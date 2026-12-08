using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>
    /// The tab row that opens the <see cref="RegisterWindow"/>, in the left column under the game menu. Each
    /// button names the seam read its screen makes (<see cref="UiLever"/>); the open tab is drawn in copper,
    /// and clicking it again closes the window.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RegisterTabs : MonoBehaviour
    {
        private const float ButtonHeight = 28f;

        private readonly List<Tab> _tabs = new List<Tab>();
        private RegisterWindow _window;
        private Action _changed;

        /// <summary>The tab buttons' labels, in order, as drawn.</summary>
        public IEnumerable<string> ShownTabs
        {
            get { foreach (Tab tab in _tabs) yield return tab.Label.text; }
        }

        public void Build()
        {
            if (_tabs.Count > 0) return;

            RectTransform inner = UiStyle.DecoratePanel(gameObject, UiStyle.PanelFill, fitContent: true);
            UiStyle.AddVerticalStack(inner.gameObject, 0f, 0f);

            RectTransform header = UiStyle.CreateRect("Header", inner);
            UiStyle.AddFill(header.gameObject, UiStyle.Trim);
            UiStyle.AddHorizontalRun(header.gameObject, UiStyle.Padding, 0f);
            UiStyle.Size(header.gameObject, -1f, 26f);
            UiStyle.CreateText("Title", header, UiStyle.TitleSize, UiStyle.HeaderInk, FontStyle.Bold).text = "Register";

            // Rows of two: four labels at the smallest shipped size do not fit one row of the column.
            RectTransform rows = UiStyle.CreateRect("Tabs", inner);
            UiStyle.AddVerticalStack(rows.gameObject, UiStyle.Padding, UiStyle.Spacing);
            Transform first = Run(rows);
            Add(first, RegisterTab.Citizens, Lever.ViewRoster);
            Add(first, RegisterTab.Work, Lever.ViewWorkPriorities);
            Transform second = Run(rows);
            Add(second, RegisterTab.Letters, Lever.ViewLetters);
            Add(second, RegisterTab.Chronicle, Lever.ViewChronicle);
            Transform third = Run(rows);
            Add(third, RegisterTab.Research, Lever.ViewResearch);
            Add(third, RegisterTab.Trade, Lever.ViewTrade);
            Transform fourth = Run(rows);
            Add(fourth, RegisterTab.Diplomacy, Lever.ViewDiplomacy);
            Add(fourth, RegisterTab.Story, Lever.ViewStoryteller);
            Transform fifth = Run(rows);
            Add(fifth, RegisterTab.Roles, Lever.ViewRoles);
            Add(fifth, RegisterTab.Strike, Lever.ViewStrikes);
        }

        private static Transform Run(Transform parent)
        {
            RectTransform run = UiStyle.CreateRect("Row", parent);
            UiStyle.AddHorizontalRun(run.gameObject, 0f, UiStyle.Spacing).childForceExpandWidth = true;
            return run;
        }

        private void Add(Transform run, RegisterTab tab, Lever lever)
        {
            Button button = UiStyle.CreateButton("Tab_" + tab, run, UiStyle.Thatch, UiStyle.TimberDark, out Text label);
            label.fontSize = UiStyle.SmallSize;
            label.text = RegisterWindow.TitleFor(tab);
            UiStyle.Size(button.gameObject, -1f, ButtonHeight).flexibleWidth = 1f;
            UiLever.Tag(button, lever);
            button.onClick.AddListener(() => Click(tab));
            _tabs.Add(new Tab { Which = tab, Fill = (Image)button.targetGraphic, Label = label, Button = button });
        }

        /// <summary>Hands the row its window and what to do once a tab has changed it (the shell redraws and
        /// makes room).</summary>
        public void Bind(RegisterWindow window, Action changed)
        {
            _window = window;
            _changed = changed;
            ShowOpen();
        }

        /// <summary>Clicks the tab for <paramref name="tab"/>, as a player would. False if there is none.</summary>
        public bool Click(RegisterTab tab)
        {
            if (_window == null) return false;
            _window.Toggle(tab);
            ShowOpen();
            _changed?.Invoke();
            return true;
        }

        /// <summary>Puts the number of letters on the stack on the Letters tab, so news is seen with the
        /// window closed: "Letters 3", or just "Letters" with none.</summary>
        public void ShowLetterCount(int count)
        {
            foreach (Tab tab in _tabs)
            {
                if (tab.Which != RegisterTab.Letters || tab.Count == count) continue;
                tab.Count = count;
                tab.Label.text = count > 0
                    ? RegisterWindow.TitleFor(RegisterTab.Letters) + " " + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : RegisterWindow.TitleFor(RegisterTab.Letters);
            }
        }

        /// <summary>Recolours the row for the window's open tab.</summary>
        public void ShowOpen()
        {
            RegisterTab open = _window != null ? _window.Open : RegisterTab.None;
            foreach (Tab tab in _tabs)
            {
                bool on = tab.Which == open;
                tab.Fill.color = on ? UiStyle.Copper : UiStyle.Thatch;
                tab.Label.color = on ? UiStyle.Plaster : UiStyle.TimberDark;
            }
        }

        private sealed class Tab
        {
            public RegisterTab Which;
            public Image Fill;
            public Text Label;
            public Button Button;
            public int Count;
        }
    }
}
