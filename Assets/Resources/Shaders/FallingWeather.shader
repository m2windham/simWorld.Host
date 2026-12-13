// SimWorld/FallingWeather: a falling raindrop or snowflake, drawn by the particle systems FallingWeather.cs builds.
// Rain is a stretched billboard (a thin streak along the drop's motion), snow a square billboard (a dot); both take
// the same soft ellipse, the quad's own shape, so one shader serves both and needs no texture.
//
// Lit as a drop in the open air is: by the sun's colour and the sky's ambient (SampleSH straight up), read once per
// vertex, so a streak is bright at noon, warm at dusk and dim blue under the moon, never a white line at midnight.
// _Tint carries the kind's colour and its opacity at the zoom (FallingWeather sets it). The particle's vertex colour
// carries its fade in at birth and out on landing.
//
// A drop is hidden below the ground and beyond the map's edge (_FallMapSize, cells): the faster drops of a column
// pass under the ground before they die, and the emitter's footprint can reach past the map onto the diorama's
// table, where no weather falls. Lives under Resources so Shader.Find resolves it in a player build too.
Shader "SimWorld/FallingWeather"
{
    Properties
    {
        _Tint("Tint (rgb colour, a opacity)", Color) = (0.8, 0.85, 0.92, 0.42)
        _SunShare("Share of the sun's light", Range(0, 2)) = 0.55
        _Edge("Edge sharpness", Range(0.5, 4)) = 1.6
        _FallMapSize("Map size in cells (x, z); 0 means no limit", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+100"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "Fall"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _SunShare;
                half _Edge;
                float4 _FallMapSize;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                // Particle vertices arrive in world space (the system simulates in world space); the object
                // transform is identity for them, so this is the usual path either way.
                float3 ws = TransformObjectToWorld(input.positionOS.xyz);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = input.uv;

                Light sun = GetMainLight();
                half3 light = sun.color * _SunShare + SampleSH(half3(0, 1, 0));
                light = min(light, half3(1.25, 1.25, 1.25));
                o.color = half4(_Tint.rgb * light, _Tint.a) * input.color;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ws = input.positionWS;
                // Under the ground, or off the map when its size is known.
                bool outside = ws.y < -0.02
                    || (_FallMapSize.x > 0.5 && (ws.x < 0.0 || ws.z < 0.0 || ws.x > _FallMapSize.x || ws.z > _FallMapSize.y));
                clip(outside ? -1.0 : 1.0);

                float d = length(input.uv * 2.0 - 1.0);     // 0 at the centre, 1 at the quad's inscribed ellipse
                half a = saturate((1.0 - d) * _Edge) * input.color.a;
                clip(a - 0.003);
                return half4(input.color.rgb, a);
            }
            ENDHLSL
        }
    }
}
