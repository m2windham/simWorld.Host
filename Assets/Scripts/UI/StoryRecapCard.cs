using System;
using System.Collections.Generic;
using SimWorld.God.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SimWorldHost.UI
{
    /// <summary>What a page of the recap shows.</summary>
    public enum RecapPageKind
    {
        /// <summary>The closing line, the cause of a loss, the totals.</summary>
        Overview,
        /// <summary>One age and its moments.</summary>
        Chapter,
        /// <summary>The people the town remembers.</summary>
        People,
    }

    /// <summary>
    /// The recap's pages: the story first, then one page per age, then the people when there are any. Pure, so a test
    /// can walk it without a recap from a real run.
    /// </summary>
    public static class RecapPages
    {
        public static int Count(int chapters, int people) => 1 + Math.Max(0, chapters) + (people > 0 ? 1 : 0);

        public static RecapPageKind Kind(int page, int chapters, int people)
        {
            if (page <= 0) return RecapPageKind.Overview;
            if (page <= chapters) return RecapPageKind.Chapter;
            return people > 0 ? RecapPageKind.People : RecapPageKind.Chapter;
        }

        /// <summary>The chapter a page shows (0 for the first age).</summary>
        public static int Chapter(int page) => page - 1;

        /// <summary>The page after stepping <paramref name="by"/> from <paramref name="page"/>, kept in range.</summary>
        public static int Step(int page, int by, int count) => Math.Min(Math.Max(page + by, 0), Math.Max(0, count - 1));
    }

    /// <summary>
    /// The story of a town at its end (<see cref="GodViewSnapshot.Recap"/>): shown when the town is lost, with a plain
    /// game-over line, and when the player ends its story (<see cref="EndingOffer"/>). The player steps through it a page
    /// at a time: the story and its totals, each age with its moments, then the people it remembers. The end-of-run
    /// screens of Frostpunk, Banished and the city builders, and a chronicle's closing pages, are the model: what
    /// happened, told back as a story, before the player decides what to do next.
    ///
    /// <para/>Every headline, line and label in it comes from the core; the host adds only the page furniture, the icons
    /// and the game-over line. It pauses the clock while it is up.
    /// </summary>
    public sealed class StoryRecapCard : MonoBehaviour
    {
        public const float Width = 640f;
        public const float IconSize = 28f;

        /// <summary>The page's body is never shorter than this, so a quiet age does not shrink the card.</summary>
        public const float BodyMinHeight = 220f;

        /// <summary>The gap kept between the card and the screen's top and bottom edges.</summary>
        public const float ScreenMargin = 16f;

        // A title with a smaller, muted note after it (rich text; no words of its own).
        private const string NoteMarkup = "{0}  <color=#{1}><size=85%>{2}</size></color>";

        /// <summary>What the clock says while the recap is up.</summary>
        public const string PauseForStory = "Story";

        private GameObject _card;
        private Image _mark;
        private TextMeshProUGUI _headline;
        private TextMeshProUGUI _loss;
        private TextMeshProUGUI _span;
        private TextMeshProUGUI _pageTitle;
        private RectTransform _body;
        private LayoutElement _bodySize;
        private ScrollRect _bodyScroll;
        private float _fitRoom = -1f;
        private float _fitContent = -1f;
        private float _fitScreen = -1f;
        private float _fitScale = -1f;
        private int _fitFrames;
        private TextMeshProUGUI _count;
        private Button _back;
        private Button _next;
        private Button _close;
        private TextMeshProUGUI _closeLabel;
        private Button _load;
        private TimeControls _time;
        private Action _loadSave;
        private Action _exitToTitle;
        private RunRecap _recap;
        private int _page;

        public bool Open => _card != null && _card.activeSelf;
        public int Page => _page;
        public int PageCount => _recap == null ? 0 : RecapPages.Count(_recap.Chapters.Count, _recap.People.Count);
        public string ShownHeadline => Open ? _headline.text : null;
        public string ShownPageTitle => Open ? _pageTitle.text : null;
        public bool ShowsLoss => Open && _loss.gameObject.activeSelf;

        /// <summary>The height the page's body is given now: its moments' height, capped to what the screen leaves; the
        /// rest scrolls.</summary>
        public float ShownBodyHeight => _bodySize != null ? _bodySize.preferredHeight : 0f;

        /// <summary>
        /// The body's height for <paramref name="content"/> of moments when the screen leaves <paramref name="room"/>
        /// for it: all of it, never under <see cref="BodyMinHeight"/>, never over the room (which wins over the
        /// minimum on a screen too short for both). Pure.
        /// </summary>
        public static float BodyHeight(float content, float room)
        {
            float wanted = Mathf.Max(content, BodyMinHeight);
            return room > 0f ? Mathf.Min(wanted, room) : wanted;
        }

        /// <summary>
        /// A title with a muted note after it, as rich text for a label with <c>richText</c> on: the core's words inside
        /// <c>&lt;noparse&gt;</c>, so nothing in them is read as a tag, and only the note's own colour and size are.
        /// </summary>
        public static string TitleText(string title, string note, Color muted) => string.IsNullOrEmpty(note)
            ? NoParse(title)
            : string.Format(NoteMarkup, NoParse(title), ColorUtility.ToHtmlStringRGB(muted), NoParse(note));

        // Words shown as they are, as EraPathPage shows the core's effect lines.
        private static string NoParse(string words) => "<noparse>" + words + "</noparse>";

        /// <summary>The icon handle for a highlight kind, under <c>Icons/Recap</c>.</summary>
        public static string KindIcon(RecapHighlightKind kind) => kind.ToString();

        /// <summary>The icon handle for a totals stat (its <see cref="RecapStat.Key"/>), under <c>Icons/Recap</c>.</summary>
        public static string StatIcon(string key) => key;

        public void Build(Transform parent, TimeControls time, Action loadSave, Action exitToTitle)
        {
            if (_card != null) return;
            _time = time;
            _loadSave = loadSave;
            _exitToTitle = exitToTitle;
            _card = UiModal.Create("StoryRecap", parent, Width, out RectTransform inner, veilAlpha: 0.5f);

            RectTransform head = UiStyle.CreateRect("Head", inner);
            HorizontalLayoutGroup headRun = UiStyle.AddHorizontalRun(head.gameObject, 0f, UiStyle.Spacing * 3f);
            headRun.childAlignment = TextAnchor.MiddleLeft;
            headRun.childForceExpandWidth = false;
            _mark = Icon(head, "Mark", 44f);
            RectTransform words = UiStyle.CreateRect("Words", head);
            UiStyle.AddVerticalStack(words.gameObject, 0f, UiStyle.Spacing);
            words.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _headline = UiStyle.CreateText("Headline", words, UiStyle.TitleSize + 4, UiStyle.Ink, FontStyles.Bold);
            _loss = UiStyle.CreateText("Loss", words, UiStyle.BodySize, UiStyle.RefusalInk, FontStyles.Bold);
            _loss.text = Strings.Get("recap.lossBanner");
            _span = UiStyle.CreateText("Span", words, UiStyle.SmallSize, UiStyle.MutedInk);

            _pageTitle = UiStyle.CreateText("PageTitle", inner, UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            // The moments in a view that scrolls once an age has more than the screen holds, so the card never runs
            // off the screen and its buttons stay in reach (DougPC check of PR 88: a full age ran 265 px under the
            // bottom at 1920x1080, every button with it).
            _body = UiScroll.Create(inner, false, 0f, UiStyle.Spacing * 2f);
            _body.name = "Body";
            GameObject view = _body.parent.gameObject;
            view.name = "BodyView";
            _bodySize = view.GetComponent<LayoutElement>();
            _bodySize.flexibleHeight = 0f;
            _bodySize.minHeight = _bodySize.preferredHeight = BodyMinHeight;
            _bodyScroll = view.GetComponent<ScrollRect>();

            RectTransform nav = UiModal.Actions(inner);
            ((HorizontalLayoutGroup)nav.GetComponent<HorizontalLayoutGroup>()).childAlignment = TextAnchor.MiddleLeft;
            _back = UiModal.GlyphButton(nav, "Previous", Strings.Get("recap.back"), 30f, Lever.RecapStep, () => Step(-1), Strings.Get("recap.backTip"));
            _count = UiStyle.CreateText("Count", nav, UiStyle.SmallSize, UiStyle.MutedInk);
            _count.alignment = TextAlignmentOptions.Center;
            UiStyle.Size(_count.gameObject, 64f, -1f);
            _next = UiModal.GlyphButton(nav, "Expand", Strings.Get("recap.next"), 30f, Lever.RecapStep, () => Step(1), Strings.Get("recap.nextTip"));
            RectTransform gap = UiStyle.CreateRect("Gap", nav);
            gap.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _close = UiModal.TextButton(nav, Strings.Get("recap.keepWatching"), 124f, false, Lever.CloseRecap, Close, Strings.Get("recap.keepWatchingTip"));
            _closeLabel = _close.GetComponentInChildren<TextMeshProUGUI>();
            _load = UiModal.TextButton(nav, Strings.Get("recap.loadSave"), 110f, false, Lever.ShowGameMenu, LoadSave, Strings.Get("recap.loadSaveTip"));
            UiModal.TextButton(nav, Strings.Get("recap.exitToTitle"), 116f, true, Lever.ExitToTitle, ExitToTitle);
        }

        private void Update()
        {
            if (!Open) return;
            // Refit when the window or the text size changes, and for the frames after a page is drawn, while the
            // text-size setting is still bringing its new labels to size (it runs in LateUpdate).
            float screen = ((RectTransform)_card.transform).rect.height;
            if (_fitFrames > 0 || !Mathf.Approximately(screen, _fitScreen) || !Mathf.Approximately(UiStyle.TextScale, _fitScale))
            {
                if (_fitFrames > 0) _fitFrames--;
                Fit();
            }
            if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
        }

        /// <summary>Opens the recap on its first page and pauses. False (and nothing shown) when there is no recap.</summary>
        public bool Show(RunRecap recap)
        {
            if (recap == null || _card == null) return false;
            _recap = recap;
            _page = 0;
            bool loss = recap.IsLoss;
            _headline.text = recap.Headline;
            _loss.gameObject.SetActive(loss);
            _span.text = string.IsNullOrEmpty(recap.TownName)
                ? Strings.Format("recap.townSpanNoName", recap.FoundedDay, recap.EndDay)
                : Strings.Format("recap.townSpan", recap.TownName, recap.FoundedDay, recap.EndDay);
            SetIcon(_mark, loss ? "Death" : recap.Ending == RecapEnding.GreatWork ? "GreatWork" : "End", loss ? UiStyle.RefusalInk : UiStyle.Ink);
            // A lost town can be watched or reloaded; a finished story goes on in the same world.
            _closeLabel.text = Strings.Get(loss ? "recap.keepWatching" : "recap.keepPlaying");
            UiTip.Set(_close, Strings.Get(loss ? "recap.keepWatchingTip" : "recap.keepPlayingTip"));
            _load.gameObject.SetActive(loss);
            RenderPage();
            _card.SetActive(true);
            _fitRoom = _fitContent = -1f;
            Fit(); // laid out now it is active (a layout under an inactive card computes nothing)
            UiCues.Play(Audio.UiCue.Open);
            if (_time != null) _time.Pause(PauseForStory);
            return true;
        }

        /// <summary>Moves <paramref name="by"/> pages, kept in range.</summary>
        public void Step(int by)
        {
            if (_recap == null) return;
            int next = RecapPages.Step(_page, by, PageCount);
            if (next == _page) return;
            _page = next;
            RenderPage();
        }

        /// <summary>Closes the recap; the clock runs on (also Escape).</summary>
        public void Close()
        {
            if (_card == null || !_card.activeSelf) return;
            _card.SetActive(false);
            if (_time != null) _time.ResumeFrom(PauseForStory);
        }

        private void LoadSave()
        {
            Close();
            _loadSave?.Invoke();
        }

        private void ExitToTitle()
        {
            Close();
            _exitToTitle?.Invoke();
        }

        private void RenderPage()
        {
            Clear(_body);
            int chapters = _recap.Chapters.Count;
            int people = _recap.People.Count;
            int count = PageCount;
            _count.text = Strings.Format("recap.pageCount", _page + 1, count);
            _back.interactable = _page > 0;
            _next.interactable = _page < count - 1;
            switch (RecapPages.Kind(_page, chapters, people))
            {
                case RecapPageKind.Overview: RenderOverview(); break;
                case RecapPageKind.Chapter: RenderChapter(_recap.Chapters[Mathf.Clamp(RecapPages.Chapter(_page), 0, chapters - 1)], chapters); break;
                case RecapPageKind.People: RenderPeople(); break;
            }
            _fitRoom = _fitContent = -1f;
            _fitFrames = 3;
            Fit();
            if (_bodyScroll != null) _bodyScroll.verticalNormalizedPosition = 1f; // each page starts at its top
        }

        /// <summary>
        /// Sizes the page's body to its moments, capped to what the screen leaves under the head and over the buttons
        /// (<see cref="BodyHeight"/>). Runs on every page and each frame the card is up, so a text-size or window change
        /// refits it; does nothing while neither the room nor the moments' height has moved. Public so an EditMode test,
        /// where <c>Update</c> does not run, can step it.
        /// </summary>
        public void Fit()
        {
            if (_card == null || _bodySize == null) return;
            var root = (RectTransform)_card.transform;
            var card = (RectTransform)root.Find("Card");
            LayoutRebuilder.ForceRebuildLayoutImmediate(card != null ? card : root);
            float content = LayoutUtility.GetPreferredHeight(_body);
            float screen = root.rect.height;
            _fitScreen = screen;
            _fitScale = UiStyle.TextScale;
            // Everything on the card but the body: its height with the body taken out.
            float rest = card != null ? LayoutUtility.GetPreferredHeight(card) - _bodySize.preferredHeight : 0f;
            float room = screen > 0f ? screen - 2f * ScreenMargin - rest : -1f;
            if (Mathf.Approximately(room, _fitRoom) && Mathf.Approximately(content, _fitContent)) return;
            _fitRoom = room;
            _fitContent = content;
            float height = BodyHeight(content, room);
            _bodySize.minHeight = _bodySize.preferredHeight = height;
            LayoutRebuilder.ForceRebuildLayoutImmediate(card != null ? card : root);
        }

        private void RenderOverview()
        {
            _pageTitle.text = Strings.Get("recap.pageOverview");
            TextMeshProUGUI closing = Text(_body, "Closing", UiStyle.BodySize, UiStyle.Ink);
            closing.text = _recap.ClosingLine;
            if (_recap.IsLoss && _recap.Cause != RecapCause.Unknown)
            {
                RectTransform row = Row(_body, "Cause");
                Image icon = Icon(row, "Icon", IconSize);
                SetIcon(icon, "died", UiStyle.RefusalInk);
                TextMeshProUGUI cause = Text(row, "Text", UiStyle.SmallSize, UiStyle.RefusalInk);
                cause.text = Strings.Format("recap.cause", Strings.Get("recap.cause." + _recap.Cause));
            }

            // The totals: two rows of four, each an icon and a number, the core's label on hover.
            IReadOnlyList<RecapStat> stats = _recap.Totals.Stats;
            RectTransform line = null;
            for (int i = 0; i < stats.Count; i++)
            {
                if (i % 4 == 0)
                {
                    line = Row(_body, "Totals");
                    line.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
                }
                RectTransform cell = Row(line, stats[i].Key);
                Image icon = Icon(cell, "Icon", IconSize);
                SetIcon(icon, StatIcon(stats[i].Key), UiStyle.Ink);
                TextMeshProUGUI value = Text(cell, "Value", UiStyle.TitleSize, UiStyle.Ink, FontStyles.Bold);
                value.text = Strings.Number(stats[i].Value);
                value.textWrappingMode = TextWrappingModes.NoWrap;
                // The hover needs something that takes the pointer: the cell's own transparent fill.
                UiStyle.AddFill(cell.gameObject, new Color(0f, 0f, 0f, 0f)).raycastTarget = true;
                UiTip.Set(cell, stats[i].Label);
            }
        }

        private void RenderChapter(RecapChapter chapter, int chapters)
        {
            _pageTitle.text = Strings.Format("recap.pageAge", chapter.Index + 1, chapters, chapter.Label);
            TextMeshProUGUI days = Text(_body, "Days", UiStyle.SmallSize, UiStyle.MutedInk);
            days.text = Strings.Format("recap.ageDays", chapter.StartDay, chapter.EndDay);
            if (chapter.Highlights.Count == 0)
            {
                Text(_body, "Quiet", UiStyle.BodySize, UiStyle.MutedInk).text = Strings.Get("recap.quietAge");
                return;
            }
            for (int i = 0; i < chapter.Highlights.Count; i++)
            {
                RecapHighlight h = chapter.Highlights[i];
                Moment(_body, KindIcon(h.Kind), h.Kind == RecapHighlightKind.GreatLoss || h.Kind == RecapHighlightKind.Death,
                    h.Title, Strings.Format("recap.day", h.Day), h.Line, Where(h.Person, h.Place));
            }
        }

        private void RenderPeople()
        {
            _pageTitle.text = Strings.Get("recap.pagePeople");
            if (_recap.People.Count == 0)
            {
                Text(_body, "None", UiStyle.BodySize, UiStyle.MutedInk).text = Strings.Get("recap.noPeople");
                return;
            }
            for (int i = 0; i < _recap.People.Count; i++)
            {
                RecapPerson p = _recap.People[i];
                Moment(_body, p.Role == RecapRole.Founder ? "Founding" : "Renown", false, p.Name,
                    Strings.Get("recap.role." + p.Role), p.Line, null);
            }
        }

        // Who and where, for the hover on a moment; null when the line has neither.
        private static string Where(string person, string place)
        {
            bool who = !string.IsNullOrEmpty(person), at = !string.IsNullOrEmpty(place);
            if (!who && !at) return null;
            if (who && at) return Strings.Format("recap.with", person) + "\n" + Strings.Format("recap.at", place);
            return who ? Strings.Format("recap.with", person) : Strings.Format("recap.at", place);
        }

        // One moment: its mark, a bold title with a muted note after it, and the line under them.
        private static void Moment(Transform parent, string icon, bool bad, string title, string note, string line, string tip)
        {
            RectTransform row = Row(parent, "Moment");
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;
            Image mark = Icon(row, "Icon", IconSize);
            SetIcon(mark, icon, bad ? UiStyle.RefusalInk : UiStyle.Ink);
            RectTransform words = UiStyle.CreateRect("Words", row);
            UiStyle.AddVerticalStack(words.gameObject, 0f, 0f);
            words.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            TextMeshProUGUI head = Text(words, "Title", UiStyle.BodySize, UiStyle.Ink, FontStyles.Bold);
            // Rich text for the note's own colour and size only; the words are the core's, inside noparse
            // (DougPC check of PR 88: with rich text off the tags showed, "First divorce  <color=#6B5538>...").
            head.richText = true;
            head.text = TitleText(title, note, UiStyle.MutedInk);
            if (!string.IsNullOrEmpty(line)) Text(words, "Line", UiStyle.SmallSize, UiStyle.MutedInk).text = line;
            if (!string.IsNullOrEmpty(tip))
            {
                UiStyle.AddFill(row.gameObject, new Color(0f, 0f, 0f, 0f)).raycastTarget = true;
                UiTip.Set(row, tip);
            }
        }

        private static RectTransform Row(Transform parent, string name)
        {
            RectTransform row = UiStyle.CreateRect(name, parent);
            HorizontalLayoutGroup run = UiStyle.AddHorizontalRun(row.gameObject, 0f, UiStyle.Spacing * 2f);
            run.childAlignment = TextAnchor.MiddleLeft;
            run.childForceExpandWidth = false;
            run.childForceExpandHeight = false;
            return row;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, int size, Color ink, FontStyles style = FontStyles.Normal)
        {
            TextMeshProUGUI text = UiStyle.CreateText(name, parent, size, ink, style);
            text.textWrappingMode = TextWrappingModes.Normal;
            return text;
        }

        private static Image Icon(Transform parent, string name, float size)
        {
            RectTransform rect = UiStyle.CreateRect(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            UiStyle.Size(rect.gameObject, size, size);
            return image;
        }

        // The glyph for handle, tinted; an empty slot (kept for alignment) where the art is missing.
        private static void SetIcon(Image image, string handle, Color ink)
        {
            Sprite sprite = UiArt.Icon(UiArt.Recap, handle);
            image.sprite = sprite;
            image.color = sprite != null ? ink : new Color(0f, 0f, 0f, 0f);
        }

        private static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                GameObject child = parent.GetChild(i).gameObject;
                child.transform.SetParent(null, false);
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }
    }
}
