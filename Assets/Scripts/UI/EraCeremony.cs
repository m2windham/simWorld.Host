using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The moment an era is reached (UX plan 4.4), in the host only: the camera eases over to the settlement at the
    /// zoom the player had, and when the era brings new chrome the shell dims, takes the new theme
    /// (<see cref="UiStyle.SetTheme"/>) and comes back, a crossfade rather than a cut. A load or a new game is not an
    /// era reached (<see cref="Celebrates"/>), so it swaps the theme at once as before. Per frame it only moves a
    /// pivot and an alpha: no allocation.
    /// </summary>
    public sealed class EraCeremony : MonoBehaviour
    {
        public const float CameraSeconds = 1.6f;
        public const float DimSeconds = 0.3f;
        public const float BrightenSeconds = 0.45f;

        /// <summary>How far the shell dims at the turn: enough to read as a change, never a blackout.</summary>
        public const float DimAlpha = 0.15f;

        private CanvasGroup _hud;
        private Transform _root;
        private IsoCamera _iso;
        private UiTheme _next;
        private System.Action _themed;
        private float _start = -1f;
        private Vector3 _from;
        private Vector3 _to;
        private bool _moving;
        private bool _fading;

        public bool Running => _moving || _fading;

        /// <summary>Whether reading era <paramref name="order"/> after <paramref name="seen"/> (-1: nothing read since
        /// the game began or was loaded) is an era reached: only a step forward within one game.</summary>
        public static bool Celebrates(int seen, int order) => seen >= 0 && order > seen;

        /// <summary>Smoothstep: the camera starts and lands gently.</summary>
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>The shell's alpha <paramref name="seconds"/> into the crossfade: down to <see cref="DimAlpha"/>
        /// over <see cref="DimSeconds"/>, then back to 1 over <see cref="BrightenSeconds"/>.</summary>
        public static float FadeAlpha(float seconds)
        {
            if (seconds <= 0f) return 1f;
            if (seconds < DimSeconds) return Mathf.Lerp(1f, DimAlpha, seconds / DimSeconds);
            return Mathf.Lerp(DimAlpha, 1f, Mathf.Clamp01((seconds - DimSeconds) / BrightenSeconds));
        }

        /// <summary>
        /// Starts the ceremony at <paramref name="now"/> (unscaled seconds). <paramref name="next"/> is the era's theme
        /// when it differs from the one in force (null: the camera only); it is applied under <paramref name="root"/>
        /// at the darkest point, then <paramref name="themed"/> runs. <paramref name="hud"/> is the shell's group; a
        /// hidden shell (the title) is not faded, and the theme is set at once.
        /// </summary>
        public void Begin(UiTheme next, Transform root, CanvasGroup hud, IsoCamera iso, float now, System.Action themed = null)
        {
            Finish();
            _start = now;
            _root = root;
            _hud = hud;
            _themed = themed;
            _next = next;
            _fading = next != null && hud != null && hud.alpha >= 1f;
            if (next != null && !_fading) ApplyTheme();

            _iso = iso;
            _moving = false;
            if (iso == null) return;
            // Where the settlement is, by the camera's own framing, keeping the player's zoom.
            float viewSize = iso.ViewSize;
            _from = iso.Pivot;
            iso.ReframeOnSettlement();
            _to = iso.Pivot;
            iso.ViewSize = viewSize;
            iso.Pivot = _from;
            _moving = (_to - _from).sqrMagnitude > 1e-4f;
        }

        /// <summary>Ends at once: the camera at the settlement, the theme applied, the shell bright.</summary>
        public void Finish()
        {
            if (_moving && _iso != null) _iso.Pivot = _to;
            _moving = false;
            if (_fading) ApplyTheme();
            if (_fading && _hud != null) _hud.alpha = 1f;
            _fading = false;
        }

        /// <summary>Advances to <paramref name="now"/>; the shell calls it every frame.</summary>
        public void Step(float now)
        {
            if (!Running) return;
            float t = now - _start;
            if (_moving)
            {
                if (_iso == null) _moving = false;
                else
                {
                    _iso.Pivot = Vector3.Lerp(_from, _to, Ease(t / CameraSeconds));
                    if (t >= CameraSeconds) _moving = false;
                }
            }
            if (_fading)
            {
                if (_next != null && t >= DimSeconds) ApplyTheme();
                if (_hud != null) _hud.alpha = FadeAlpha(t);
                if (t >= DimSeconds + BrightenSeconds)
                {
                    if (_hud != null) _hud.alpha = 1f;
                    _fading = false;
                }
            }
        }

        private void ApplyTheme()
        {
            if (_next == null) return;
            UiStyle.SetTheme(_next, _root);
            _next = null;
            _themed?.Invoke();
        }
    }
}
