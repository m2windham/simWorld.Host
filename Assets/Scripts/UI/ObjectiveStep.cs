namespace SimWorldHost.UI
{
    /// <summary>
    /// How the pinned objective names an unmet era condition (<see cref="ObjectiveCard"/>): its short label on the
    /// card, and the core's whole line on the hover. The whole line (<c>EraConditionLine.Text</c>: the reading, what
    /// holds it up, and the lever that starts it, as in "50 bronze cast: none yet; waits on Bronze research (not the
    /// research focus)") is too long for the card's one line, and the ellipsis cut it before the lever. Pure, so it
    /// can be tested without a scene.
    /// </summary>
    public static class ObjectiveStep
    {
        /// <summary>The step for an unmet condition: <paramref name="label"/>, or <paramref name="text"/> when there is
        /// no label. <paramref name="tip"/> is <paramref name="text"/> when it says more than the label, else null.</summary>
        public static string Condition(string label, string text, out string tip)
        {
            tip = null;
            if (string.IsNullOrEmpty(label)) return text;
            if (!string.IsNullOrEmpty(text) && text != label) tip = text;
            return label;
        }
    }
}
