namespace SimWorldHost.UI
{
    /// <summary>
    /// How long the core's answer to a click stays on a register page. The answer ("Pottery is now the
    /// civilization's research focus.") says what the last press did; left up, it reads as news about the present
    /// long after it was true (the stale focus line a playtest found). So it goes when the page is hidden, and after
    /// <see cref="Seconds"/> of real time, as a toast does, whatever speed the game runs at.
    /// </summary>
    public static class UiAnswerLine
    {
        /// <summary>Real seconds an answer stays up.</summary>
        public const float Seconds = 6f;

        /// <summary>Whether an answer shown at <paramref name="shownAt"/> (unscaled seconds) has had its time by
        /// <paramref name="now"/>.</summary>
        public static bool Expired(float shownAt, float now) => now - shownAt >= Seconds;
    }
}
