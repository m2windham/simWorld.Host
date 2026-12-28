using System.Collections.Generic;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Audio
{
    /// <summary>
    /// The game's one audio component. It installs itself after the scene loads (no scene edit), owns a pool of
    /// one-shot voices and one looping source per bed, and routes every sound through five groups (Master,
    /// Music, Ambience, World, UI) whose volumes are <see cref="AudioVolumes"/>.
    ///
    /// <para/><b>Routing is in code, not an <c>AudioMixer</c> asset.</b> A mixer and its exposed volume
    /// parameters can only be authored in the Editor's mixer window; Unity has no public API to create one, and
    /// this lane may not open the shared Editor. Each source's volume is its cue's gain times its group times
    /// Master times the duck, recomputed every frame from cached floats. A mixer asset can replace this later by
    /// setting <c>outputAudioMixerGroup</c> on the sources; the table and the API stay as they are.
    ///
    /// <para/><b>What it reads.</b> The god snapshot the UI shell already took (<see cref="UiShell.LatestSnapshot"/>),
    /// compared with the one before it when the shell refreshes; the pacer's speed and pause, every frame (two
    /// fields); and, every <see cref="MapReadSeconds"/>, the open settlement's buildings and outdoor air. Never
    /// inside the simulation's tick. No allocation per frame once warm.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioDirector : MonoBehaviour
    {
        public const int VoiceCount = 12;
        public const int MaxCuesPerRefresh = 3;
        public const float MapReadSeconds = 4f;
        public const float BedFadePerSecond = 0.25f;
        public const float DuckDownSeconds = 0.08f;
        public const float DuckUpSeconds = 0.8f;
        public const string StormCondition = "Flashstorm";

        public static AudioDirector Instance { get; private set; }

        private readonly AudioClip[] _cueClips = new AudioClip[CueTable.CueCount];
        private readonly AudioClip[] _loopClips = new AudioClip[CueTable.LoopCount];
        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private readonly CueSpec[] _voiceSpec = new CueSpec[VoiceCount];
        private readonly bool[] _voiceDucks = new bool[VoiceCount];
        private readonly AudioSource[] _beds = new AudioSource[CueTable.LoopCount];
        private readonly float[] _bedLevel = new float[CueTable.LoopCount];

        private readonly CueLimiter _limiter = new CueLimiter();
        private readonly List<SoundCue> _cues = new List<SoundCue>(8);
        private GameSoundState _before = new GameSoundState();
        private GameSoundState _after = new GameSoundState();
        private HashSet<long> _built = new HashSet<long>();
        private HashSet<long> _builtNext = new HashSet<long>();

        private GodViewSnapshot _lastSnapshot;
        private ITickPacer _pacer;
        private bool _wasPaused;
        private float _wasTicksPerSecond;
        private IsoCamera _iso;
        private float _nextFind;

        private bool _loaded;
        private float _hour = TimeOfDay.BaselineHour;
        private bool _storm;
        private float _rain;
        private float _outdoor = float.NaN;
        private float _nextMapRead;
        private int _builtTile = -1;
        private int _builtTick;

        private float _duck = 1f;
        private float _duckLevel = 1f;
        private float _duckUntil;

        /// <summary>Clips the table names that were not found under <c>Resources/SimWorldAudio</c>.</summary>
        public int MissingClips { get; private set; }

        /// <summary>One-shots started since this director woke, for a smoke run to count.</summary>
        public int Played { get; private set; }

        /// <summary>The open settlement's outdoor air in Celsius as last read (every <see cref="MapReadSeconds"/>),
        /// or NaN at civilization scope. The music reads it rather than asking the map again.</summary>
        public float OutdoorCelsius => _outdoor;

        /// <summary>What music, ambience and world sounds are scaled by now, 1 when nothing ducks them.</summary>
        public float Duck => _duck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (Instance != null || FindAnyObjectByType<AudioDirector>() != null) return;
            var go = new GameObject("AudioDirector");
            DontDestroyOnLoad(go);
            go.AddComponent<AudioDirector>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            for (int i = 0; i < _cueClips.Length; i++) _cueClips[i] = Load(CueTable.For((SoundCue)i).Clip);
            for (int i = 0; i < _loopClips.Length; i++) _loopClips[i] = Load(CueTable.For((LoopBed)i).Clip);

            for (int i = 0; i < VoiceCount; i++) _voices[i] = NewSource("Voice " + i, false);
            for (int i = 0; i < _beds.Length; i++)
            {
                _beds[i] = NewSource(((LoopBed)i).ToString(), true);
                _beds[i].clip = _loopClips[i];
                _beds[i].volume = 0f;
                if (_loopClips[i] != null && (LoopBed)i != LoopBed.Music) _beds[i].Play();
            }

            // The music is the music director's: situational tracks with crossfades, the old pad as the title.
            // The Music bed keeps its row (and its clip, which the music director plays as the title) but stays silent.
            gameObject.AddComponent<MusicDirector>();
        }

        private void Start()
        {
            if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            FindHostParts();
            Debug.Log($"[AudioDirector] Started: {CueTable.CueCount} cues, {CueTable.LoopCount} beds, {VoiceCount} voices, "
                + $"{MissingClips} clips missing, pacer {(_pacer != null ? "bound" : "absent")}.");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Plays <paramref name="cue"/> now, unless its rate limit or the burst limit holds it back or
        /// every voice is busy with something more important.</summary>
        public void Play(SoundCue cue)
        {
            float now = Time.unscaledTime;
            AudioClip clip = _cueClips[(int)cue];
            if (clip == null || !_limiter.Allow(cue, now)) return;

            CueSpec spec = CueTable.For(cue);
            int voice = PickVoice(spec.Priority);
            if (voice < 0) return;

            AudioSource source = _voices[voice];
            _voiceSpec[voice] = spec;
            _voiceDucks[voice] = spec.Duck < 1f;
            source.clip = clip;
            source.pitch = spec.PitchJitter > 0f ? 1f + Random.Range(-spec.PitchJitter, spec.PitchJitter) : 1f;
            source.volume = VoiceVolume(voice);
            source.Play();
            Played++;

            if (spec.Duck < 1f)
            {
                _duckLevel = Mathf.Min(_duckLevel, spec.Duck);
                _duckUntil = Mathf.Max(_duckUntil, now + clip.length * 0.8f);
            }
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            if ((_pacer == null || _iso == null) && now >= _nextFind) FindHostParts();

            ReadSnapshot();
            ReadPacer();
            if (now >= _nextMapRead) ReadMap(now);

            UpdateDuck(now, dt);
            for (int i = 0; i < VoiceCount; i++)
            {
                if (_voices[i].isPlaying) _voices[i].volume = VoiceVolume(i);
            }

            float viewSize = _iso != null ? _iso.ViewSize : 0f;
            AmbienceLevels target = AmbienceMix.Compute(_loaded, _hour, _outdoor, viewSize, _rain, _storm);
            for (int i = 0; i < _beds.Length; i++)
            {
                _bedLevel[i] = Mathf.MoveTowards(_bedLevel[i], target.Get((LoopBed)i), BedFadePerSecond * dt);
                CueSpec spec = CueTable.For((LoopBed)i);
                if ((LoopBed)i == LoopBed.Music) continue;
                _beds[i].volume = _bedLevel[i] * spec.Gain * AudioVolumes.Effective(spec.Bus) * _duck;
            }
        }

        /// <summary>When the shell has taken a new snapshot: what changed, and the ambience's inputs.</summary>
        private void ReadSnapshot()
        {
            GodViewSnapshot snapshot = UiShell.LatestSnapshot;
            if (snapshot == null || ReferenceEquals(snapshot, _lastSnapshot)) return;
            _lastSnapshot = snapshot;

            (_before, _after) = (_after, _before);
            _after.Read(snapshot);
            GameSounds.Detect(_before, _after, _cues);
            for (int i = 0; i < _cues.Count && i < MaxCuesPerRefresh; i++) Play(_cues[i]);

            _loaded = snapshot.ContentLoaded;
            _hour = TimeOfDay.TargetHour(HostOptions.DayNight, snapshot);
            _storm = false;
            if (_loaded)
            {
                IReadOnlyList<ConditionLine> conditions = snapshot.Conditions;
                for (int i = 0; i < conditions.Count; i++)
                {
                    if (conditions[i].DefName == StormCondition) _storm = true;
                }
            }
        }

        private void ReadPacer()
        {
            if (_pacer == null) return;
            bool paused = _pacer.Paused;
            float tps = _pacer.TicksPerSecond;
            if (GameSounds.SpeedCue(_wasPaused, _wasTicksPerSecond, paused, tps, out SoundCue cue)) Play(cue);
            _wasPaused = paused;
            _wasTicksPerSecond = tps;
        }

        /// <summary>The open settlement's finished buildings (a new one is a sound) and its outdoor air.</summary>
        private void ReadMap(float now)
        {
            _nextMapRead = now + MapReadSeconds;
            GodViewSnapshot god = _lastSnapshot;
            if (god == null || !god.ContentLoaded || !god.FocusedSettlementTile.HasValue)
            {
                _builtTile = -1;
                _outdoor = float.NaN;
                _rain = 0f;
                return;
            }
            int tile = god.FocusedSettlementTile.Value;

            // The weather the core now exposes (GodViewSnapshot.AmbienceAt, REQ_audio_weather): the rain bed follows
            // RainRate. Snow stays quiet: the bed is drops on a hiss, which snow is not. 0 without a map.
            AmbienceView ambience = GodViewSnapshot.AmbienceAt(tile);
            _rain = ambience == null ? 0f : Mathf.Clamp01(ambience.RainRate);

            CellTemperatureView air = MapViewSnapshot.TemperatureAt(tile, new IntVec3(0, 0, 0));
            _outdoor = air.HasMap ? air.OutdoorTemperature : float.NaN;

            SettlementBuildings buildings = MapViewSnapshot.CaptureBuildings(tile);
            if (!buildings.HasMap)
            {
                _builtTile = -1;
                return;
            }
            _builtNext.Clear();
            IReadOnlyList<BuildingView> list = buildings.Buildings;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsComplete) _builtNext.Add(GameSounds.BuildingKey(list[i]));
            }

            int step = buildings.TicksGame - _builtTick;
            bool sameGame = _builtTile == tile && step >= 0 && step <= GameSounds.MaxTickStep;
            if (sameGame && GameSounds.NewlyBuilt(_built, _builtNext) > 0) Play(SoundCue.BuildingDone);

            (_built, _builtNext) = (_builtNext, _built);
            _builtTile = tile;
            _builtTick = buildings.TicksGame;
        }

        private void UpdateDuck(float now, float dt)
        {
            if (now >= _duckUntil) _duckLevel = 1f;
            float speed = _duckLevel < _duck ? 1f / DuckDownSeconds : 1f / DuckUpSeconds;
            _duck = Mathf.MoveTowards(_duck, _duckLevel, speed * dt);
        }

        private float VoiceVolume(int voice)
        {
            CueSpec spec = _voiceSpec[voice];
            float duck = spec.Bus == AudioBus.UI || _voiceDucks[voice] ? 1f : _duck;
            return spec.Gain * AudioVolumes.Effective(spec.Bus) * duck;
        }

        /// <summary>A free voice, or else the least important busy one if it matters less than
        /// <paramref name="priority"/>; -1 when every voice is busy with something at least as important.</summary>
        private int PickVoice(int priority)
        {
            int weakest = -1;
            for (int i = 0; i < VoiceCount; i++)
            {
                if (!_voices[i].isPlaying) return i;
                if (weakest < 0 || _voiceSpec[i].Priority < _voiceSpec[weakest].Priority) weakest = i;
            }
            return _voiceSpec[weakest].Priority < priority ? weakest : -1;
        }

        private void FindHostParts()
        {
            _nextFind = Time.unscaledTime + 2f;
            if (_pacer == null)
            {
                _pacer = FindAnyObjectByType<SimHarness>();
                if (_pacer != null)
                {
                    _wasPaused = _pacer.Paused;
                    _wasTicksPerSecond = _pacer.TicksPerSecond;
                }
            }
            if (_iso == null) _iso = FindAnyObjectByType<IsoCamera>();
        }

        private AudioSource NewSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.priority = loop ? 64 : 128;
            return source;
        }

        private AudioClip Load(string clip)
        {
            AudioClip loaded = Resources.Load<AudioClip>(CueTable.ResourcePath(clip));
            if (loaded == null)
            {
                MissingClips++;
                Debug.LogWarning($"[AudioDirector] No clip '{clip}' under Resources/{CueTable.ResourceFolder}.");
            }
            return loaded;
        }
    }

    /// <summary>
    /// The UI's door to sound: <c>UiSound.Play(UiCue.Click)</c>. Static and allocation-free; does nothing when no
    /// director is running (an EditMode test, a tool), so a panel can call it unconditionally.
    /// </summary>
    public static class UiSound
    {
        public static void Play(UiCue cue)
        {
            AudioDirector director = AudioDirector.Instance;
            if (director != null) director.Play(CueTable.Of(cue));
        }
    }
}
