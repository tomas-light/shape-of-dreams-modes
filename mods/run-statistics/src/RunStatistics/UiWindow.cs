using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static RunStatistics.Ui;

namespace RunStatistics
{
    internal sealed class UiWindow
    {
        private const int PageSize = 4;
        private const float TableHeight = 567;
        private static readonly float[] Widths = { 378, 378, 274, 258, 232 };
        private static readonly StatsTab[] Tabs = { StatsTab.Overview, StatsTab.Shields, StatsTab.Loot };

        private readonly List<UiValue> _values = new List<UiValue>();
        private readonly Action _close;
        private readonly bool _final;
        private readonly RectTransform _root;
        private RectTransform _panel;
        private TextMeshProUGUI _note;
        private PlayerStats[] _players;
        private StatsTab _tab;
        private string _language;
        private int _offset;

        internal UiWindow(RectTransform root, bool final, StatsTab tab, Action close)
        {
            _root = root;
            _final = final;
            _tab = tab;
            _close = close;
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = new Vector2(1920, 1080);
            root.gameObject.AddComponent<GraphicRaycaster>();
            var shade = Create("Backdrop", root);
            Fill(shade);
            Paint(shade, Rgb(0x030b19, 143));
            Click(shade, close);
        }

        internal void Switch(int direction) =>
            Select(Tabs[((int)_tab + direction + Tabs.Length) % Tabs.Length]);

        private void Select(StatsTab tab)
        {
            if (tab == _tab)
                return;

            _tab = tab;
            Refresh(_players, true);
        }

        internal void Page(int direction)
        {
            if (_players.Length <= PageSize)
                return;
            int pages = (_players.Length + PageSize - 1) / PageSize;
            _offset = ((_offset / PageSize + direction + pages) % pages) * PageSize;
            Refresh(_players, true);
        }

        internal void Focus(string guid, PlayerStats[] players)
        {
            int index = Array.FindIndex(players, player => player.Guid == guid);
            _offset = Mathf.Max(0, index) / PageSize * PageSize;
            Refresh(players, true);
        }

        internal void Refresh(PlayerStats[] players, bool rebuild = false)
        {
            if (_offset >= players.Length)
                _offset = 0;
            int count = Mathf.Min(players.Length - _offset, PageSize);
            rebuild |= _players == null || players.Length != _players.Length || _language != Language;
            for (int i = _offset; !rebuild && i < _offset + count; i++)
            {
                var old = _players[i];
                var next = players[i];
                rebuild = old.Guid != next.Guid || old.Name != next.Name || old.Hero != next.Hero || old.Level != next.Level;
            }
            _players = players;
            _language = Language;

            // Build across the whole party even on the last page of a long run.
            var table = StatsTable.Build(players, _tab, _language);
            if (rebuild)
                Build(table, count);

            _note.text = count == 0 ? T("Empty") : table.Note;
            int index = 0;
            foreach (var section in table.Sections)
                foreach (var row in section.Rows)
                    for (int i = _offset; i < _offset + count; i++)
                        _values[index++].Show(row.Cells[i]);
        }

        private void Build(StatsTable table, int count)
        {
            Remove(_panel);
            _values.Clear();
            bool narrow = count < 3;
            float column = Widths[count];
            float left = count <= 1 ? 390 : 352;
            float width = left + column * Mathf.Max(1, count) + 62;
            float header = narrow ? 131 : 93;
            float foot = narrow ? 78 : 66;
            float height = header + 96 + TableHeight + foot + 8;
            _panel = Create("RunStatisticsPanel", _root);
            _panel.sizeDelta = new Vector2(width, height);
            Paint(_panel, Rgb(0x263548), true);
            Frame(width, height);
            Header(width, header, narrow);
            Footer(width, height - foot - 8, foot, narrow);

            var body = Create("Table", _panel);
            Place(body, 31, header, width - 62, 96 + TableHeight);
            if (count == 0)
            {
                Label(body, 0, 220, width - 62, 100, T("Empty"), 28, Ice, TextAlignmentOptions.Center);
                return;
            }

            Legend(body, left);
            var heroIcon = FindHeroIcon();
            for (int i = 0; i < count; i++)
                Player(body, _players[i + _offset], left + column * i, column, heroIcon);

            float sectionHeight = _tab == StatsTab.Shields ? 36.75f : 45;
            float rowHeight = _tab == StatsTab.Shields ? 35 : _tab == StatsTab.Loot ? 48 : 54;
            float y = 96;
            foreach (var section in table.Sections)
            {
                Section(body, section, width - 62, y, sectionHeight);
                y += sectionHeight;
                bool stripe = false;
                foreach (var data in section.Rows)
                {
                    var row = Box(body, 0, y, width - 62, rowHeight,
                        section.Key == "shield" && _tab == StatsTab.Shields ? Rgb(0x3b7898, 18) :
                        stripe ? Rgb(0x8ca5c8, 10) : Color.clear, "Row");
                    Box(row, 0, rowHeight - 1, width - 62, 1, Rgb(0x506687, 51));
                    Label(row, 51, 0, left - 63, rowHeight, data.Label, rowHeight < 40 ? 22 : 23, Ice);
                    for (int i = 0; i < count; i++)
                    {
                        float x = left + column * i;
                        Box(row, x, 0, 1, rowHeight, Rgb(0x6e8bb0, 37));
                        _values.Add(new UiValue(row, x, 0, column, rowHeight, rowHeight < 40 ? 22 : 24));
                    }
                    stripe = !stripe;
                    y += rowHeight;
                }
            }
        }

        private void Frame(float w, float h)
        {
            Icon(_panel, Symbol.Shadow, -w * .08f, -h * .08f, w * 1.16f, h * 1.19f, Color.white);
            Box(_panel, 0, 0, w, h, Rgb(0x263548));
            Box(_panel, 5, 5, w - 10, h - 10, Rgb(0x7189a4));
            Box(_panel, 6, 6, w - 12, h - 12, Rgb(0x111b29));
            Box(_panel, 10, 10, w - 20, h - 20, Rgb(0x233449));
            Icon(_panel, Symbol.Panel, 11, 11, w - 22, h - 22, Color.white);
            for (int i = 0; i < 4; i++)
            {
                bool right = i % 2 == 1, bottom = i >= 2;
                Icon(_panel, Symbol.Corner, right ? w - 57 : 0, bottom ? h - 57 : 0, 57, 57,
                    Rgb(0x91aac6), right, bottom);
            }
        }

        private void Header(float w, float h, bool narrow)
        {
            float center = narrow ? 45 : 51;
            Icon(_panel, Symbol.Glow, 17, center - 31, 62, 62, Rgb(0x9ad7ff, 60));
            Icon(_panel, Symbol.Title, 31, center - 17, 34, 34, Rgb(0xa6d3f4));
            Label(_panel, 80, center - 30, w - (narrow ? 184 : 718), 60,
                T(_final ? "FinalTitle" : "Title"), narrow ? 34 : 37, Snow, heading: true);
            var exit = Box(_panel, w - 82, center - 22, 43, 43, Rgb(0x26394e), "RunStatisticsClose");
            Icon(exit, Symbol.Cross, 10, 10, 23, 23, Ice);
            Click(exit, _close);
            Icon(_panel, Symbol.Stripe, 13, h - 1, w - 26, 1, Rgb(0x8aa4c7));

            float x = narrow ? 32 : w - 638;
            float y = narrow ? 76 : 22;
            float height = narrow ? 45 : 58;
            foreach (var tab in Tabs)
            {
                bool active = _tab == tab;
                float width = narrow ? (w - 64) / 3 : tab == StatsTab.Loot ? 222 : 156;
                var button = Box(_panel, x, y, width, height, Rgb(0x273b53, 60), "RunStatistics" + tab);
                if (tab != StatsTab.Overview)
                    Box(button, 0, 13, 1, height - 26, Rgb(0x7c9bb8, 128));
                if (active)
                {
                    Icon(button, Symbol.Glow, 0, 4, width, height, Rgb(0xffb439, 43));
                    Icon(button, Symbol.Stripe, 3, height - 1, width - 6, 2, Gold);
                    Icon(button, Symbol.Glow, width / 2 - 23, height - 15, 46, 30, Rgb(0xffba49, 103));
                    Icon(button, Symbol.Star, width / 2 - 9, height - 9, 18, 18, Gold);
                }
                Label(button, 6, 0, width - 12, height, T(tab.ToString()), narrow ? 24 : 25,
                    active ? Gold : Ice, TextAlignmentOptions.Center);
                Click(button, () => Select(tab));
                x += width;
            }
        }

        private void Footer(float w, float y, float h, bool narrow)
        {
            Icon(_panel, Symbol.Stripe, 13, y, w - 26, 1, Rgb(0x8aa4c7));
            Icon(_panel, Symbol.Info, 42, y + h / 2 - 11, 22, 22, Rgb(0x8fb2d0));
            _note = Label(_panel, 75, y + 4, w - (narrow ? 118 : 272), h - 8, "", 19, Muted, wrap: true);
            if (narrow)
                return;
            var close = Box(_panel, w - 178, y + h / 2 - 15, 44, 30, Rgb(0x627b95));
            Box(close, 1, 1, 42, 28, Rgb(0x233247));
            Label(close, 0, 0, 44, 30, "Esc", 17, Ice, TextAlignmentOptions.Center);
            Label(_panel, w - 125, y, 92, h, T("Close"), 19, Ice);
            Click(close, _close);
        }

        private void Legend(Transform body, float width)
        {
            bool solo = _players.Length == 1;
            bool paged = _players.Length > PageSize;
            float y = paged ? 5 : 27;
            Icon(body, solo ? Symbol.My : Symbol.Star, 18, y + 10, 22, 22, solo ? Ice : Gold);
            Label(body, 51, y, width - 65, 42, T(solo ? "Solo" : "Best"), 20, Muted);
            if (!paged)
                return;

            int page = _offset / PageSize + 1;
            int pages = (_players.Length + PageSize - 1) / PageSize;
            Label(body, 64, 47, 92, 36, $"{page} / {pages}", 20, Ice, TextAlignmentOptions.Center);
            foreach (int direction in new[] { -1, 1 })
            {
                bool previous = direction < 0;
                var arrow = Box(body, previous ? 20 : 158, 47, 42, 36, Rgb(0x26394e),
                    previous ? "RunStatisticsPrevious" : "RunStatisticsNext");
                Icon(arrow, Symbol.Chevron, 11, 8, 20, 20, Ice, previous);
                Click(arrow, () => Page(direction));
            }
        }

        private static UI_HeroIcon FindHeroIcon()
        {
            UI_HeroIcon resultIcon = null;
            foreach (var view in View.instances)
            {
                if (view == null)
                    continue;
                if (view is UI_InGame_ScoreboardView board && board.itemPrefab != null &&
                    board.itemPrefab.icon != null)
                    return board.itemPrefab.icon;
                if (view is UI_InGame_ResultView result)
                {
                    var name = result.GetComponentInChildren<UI_InGame_Result_PlayerName>(true);
                    if (name != null)
                        resultIcon = name.heroIcon;
                }
            }
            return resultIcon;
        }

        private static void HeroIcon(Transform body, UI_HeroIcon template, Hero hero, string type, float x)
        {
            if (template == null || template.icon == null)
            {
                // During scene transitions only the game's sprite may be available.
                var image = Box(body, x - 9, 9, 78, 78, hero.mainColor, "Hero").GetComponent<Image>();
                image.sprite = hero.icon;
                image.preserveAspect = true;
                return;
            }

            var icon = UnityEngine.Object.Instantiate(template, body, false);
            icon.name = "Hero";
            var rect = (RectTransform)icon.transform;
            Place(rect, x - 2, 16, 120, 120);
            rect.localScale = Vector3.one * (64f / 120);
            foreach (var graphic in icon.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
            icon.icon.preserveAspect = true;
            icon.gameObject.SetActive(true);
            // Setup uses Random.Range for the shader animation. Opening the table
            // must not advance Unity's shared random stream.
            var state = UnityEngine.Random.state;
            try { icon.Setup(type); }
            finally { UnityEngine.Random.state = state; }
        }

        private static void Player(Transform body, PlayerStats player, float x, float width, UI_HeroIcon template)
        {
            Hero hero = null;
            string localized = null;
            if (!string.IsNullOrEmpty(player.Hero))
            {
                DewLocalization.TryGetUIValue(player.Hero + "_Name", out localized);
                if (DewResources.database.typeNameToType.TryGetValue(player.Hero, out var type) &&
                    typeof(Hero).IsAssignableFrom(type))
                    hero = DewResources.GetByType(type) as Hero;
            }

            var tint = hero != null ? Color.Lerp(hero.mainColor, Color.white, .32f) : Ice;
            tint.a = 1;
            var glow = tint;
            glow.a = .16f;
            Icon(body, Symbol.Glow, x + 5, 20, width - 10, 110, glow);
            Icon(body, Symbol.Stripe, x + 10, 94, width - 20, 2, tint);
            float inset = width > 300 ? 38 : 12;
            float iconX = x + inset;
            bool hasIcon = hero != null && hero.icon != null;
            if (hasIcon)
                HeroIcon(body, template, hero, player.Hero, iconX);
            float textX = iconX + (hasIcon ? 71 : 0);
            float textWidth = x + width - textX - 9;
            string filtered = string.IsNullOrWhiteSpace(player.Name) ? null : DewSafety.FilterProfanityIfEnabled(player.Name);
            string name = string.IsNullOrWhiteSpace(filtered) ? "—" :
                filtered.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
            Label(body, textX, 15, textWidth, 36, name, 25, Snow);
            Label(body, textX, 49, textWidth, 30,
                StatsText.Hero(Language, localized ?? player.Hero, player.Level), 19, tint);
        }

        private void Section(Transform body, StatsSection section, float w, float y, float h)
        {
            Color tone = section.Key switch
            {
                "damage" => Rgb(0xffb280),
                "aid" => Rgb(0x87eabf),
                "shield" => Cyan,
                "coin" => Gold,
                "kills" => Rgb(0xffb28b),
                _ => Ice
            };
            var heading = Box(body, 0, y, w, h, Rgb(0x1b2a3e), "Section");
            var glow = tone;
            glow.a = .12f;
            Icon(heading, Symbol.Glow, -15, 0, w * .48f, h, glow);
            Box(heading, 0, 0, w, 1, Rgb(0x657e9b, 64));
            Box(heading, 0, 8, 2, h - 16, tone);
            if (Enum.TryParse<Symbol>(section.Key, true, out var symbol))
                Icon(heading, symbol, 15, h / 2 - 13, 26, 26, tone);
            var title = Label(heading, 51, 0, w * .55f, h, section.Title, h < 40 ? 23 : 24, tone);
            if (!string.IsNullOrEmpty(section.Extra))
            {
                float start = 64 + Mathf.Min(w * .55f, title.preferredWidth);
                Label(heading, start, 0, w - start - 15, h, section.Extra, 19, Ice);
            }
        }
    }
}
