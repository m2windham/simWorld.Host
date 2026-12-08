// SimWorld/DioramaBase: the map's edge as a finished model base, drawn by DioramaBase.cs in one mesh whose UV.x
// says which piece a face is: 0 the earth block's cut faces, 1 the plinth's top, 2 the plinth's sides, 3 the
// table.
//
// The earth is drawn as a cut through real ground, from the top: the turf or edge cell's own colour as a thin
// lip, dark topsoil, lighter subsoil with stones in it, then grey bedrock, each boundary wavering along the edge
// as strata do. Where the edge cell is water the cut is clear resin, deep green-blue, glossy, with a bright
// meniscus line, over a band of riverbed. The plinth is timber with grain along its length and a dark trim
// line at its edges (it is a made thing, the settlement register). The table is dark wood, darker close in
// where the plinth shades it. All of it is lit by URP like the map, so it goes dark at night with the land.
// Lives under Resources so Shader.Find resolves it in a player build too.
Shader "SimWorld/DioramaBase"
{
    Properties
    {
        _Topsoil("Topsoil", Color) = (0.27, 0.19, 0.12, 1)
        _Subsoil("Subsoil", Color) = (0.55, 0.41, 0.27, 1)
        _Stone("Stones", Color) = (0.56, 0.54, 0.5, 1)
        _Bedrock("Bedrock", Color) = (0.42, 0.39, 0.36, 1)
        _Resin("Resin water", Color) = (0.1, 0.3, 0.32, 1)
        _Riverbed("Riverbed", Color) = (0.48, 0.43, 0.33, 1)
        _Timber("Plinth timber", Color) = (0.47, 0.32, 0.2, 1)
        _Trim("Plinth trim", Color) = (0.16, 0.1, 0.06, 1)
        _TableWood("Table", Color) = (0.2, 0.135, 0.085, 1)
        _Shape("Earth depth, plinth margin, plinth height (set by DioramaBase.cs)", Vector) = (2.6, 1.4, 0.9, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Topsoil;
            half4 _Subsoil;
            half4 _Stone;
            half4 _Bedrock;
            half4 _Resin;
            half4 _Riverbed;
            half4 _Timber;
            half4 _Trim;
            half4 _TableWood;
            float4 _Shape;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SimCellTex);
            float4 _SimMapSize;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float part : TEXCOORD2;
                half fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs v = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = v.positionCS;
                o.positionWS = v.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.part = input.uv.x;
                o.fogFactor = ComputeFogFactor(v.positionCS.z);
                return o;
            }

            float Hash1(float n) { return frac(sin(n * 12.9898) * 43758.5453); }
            float Hash2(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            // Smooth 1D value noise in [0,1].
            float Noise1(float x)
            {
                float i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(Hash1(i), Hash1(i + 1.0), f);
            }

            // Smooth 2D value noise in [0,1].
            float Noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash2(i), b = Hash2(i + float2(1, 0)), c = Hash2(i + float2(0, 1)), d = Hash2(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Distance to the nearest of a jittered grid of points: small values are inside a stone.
            float Pebble(float2 p)
            {
                float2 i = floor(p);
                float best = 9.0;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 c = i + float2(x, y);
                    float2 h = float2(Hash2(c), Hash2(c + 17.3));
                    float r = 0.18 + 0.22 * Hash2(c + 41.7);           // each stone its own size
                    float2 d = (c + h - p) * float2(1.0, 1.35);         // a little flattened, as stones lie
                    best = min(best, length(d) / r);
                }
                return best;
            }

            // The cut face of the earth block: depth below the ground, and position along the edge.
            half3 EarthAt(float3 ws, float3 n, out half smooth)
            {
                smooth = 0.05;
                float e = abs(n.x) > 0.5 ? ws.z : ws.x;
                float d = -ws.y;
                int2 c = clamp(int2(floor(ws.xz - n.xz * 0.5)), int2(0, 0), int2(max(_SimMapSize.xy, 1.0)) - 1);
                half4 edge = LOAD_TEXTURE2D_LOD(_SimCellTex, c, 0);
                bool water = edge.a < 0.25;

                float grain = Noise2(float2(e * 3.1, d * 3.1)) - 0.5;
                if (water)
                {
                    float surface = 0.7 + (Noise1(e * 0.3) - 0.5) * 0.1;
                    if (d < surface)
                    {
                        smooth = 0.88;
                        half3 resin = _Resin.rgb * lerp(1.15, 0.55, saturate(d / surface));
                        return d < 0.025 ? lerp(resin, half3(0.75, 0.85, 0.85), 0.6) : resin;   // the meniscus
                    }
                    if (d < surface + 0.25) return _Riverbed.rgb * (1.0 + grain * 0.25);
                }

                float lip = 0.07 + Noise1(e * 2.3) * 0.05;
                if (!water && d < lip) return edge.rgb * 0.78;                                 // turf, the cell's own

                float top = 0.55 + (Noise1(e * 0.35) - 0.5) * 0.35;
                if (d < top) return _Topsoil.rgb * (1.0 + grain * 0.3);

                float sub = 1.75 + (Noise1(e * 0.22 + 17.0) - 0.5) * 0.6;
                if (d < sub)
                {
                    half3 soil = _Subsoil.rgb * (1.0 + grain * 0.22);
                    float stone = Pebble(float2(e, d) * 2.6);
                    if (stone < 1.0)
                        return _Stone.rgb * (0.82 + 0.3 * Hash2(floor(float2(e, d) * 2.6))) * lerp(1.0, 0.8, stone);
                    return soil * lerp(0.85, 1.0, saturate(stone - 1.0));                   // soil darker round a stone
                }

                float band = Noise1(d * 6.0 + Noise1(e * 0.5) * 2.0);
                return _Bedrock.rgb * (0.88 + 0.2 * band + grain * 0.12);
            }

            // Timber, the grain along the piece's length (its longer axis on that face).
            half3 TimberAt(float3 ws, float3 n, bool top)
            {
                float along, across;
                if (top)
                {
                    bool zMargin = ws.z < 0.0 || ws.z > _SimMapSize.y;
                    along = zMargin ? ws.x : ws.z;
                    across = zMargin ? ws.z : ws.x;
                }
                else
                {
                    along = abs(n.x) > 0.5 ? ws.z : ws.x;
                    across = ws.y;
                }
                float rings = Noise1(across * 9.0 + Noise1(along * 0.35) * 3.0);
                float streak = Noise2(float2(along * 0.6, across * 24.0));
                half3 wood = _Timber.rgb * (0.82 + 0.22 * rings + 0.1 * (streak - 0.5));

                // Dark trim at the plinth's edges: the outer top edge, the groove where the earth sits, the foot.
                float mx = min(abs(ws.x), abs(ws.x - _SimMapSize.x));
                float mz = min(abs(ws.z), abs(ws.z - _SimMapSize.y));
                float inner = (ws.x >= 0.0 && ws.x <= _SimMapSize.x) ? mz : (ws.z >= 0.0 && ws.z <= _SimMapSize.y) ? mx : min(mx, mz);
                float edgeDist;
                if (top)
                {
                    float outer = _Shape.y - max(max(-ws.x, ws.x - _SimMapSize.x), max(-ws.z, ws.z - _SimMapSize.y));
                    edgeDist = min(outer, inner);
                }
                else
                {
                    float yTop = -_Shape.x, yFoot = -(_Shape.x + _Shape.z);
                    edgeDist = min(yTop - ws.y, ws.y - yFoot);
                }
                return lerp(_Trim.rgb, wood, smoothstep(0.03, 0.09, edgeDist));
            }

            // The table: dark wood, shaded close to the plinth, fading a little with distance.
            half3 TableAt(float3 ws)
            {
                float2 lo = -_Shape.yy, hi = _SimMapSize.xy + _Shape.yy;
                float2 q = max(max(lo - ws.xz, ws.xz - hi), 0.0);
                float dist = length(q);
                float contact = lerp(0.45, 1.0, smoothstep(0.0, 4.0, dist));
                float far = lerp(1.0, 0.7, smoothstep(30.0, 160.0, dist));
                float grain = Noise2(float2(ws.x * 0.08, ws.z * 1.7));
                return _TableWood.rgb * contact * far * (0.9 + 0.2 * grain);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                half smooth = 0.1;
                half3 albedo;
                if (input.part < 0.5) albedo = EarthAt(input.positionWS, n, smooth);
                else if (input.part < 2.5) { albedo = TimberAt(input.positionWS, n, input.part < 1.5); smooth = 0.25; }
                else { albedo = TableAt(input.positionWS); smooth = 0.2; }

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(n);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = 0;
                surface.smoothness = smooth;
                surface.occlusion = 1;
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

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(Attributes input) : SV_POSITION { return TransformObjectToHClip(input.positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            V2F Vert(Attributes input)
            {
                V2F o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 Frag(V2F input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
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
