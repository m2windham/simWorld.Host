// SimWorld/GrassTuft: a tuft of grass blades, drawn instanced by GrassTufts.cs at the close zooms.
//
// The colour is the ground's own: the palette texel of the cell the tuft grows from (_SimCellTex, the texture
// FidelityTerrain draws from, set as a global by GroundDressing), darker at the root where blades shade each
// other and lighter, yellower, at the tip where they catch the sun and dry, as real grass does. That ramp is
// what makes a tuft read against the meadow it grows from: the first version kept it mild and at ViewSize 12
// the tufts vanished into the ground (DougPC, 2026-12-08). Lit with the
// ground's normal (straight up), so a tuft never reads brighter or darker than the meadow it stands in, only
// textured. It sways a little, the root still, the tip most. _SimTuftFade (1 close, 0 from ViewSize 26) lowers
// the blades into the ground as the camera pulls back, so they leave without popping. Casts no shadow.
// Lives under Resources so Shader.Find resolves it in a player build too.
Shader "SimWorld/GrassTuft"
{
    Properties
    {
        _RootShade("Root shade", Range(0, 1)) = 0.45
        _TipLift("Tip lift", Range(1, 2)) = 1.45
        _Sway("Sway (cells at the tip)", Range(0, 0.2)) = 0.05
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half _RootShade;
            half _TipLift;
            half _Sway;
        CBUFFER_END

        TEXTURE2D(_SimCellTex);
        float4 _SimMapSize;
        half _SimTuftFade;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float Hash(float2 p)
        {
            return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
        }

        // The blade's world position: lowered by the fade, bent by the wind, tip most.
        float3 TuftWorld(Attributes input, out float3 origin, out float h)
        {
            origin = TransformObjectToWorld(float3(0, 0, 0));
            h = input.uv.y;
            float3 os = input.positionOS.xyz;
            os.y *= _SimTuftFade;
            float3 ws = TransformObjectToWorld(os);
            float t = _Time.y;
            float gust = 0.6 + 0.4 * sin(t * 0.7 + origin.x * 0.11 + origin.z * 0.07);
            float2 wind = float2(sin(t * 1.9 + origin.x * 0.9 + origin.z * 0.6), cos(t * 1.4 + origin.z * 0.8 - origin.x * 0.3));
            ws.xz += wind * (_Sway * gust * h * h * _SimTuftFade);
            return ws;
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
            #pragma multi_compile_instancing

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 albedo : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                float3 origin;
                float h;
                float3 ws = TuftWorld(input, origin, h);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);

                int2 c = clamp(int2(floor(origin.xz)), int2(0, 0), int2(max(_SimMapSize.xy, 1.0)) - 1);
                half3 ground = LOAD_TEXTURE2D_LOD(_SimCellTex, c, 0).rgb;
                half vary = 0.9 + 0.2 * Hash(origin.xz);
                half3 tip = ground * _TipLift * half3(1.1, 1.06, 0.72);   // sun-bleached tips, a straw cast
                o.albedo = lerp(ground * _RootShade, tip, h) * vary;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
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
                surface.albedo = input.albedo;
                surface.metallic = 0;
                surface.smoothness = 0.08;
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
            Cull Off
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 origin;
                float h;
                return TransformWorldToHClip(TuftWorld(input, origin, h));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 origin;
                float h;
                return TransformWorldToHClip(TuftWorld(input, origin, h));
            }

            half4 Frag() : SV_Target
            {
                float3 n = float3(0, 1, 0);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(n);
                    float2 remapped = saturate(oct * 0.5 + 0.5);
                    return half4(PackFloat2To888(remapped), 0.0);
                #else
                    return half4(n, 0.0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
