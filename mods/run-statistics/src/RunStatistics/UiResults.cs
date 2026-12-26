using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static RunStatistics.Ui;

namespace RunStatistics
{
    // This panel has no IGameResultStatItem. The game continues to calculate
    // and display the score from its own list, including on Next/PrevPlayer.
    internal sealed class UiResults
    {
        private static readonly AccessTools.FieldRef<UI_InGame_ResultView, int> PlayerIndex =
            AccessTools.FieldRefAccess<UI_InGame_ResultView, int>("_playerIndex");

        private const float Height = 111;
        private const float Gap = 12;
        private const float SummaryScale = 1.55f;
        private readonly Action<StatsTab> _open;
        private readonly UiValue[] _values = new UiValue[3];
        private readonly Vector3[] _corners = new Vector3[4];
        private RectTransform _scroll;
        private VerticalLayoutGroup _list;
        private float _spacing;
        private RectTransform _summary;
        private RectTransform _button;
        private TextMeshProUGUI _note;
        private float _bottom;
        private float _width;
        private int _lastIndex = -1;
        private float _nextUpdate;

        internal readonly UI_InGame_ResultView View;
        internal string SelectedGuid { get; private set; }

        internal UiResults(UI_InGame_ResultView view, Action<StatsTab> open)
        {
            View = view;
            _open = open;
        }

        internal void Attach()
        {
            var ready = (RectTransform)View.readyToggle.transform;
            _button = Create("RunStatisticsResultLauncher", ready.parent);
            _button.sizeDelta = ready.rect.size;
            _button.anchorMin = _button.anchorMax = ready.anchorMin;
            _button.pivot = Vector2.right;
            UiResultButton.Attach(_button, ready, () => _open(StatsTab.Overview));
            AlignLauncher();

            // The first game stat is elapsed time on the left. Only reserve space
            // below the scrollable score list that contains the world/location rows.
            foreach (var stat in View.GetComponentsInChildren<UI_InGame_Result_GameStatsItem>(true))
            {
                if (stat.key != nameof(DewGameResult.visitedWorlds) && stat.key != nameof(DewGameResult.visitedLocations))
                    continue;
                var scroll = stat.GetComponentInParent<ScrollRect>(true);
                if (scroll == null || scroll.content == null || !stat.transform.IsChildOf(scroll.content))
                    continue;

                _scroll = (RectTransform)scroll.transform;
                _bottom = _scroll.offsetMin.y;
                _scroll.offsetMin += Vector2.up * (Height * SummaryScale + Gap);
                _list = scroll.content.GetComponent<VerticalLayoutGroup>();
                if (_list != null)
                {
                    _spacing = _list.spacing;
                    // Recover the extra height from the 14 gaps, keeping all
                    // fifteen stock rows and their fonts at their native size.
                    int gaps = Mathf.Max(1, scroll.content.childCount - 1);
                    _list.spacing = Mathf.Max(0, _spacing - Height * (SummaryScale - 1) / gaps);
                }
                break;
            }
        }

        private void AlignLauncher()
        {
            // Continue has a 1.5 local scale in both result scenes. Its unscaled
            // rect is too small to use as the distance between the buttons.
            var ready = (RectTransform)View.readyToggle.transform;
            ready.GetWorldCorners(_corners);
            var lowerLeft = ready.parent.InverseTransformPoint(_corners[0]);
            var upperRight = ready.parent.InverseTransformPoint(_corners[2]);
            var size = upperRight - lowerLeft;
            _button.localScale = new Vector3(size.x / _button.rect.width, size.y / _button.rect.height, 1);
            _button.localPosition = lowerLeft + Vector3.left * (22 * _button.localScale.x);
        }

        internal void Detach()
        {
            if (_list != null)
                _list.spacing = _spacing;
            if (_scroll != null)
                _scroll.offsetMin = new Vector2(_scroll.offsetMin.x, _bottom);
            Remove(_button);
            Remove(_summary);
        }

        internal void Refresh()
        {
            AlignLauncher();
            int index = PlayerIndex(View);
            var result = View.current;
            if (result == null || index < 0 || index >= result.players.Count)
                return;
            SelectedGuid = result.players[index].playerGuid;
            if (_scroll == null || _scroll.rect.width < 1)
                return;

            // A guest may receive the shield snapshot just after the vanilla results.
            float width = _scroll.rect.width / SummaryScale;
            bool resize = _summary == null || Mathf.Abs(width - _width) > .5f;
            if (!resize && index == _lastIndex && Time.unscaledTime < _nextUpdate)
                return;
            _lastIndex = index;
            _nextUpdate = Time.unscaledTime + .5f;
            var players = StatsReader.Capture();
            int selected = Array.FindIndex(players, p => p.Guid == SelectedGuid);
            var row = selected >= 0 ? players[selected] : StatsProjection.Read(result.players[index]);
            var table = StatsTable.Build(new[] { row }, StatsTab.Shields, Language);
            if (resize)
                Build(width, table.Sections[0].Rows);

            _note.text = table.FinalNote ?? "";
            for (int i = 0; i < _values.Length; i++)
                _values[i].Show(table.Sections[0].Rows[i].Cells[0]);
        }

        private void Build(float width, StatsRow[] rows)
        {
            Remove(_summary);
            _width = width;
            _summary = Box(_scroll.parent, 0, 0, width, Height, Rgb(0x14283d), "RunStatisticsSummary");
            _summary.anchorMin = _summary.anchorMax = _summary.pivot = Vector2.zero;
            _summary.localScale = new Vector3(SummaryScale, SummaryScale, 1);
            _summary.anchoredPosition = new Vector2(_scroll.offsetMin.x, _bottom);
            var header = Box(_summary, 0, 0, width, 38, Rgb(0x1b2a3e));
            Box(_summary, 0, 0, width, 1, Rgb(0x4b6580));
            Box(_summary, 0, Height - 1, width, 1, Rgb(0x4b6580));
            Icon(header, Symbol.Shield, 13, 7, 24, 24, Cyan);
            float titleWidth = Mathf.Min(146, width * .22f);
            Label(header, 46, 0, titleWidth, 38, T("Shields"), 22, Cyan);
            float area = Mathf.Min(262, width * .4f);
            float end = width - area;
            _note = Label(header, 51 + titleWidth, 0, end - 56 - titleWidth, 38, "", 17, Gold,
                TextAlignmentOptions.Center, wrap: true);
            var details = Create("RunStatisticsDetails", header);
            Place(details, end, 0, area, 38);
            Label(details, 0, 0, area - 39, 38, T("Details"), 20, Rgb(0xb5d7ee), TextAlignmentOptions.Right);
            Icon(details, Symbol.Chevron, area - 30, 10, 18, 18, Ice);

            float column = width / _values.Length;
            for (int i = 0; i < _values.Length; i++)
            {
                float x = column * i;
                if (i > 0)
                    Box(_summary, x, 46, 1, 55, Rgb(0x384e65));
                Label(_summary, x + 5, 41, column - 10, 31, rows[i].Label, 21, Ice, TextAlignmentOptions.Center);
                _values[i] = new UiValue(_summary, x, 70, column, 34, 25);
            }

            // Keep the header and values under a single tint and hit target.
            var highlight = Create("Highlight", _summary);
            Fill(highlight);
            var tint = Paint(highlight, Color.white);
            tint.canvasRenderer.SetColor(Color.clear);
            var button = AddButton(_summary, () => _open(StatsTab.Shields));
            button.targetGraphic = tint;
            var colors = button.colors;
            colors.normalColor = colors.disabledColor = Color.clear;
            colors.highlightedColor = colors.selectedColor = Rgb(0x89cbff, 27);
            colors.pressedColor = Rgb(0x000000, 45);
            colors.fadeDuration = .08f;
            button.colors = colors;
            _summary.gameObject.AddComponent<UiEntryFocus>();
        }
    }
}
