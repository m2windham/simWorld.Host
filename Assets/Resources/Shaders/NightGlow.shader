// SimWorld/NightGlow: the warm pool of firelight round a fire or hearth, drawn instanced by NightGlow.cs on a
// flat quad just above the ground. It multiplies what is drawn there (Blend DstColor One: dst * (1 + glow)),
// so it lights the ground's own colour, as light does: grass turns warm green, a road warm grey, deep water
// stays dark, instead of a flat orange disc pasted on top. Light from a fire falls off fast and
// flickers, so the pool is bright at the centre, gone at its edge, and breathes on a beat of its own (the
// phase rides in the instance's unused y scale). _SimGlowStrength (0 by day, 1 at night, from the hour)
// scales it all, squared so dusk only hints at it: by day the sun drowns firelight, as it does outdoors.
//
// The pool is pulled toward the camera along its view axis by _DepthLift. Under the orthographic god camera
// that moves nothing on screen, only in depth, so the pool passes the depth test over whatever lies low on the
// ground (a floor, a rug, filth, feet) and lights that too, as a fire lights a hall's floor. Without it a floor
// drawn above the pool hid it, and a stove indoors threw no light. Lives under Resources so Shader.Find
// resolves it in a player build too.
Shader "SimWorld/NightGlow"
{
    Properties
    {
        _GlowColor("Firelight", Color) = (1.0, 0.56, 0.24, 1)
        _Intensity("Intensity (multiple of the night light at the centre)", Range(0, 8)) = 4
        _DepthLift("Depth lift toward the camera (world units)", Range(0, 1)) = 0.35
        _Flicker("Flicker", Range(0, 0.5)) = 0.18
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
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }

            Blend DstColor One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GlowColor;
                half _Intensity;
                half _Flicker;
                float _DepthLift;
            CBUFFER_END

            half _SimGlowStrength;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half flicker : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                float3 ws = TransformObjectToWorld(input.positionOS.xyz);
                ws -= GetViewForwardDir() * _DepthLift;   // toward the camera: same place on screen, nearer in depth
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = input.uv;
                float phase = frac(length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21)) - 1.0) * 6.2831853;
                float t = _Time.y;
                // Three unrelated rates, so the flicker never settles into a visible rhythm.
                half f = 0.5 * sin(t * 7.3 + phase) + 0.3 * sin(t * 13.1 + phase * 2.7) + 0.2 * sin(t * 2.9 + phase * 1.3);
                o.flicker = 1.0 + _Flicker * f;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float d = length(input.uv - 0.5) * 2.0;     // 0 at the fire, 1 at the pool's edge
                half fall = saturate(1.0 - d);
                fall = fall * fall;                         // bright near the fire, a long faint tail
                half night = _SimGlowStrength * _SimGlowStrength;
                half3 c = _GlowColor.rgb * (_Intensity * night * input.flicker * fall);
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
