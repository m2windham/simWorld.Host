using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace SimWorldHost
{
    /// <summary>
    /// Tilt-shift for the orthographic god view (AGENTS.md §3, diorama framing): a sharp band across the
    /// middle of the screen and a blur that rises toward the top and bottom. Bokeh depth of field was tried
    /// and removed because under an orthographic camera it blurs the whole frame alike; this blurs by screen
    /// row instead. Its strength is <see cref="IsoCamera.DioramaBlend"/>, which the camera writes to
    /// <see cref="Strength"/>: off at the settlement band, full at the region band. At zero the pass is not
    /// enqueued at all, so close up it costs nothing.
    /// </summary>
    public sealed class TiltShiftFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _shader;

        [Tooltip("Half-height of the sharp band through the focus, as a fraction of the screen height.")]
        [SerializeField, Range(0f, 0.45f)] private float _bandHalfHeight = 0.12f;

        [Tooltip("Blur radius in pixels at the top and bottom edge, at full strength, for a 1080-pixel-tall frame.")]
        [SerializeField, Range(0f, 32f)] private float _maxRadiusAt1080 = 12f;

        /// <summary>0 for no blur, 1 for full; written by <see cref="IsoCamera"/> from its DioramaBlend.</summary>
        public static float Strength;

        private Material _material;
        private TiltShiftPass _pass;

        public override void Create()
        {
            if (_shader == null) return;
            _material = CoreUtils.CreateEngineMaterial(_shader);
            _pass = new TiltShiftPass(_material) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // The game camera only: the scene view and previews stay sharp.
            if (_pass == null || Strength <= 0.001f || renderingData.cameraData.cameraType != CameraType.Game) return;

            _pass.Setup(Strength, _bandHalfHeight, _maxRadiusAt1080);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
        }

        private sealed class TiltShiftPass : ScriptableRenderPass
        {
            private static readonly int ParamsId = Shader.PropertyToID("_TiltShiftParams");
            private static readonly int TexelId = Shader.PropertyToID("_TiltShiftTexel");

            private readonly Material _material;
            private float _strength;
            private float _band;
            private float _radiusAt1080;

            public TiltShiftPass(Material material)
            {
                _material = material;
                profilingSampler = new ProfilingSampler("TiltShift");
                requiresIntermediateTexture = true;
            }

            public void Setup(float strength, float band, float radiusAt1080)
            {
                _strength = strength;
                _band = band;
                _radiusAt1080 = radiusAt1080;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;

                TextureHandle source = resources.activeColorTexture;
                TextureDesc desc = renderGraph.GetTextureDesc(source);
                desc.name = "_TiltShiftHorizontal";
                desc.clearBuffer = false;
                TextureHandle horizontal = renderGraph.CreateTexture(desc);

                // Constant for the frame, so set once here rather than per pass.
                _material.SetVector(ParamsId, new Vector4(_strength, _band, _radiusAt1080 * desc.height / 1080f, 0f));
                _material.SetVector(TexelId, new Vector4(1f / desc.width, 1f / desc.height, 0f, 0f));

                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, horizontal, _material, 0), "TiltShift Horizontal");
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(horizontal, source, _material, 1), "TiltShift Vertical");
            }
        }
    }
}
