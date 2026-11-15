// Tilt-shift for the orthographic god view: a sharp horizontal band through the focus (the screen's
// middle, where the pivot is) and a blur that rises toward the top and bottom edges. Under an
// orthographic camera depth says nothing about distance from the eye, so Bokeh depth of field blurs the
// whole frame alike; a diorama reads from where on the screen a thing is, so this blurs by screen row.
// Two separable passes (0 horizontal, 1 vertical) driven by TiltShiftFeature.
Shader "Hidden/SimWorld/TiltShift"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Blend Off Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        // x: strength 0..1; y: half-height of the sharp band, in screen fractions; z: blur radius in
        // pixels at full strength at the frame's top and bottom edge.
        float4 _TiltShiftParams;
        // xy: one pixel, in uv.
        float4 _TiltShiftTexel;

        float BlurRadius(float v)
        {
            float d = saturate((abs(v - 0.5) - _TiltShiftParams.y) / (0.5 - _TiltShiftParams.y));
            return d * d * _TiltShiftParams.x * _TiltShiftParams.z;
        }

        half4 Tap(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
        }

        // Nine-tap Gaussian along dir, its taps spread so the kernel reaches about the radius.
        half4 Blur(float2 uv, float2 dir)
        {
            // In the sharp band r is 0 and every tap lands on uv: the same pixel back. No branch, so
            // no divergence at the band's edge.
            float r = BlurRadius(uv.y);
            float2 stride = dir * _TiltShiftTexel.xy * (r / 3.0);
            half4 c = Tap(uv) * 0.2270270;
            c += (Tap(uv + stride) + Tap(uv - stride)) * 0.1945946;
            c += (Tap(uv + stride * 2.0) + Tap(uv - stride * 2.0)) * 0.1216216;
            c += (Tap(uv + stride * 3.0) + Tap(uv - stride * 3.0)) * 0.0540541;
            c += (Tap(uv + stride * 4.0) + Tap(uv - stride * 4.0)) * 0.0162162;
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "TiltShiftHorizontal"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return Blur(input.texcoord, float2(1.0, 0.0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "TiltShiftVertical"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return Blur(input.texcoord, float2(0.0, 1.0));
            }
            ENDHLSL
        }
    }
}
