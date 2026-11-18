// SimWorld/SnowOverlay: snow lying on the ground, drawn by MapRenderer (SnowOverlay.cs) on one quad just above
// the terrain. _SnowTex holds one texel per cell, R the cell's opacity (SnowOverlay.AlphaFor of its depth),
// sampled bilinearly at a noise-warped position so a drift's edge is soft and irregular rather than a grid
// (land register, AGENTS.md section 3). Thin snow is broken into patches by the same noise, so a dusting reads as
// a dusting and deep snow as an even coat. Lit by URP's PBR path, so tree and building shadows and SSAO fall on
// it as they do on the ground. Lives under Resources so Shader.Find resolves it in a player build too.
Shader "SimWorld/SnowOverlay"
{
    Properties
    {
        [NoScaleOffset] _SnowTex("Snow opacity (R, one texel per cell)", 2D) = "black" {}
        [NoScaleOffset] _NoiseTex("Noise (MapRenderer.BuildNoiseTexture)", 2D) = "grey" {}
        _MapSize("Map size in cells (xy)", Vector) = (200, 200, 0, 0)
        _SnowColor("Snow colour", Color) = (0.82, 0.84, 0.88, 1)
        _EdgeWarp("Edge warp (cells)", Range(0, 1.2)) = 0.6
        _Patchiness("Patchiness of thin snow", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MapSize;
                half4 _SnowColor;
                half _EdgeWarp;
                half _Patchiness;
            CBUFFER_END

            TEXTURE2D(_SnowTex);
            SAMPLER(sampler_SnowTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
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
                // The baked noise tiles every 32 cells (MapRenderer.BuildNoiseTexture); .rg are two octaves, .b patches.
                half4 n = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz * (0.55 / 32.0));
                float2 warped = xz + (n.rg - 0.5) * _EdgeWarp;
                half a = SAMPLE_TEXTURE2D(_SnowTex, sampler_SnowTex, warped / _MapSize.xy).r;

                // Thin snow lies in patches; deep snow covers. At full opacity the noise no longer matters.
                half patch = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, xz * (1.7 / 32.0)).b;
                half cover = saturate(a * 1.6);
                a *= lerp(1.0 - _Patchiness * (1.0 - saturate(patch * 1.8)), 1.0, cover);
                clip(a - 0.004);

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
                surface.albedo = _SnowColor.rgb;
                surface.metallic = 0;
                surface.smoothness = 0.15;
                surface.occlusion = 1;
                surface.alpha = a;
                surface.normalTS = half3(0, 0, 1);

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, a);
            }
            ENDHLSL
        }
    }
}
