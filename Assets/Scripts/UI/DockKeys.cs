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

        /// <summary>A tooltip with its key after it: "… [P]". Unchanged when there is no key.</summary>
        public static string WithKey(string tip, string label)
        {
            string name = Name(label);
            if (name == null) return tip;
            return string.IsNullOrEmpty(tip) ? "[" + name + "]" : tip + " [" + name + "]";
        }

        /// <summary>Every control the game answers to from the keyboard, as the Menu's controls list shows them.</summary>
        public static (string keys, string does)[] Controls => new[]
        {
            (Strings.Get("controls.move.keys"), Strings.Get("controls.move.does")),
            (Strings.Get("controls.drag.keys"), Strings.Get("controls.drag.does")),
            (Strings.Get("controls.zoom.keys"), Strings.Get("controls.zoom.does")),
            (Strings.Get("controls.centre.keys"), Strings.Get("controls.centre.does")),
            (Strings.Get("controls.pause.keys"), Strings.Get("controls.pause.does")),
            (Strings.Get("controls.speed.keys"), Strings.Get("controls.speed.does")),
            (Strings.Get("controls.rotate.keys"), Strings.Get("controls.rotate.does")),
            (Strings.Get("controls.pages.keys"), Strings.Get("controls.pages.does")),
            (Strings.Get("controls.save.keys"), Strings.Get("controls.save.does")),
            (Strings.Get("controls.escape.keys"), Strings.Get("controls.escape.does")),
        };
    }
}
