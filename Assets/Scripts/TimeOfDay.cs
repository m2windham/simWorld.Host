using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost
{
    /// <summary>
    /// Controls directional sun lighting and ambient environment for the settlement view.
    /// Provides the canonical golden afternoon baseline (pitch 35°, yaw 25°, #FFF1D6, 1.25 lux, trilight
    /// ambient) at hour 14.
    ///
    /// <para/><b>Day and night (decided 2026-11-24).</b> In play the light follows the game's own hour
    /// (<see cref="GodViewSnapshot.HourOfDay"/>, from the shell's last capture), eased so a fast game does not
    /// strobe: <see cref="LightAt"/> maps the hour to the sun's direction, colour and strength and the ambient
    /// fill. Nights are moonlit, cool and dim but readable, never black. The player can turn it off
    /// (<see cref="HostOptions.DayNight"/>, game menu), which holds the hour-14 look.
    ///
    /// <para/><b>Zoomed out, nights are lighter</b> (<see cref="FarLifted"/>): the far map is read for its
    /// shapes, and at the close-up night's level it went near black (playtest 4). The floor rises with the
    /// camera's <see cref="IsoCamera.DioramaBlend"/>, so close up the night is as it was.
    /// </summary>
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public sealed class TimeOfDay : MonoBehaviour
    {
        [Header("Sun Reference")]
        [SerializeField] private Light _sun;

        [Header("Time of Day")]
        [Tooltip("Hour of the day from 0.0 to 24.0. Canonical reference is 14.0 (2:00 PM golden afternoon).")]
        [SerializeField, Range(0f, 24f)] private float _hour = 14f;

        [Tooltip("When enabled in play mode, time progresses automatically according to Day Length.")]
        [SerializeField] private bool _enableCycle;

        [Tooltip("Full 24-hour cycle duration in real-time seconds.")]
        [SerializeField] private float _dayLengthSeconds = 120f;

        [Header("Canonical Baseline (Hour 14)")]
        [SerializeField] private float _basePitch = 35f;
        [SerializeField] private float _baseYaw = 25f;
        [SerializeField] private float _baseIntensity = 1.25f;
        [SerializeField] private Color _sunColor = new Color(1f, 0.9451f, 0.8392f, 1f); // #FFF1D6

        [Tooltip("How dark the sun's shadows are, 0 to 1. Below 1 the ambient fill shows through: gentle shadows (AGENTS.md §3).")]
        [SerializeField, Range(0f, 1f)] private float _shadowStrength = 0.5f;

        [Header("Ambient Lighting (Trilight)")]
        [Tooltip("Strong fill: the shaded side of a thing stays readable, so silhouette and palette carry it, not darkness.")]
        [SerializeField] private bool _manageAmbient = true;
        [SerializeField] private Color _skyColor = new Color(0.50f, 0.56f, 0.62f, 1f);     // #808F9E
        [SerializeField] private Color _equatorColor = new Color(0.47f, 0.42f, 0.36f, 1f); // #786B5C
        [SerializeField] private Color _groundColor = new Color(0.28f, 0.24f, 0.19f, 1f);  // #473D30

        /// <summary>
        /// Current hour of the day (0–24). Setting this recalculates sun position and ambient values.
        /// </summary>
        public float Hour
        {
            get => _hour;
            set
            {
                _hour = Mathf.Repeat(value, 24f);
                Apply();
            }
        }

        /// <summary>
        /// Whether time progression is active in Play Mode.
        /// </summary>
        public bool EnableCycle
        {
            get => _enableCycle;
            set => _enableCycle = value;
        }

        /// <summary>
        /// Real-world seconds for a full 24h diurnal cycle.
        /// </summary>
        public float DayLengthSeconds
        {
            get => _dayLengthSeconds;
            set => _dayLengthSeconds = Mathf.Max(1f, value);
        }

        private void Reset()
        {
            _sun = GetComponent<Light>();
            if (_sun == null)
            {
                _sun = FindAnyObjectByType<Light>();
            }
        }

        private void Awake()
        {
            if (_sun == null)
            {
                _sun = GetComponent<Light>();
            }
            if (_sun == null)
            {
                _sun = FindAnyObjectByType<Light>();
            }
            Apply();
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            if (_enableCycle && _dayLengthSeconds > 0f)
            {
                _hour = Mathf.Repeat(_hour + (Time.deltaTime / _dayLengthSeconds) * 24f, 24f);
                Apply();
                return;
            }
            float next = Ease(_hour, TargetHour(HostOptions.DayNight, UiShell.LatestSnapshot), Time.unscaledDeltaTime);
            if (_camera == null) _camera = FindAnyObjectByType<IsoCamera>();
            float far = _camera != null ? _camera.DioramaBlend : 0f;
            if (next == _hour && far == _far) return;
            _hour = next;
            _far = far;
            Apply();
        }

        private IsoCamera _camera;
        private float _far;

        /// <summary>The sun's strength, as a multiplier, below which a fully zoomed-out night does not go.</summary>
        public const float FarNightIntensity = 0.6f;

        /// <summary>The ambient multiplier below which a fully zoomed-out night does not go: a pale moonlit fill.</summary>
        public static readonly Color FarNightFill = new Color(0.72f, 0.78f, 0.9f);

        /// <summary><paramref name="light"/> with its strength and fill raised toward <see cref="FarNightIntensity"/>
        /// and <see cref="FarNightFill"/> by <paramref name="far"/> (0 close up, 1 fully zoomed out). Never darker
        /// than it was, so a day is untouched.</summary>
        public static DayLight FarLifted(DayLight light, float far)
        {
            far = Mathf.Clamp01(far);
            if (far <= 0f) return light;
            float intensity = Mathf.Max(light.Intensity, FarNightIntensity * far);
            Color a = light.Ambient;
            Color fill = new Color(
                Mathf.Max(a.r, Mathf.Lerp(a.r, FarNightFill.r, far)),
                Mathf.Max(a.g, Mathf.Lerp(a.g, FarNightFill.g, far)),
                Mathf.Max(a.b, Mathf.Lerp(a.b, FarNightFill.b, far)),
                a.a);
            return new DayLight(light.Pitch, light.Yaw, light.SunTint, intensity, light.Shadows, fill);
        }

        /// <summary>The hour the light shows: the game's, with day and night on and a game running; else 14.</summary>
        public static float TargetHour(bool dayNight, GodViewSnapshot snapshot) =>
            dayNight && snapshot != null && snapshot.ContentLoaded ? Mathf.Repeat(snapshot.HourOfDay, 24f) : BaselineHour;

        public const float BaselineHour = 14f;

        /// <summary>Hours of difference past which the light jumps rather than eases (a load, the option flipped
        /// the long way round).</summary>
        public const float SnapHours = 3f;

        /// <summary><paramref name="hour"/> moved toward <paramref name="target"/> the short way round the clock,
        /// most of the way in a quarter second; within <see cref="SnapHours"/> or not at all beyond.</summary>
        public static float Ease(float hour, float target, float deltaSeconds)
        {
            float delta = Mathf.DeltaAngle(hour * 15f, target * 15f) / 15f;
            if (Mathf.Abs(delta) < 0.001f || Mathf.Abs(delta) > SnapHours) return target;
            return Mathf.Repeat(hour + delta * Mathf.Clamp01(deltaSeconds * 8f), 24f);
        }

        /// <summary>The light at one hour, as multipliers on the baseline the inspector holds.</summary>
        public readonly struct DayLight
        {
            public DayLight(float pitch, float yaw, Color sunTint, float intensity, bool shadows, Color ambient)
            {
                Pitch = pitch;
                Yaw = yaw;
                SunTint = sunTint;
                Intensity = intensity;
                Shadows = shadows;
                Ambient = ambient;
            }

            public float Pitch { get; }
            public float Yaw { get; }
            /// <summary>Multiplies the baseline sun colour: white at hour 14.</summary>
            public Color SunTint { get; }
            /// <summary>Multiplies the baseline intensity: 1 at hour 14.</summary>
            public float Intensity { get; }
            public bool Shadows { get; }
            /// <summary>Multiplies the three ambient colours: white at hour 14.</summary>
            public Color Ambient { get; }
        }

        private static readonly Color Moon = new Color(0.62f, 0.74f, 1f);
        private static readonly Color Dawn = new Color(1f, 0.78f, 0.6f);
        private static readonly Color Gold = new Color(1f, 0.9f, 0.76f);
        private static readonly Color Dusk = new Color(1f, 0.68f, 0.52f);
        private static readonly Color NightFill = new Color(0.42f, 0.5f, 0.66f);
        private static readonly Color DawnFill = new Color(0.72f, 0.7f, 0.72f);
        private static readonly Color DuskFill = new Color(0.7f, 0.64f, 0.66f);

        // The day in keys, linear between them and round the clock. The light swaps from sun to moon at the
        // two dips (05:45 and 20:00), where it is dimmest, so the jump in direction barely shows.
        private static readonly (float hour, float intensity, Color tint, Color fill)[] Keys =
        {
            (0f, 0.32f, Moon, NightFill),
            (5f, 0.32f, Moon, NightFill),
            (5.75f, 0.12f, Dawn, DawnFill),
            (7f, 0.65f, Dawn, new Color(0.85f, 0.83f, 0.84f)),
            (9f, 0.95f, Color.white, new Color(0.96f, 0.96f, 0.96f)),
            (14f, 1f, Color.white, Color.white),
            (17f, 0.85f, Gold, new Color(0.93f, 0.91f, 0.9f)),
            (19f, 0.45f, Dusk, DuskFill),
            (20f, 0.12f, Dusk, DuskFill),
            (21f, 0.32f, Moon, NightFill),
            (24f, 0.32f, Moon, NightFill),
        };

        public const float MoonRise = 20f;
        public const float MoonSet = 5.75f;

        /// <summary>
        /// The light at <paramref name="hour"/> about the baseline direction (<paramref name="basePitch"/>,
        /// <paramref name="baseYaw"/>). By day the sun swings 15 degrees an hour and is highest at noon, exactly
        /// the baseline at hour 14; by night a fixed, high, cool moon, without shadows.
        /// </summary>
        public static DayLight LightAt(float hour, float basePitch, float baseYaw)
        {
            hour = Mathf.Repeat(hour, 24f);
            int k = 0;
            while (k < Keys.Length - 2 && hour >= Keys[k + 1].hour) k++;
            var a = Keys[k];
            var b = Keys[k + 1];
            float t = (hour - a.hour) / (b.hour - a.hour);
            float intensity = Mathf.Lerp(a.intensity, b.intensity, t);
            Color tint = Color.Lerp(a.tint, b.tint, t);
            Color fill = Color.Lerp(a.fill, b.fill, t);

            bool moon = hour >= MoonRise || hour < MoonSet;
            if (moon) return new DayLight(55f, baseYaw - 110f, tint, intensity, false, fill);

            float arc = Mathf.Sin((hour - 6f) / 12f * Mathf.PI) - Mathf.Sin((BaselineHour - 6f) / 12f * Mathf.PI);
            float pitch = Mathf.Max(12f, basePitch + 25f * arc);
            return new DayLight(pitch, baseYaw + (hour - BaselineHour) * 15f, tint, intensity, intensity >= 0.3f, fill);
        }

        private void OnValidate()
        {
            if (_sun == null)
            {
                _sun = GetComponent<Light>();
            }
            Apply();
        }

        /// <summary>
        /// Explicitly sets the time of day to a given hour.
        /// </summary>
        public void SetTime(float hour)
        {
            _hour = Mathf.Repeat(hour, 24f);
            Apply();
        }

        /// <summary>
        /// Applies current time settings to the directional sun and ambient lighting.
        /// If not cycling, exact canonical values are preserved.
        /// </summary>
        public void Apply()
        {
            if (_sun == null) return;

            DayLight light = FarLifted(LightAt(_hour, _basePitch, _baseYaw), _far);
            _sun.transform.rotation = Quaternion.Euler(light.Pitch, light.Yaw, 0f);
            _sun.color = _sunColor * light.SunTint;
            _sun.intensity = _baseIntensity * light.Intensity;
            _sun.shadows = light.Shadows ? LightShadows.Soft : LightShadows.None;
            _sun.shadowStrength = _shadowStrength;

            if (_manageAmbient)
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = _skyColor * light.Ambient;
                RenderSettings.ambientEquatorColor = _equatorColor * light.Ambient;
                RenderSettings.ambientGroundColor = _groundColor * light.Ambient;
                RenderSettings.ambientIntensity = 1.0f;
            }
        }
    }
}
