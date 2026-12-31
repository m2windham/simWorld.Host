using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// Settings: one row per <see cref="DisplaySetting"/>, each a mark, a short name (its tooltip says more), and the
    /// value between back and next arrows. A change applies at once and is kept for this user
    /// (<see cref="DisplayOptions.Cycle"/>). Reset puts back the game's own defaults. Opened from the game menu's gear and
    /// the title's Options; Escape or Close shuts it.
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        public const float Width = 440f;
        private const float RowHeight = 28f;

        /// <summary>The mark beside each row, an <see cref="UiArt.Actions"/> glyph.</summary>
        public static string GlyphOf(DisplaySetting setting) => setting switch
        {
            DisplaySetting.WindowMode => "Window",
            DisplaySetting.Resolution => "Display",
            DisplaySetting.VSync => "VSync",
            DisplaySetting.FrameCap => "FrameCap",
            DisplaySetting.Quality => "Quality",
            DisplaySetting.UiScale => "UiScale",
            DisplaySetting.TextSize => "TextSize",
            _ => null,
        };

        private static readonly DisplaySetting[] Rows = (DisplaySetting[])Enum.GetValues(typeof(DisplaySetting));

        private GameObject _card;
        private readonly TextMeshProUGUI[] _values = new TextMeshProUGUI[Rows.Length];

        public bool Open => _card != null && _card.activeSelf;

        /// <summary>The value a row shows, for tests.</summary>
        public string ShownValue(DisplaySetting setting) => _values[(int)setting] != null ? _values[(int)setting].text : null;

        public void Build(Transform parent)
        {
            if (_card != null) return;
            _card = UiModal.Create("Settings", parent, Width, out RectTransform inner);
            UiModal.Title(inner, Strings.Get("settings.title"));
            foreach (DisplaySetting setting in Rows) BuildRow(inner, setting);

            RectTransform actions = UiModal.Actions(inner);
            UiModal.TextButton(actions, Strings.Get("settings.reset"), 90f, false, Lever.ResetDisplay, ResetAll, Strings.Get("settings.resetTip"));
            UiModal.TextButton(actions, Strings.Get("settings.close"), 96f, true, Lever.CloseSettings, Close, Strings.Get("settings.closeTip"));
            DisplayOptions.Changed += Render;
        }

        private void OnDestroy() => DisplayOptions.Changed -= Render;

        private void BuildRow(Transform inner, DisplaySetting setting)
        {
            RectTransform row = UiStyle.CreateRect("Row_" + setting, inner);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing * 2f);
            run.childForceExpandHeight = false;
            UiStyle.Size(row.gameObject, -1f, RowHeight);

            RectTransform mark = UiStyle.CreateRect("Mark", row);
            Image icon = mark.gameObject.AddComponent<Image>();
            icon.sprite = UiArt.Icon(UiArt.Actions, GlyphOf(setting));
            icon.color = UiStyle.MutedInk;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UiStyle.Size(mark.gameObject, 20f, 20f);
            if (icon.sprite == null) icon.enabled = false;

            TextMeshProUGUI name = UiStyle.CreateText("Name", row, UiStyle.SmallSize, UiStyle.Ink, FontStyles.Bold);
            name.text = DisplayOptions.Label(setting);
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.raycastTarget = true;
            UiStyle.Size(name.gameObject, 120f, RowHeight);
            UiTip.Set(name, DisplayOptions.Tip(setting));

            UiModal.GlyphButton(row, "Previous", "<", 24f, Lever.SetDisplayOption, () => DisplayOptions.Cycle(setting, -1),
                Strings.Format("settings.previousTip", DisplayOptions.Label(setting)));
            TextMeshProUGUI value = UiStyle.CreateText("Value", row, UiStyle.SmallSize, UiStyle.Ink);
            value.alignment = TextAlignmentOptions.Center;
            value.textWrappingMode = TextWrappingModes.NoWrap;
            value.raycastTarget = true;
            UiStyle.Size(value.gameObject, 150f, RowHeight);
            UiTip.Set(value, DisplayOptions.Tip(setting));
            _values[(int)setting] = value;
            UiModal.GlyphButton(row, "Expand", ">", 24f, Lever.SetDisplayOption, () => DisplayOptions.Cycle(setting, 1),
                Strings.Format("settings.nextTip", DisplayOptions.Label(setting)));
        }

        /// <summary>Redraws every row's value from the saved settings.</summary>
        public void Render()
        {
            if (_card == null) return;
            foreach (DisplaySetting setting in Rows) _values[(int)setting].text = DisplayOptions.ValueText(setting);
        }

        /// <summary>Opens the page.</summary>
        public void Show()
        {
            Render();
            _card.SetActive(true);
            UiCues.Play(Audio.UiCue.Open);
        }

        /// <summary>Opens or closes it.</summary>
        public void Toggle()
        {
            if (Open) Close();
            else Show();
        }

        public void Close()
        {
            if (_card == null || !_card.activeSelf) return;
            _card.SetActive(false);
            UiCues.Play(Audio.UiCue.Close);
        }

        private void ResetAll() => DisplayOptions.ResetAll();
    }
}
