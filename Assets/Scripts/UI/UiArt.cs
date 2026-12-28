using System.Collections.Generic;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The 2D art, by name, for any panel: 9-slice frames, the two tint sprites <see cref="UiStyle"/> draws
    /// every panel and button with, and icons keyed by the handle the seam already carries. A missing file is
    /// null, never an error, so a panel falls back to its flat fill or its text exactly as it drew before the
    /// art existed. Adding an icon is adding a file.
    ///
    /// <para/><b>Where the files are.</b> <c>Assets/Art/UI/Resources/UI/</c> and
    /// <c>Assets/Art/Icons/Resources/Icons/</c>, made by <c>tools/art2d/</c> and imported by
    /// <c>UiArtPostprocessor</c> (sprites, slice borders, 200 ppu for frames so they draw at reference size).
    ///
    /// <para/><b>Icon folders</b>, one per kind of handle, since an era and an item can share a defName:
    /// <c>Things</c> (<c>StockLine.DefName</c>, plus <c>Nutrition</c>), <c>Needs</c> (NeedDef), <c>Mood</c>
    /// (<c>Mood_*</c>, <c>Break_*</c>, <c>MentalState</c>, <c>Health_*</c>), <c>Alerts</c>
    /// (<c>AlertView.DefName</c>), <c>Eras</c> (EraDef), <c>Letters</c> (LetterDef), <c>Subjects</c> (a letter's subject def), <c>Chronicle</c> (a chronicle line's category), <c>Speed</c>, <c>Dock</c> (the dock's labels), <c>Actions</c> (a button's action).
    /// </summary>
    public static class UiArt
    {
        public const string Things = "Things";
        public const string Needs = "Needs";
        public const string Mood = "Mood";
        public const string Alerts = "Alerts";
        public const string Eras = "Eras";
        public const string Letters = "Letters";
        public const string Speed = "Speed";

        /// <summary>What a letter is about, by <c>LetterView.SubjectDefName</c> (the disease, the animal kind, the
        /// raiders' faction, the research project). A letter card falls back to its kind's icon in
        /// <see cref="Letters"/> until one exists (requested in docs/requests/ui-text-cleanup-icons.md).</summary>
        public const string Subjects = "Subjects";

        /// <summary>A chronicle line's kind, by <c>ChronicleLine.Category</c> ("Birth", "Death", "Edict issued", an
        /// incident's defName). A line with an icon here shows the icon and its detail; without one, its whole words
        /// (requested in docs/requests/ui-text-cleanup-icons.md).</summary>
        public const string Chronicle = "Chronicle";

        /// <summary>The dock's buttons, by label: People, Build, Work, Research, Letters, Realm, Chronicle
        /// (requested in docs/requests/ui-dusk-icons.md; a button draws its initial until one arrives).</summary>
        public const string Dock = "Dock";

        /// <summary>White glyphs for actions a button takes: <c>JumpTo</c> (show where it is), <c>Dismiss</c>,
        /// <c>Close</c>. Drawn by tools/art2d/glyphs.py.</summary>
        public const string Actions = "Actions";

        /// <summary>White glyphs for the weather, one per WeatherDef by its defName (<c>Clear</c>, <c>Rain</c>,
        /// <c>SnowHard</c>...), shown on the clock card. Drawn by tools/art2d/glyphs.py.</summary>
        public const string Weather = "Weather";

        /// <summary>White glyphs for the story recap: one per totals stat by its key (<c>peak</c>, <c>born</c> ...), one per
        /// moment kind (<c>Founding</c>, <c>CloseCall</c> ...), and <c>Outlaws</c>. Drawn by tools/art2d/glyphs.py.</summary>
        public const string Recap = "Recap";

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>White trim with cut corners: <see cref="UiStyle.DecoratePanel"/>'s outer image.</summary>
        public static Sprite TintTrim => Load("UI/Tint/Trim");

        /// <summary>White fill with cut corners and a bottom lip: the inner image, tinted by its fill colour.</summary>
        public static Sprite TintFill => Load("UI/Tint/Fill");

        /// <summary>A full-colour frame from <c>UI/Frames</c>: Panel, PanelInset, Button_Normal/Hover/Pressed/Disabled,
        /// ButtonSecondary_*, Tab_Active, Tab_Inactive, Tooltip, LetterCard, LetterCard_Stripe, HeaderBar, Divider,
        /// ScrollTrack, ScrollThumb, Toggle_On, Toggle_Off.</summary>
        public static Sprite Frame(string name) => Load("UI/Frames/" + name);

        /// <summary>The icon for <paramref name="handle"/> in <paramref name="folder"/>, or null when there is none.</summary>
        public static Sprite Icon(string folder, string handle)
        {
            if (string.IsNullOrEmpty(handle)) return null;
            return Load("Icons/" + folder + "/" + handle);
        }

        /// <summary>
        /// As <see cref="Icon(string, string)"/>, but on a dark panel (<paramref name="dark"/>) the <c>Dusk/</c>
        /// variant first: the parchment icons' dark outline is lost on Dusk (REQ_008 §1). Glyph folders there are
        /// white, for tinting through <c>Image.color</c>; <c>Dusk/Things</c> keeps its colours with a pale rim.
        /// Falls back to the parchment icon where there is no dark one.
        /// </summary>
        public static Sprite Icon(string folder, string handle, bool dark)
        {
            if (!dark || string.IsNullOrEmpty(handle)) return Icon(folder, handle);
            return Load("Icons/Dusk/" + folder + "/" + handle) ?? Icon(folder, handle);
        }

        private static Sprite Load(string path)
        {
            // Misses are cached too, so a panel asking every refresh for an icon that does not exist pays once.
            if (!Cache.TryGetValue(path, out Sprite sprite))
            {
                sprite = Resources.Load<Sprite>(path);
                Cache[path] = sprite;
            }
            return sprite;
        }
    }
}
