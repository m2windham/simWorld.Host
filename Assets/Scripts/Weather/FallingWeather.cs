using System;
using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;
using UnityEngine.Rendering;

using Kind = SimWorldHost.FallingWeatherMath.Kind;

namespace SimWorldHost
{
    /// <summary>
    /// Rain and snow falling over the open settlement, as hard as the core says it is raining or snowing
    /// (<see cref="GodViewSnapshot.AmbienceAt"/>: <c>RainRate</c>, <c>SnowRate</c>, <c>WindSpeed</c>), slanted by
    /// the wind. Before this the weather was a sound and a word in the status bar, and the world looked the same in
    /// a downpour as on a clear day (the engagement studies' Boredom finding). Snow already lies on the ground
    /// (<see cref="SnowOverlay"/>); this is what falls onto it.
    ///
    /// <para/><b>Two particle systems built in code</b>, no prefab and no scene edit: thin stretched streaks for rain,
    /// small soft dots for snow, both simulated in world space so a drop falls where it is in the world. Each frame
    /// the emitter follows the camera's view of the ground (<see cref="FallingWeatherMath.SpawnArea"/>), the wind
    /// sets every drop's sideways speed (so a gust leans the whole curtain at once), and the shown rate eases
    /// toward the core's over a few seconds, so a shower comes on and passes instead of switching. The numbers,
    /// and why they are what they are, live in <see cref="FallingWeatherMath"/>.
    ///
    /// <para/><b>Cost.</b> At most <see cref="FallingWeatherMath.RainMaxParticles"/> rain and
    /// <see cref="FallingWeatherMath.SnowMaxParticles"/> snow particles, two draws while it falls, and nothing at all
    /// on a dry day: a system with nothing to show is switched off. The shader is unlit by its own lights (the sun's
    /// colour and the sky's ambient, read per vertex) and its fragment is a few instructions, but the streaks are
    /// transparent overdraw. Nothing here allocates per frame.
    ///
    /// <para/>Added to the renderer's object at scene load, like <see cref="GroundDressing"/>. Switched off from the
    /// command line with <c>-no-falling-weather</c>, to measure what it costs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FallingWeather : MonoBehaviour
    {
        public const string OffArg = "-no-falling-weather";

        /// <summary>Shader the drops draw with; under <c>Resources/Shaders</c> so a player build keeps it.</summary>
        public const string ShaderName = "SimWorld/FallingWeather";

        /// <summary>Seconds between reads of the core's weather. The core blends a change over hours of game time,
        /// and the shown rate eases in between, so a second is plenty.</summary>
        public const float ReadSeconds = 1f;

        /// <summary>Past the map's own transparent overlays (snow, roofs, water glint), which are at or under the
        /// Transparent queue: drops between the camera and a roof are in front of it. Depth still hides a drop
        /// behind a wall.</summary>
        public const int DrawQueue = (int)RenderQueue.Transparent + 100;

        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int MapSizeId = Shader.PropertyToID("_FallMapSize");

        /// <summary>Rain is clear water: a pale sky-grey, mostly see-through, seen by the light it catches.</summary>
        public static readonly Color RainTint = new Color(0.80f, 0.85f, 0.92f, 0.42f);

        /// <summary>Snow is white and nearly opaque, a touch blue as it is in shade.</summary>
        public static readonly Color SnowTint = new Color(0.97f, 0.98f, 1f, 0.9f);

        private MapRenderer _renderer;
        private IsoCamera _iso;
        private Camera _camera;
        private readonly Fall _rain = new Fall(Kind.Rain);
        private readonly Fall _snow = new Fall(Kind.Snow);
        private float _nextRead;
        private float _nextFind;
        private float _rainTarget;
        private float _snowTarget;
        private float _wind;
        private int _tile = -1;
        private Vector2 _windDir = new Vector2(1f, 0f);
        private Shader _shader;
        private bool _shaderMissing;

        /// <summary>The rain rate being shown now, eased toward the core's (0 to 1).</summary>
        public float ShownRain => _rain.Shown;

        /// <summary>The snow rate being shown now, eased toward the core's (0 to 1).</summary>
        public float ShownSnow => _snow.Shown;

        /// <summary>Particles alive in each system now, for a frame-cost probe or a smoke run.</summary>
        public int RainParticles => _rain.Count;

        public int SnowParticles => _snow.Count;

        /// <summary>Puts the weather on the scene's renderer once it has loaded, unless switched off.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), OffArg) >= 0) return;
            MapRenderer renderer = FindAnyObjectByType<MapRenderer>();
            if (renderer == null || renderer.GetComponent<FallingWeather>() != null) return;
            renderer.gameObject.AddComponent<FallingWeather>();
        }

        private void OnEnable()
        {
            _renderer = GetComponent<MapRenderer>();
            if (_renderer == null) { enabled = false; return; }
            _renderer.SceneDropped += OnSceneDropped;
        }

        private void OnDisable()
        {
            if (_renderer != null) _renderer.SceneDropped -= OnSceneDropped;
            _rain.Clear();
            _snow.Clear();
        }

        private void OnDestroy()
        {
            _rain.Dispose();
            _snow.Dispose();
        }

        /// <summary>The map closed or changed: the old map's drops go at once rather than falling on the new one.</summary>
        private void OnSceneDropped()
        {
            _rain.Clear();
            _snow.Clear();
            _rainTarget = _snowTarget = 0f;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            if (now >= _nextRead)
            {
                _nextRead = now + ReadSeconds;
                ReadAmbience();
            }
            if ((_iso == null || _camera == null) && now >= _nextFind)
            {
                _nextFind = now + 2f;
                _iso = FindAnyObjectByType<IsoCamera>();
                _camera = _iso != null ? _iso.GetComponent<Camera>() : null;
            }

            bool canDraw = _iso != null && _camera != null && _renderer.HasScene && !_shaderMissing;
            float gust = FallingWeatherMath.Gust(now);
            Step(_rain, canDraw ? _rainTarget : 0f, dt, gust, canDraw);
            Step(_snow, canDraw ? _snowTarget : 0f, dt, gust, canDraw);
        }

        /// <summary>The open settlement's rain, snow and wind, or calm when none is open or it has no map.</summary>
        private void ReadAmbience()
        {
            _rainTarget = _snowTarget = _wind = 0f;
            GodViewSnapshot god = UiShell.LatestSnapshot;
            if (god == null || !god.ContentLoaded || !god.FocusedSettlementTile.HasValue) return;
            int tile = god.FocusedSettlementTile.Value;
            AmbienceView ambience = GodViewSnapshot.AmbienceAt(tile);
            if (ambience == null || !ambience.HasMap) return;
            _rainTarget = ambience.RainRate;
            _snowTarget = ambience.SnowRate;
            _wind = ambience.WindSpeed;
            if (tile != _tile)
            {
                _tile = tile;
                FallingWeatherMath.WindDirection(tile, IsoCamera.Yaw, out _windDir.x, out _windDir.y);
            }
        }

        private void Step(Fall fall, float target, float dt, float gust, bool canDraw)
        {
            Kind kind = fall.Kind;
            fall.Shown = FallingWeatherMath.Ease(fall.Shown, target, dt, FallingWeatherMath.FadeSeconds(kind));
            int onScreen = FallingWeatherMath.OnScreenCount(kind, fall.Shown);
            if (!canDraw || onScreen == 0)
            {
                fall.Quiet();
                return;
            }
            if (!fall.Built && !Build(fall)) return;

            float viewSize = _iso.ViewSize;
            float aspect = _camera.aspect;
            float height = FallingWeatherMath.ColumnHeight(kind, viewSize);
            float life = FallingWeatherMath.Lifetime(kind, viewSize);
            float drift = FallingWeatherMath.WindDrift(_wind, gust);
            Vector3 windVel = new Vector3(_windDir.x * drift, 0f, _windDir.y * drift);

            Quaternion yaw = Quaternion.Euler(0f, IsoCamera.Yaw, 0f);
            Vector3 right = yaw * Vector3.right;
            Vector3 ahead = yaw * Vector3.forward;
            FallingWeatherMath.SpawnBox box = FallingWeatherMath.SpawnArea(viewSize, aspect, IsoCamera.Pitch, height,
                Vector3.Dot(windVel, right) * life, Vector3.Dot(windVel, ahead) * life);

            int max = kind == Kind.Rain ? FallingWeatherMath.RainMaxParticles : FallingWeatherMath.SnowMaxParticles;
            float emission = FallingWeatherMath.EmissionPerSecond(onScreen, box.ScreenShare, life, max);

            Vector3 pivot = _iso.Pivot;
            Vector3 origin = pivot + right * box.CenterRight + ahead * box.CenterAhead + Vector3.up * height;
            fall.Apply(origin, yaw, box.SizeRight, box.SizeAhead, life, emission,
                FallingWeatherMath.DrawnSize(kind, viewSize), windVel,
                FallingWeatherMath.ZoomAlpha(viewSize), _renderer.SizeX, _renderer.SizeZ);
        }

        private bool Build(Fall fall)
        {
            if (_shader == null)
            {
                // Found by name like the snow overlay: a missing shader costs the weather, never the map.
                _shader = Shader.Find(ShaderName);
                if (_shader == null)
                {
                    _shaderMissing = true;
                    Debug.LogWarning($"[FallingWeather] Shader '{ShaderName}' not found; rain and snow will not be drawn.");
                    return false;
                }
            }
            fall.Build(transform, _shader);
            return true;
        }

        /// <summary>One kind of weather's particle system, and what was last handed to it, so an unchanged value is
        /// not set again.</summary>
        private sealed class Fall : IDisposable
        {
            public readonly Kind Kind;
            public float Shown;

            private GameObject _go;
            private ParticleSystem _ps;
            private Material _mat;
            private float _size = -1f, _life = -1f, _emission = -1f, _alpha = -1f;
            private float _boxRight = -1f, _boxAhead = -1f;
            private int _mapX = -1, _mapZ = -1;

            public Fall(Kind kind) => Kind = kind;

            public bool Built => _ps != null;

            public int Count => _ps != null && _go.activeSelf ? _ps.particleCount : 0;

            public void Build(Transform parent, Shader shader)
            {
                bool rain = Kind == Kind.Rain;
                _go = new GameObject(rain ? "FallingRain" : "FallingSnow");
                // Inactive while it is set up, so it does not play its default burst on waking.
                _go.SetActive(false);
                _go.transform.SetParent(parent, false);
                _ps = _go.AddComponent<ParticleSystem>();

                ParticleSystem.MainModule main = _ps.main;
                main.playOnAwake = false;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Local;
                // Real time: a drop falls at its real speed whatever the game's speed, as the water and the grass move.
                main.useUnscaledTime = true;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                main.startSpeed = 0f;
                main.gravityModifier = 0f;
                main.startColor = Color.white;
                main.maxParticles = rain ? FallingWeatherMath.RainMaxParticles : FallingWeatherMath.SnowMaxParticles;

                ParticleSystem.EmissionModule emission = _ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;

                ParticleSystem.ShapeModule shape = _ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.position = Vector3.zero;
                shape.rotation = Vector3.zero;

                // Every drop's velocity comes from here, in world space: the fall (each drop its own speed between
                // the kind's bounds) and the wind's drift. Set again each frame, so a gust leans them all at once.
                ParticleSystem.VelocityOverLifetimeModule velocity = _ps.velocityOverLifetime;
                velocity.enabled = true;
                velocity.space = ParticleSystemSimulationSpace.World;

                // Fade in at birth, so a drop or flake never pops into being mid-screen; snow also fades as it
                // settles, where it joins the snow already lying.
                ParticleSystem.ColorOverLifetimeModule colour = _ps.colorOverLifetime;
                colour.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, rain ? 0.08f : 0.12f),
                        new GradientAlphaKey(1f, rain ? 1f : 0.88f), new GradientAlphaKey(rain ? 1f : 0f, 1f),
                    });
                colour.color = new ParticleSystem.MinMaxGradient(gradient);

                if (!rain)
                {
                    // A flake sways and flutters on the air's small eddies; a raindrop is too heavy to.
                    ParticleSystem.NoiseModule noise = _ps.noise;
                    noise.enabled = true;
                    noise.strength = 0.35f;
                    noise.frequency = 0.5f;
                    noise.scrollSpeed = 0.25f;
                    noise.damping = true;
                    noise.octaveCount = 1;
                    noise.quality = ParticleSystemNoiseQuality.Medium;
                }

                ParticleSystemRenderer r = _go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = rain ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
                r.lengthScale = FallingWeatherMath.RainLengthToWidth;
                r.velocityScale = 0f;
                r.cameraVelocityScale = 0f;
                r.sortMode = ParticleSystemSortMode.None;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;

                _mat = new Material(shader)
                {
                    name = rain ? "SimWorld/FallingRain (runtime)" : "SimWorld/FallingSnow (runtime)",
                    renderQueue = DrawQueue,
                };
                r.sharedMaterial = _mat;
            }

            public void Apply(Vector3 origin, Quaternion rotation, float boxRight, float boxAhead, float life,
                float emissionPerSecond, float size, Vector3 windVel, float zoomAlpha, int mapX, int mapZ)
            {
                bool rain = Kind == Kind.Rain;
                _go.transform.SetPositionAndRotation(origin, rotation);

                if (Moved(ref _boxRight, boxRight, 0.01f) | Moved(ref _boxAhead, boxAhead, 0.01f))
                {
                    ParticleSystem.ShapeModule shape = _ps.shape;
                    shape.scale = new Vector3(_boxRight, 0f, _boxAhead);
                }

                ParticleSystem.MainModule main = _ps.main;
                if (Moved(ref _life, life, 0.02f)) main.startLifetime = _life;
                if (Moved(ref _size, size, 0.02f)) main.startSize = new ParticleSystem.MinMaxCurve(_size * 0.75f, _size * 1.25f);

                if (Moved(ref _emission, emissionPerSecond, 0.02f))
                {
                    ParticleSystem.EmissionModule emission = _ps.emission;
                    emission.rateOverTime = _emission;
                }

                ParticleSystem.VelocityOverLifetimeModule velocity = _ps.velocityOverLifetime;
                // All three axes must share a mode; two equal constants is a constant in that mode.
                velocity.x = new ParticleSystem.MinMaxCurve(windVel.x, windVel.x);
                velocity.y = new ParticleSystem.MinMaxCurve(-FallingWeatherMath.MaxFallSpeed(Kind), -FallingWeatherMath.MinFallSpeed(Kind));
                velocity.z = new ParticleSystem.MinMaxCurve(windVel.z, windVel.z);

                if (Moved(ref _alpha, zoomAlpha, 0.01f))
                {
                    Color tint = rain ? RainTint : SnowTint;
                    tint.a *= _alpha;
                    _mat.SetColor(TintId, tint);
                }
                if (mapX != _mapX || mapZ != _mapZ)
                {
                    _mapX = mapX;
                    _mapZ = mapZ;
                    _mat.SetVector(MapSizeId, new Vector4(mapX, mapZ, 0f, 0f));
                }

                if (!_go.activeSelf) _go.SetActive(true);
                if (!_ps.isPlaying) _ps.Play(false);
            }

            /// <summary>Nothing to show: stop emitting, let the last drops land, then switch off.</summary>
            public void Quiet()
            {
                if (_ps == null || !_go.activeSelf) return;
                if (_emission != 0f)
                {
                    _emission = 0f;
                    ParticleSystem.EmissionModule emission = _ps.emission;
                    emission.rateOverTime = 0f;
                }
                if (_ps.particleCount == 0)
                {
                    _ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    _go.SetActive(false);
                }
            }

            /// <summary>Every drop gone now, and the shown rate back to none.</summary>
            public void Clear()
            {
                Shown = 0f;
                if (_ps == null) return;
                _ps.Clear(false);
                _emission = 0f;
                ParticleSystem.EmissionModule emission = _ps.emission;
                emission.rateOverTime = 0f;
                _go.SetActive(false);
            }

            public void Dispose()
            {
                if (_mat != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(_mat);
                    else UnityEngine.Object.DestroyImmediate(_mat);
                }
                _mat = null;
                _ps = null;
                _go = null;
            }

            /// <summary>Whether <paramref name="value"/> differs from <paramref name="held"/> by more than
            /// <paramref name="share"/> of it; if so <paramref name="held"/> takes it.</summary>
            private static bool Moved(ref float held, float value, float share)
            {
                if (held >= 0f && Mathf.Abs(value - held) <= share * Mathf.Max(Mathf.Abs(held), 1e-3f)) return false;
                held = value;
                return true;
            }
        }
    }
}
