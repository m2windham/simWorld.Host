namespace SimWorldHost.Audio
{
    /// <summary>
    /// Keeps cues from stacking. Two rules: a cue does not repeat inside its own <see cref="CueSpec.MinInterval"/>
    /// (ten letters arriving at speed 5 make one chime, not ten), and no more than <see cref="MaxBurst"/> world
    /// sounds start inside <see cref="BurstWindow"/>, unless the cue is urgent (a threat, a raid, a fire, an
    /// era), which always gets through. Times are real seconds. No allocation after construction.
    /// </summary>
    public sealed class CueLimiter
    {
        public const int MaxBurst = 2;
        public const float BurstWindow = 0.6f;
        public const int UrgentPriority = 75;

        private readonly float[] _last;
        private readonly float[] _worldStarts = new float[MaxBurst];
        private int _nextWorld;

        public CueLimiter()
        {
            _last = new float[CueTable.CueCount];
            for (int i = 0; i < _last.Length; i++) _last[i] = float.NegativeInfinity;
            for (int i = 0; i < _worldStarts.Length; i++) _worldStarts[i] = float.NegativeInfinity;
        }

        /// <summary>Whether <paramref name="cue"/> may sound at <paramref name="now"/>; if so, it is counted.</summary>
        public bool Allow(SoundCue cue, float now)
        {
            CueSpec spec = CueTable.For(cue);
            int i = (int)cue;
            if (now - _last[i] < spec.MinInterval) return false;

            bool world = spec.Bus == AudioBus.World;
            if (world && spec.Priority < UrgentPriority)
            {
                int inWindow = 0;
                for (int k = 0; k < _worldStarts.Length; k++)
                {
                    if (now - _worldStarts[k] < BurstWindow) inWindow++;
                }
                if (inWindow >= MaxBurst) return false;
            }

            _last[i] = now;
            if (world)
            {
                _worldStarts[_nextWorld] = now;
                _nextWorld = (_nextWorld + 1) % _worldStarts.Length;
            }
            return true;
        }
    }
}
