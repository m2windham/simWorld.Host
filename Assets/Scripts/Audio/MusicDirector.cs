using SimWorld.God.View;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Audio
{
    /// <summary>
    /// The situational music. <see cref="AudioDirector"/> adds it beside itself; it owns two looping sources and
    /// crossfades between them when <see cref="MusicChoice"/> picks a new track: day (two voices), night, hard times,
    /// tension, celebration, and the title pad with no game running.
    ///
    /// <para/><b>What it reads.</b> Only what the host already has: the god snapshot the UI shell took
    /// (<see cref="UiShell.LatestSnapshot"/>, through <see cref="MusicFacts"/>), compared with the one before for a
    /// new age or the great work raised; the hour the light shows (<see cref="TimeOfDay.TargetHour"/>, so with day and
    /// night off the music stays with the day, as the ambience does); and the open settlement's outdoor air, which the
    /// audio director already reads every few seconds. Never inside the simulation's tick.
    ///
    /// <para/><b>Levels.</b> A source's volume is its track's gain times the crossfade times the Music group
    /// (<see cref="AudioVolumes"/>, the settings slider) times the audio director's duck, so the era fanfare and the
    /// raid horn still push the music down. Recomputed every frame from cached floats; no allocation once warm.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MusicDirector : MonoBehaviour
    {
        /// <summary>How often the choice is made. The snapshot itself only changes every half second.</summary>
        public const float DecideSeconds = 0.5f;

        public static MusicDirector Instance { get; private set; }

        private readonly AudioClip[] _clips = new AudioClip[MusicTracks.Count];
        private readonly AudioSource[] _sources = new AudioSource[2];
        private readonly MusicTrack[] _sourceTrack = new MusicTrack[2];
        private readonly float[] _sourceLevel = new float[2];
        private readonly MusicChoice _choice = new MusicChoice();

        private MusicFacts _before = new MusicFacts();
        private MusicFacts _after = new MusicFacts();
        private GodViewSnapshot _lastSnapshot;
        private bool _celebratePending;
        private float _nextDecide;

        private int _front;
        private float _fadeStart;
        private float _fadeSeconds = 1f;
        private float _fadeFrom = 1f;

        /// <summary>The track the choice holds now.</summary>
        public MusicTrack Current => _choice.Current;

        /// <summary>Track clips that were not found under <c>Resources/SimWorldAudio</c>.</summary>
        public int MissingClips { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            for (int i = 0; i < _clips.Length; i++)
            {
                string clip = MusicTracks.For((MusicTrack)i).Clip;
                _clips[i] = Resources.Load<AudioClip>(CueTable.ResourcePath(clip));
                if (_clips[i] == null)
                {
                    MissingClips++;
                    Debug.LogWarning($"[MusicDirector] No clip '{clip}' under Resources/{CueTable.ResourceFolder}.");
                }
            }
            for (int i = 0; i < _sources.Length; i++)
            {
                var go = new GameObject("Music " + (char)('A' + i));
                go.transform.SetParent(transform, false);
                AudioSource source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = true;
                source.spatialBlend = 0f;
                source.priority = 32;
                source.volume = 0f;
                _sources[i] = source;
            }
            StartOn(_front, MusicTrack.Title, Time.unscaledTime, MusicChoice.FadeSeconds(MusicTrack.Title, MusicTrack.Title));
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            ReadSnapshot();
            if (now >= _nextDecide) Decide(now);
            Mix(now);
        }

        /// <summary>A new snapshot from the shell: the facts, and whether this look is a celebration. The edge is
        /// kept until the next decision so a snapshot that arrives between decisions is not lost.</summary>
        private void ReadSnapshot()
        {
            GodViewSnapshot snapshot = UiShell.LatestSnapshot;
            if (snapshot == null || ReferenceEquals(snapshot, _lastSnapshot)) return;
            _lastSnapshot = snapshot;
            (_before, _after) = (_after, _before);
            _after.Read(snapshot);
            if (MusicFacts.Celebrates(_before, _after)) _celebratePending = true;
        }

        private void Decide(float now)
        {
            _nextDecide = now + DecideSeconds;
            AudioDirector audio = AudioDirector.Instance;
            GodViewSnapshot snapshot = _lastSnapshot;
            var situation = new MusicSituation
            {
                // The title is the menu's music even with a game loaded behind it (docs/audio.md).
                Loaded = _after.Loaded && !UiShell.TitleShowing,
                TownLost = _after.TownLost,
                Night = AmbienceMix.NightAmount(snapshot != null && _after.Loaded
                    ? TimeOfDay.TargetHour(HostOptions.DayNight, snapshot)
                    : TimeOfDay.BaselineHour),
                OutdoorCelsius = audio != null ? audio.OutdoorCelsius : float.NaN,
                Hardship = _after.Hardship(),
                Danger = _after.Danger(),
                Celebrate = _celebratePending,
            };
            _celebratePending = false;

            MusicTrack previous = _choice.Current;
            MusicTrack track = _choice.Step(situation, now, out bool changed);
            if (changed) StartOn(1 - _front, track, now, MusicChoice.FadeSeconds(previous, track));
        }

        /// <summary>Starts <paramref name="track"/> on a source from its beginning and makes it the front one; the
        /// other source fades out from wherever it is.</summary>
        private void StartOn(int index, MusicTrack track, float now, float fadeSeconds)
        {
            AudioSource source = _sources[index];
            source.Stop();
            source.clip = _clips[(int)track];
            source.volume = 0f;
            _sourceTrack[index] = track;
            _sourceLevel[index] = 0f;
            if (source.clip != null) source.Play();
            _fadeFrom = _sourceLevel[1 - index];
            _front = index;
            _fadeStart = now;
            _fadeSeconds = Mathf.Max(0.05f, fadeSeconds);
        }

        private void Mix(float now)
        {
            MusicChoice.CrossfadeLevels((now - _fadeStart) / _fadeSeconds, out float outgoing, out float incoming);
            int back = 1 - _front;
            _sourceLevel[_front] = incoming;
            _sourceLevel[back] = _fadeFrom * outgoing;
            if (_sourceLevel[back] <= 0.0001f && _sources[back].isPlaying) _sources[back].Stop();

            float group = AudioVolumes.Effective(AudioBus.Music);
            AudioDirector audio = AudioDirector.Instance;
            float duck = audio != null ? audio.Duck : 1f;
            for (int i = 0; i < _sources.Length; i++)
            {
                float gain = MusicTracks.For(_sourceTrack[i]).Gain;
                _sources[i].volume = _sourceLevel[i] * gain * group * duck;
            }
        }
    }
}
