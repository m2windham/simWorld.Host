// SimWorld/FidelityTerrain: the ground of the fidelity lane, drawn by MapRenderer on one quad.
//
// _CellTex holds one texel per cell: RGB the terrain's palette colour, A its class (0 water, 0.5 bare
// ground, 1 vegetated ground). It is point-sampled by hand: four Loads blended with a smoothstep over a
// noise-warped cell coordinate, so a boundary between two terrains is a soft, irregular seam about
// _EdgeSoftness cells wide instead of a hard, gridded edge. Over that: low-frequency value noise
// (patches several cells across) and fine noise, grass tone shifts where A says vegetated, a shoreline
// band where the blended class crosses from water to land, and _OccTex (one texel per cell, built and
// blurred on the CPU from what stands on the cells) darkening the ground under and around trees and
// buildings. _Detail (0..1, set from the camera's ViewSize; 0 at ViewSize >= 16) fades in sub-cell
// texture that only reads at the close zooms. When GroundDressing.cs has set its globals, that sub-cell texture
// is a detail layer per kind of ground instead (GroundDetailTextures.cs: blades, pebbles, ripples, setts),
// blended across cell edges like the colour, with its wetness as gloss; unset, the old close-zoom texture draws.
// Lit by URP's own PBR path: sun, shadows, SSAO, fog.
// Lives under Resources so Shader.Find resolves it in a player build too.
Shader "SimWorld/FidelityTerrain"
{
    Properties
    {
        [NoScaleOffset] _CellTex("Cells (RGB colour, A class)", 2D) = "grey" {}
        [NoScaleOffset] _OccTex("Occlusion (R)", 2D) = "black" {}
        [NoScaleOffset] _NoiseTex("Noise (MapRenderer.BuildNoiseTexture)", 2D) = "grey" {}
        _MapSize("Map size in cells (xy)", Vector) = (200, 200, 0, 0)
        _EdgeSoftness("Edge softness (cells)", Range(0, 0.5)) = 0.42
        _EdgeWarp("Edge warp (cells)", Range(0, 1.2)) = 0.7
        _PatchStrength("Patch value noise", Range(0, 0.3)) = 0.08
        _FineStrength("Fine value noise", Range(0, 0.2)) = 0.04
        _OccStrength("Occlusion darkening", Range(0, 1)) = 0.1
        _ShoreTint("Shore tint", Color) = (0.78, 0.72, 0.55, 1)
        _Detail("Close-zoom detail (0..1)", Range(0, 1)) = 0
    }

    SubShader
    {
        // The queue does not decide tree shadows (an earlier note blamed Geometry+1): captured alternately
        // at 2000 and 2001 they are the same. What decides them is shadow-map texel size; see docs/NOW.md.
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MapSize;
            half _EdgeSoftness;
            half _EdgeWarp;
            half _PatchStrength;
            half _FineStrength;
            half _OccStrength;
            half4 _ShoreTint;
            half _Detail;
        CBUFFER_END

        TEXTURE2D(_CellTex);
        TEXTURE2D(_OccTex);
        SAMPLER(sampler_OccTex);

        TEXTURE2D(_NoiseTex);
        SAMPLER(sampler_NoiseTex);

        // Ground splotches (GroundSplotch.cs): globals, not material properties, so MapRenderer's material
        // needs no change and the SRP Batcher's UnityPerMaterial is untouched. Unset, the strength is 0 and the
        // ground is drawn exactly as before.
        TEXTURE2D(_SimGroundSplotch);
        SAMPLER(sampler_SimGroundSplotch);
        half _SimGroundSplotchStrength;

        // Ground detail (GroundDressing.cs, 2026-12-08): a surface texture per ground kind, made in code
        // (GroundDetailTextures.cs). _SimGroundKind holds one texel per cell, the cell's GroundKind; the array
        // holds one tiling layer per kind, R value (0.5 neutral) and G wetness. Globals, like the splotches, so
        // MapRenderer's material is untouched; unset, the strength is 0 and the ground is drawn as before.
        TEXTURE2D(_SimGroundKind);
        TEXTURE2D_ARRAY(_SimGroundDetail);
        SAMPLER(sampler_SimGroundDetail);
        half _SimGroundDetailStrength;
        float _SimGroundDetailTileCells;

        // Value noise in [0,1] from the baked tiling texture (MapRenderer.BuildNoiseTexture, 32 lattice cells
        // across): one unit of p is one lattice cell. Computed here it cost ~30 hashes a pixel, 0.6-1.1 ms.
        // .r .g .a are single octaves with different seeds, .b three octaves (the patch noise).
        half4 Noise(float2 p)
        {
            return SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p * (1.0 / 32.0));
        }

        half4 LoadCell(int2 c)
        {
            c = clamp(c, int2(0, 0), int2(_MapSize.xy) - 1);
            return LOAD_TEXTURE2D(_CellTex, c);
        }

        // The four cells around world xz and the blend weights between them, on the noise-warped coordinate:
        // c is the lower-left cell, f the weight toward +x and +z.
        void CellCorners(float2 xz, out int2 c, out float2 f)
        {
            float2 warp = Noise(xz * 0.55).rg - 0.5;
            float2 t = xz + warp * _EdgeWarp - 0.5;      // texel centres sit at integer + 0.5
            f = smoothstep(0.5 - _EdgeSoftness, 0.5 + _EdgeSoftness, frac(t));
            c = int2(floor(t));
        }

        // The cell colour and class at world xz, blended across cell boundaries.
        half4 BlendedCell(float2 xz)
        {
            int2 c;
            float2 f;
            CellCorners(xz, c, f);
            half4 a = LoadCell(c);
            half4 b = LoadCell(c + int2(1, 0));
            half4 d = LoadCell(c + int2(0, 1));
            half4 e = LoadCell(c + int2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
        }

        // A cell's code in _SimGroundKind: the GroundKind in the low seven bits, and the top bit set where ground
        // that would grow grass is under a roof (GroundKinds.IndoorBit): a hall's floor is trodden earth.
        uint LoadKind(int2 c)
        {
            c = clamp(c, int2(0, 0), int2(_MapSize.xy) - 1);
            return (uint)(LOAD_TEXTURE2D(_SimGroundKind, c).r * 255.0 + 0.5);
        }

        // One kind's detail (R value, G wetness): two reads of its layer at different angles and scales,
        // blended by a slow noise, so the 4-cell tile never shows as a repeat. Gradients are passed in,
        // taken outside any branch, so the mips are right where neighbouring pixels take different paths.
        half2 KindDetail(uint kind, float2 uvA, float2 uvB, float4 gradA, float4 gradB, half mixB)
        {
            kind &= 127u;
            half2 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_SimGroundDetail, sampler_SimGroundDetail, uvA, kind, gradA.xy, gradA.zw).rg;
            half2 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_SimGroundDetail, sampler_SimGroundDetail, uvB, kind, gradB.xy, gradB.zw).rg;
            return lerp(a, b, mixB);
        }

        // The ground's detail at world xz, blended across cell edges with the same weights as the colour,
        // so a meadow's blades fade into a road's stones along the same soft, irregular seam. indoor is how far
        // xz is into roofed ground that would otherwise grow grass, blended the same way.
        half2 GroundDetail(float2 xz, out half indoor)
        {
            float tile = max(1.0, _SimGroundDetailTileCells);
            float2 uvA = xz / tile;
            float2 uvB = float2(xz.x * 0.799 - xz.y * 0.602, xz.x * 0.602 + xz.y * 0.799) / (tile * 1.13) + 0.37;
            float4 gradA = float4(ddx(uvA), ddy(uvA));
            float4 gradB = float4(ddx(uvB), ddy(uvB));
            half mixB = smoothstep(0.3, 0.7, Noise(xz * 0.09).g);

            int2 c;
            float2 f;
            CellCorners(xz, c, f);
            uint k00 = LoadKind(c);
            uint k10 = LoadKind(c + int2(1, 0));
            uint k01 = LoadKind(c + int2(0, 1));
            uint k11 = LoadKind(c + int2(1, 1));
            half4 in4 = half4(k00 >= 128u, k10 >= 128u, k01 >= 128u, k11 >= 128u);
            indoor = lerp(lerp(in4.x, in4.y, f.x), lerp(in4.z, in4.w, f.x), f.y);

            // Most pixels: one kind, two reads. No early return, so every path assigns the result (an early
            // return here drew D3D's "potentially uninitialized variable" warning, which fails the shader test).
            half2 d = KindDetail(k00, uvA, uvB, gradA, gradB, mixB);
            if (k00 != k10 || k00 != k01 || k00 != k11)
            {
                half2 d10 = KindDetail(k10, uvA, uvB, gradA, gradB, mixB);
                half2 d01 = KindDetail(k01, uvA, uvB, gradA, gradB, mixB);
                half2 d11 = KindDetail(k11, uvA, uvB, gradA, gradB, mixB);
                d = lerp(lerp(d, d10, f.x), lerp(d01, d11, f.x), f.y);
            }
            return d;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = v.positionCS;
                o.positionWS = v.positionWS;
                o.fogFactor = ComputeFogFactor(v.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 xz = input.positionWS.xz;
                half4 cell = BlendedCell(xz);
                half3 albedo = cell.rgb;
                half cls = cell.a;
                half water = saturate(1.0 - cls * 2.0);           // 1 in open water, 0 on any land
                half veg = saturate(cls * 2.0 - 1.0);             // 1 on vegetated ground

                // Patches several cells across, and a fine grain: value, not hue, so the palette still reads.
                half patch = Noise(xz * 0.075).b - 0.5;
                half fine = Noise(xz * 1.7).a - 0.5;
                half land = 1.0 - water;

                // Ground detail per kind (read here, applied below), and whether this is a roofed floor.
                half2 detail2 = half2(0.5, 0);
                half indoor = 0;
                if (_SimGroundDetailStrength > 0.001)
                    detail2 = GroundDetail(xz, indoor);

                // Under a roof nothing grows: a hall's floor is trodden earth, not the meadow it was built on.
                albedo = lerp(albedo, half3(0.16, 0.115, 0.075), indoor * 0.85);
                veg *= 1.0 - indoor;

                albedo *= 1.0 + land * (patch * 2.0 * _PatchStrength + fine * 2.0 * _FineStrength);

                // Vegetated ground: drier, yellower where the patch noise is high; lusher where low.
                half3 dry = albedo * half3(1.06, 1.03, 0.90);
                half3 lush = albedo * half3(0.93, 1.01, 0.93);
                albedo = lerp(albedo, lerp(lush, dry, saturate(patch * 2.5 + 0.5)), veg * 0.5);

                // Ground detail per kind: blades, ripples, pebbles, setts (GroundDetailTextures.cs).
                half wetness = 0;
                if (_SimGroundDetailStrength > 0.001)
                {
                    half2 d = detail2;
                    // Stronger close up, where a cell is many pixels across; a whisper of it far out, where the
                    // mips have averaged most of it away anyway.
                    half amp = _SimGroundDetailStrength * lerp(0.5, 1.0, _Detail);
                    albedo *= 1.0 + (d.x - 0.5) * 1.5 * amp * land;
                    wetness = d.y * land * saturate(amp);
                    albedo *= 1.0 - wetness * 0.22;
                }

                // Close zoom: blade-like streaks on vegetated ground, grit on bare ground. The older, cheaper
                // version of the detail above, kept for when that is off.
                if (_Detail > 0.001 && _SimGroundDetailStrength <= 0.001)
                {
                    float blades = Noise(float2(xz.x * 9.0 + xz.y * 3.0, xz.y * 22.0 - xz.x * 5.0)).a;
                    float grit = Noise(xz * 14.0).r;
                    half detail = lerp((grit - 0.5) * 0.14, (blades - 0.5) * 0.20, veg) * land;
                    albedo *= 1.0 + detail * _Detail;
                }

                // Splotches that break up the cell grid: grass clumps and dry patches on vegetated ground,
                // pebbles and damp patches on bare ground, wind ripples where bare ground is bright (sand).
                // One sample every 8 cells, and a breakup mask from a rotated 13.7-cell sample, so the repeat
                // never lines up. Value only, like the noise above, so the palette still reads.
                if (_SimGroundSplotchStrength > 0.001)
                {
                    half4 s = SAMPLE_TEXTURE2D(_SimGroundSplotch, sampler_SimGroundSplotch, xz * 0.125);
                    float2 r = float2(xz.x * 0.6 - xz.y * 0.8, xz.x * 0.8 + xz.y * 0.6) * (1.0 / 13.7);
                    half breakup = SAMPLE_TEXTURE2D(_SimGroundSplotch, sampler_SimGroundSplotch, r).a;
                    half sandy = saturate((dot(cell.rgb, half3(0.2126, 0.7152, 0.0722)) - 0.45) * 8.0);
                    half bare = lerp(s.g, s.b, sandy);
                    half v = lerp(bare, s.r, veg) - 0.5;
                    albedo *= 1.0 + v * _SimGroundSplotchStrength * saturate(0.35 + breakup * 1.3) * land;
                }

                // Shoreline: a pale band of wet sand on the land side of the seam, deeper water further out.
                half shore = saturate(1.0 - abs(water - 0.22) * 6.0);
                albedo = lerp(albedo, _ShoreTint.rgb, shore * 0.45);
                albedo *= 1.0 - water * saturate((water - 0.6) * 2.5) * 0.18;

                // Under and around trees and buildings.
                half occ = SAMPLE_TEXTURE2D(_OccTex, sampler_OccTex, xz / _MapSize.xy).r;
                albedo *= 1.0 - occ * _OccStrength * land;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = half3(0, 1, 0);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.specular = half3(0, 0, 0);
                surface.metallic = 0;
                surface.smoothness = max(water * 0.35, wetness * 0.6);
                surface.occlusion = 1.0 - occ * 0.5 * land;
                surface.alpha = 1;
                surface.normalTS = half3(0, 0, 1);

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target
            {
                float3 n = float3(0, 1, 0);
                #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5);
                return half4(PackFloat2To888(oct), 0);
                #else
                return half4(n, 0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
