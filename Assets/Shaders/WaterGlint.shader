// Moving light on open water (AGENTS.md §3: the world moves when you are not touching it). One quad over
// the whole map, drawn just above the ground by MapRenderer: _MaskTex holds one texel per cell, opaque on
// water and clear everywhere else. What is drawn is only light, so the water underneath keeps the
// terrain's own palette colour and nothing is drawn at all off the water.
//
// Real water as the blueprint (2026-12-08). The first version drew long parallel ripple lines in one fixed
// direction across the whole map; on a river that does not run that way they read as white streaks
// painted over the water (noted on host/ui-dusk). Sunlight on real moving water is the other thing: many
// small sparkles where a ripple's face happens to tilt toward the sun, each living a moment, clustered in
// drifting patches where a gust roughens the surface, and from far away only a soft sheen. So:
//   - sparkles are where two value-noise fields drifting in different directions both peak: small,
//     scattered, never lined up, and each one fades in and out as the fields slide past each other;
//   - a slow broad noise gathers them into patches that wander, the gusts;
//   - their size is tied to the screen: as a cell shrinks on screen (zoomed out) the sparkles fade and a
//     gentle broad sheen takes over, so the far map does not crawl with sub-pixel glitter;
//   - the mask is sampled bilinearly and pulled in from the shore, so the light stops a little inside the
//     water's edge, as on a bank, instead of in a cell-sized staircase.
Shader "SimWorld/WaterGlint"
{
    Properties
    {
        [NoScaleOffset] _MaskTex("Water mask (one texel per cell)", 2D) = "black" {}
        _GlintColor("Glint colour", Color) = (0.95, 0.98, 1.0, 1.0)
        _Shimmer("Sheen alpha on water", Range(0.0, 0.5)) = 0.04
        _Glint("Alpha of a sparkle", Range(0.0, 1.0)) = 0.55
        _SparkleScale("Sparkles per cell (frequency)", Range(1.0, 8.0)) = 3.2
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
            SAMPLER(sampler_linear_clamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _GlintColor;
                float _Shimmer;
                float _Glint;
                float _SparkleScale;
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

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            // Value noise in [0,1], smooth across lattice cells.
            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(i);
                float b = Hash(i + float2(1, 0));
                float c = Hash(i + float2(0, 1));
                float d = Hash(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                half raw = SAMPLE_TEXTURE2D(_MaskTex, sampler_linear_clamp, input.uv).a;
                // Bilinear across the cell grid, then pulled in from the shore: 0.5 is the water's edge, and
                // the light starts a little inside it.
                half mask = smoothstep(0.55, 0.95, raw);

                float2 p = input.positionXZ;
                float t = _Time.y;

                // How many screen pixels one cell spans: sparkles live only where they are a few pixels wide.
                // Taken before the early-out below, so the derivatives are never asked for in divergent flow.
                float cellPixels = 1.0 / max(1e-4, max(length(ddx(p)), length(ddy(p))));
                half close = saturate((cellPixels - 10.0) / 20.0);   // 0 below ~10 px a cell, 1 above ~30
                if (mask <= 0.0) return half4(0, 0, 0, 0);

                // Gusts: slow, broad patches of rougher water that wander.
                float gust = ValueNoise(p * 0.12 + float2(t * 0.05, -t * 0.03));
                gust = smoothstep(0.25, 0.85, gust);

                // Two sparkle fields drifting different ways (the second rotated so their lattices never
                // line up); a glint is where both peak at once, so it is small and short-lived.
                float2 q = p * _SparkleScale;
                float a = ValueNoise(q + float2(t * 0.9, t * 0.4));
                float2 r = float2(q.x * 0.8 - q.y * 0.6, q.x * 0.6 + q.y * 0.8) * 1.3;
                float b = ValueNoise(r - float2(t * 0.5, -t * 0.8));
                half sparkle = smoothstep(0.72, 0.9, a * b * 1.6) * (0.35 + 0.65 * gust);

                // Far away: a soft sheen in the same gust patches, no sparkles.
                half sheen = _Shimmer * (0.5 + gust);
                half alpha = mask * (sheen + sparkle * _Glint * close);
                half3 rgb = MixFog(_GlintColor.rgb, input.fogFactor);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
