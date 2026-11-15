// Moving light on open water (AGENTS.md §3: the world moves when you are not touching it). One quad over
// the whole map, drawn just above the ground by MapRenderer: _MaskTex holds one texel per cell, opaque on
// water and clear everywhere else, point-sampled so the glint stops exactly where the terrain's water
// stops. What is drawn is only light: short ripple lines that travel and break up, so the water underneath keeps
// the terrain's own palette colour and nothing is drawn at all off the water.
Shader "SimWorld/WaterGlint"
{
    Properties
    {
        [NoScaleOffset] _MaskTex("Water mask (one texel per cell)", 2D) = "black" {}
        _GlintColor("Glint colour", Color) = (0.92, 0.97, 1.0, 1.0)
        _Shimmer("Alpha everywhere on water", Range(0.0, 0.5)) = 0.04
        _Glint("Alpha added on a crest", Range(0.0, 1.0)) = 0.45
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
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_point_clamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _GlintColor;
                float _Shimmer;
                float _Glint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 positionXZ : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.uv = input.uv;
                output.positionXZ = pos.positionWS.xz;
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_point_clamp, input.uv).a;

                // Thin ripple lines across the flow, wavering as they travel, broken into short dashes by a
                // slow patchwork that drifts the other way: light catching ripples, not spots on the water.
                float2 p = input.positionXZ;
                float t = _Time.y;
                float along = dot(p, float2(0.8, 0.6));
                float across = dot(p, float2(-0.6, 0.8));
                float ripple = sin(across * 5.0 + t * 1.4 + sin(along * 0.9 + t * 0.3) * 1.5);
                float patch = sin(along * 0.7 - t * 0.5) * sin(across * 0.45 + along * 0.3 + t * 0.35);
                half crest = smoothstep(0.88, 1.0, ripple) * smoothstep(0.2, 0.8, patch);

                half alpha = mask * (_Shimmer + crest * _Glint);
                half3 rgb = MixFog(_GlintColor.rgb, input.fogFactor);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
