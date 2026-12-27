using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SimWorldHost.UI
{
    /// <summary>What one graphics level changes in the render pipeline.</summary>
    public readonly struct QualityPreset
    {
        public QualityPreset(float renderScale, int shadowResolution, bool contactShadows)
        {
            RenderScale = renderScale;
            ShadowResolution = shadowResolution;
            ContactShadows = contactShadows;
        }

        /// <summary>The 3D image's resolution against the screen's (the interface is always sharp).</summary>
        public float RenderScale { get; }

        /// <summary>The sun's shadow map, in pixels a side.</summary>
        public int ShadowResolution { get; }

        /// <summary>Whether the screen-space ambient occlusion feature runs (the soft contact shadows under things).</summary>
        public bool ContactShadows { get; }
    }

    /// <summary>
    /// The three graphics levels, made to differ where the frame's cost is: High is the pipeline asset as authored
    /// (the look every capture in <c>docs/baseline</c> shows); Medium halves the sun's shadow map; Low also draws the
    /// world at 80% of the screen's resolution and turns contact shadows (SSAO) off. Every quality tier in
    /// <c>QualitySettings</c> points at the same URP asset, so picking a tier changed nothing; this does.
    ///
    /// <para/><b>Nothing authored is edited.</b> Medium and Low run on a copy of the URP asset made at run time and set as
    /// the current tier's pipeline; High puts the tier's own asset back. The one shared thing touched is the SSAO
    /// feature's on/off flag on the renderer data, and <see cref="Restore"/> puts that and the tier's pipeline back when
    /// play ends, so leaving Play mode in the Editor leaves <c>Assets/Settings</c> and <c>QualitySettings</c> as they were.
    /// <c>MapRenderer.cs</c> is not involved: its materials are on the same pipeline whatever its settings.
    /// </summary>
    public static class GraphicsQuality
    {
        public const int MediumShadowCap = 2048;
        public const int LowShadowCap = 1024;
        public const float LowRenderScale = 0.8f;

        private static UniversalRenderPipelineAsset _authored;
        private static RenderPipelineAsset _tierOriginal;
        private static bool _haveTierOriginal;
        private static UniversalRenderPipelineAsset _copy;
        private static readonly List<(ScriptableRendererFeature feature, bool wasActive)> Ssao =
            new List<(ScriptableRendererFeature, bool)>();

        /// <summary>The level last applied (High until something else is).</summary>
        public static GraphicsLevel Applied { get; private set; } = GraphicsLevel.High;

        /// <summary>What <paramref name="level"/> means given the authored render scale and shadow map. Pure.</summary>
        public static QualityPreset Preset(GraphicsLevel level, float authoredScale, int authoredShadow)
        {
            switch (level)
            {
                case GraphicsLevel.Low:
                    return new QualityPreset(System.Math.Min(authoredScale, LowRenderScale), System.Math.Min(authoredShadow, LowShadowCap), false);
                case GraphicsLevel.Medium:
                    return new QualityPreset(authoredScale, System.Math.Min(authoredShadow, MediumShadowCap), true);
                default:
                    return new QualityPreset(authoredScale, authoredShadow, true);
            }
        }

        /// <summary>Applies <paramref name="level"/> now. Does nothing where the pipeline is not URP.</summary>
        public static void Apply(GraphicsLevel level)
        {
            if (!Capture()) return;
            QualityPreset preset = Preset(level, _authored.renderScale, _authored.mainLightShadowmapResolution);
            if (level == GraphicsLevel.High)
            {
                QualitySettings.renderPipeline = _tierOriginal;
            }
            else
            {
                if (_copy == null)
                {
                    _copy = Object.Instantiate(_authored);
                    _copy.name = _authored.name + " (settings)";
                    _copy.hideFlags = HideFlags.DontSave;
                }
                _copy.renderScale = preset.RenderScale;
                _copy.mainLightShadowmapResolution = preset.ShadowResolution;
                QualitySettings.renderPipeline = _copy;
            }
            SetContactShadows(preset.ContactShadows);
            Applied = level;
        }

        /// <summary>Puts the tier's own pipeline and the SSAO flag back as they were before any level was applied.</summary>
        public static void Restore()
        {
            if (_haveTierOriginal) QualitySettings.renderPipeline = _tierOriginal;
            foreach ((ScriptableRendererFeature feature, bool wasActive) in Ssao)
                if (feature != null) feature.SetActive(wasActive);
            Applied = GraphicsLevel.High;
        }

        // The authored asset and the current tier's own setting, read once, before anything here changes them.
        private static bool Capture()
        {
            if (_authored != null) return true;
            RenderPipelineAsset tier = QualitySettings.renderPipeline;
            _authored = (tier != null ? tier : GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (_authored == null) return false;
            _tierOriginal = tier;
            _haveTierOriginal = true;
            Ssao.Clear();
            ReadOnlySpanWalk(_authored);
            return true;
        }

        private static void ReadOnlySpanWalk(UniversalRenderPipelineAsset asset)
        {
            var list = asset.rendererDataList;
            for (int i = 0; i < list.Length; i++)
            {
                ScriptableRendererData data = list[i];
                if (data == null || data.rendererFeatures == null) continue;
                foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                    if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion")
                        Ssao.Add((feature, feature.isActive));
            }
        }

        private static void SetContactShadows(bool on)
        {
            foreach ((ScriptableRendererFeature feature, bool wasActive) in Ssao)
                if (feature != null) feature.SetActive(on && wasActive);
        }
    }
}
