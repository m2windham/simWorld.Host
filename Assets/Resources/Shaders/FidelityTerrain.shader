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
// texture that only reads at the close zooms. Lit by URP's own PBR path: sun, shadows, SSAO, fog.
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

        // The cell colour and class at world xz, blended across cell boundaries.
        half4 BlendedCell(float2 xz)
        {
            float2 warp = Noise(xz * 0.55).rg - 0.5;
            float2 t = xz + warp * _EdgeWarp - 0.5;      // texel centres sit at integer + 0.5
            float2 i = floor(t);
            float2 f = smoothstep(0.5 - _EdgeSoftness, 0.5 + _EdgeSoftness, frac(t));
            int2 c = int2(i);
            half4 a = LoadCell(c);
            half4 b = LoadCell(c + int2(1, 0));
            half4 d = LoadCell(c + int2(0, 1));
            half4 e = LoadCell(c + int2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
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
                albedo *= 1.0 + land * (patch * 2.0 * _PatchStrength + fine * 2.0 * _FineStrength);

                // Vegetated ground: drier, yellower where the patch noise is high; lusher where low.
                half3 dry = albedo * half3(1.06, 1.03, 0.90);
                half3 lush = albedo * half3(0.93, 1.01, 0.93);
                albedo = lerp(albedo, lerp(lush, dry, saturate(patch * 2.5 + 0.5)), veg * 0.5);

                // Close zoom: blade-like streaks on vegetated ground, grit on bare ground.
                if (_Detail > 0.001)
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
                surface.smoothness = water * 0.35;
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
