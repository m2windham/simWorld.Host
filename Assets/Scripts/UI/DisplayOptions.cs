using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SimWorldHost.UI
{
    /// <summary>The settings on the Settings page, in its order.</summary>
    public enum DisplaySetting
    {
        WindowMode,
        Resolution,
        VSync,
        FrameCap,
        Quality,
        UiScale,
        TextSize,
    }

    /// <summary>How the game's window sits on the screen.</summary>
    public enum WindowChoice
    {
        /// <summary>Exclusive full screen: the game owns the display mode.</summary>
        Fullscreen,

        /// <summary>A borderless window the size of the screen (Unity's default for this project).</summary>
        Borderless,

        Windowed,
    }

    /// <summary>The three graphics levels (<see cref="GraphicsQuality"/>). High is the look as authored.</summary>
    public enum GraphicsLevel
    {
        Low,
        Medium,
        High,
    }

    /// <summary>
    /// Display, graphics and interface settings, per user in <see cref="PlayerPrefs"/> like <see cref="HostOptions"/>:
    /// window mode, resolution, vsync, a frame cap, the graphics level, the interface scale and the text size. Host
    /// presentation only; none of it reaches the simulation.
    ///
    /// <para/>A setting the player has never changed is never written or applied: the game then starts as it always
    /// did (Unity's own window and resolution memory, the quality tier's vsync, the look as authored). Measured runs
    /// (<c>-verify</c>, <c>-framecost</c>) apply none of it, so their figures stay comparable.
    /// </summary>
    public static class DisplayOptions
    {
        public const string KeyPrefix = "simworld.display.";
        public const string WindowKey = KeyPrefix + "window";
        public const string WidthKey = KeyPrefix + "width";
        public const string HeightKey = KeyPrefix + "height";
        public const string VSyncKey = KeyPrefix + "vsync";
        public const string FrameCapKey = KeyPrefix + "frameCap";
        public const string QualityKey = KeyPrefix + "quality";
        public const string UiScaleKey = KeyPrefix + "uiScale";
        public const string TextScaleKey = KeyPrefix + "textScale";

        /// <summary>Frame caps on offer, 0 for none. Used only with vsync off: vsync already holds the rate.</summary>
        public static readonly int[] FrameCaps = { 0, 30, 60, 120, 144 };

        /// <summary>Interface scales on offer: smaller gives more of the map on a big screen, bigger reads easier.</summary>
        public static readonly float[] UiScales = { 0.8f, 0.9f, 1f, 1.1f, 1.25f };

        /// <summary>Text sizes on offer, on top of the interface scale.</summary>
        public static readonly float[] TextScales = { 1f, 1.1f, 1.2f };

        /// <summary>The smallest resolution offered: the interface is laid out for 1280x720.</summary>
        public const int MinWidth = 1280;
        public const int MinHeight = 720;

        /// <summary>Raised after a setting changes, so the shell can re-apply the interface scale and text size.</summary>
        public static event Action Changed;

        // ---- reading ----

        public static bool Has(string key) => PlayerPrefs.HasKey(key);

        public static WindowChoice Window =>
            Has(WindowKey) ? (WindowChoice)Mathf.Clamp(PlayerPrefs.GetInt(WindowKey), 0, 2) : FromMode(Screen.fullScreenMode);

        public static Vector2Int ResolutionSize =>
            Has(WidthKey) && Has(HeightKey)
                ? new Vector2Int(PlayerPrefs.GetInt(WidthKey), PlayerPrefs.GetInt(HeightKey))
                : new Vector2Int(Screen.width, Screen.height);

        public static bool VSync => Has(VSyncKey) ? PlayerPrefs.GetInt(VSyncKey) != 0 : QualitySettings.vSyncCount > 0;

        public static int FrameCap => Has(FrameCapKey) ? Mathf.Max(0, PlayerPrefs.GetInt(FrameCapKey)) : 0;

        public static GraphicsLevel Quality =>
            Has(QualityKey) ? (GraphicsLevel)Mathf.Clamp(PlayerPrefs.GetInt(QualityKey), 0, 2) : GraphicsLevel.High;

        public static float UiScale => Has(UiScaleKey) ? Nearest(UiScales, PlayerPrefs.GetFloat(UiScaleKey)) : 1f;

        public static float TextScale => Has(TextScaleKey) ? Nearest(TextScales, PlayerPrefs.GetFloat(TextScaleKey)) : 1f;

        // ---- words ----

        /// <summary>The row's short name.</summary>
        public static string Label(DisplaySetting setting) => setting switch
        {
            DisplaySetting.WindowMode => "Window",
            DisplaySetting.Resolution => "Resolution",
            DisplaySetting.VSync => "VSync",
            DisplaySetting.FrameCap => "Frame cap",
            DisplaySetting.Quality => "Graphics",
            DisplaySetting.UiScale => "UI scale",
            DisplaySetting.TextSize => "Text size",
            _ => setting.ToString(),
        };

        /// <summary>The row's tooltip.</summary>
        public static string Tip(DisplaySetting setting) => setting switch
        {
            DisplaySetting.WindowMode => "Fullscreen, borderless window or window",
            DisplaySetting.Resolution => "Screen resolution, or the window's size",
            DisplaySetting.VSync => "Match the screen's refresh rate. Stops tearing",
            DisplaySetting.FrameCap => "Highest frame rate with VSync off. Lower runs cooler",
            DisplaySetting.Quality => "Low: faster, softer image, no contact shadows. High: the full look",
            DisplaySetting.UiScale => "Size of panels and buttons",
            DisplaySetting.TextSize => "Size of text, on top of UI scale",
            _ => string.Empty,
        };

        /// <summary>The value as its row shows it.</summary>
        public static string ValueText(DisplaySetting setting)
        {
            switch (setting)
            {
                case DisplaySetting.WindowMode: return WindowText(Window);
                case DisplaySetting.Resolution: return ResolutionText(ResolutionSize);
                case DisplaySetting.VSync: return VSync ? "On" : "Off";
                case DisplaySetting.FrameCap: return VSync ? "VSync" : FrameCapText(FrameCap);
                case DisplaySetting.Quality: return Quality.ToString();
                case DisplaySetting.UiScale: return Percent(UiScale);
                case DisplaySetting.TextSize: return Percent(TextScale);
                default: return string.Empty;
            }
        }

        public static string WindowText(WindowChoice choice) => choice switch
        {
            WindowChoice.Fullscreen => "Fullscreen",
            WindowChoice.Borderless => "Borderless",
            _ => "Windowed",
        };

        /// <summary>"1920 x 1080": an x the fonts carry, not a multiplication sign they may not.</summary>
        public static string ResolutionText(Vector2Int size) =>
            size.x.ToString(CultureInfo.InvariantCulture) + " x " + size.y.ToString(CultureInfo.InvariantCulture);

        public static string FrameCapText(int cap) => cap <= 0 ? "None" : cap.ToString(CultureInfo.InvariantCulture) + " fps";

        public static string Percent(float scale) => Mathf.RoundToInt(scale * 100f).ToString(CultureInfo.InvariantCulture) + "%";

        // ---- pure helpers ----

        /// <summary><paramref name="index"/> moved by <paramref name="step"/> through <paramref name="count"/> choices,
        /// wrapping at both ends.</summary>
        public static int StepIndex(int index, int count, int step)
        {
            if (count <= 0) return -1;
            int i = (index + step) % count;
            return i < 0 ? i + count : i;
        }

        /// <summary>The entry of <paramref name="choices"/> closest to <paramref name="value"/>.</summary>
        public static float Nearest(float[] choices, float value)
        {
            float best = choices[0];
            foreach (float c in choices) if (Mathf.Abs(c - value) < Mathf.Abs(best - value)) best = c;
            return best;
        }

        public static int IndexOf(float[] choices, float value)
        {
            int best = 0;
            for (int i = 0; i < choices.Length; i++) if (Mathf.Abs(choices[i] - value) < Mathf.Abs(choices[best] - value)) best = i;
            return best;
        }

        /// <summary>
        /// The resolutions to offer: the display's modes once each by size (refresh rates folded together), smallest
        /// first, none below <see cref="MinWidth"/> x <see cref="MinHeight"/> unless that would leave nothing, and the
        /// current size always among them.
        /// </summary>
        public static List<Vector2Int> ResolutionChoices(IEnumerable<Vector2Int> modes, Vector2Int current)
        {
            var all = new List<Vector2Int>();
            if (modes != null)
                foreach (Vector2Int m in modes)
                    if (m.x > 0 && m.y > 0 && !all.Contains(m)) all.Add(m);
            var big = all.FindAll(m => m.x >= MinWidth && m.y >= MinHeight);
            List<Vector2Int> list = big.Count > 0 ? big : all;
            if (current.x > 0 && current.y > 0 && !list.Contains(current)) list.Add(current);
            list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return list;
        }

        /// <summary>The canvas's reference resolution for an interface scale: the 1280x720 layout drawn
        /// <paramref name="scale"/> times as big.</summary>
        public static Vector2 ReferenceFor(float scale) =>
            UiStyle.ReferenceResolution / Mathf.Max(0.5f, scale);

        public static FullScreenMode ToMode(WindowChoice choice) => choice switch
        {
            WindowChoice.Fullscreen => FullScreenMode.ExclusiveFullScreen,
            WindowChoice.Borderless => FullScreenMode.FullScreenWindow,
            _ => FullScreenMode.Windowed,
        };

        public static WindowChoice FromMode(FullScreenMode mode) => mode switch
        {
            FullScreenMode.ExclusiveFullScreen => WindowChoice.Fullscreen,
            FullScreenMode.FullScreenWindow => WindowChoice.Borderless,
            FullScreenMode.MaximizedWindow => WindowChoice.Borderless,
            _ => WindowChoice.Windowed,
        };

        /// <summary>What <see cref="Application.targetFrameRate"/> should be: none with vsync on (it holds the rate),
        /// else the cap, -1 for none.</summary>
        public static int TargetFrameRate(bool vsync, int cap) => vsync || cap <= 0 ? -1 : cap;

        // ---- changing ----

        /// <summary>
        /// Moves <paramref name="setting"/> one choice on (<paramref name="step"/> 1) or back (-1), applies it now and
        /// keeps it for this user. The Settings page's arrows.
        /// </summary>
        public static void Cycle(DisplaySetting setting, int step)
        {
            switch (setting)
            {
                case DisplaySetting.WindowMode:
                    PlayerPrefs.SetInt(WindowKey, StepIndex((int)Window, 3, step));
                    ApplyWindow();
                    break;
                case DisplaySetting.Resolution:
                    List<Vector2Int> sizes = ResolutionChoices(DisplayModes(), ResolutionSize);
                    int i = StepIndex(Mathf.Max(0, sizes.IndexOf(ResolutionSize)), sizes.Count, step);
                    if (i < 0) return;
                    PlayerPrefs.SetInt(WidthKey, sizes[i].x);
                    PlayerPrefs.SetInt(HeightKey, sizes[i].y);
                    ApplyWindow();
                    break;
                case DisplaySetting.VSync:
                    PlayerPrefs.SetInt(VSyncKey, VSync ? 0 : 1);
                    ApplyFrameRate();
                    break;
                case DisplaySetting.FrameCap:
                    int cap = Array.IndexOf(FrameCaps, FrameCap);
                    PlayerPrefs.SetInt(FrameCapKey, FrameCaps[StepIndex(Mathf.Max(0, cap), FrameCaps.Length, step)]);
                    // A cap does nothing under vsync; choosing one turns vsync off, as most games' menus do.
                    PlayerPrefs.SetInt(VSyncKey, 0);
                    ApplyFrameRate();
                    break;
                case DisplaySetting.Quality:
                    PlayerPrefs.SetInt(QualityKey, StepIndex((int)Quality, 3, step));
                    GraphicsQuality.Apply(Quality);
                    break;
                case DisplaySetting.UiScale:
                    PlayerPrefs.SetFloat(UiScaleKey, UiScales[StepIndex(IndexOf(UiScales, UiScale), UiScales.Length, step)]);
                    break;
                case DisplaySetting.TextSize:
                    PlayerPrefs.SetFloat(TextScaleKey, TextScales[StepIndex(IndexOf(TextScales, TextScale), TextScales.Length, step)]);
                    break;
            }
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Puts every setting the player has changed back to the game's own defaults and applies them.</summary>
        public static void ResetAll()
        {
            foreach (string key in new[] { WindowKey, WidthKey, HeightKey, VSyncKey, FrameCapKey, QualityKey, UiScaleKey, TextScaleKey })
                PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
            GraphicsQuality.Apply(GraphicsLevel.High);
            Changed?.Invoke();
        }

        // ---- applying ----

        /// <summary>The display's modes, by size.</summary>
        public static IEnumerable<Vector2Int> DisplayModes()
        {
            foreach (Resolution r in Screen.resolutions) yield return new Vector2Int(r.width, r.height);
        }

        /// <summary>Applies what the player has saved (and only that), at start. The interface scale and text size are
        /// the shell's (<see cref="ReleaseShell"/>), through <see cref="Changed"/>.</summary>
        public static void ApplySaved()
        {
            if (Has(WindowKey) || Has(WidthKey)) ApplyWindow();
            if (Has(VSyncKey) || Has(FrameCapKey)) ApplyFrameRate();
            if (Has(QualityKey)) GraphicsQuality.Apply(Quality);
        }

        private static void ApplyWindow()
        {
            if (Application.isEditor) return; // the Game view's size is the Editor's
            Vector2Int size = ResolutionSize;
            Screen.SetResolution(size.x, size.y, ToMode(Window));
        }

        private static void ApplyFrameRate()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = TargetFrameRate(VSync, FrameCap);
        }
    }
}
