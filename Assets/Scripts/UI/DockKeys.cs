using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The key that opens each dock button's page, and the hint its tooltip shows. Players of building games
    /// open their main pages from the keyboard and learn the keys from the tooltips (the review of 2026-12-22 found
    /// the dock had none, and R lifting the roofs named nowhere). Letters are picked to stay clear of the keys the
    /// game already uses: WASD and the arrows pan, Space pauses, 1 to 5 set the speed, R turns a placement or lifts
    /// the roofs, C and Home recentre, F5 and F9 save and load, Escape closes.
    /// </summary>
    public static class DockKeys
    {
        /// <summary>The key for a dock button by its label, or <see cref="KeyCode.None"/>.</summary>
        public static KeyCode For(string label) => label switch
        {
            "People" => KeyCode.P,
            "Build" => KeyCode.B,
            "Work" => KeyCode.J,
            "Research" => KeyCode.T,
            "Letters" => KeyCode.L,
            "Realm" => KeyCode.N,
            "Chronicle" => KeyCode.H,
            _ => KeyCode.None,
        };

        /// <summary>The key's name as a tooltip shows it ("P"), or null when the button has none.</summary>
        public static string Name(string label)
        {
            KeyCode key = For(label);
            return key == KeyCode.None ? null : key.ToString();
        }

        /// <summary>A tooltip with its key on a line of its own: "…\nKey: P". Unchanged when there is no key.</summary>
        public static string WithKey(string tip, string label)
        {
            string name = Name(label);
            if (name == null) return tip;
            return string.IsNullOrEmpty(tip) ? "Key: " + name : tip + "\nKey: " + name;
        }

        /// <summary>Every control the game answers to from the keyboard, as the Menu's controls list shows them.</summary>
        public static readonly (string keys, string does)[] Controls =
        {
            ("W A S D / arrows", "Move the view"),
            ("Middle mouse drag", "Move the view"),
            ("Mouse wheel", "Zoom"),
            ("C / Home", "Back to the settlement"),
            ("Space", "Pause or resume"),
            ("1 to 5", "Game speed"),
            ("R", "Turn what you are placing; with nothing in hand, lift the roofs or put them back"),
            ("P, B, J, T, L, N, H", "People, Build, Work, Research, Letters, Realm, Chronicle"),
            ("F5 / F9", "Save / load"),
            ("Escape", "Close the open page, or open the menu"),
        };
    }
}
