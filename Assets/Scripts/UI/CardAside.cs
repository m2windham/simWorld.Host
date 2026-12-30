namespace SimWorldHost.UI
{
    /// <summary>
    /// Whether a card the player closed stays closed. A card is closed on what it says now (its <c>key</c>: the band's
    /// state, the work's stage, the step it names); it stays away while the key is the same and comes back as soon as
    /// it changes, since that is news. A card with nothing to show (a null key) forgets what was closed, so the same
    /// thing going and coming back is news too. Per session: a closed card is a glance put aside, not part of the save.
    /// Pure.
    /// </summary>
    public sealed class CardAside
    {
        private string _closed;

        /// <summary>The key the card was closed on, or null.</summary>
        public string Closed => _closed;

        /// <summary>Whether the card shows for <paramref name="key"/> (null: there is nothing to show).</summary>
        public bool Shows(string key)
        {
            if (key == null)
            {
                _closed = null;
                return false;
            }
            if (_closed != null && _closed != key) _closed = null;
            return _closed == null;
        }

        /// <summary>The player closed the card while it showed <paramref name="key"/>.</summary>
        public void Close(string key) => _closed = key;

        /// <summary>Another game: nothing is closed.</summary>
        public void Forget() => _closed = null;
    }
}
