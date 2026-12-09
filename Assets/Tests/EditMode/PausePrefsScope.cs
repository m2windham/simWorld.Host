using System;
using SimWorldHost.UI;
using UnityEngine;

namespace SimWorldHost.Tests
{
    /// <summary>
    /// Clears every pause option (the old single key and each kind's) for a test and puts back whatever the player
    /// had when disposed, so a test sees the defaults and leaves the Editor's own settings as they were.
    /// </summary>
    public sealed class PausePrefsScope : IDisposable
    {
        private readonly string[] _keys;
        private readonly int?[] _saved;

        public PausePrefsScope()
        {
            PauseKind[] kinds = (PauseKind[])Enum.GetValues(typeof(PauseKind));
            _keys = new string[kinds.Length + 1];
            _keys[0] = HostOptions.PauseOnDecisionsKey;
            for (int i = 0; i < kinds.Length; i++) _keys[i + 1] = HostOptions.PauseKey(kinds[i]);
            _saved = new int?[_keys.Length];
            for (int i = 0; i < _keys.Length; i++)
            {
                _saved[i] = PlayerPrefs.HasKey(_keys[i]) ? PlayerPrefs.GetInt(_keys[i]) : null;
                PlayerPrefs.DeleteKey(_keys[i]);
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < _keys.Length; i++)
            {
                if (_saved[i].HasValue) PlayerPrefs.SetInt(_keys[i], _saved[i].Value);
                else PlayerPrefs.DeleteKey(_keys[i]);
            }
            PlayerPrefs.Save();
        }
    }
}
