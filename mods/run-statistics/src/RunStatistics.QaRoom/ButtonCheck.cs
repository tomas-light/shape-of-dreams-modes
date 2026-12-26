using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RunStatistics.QaRoom
{
    public sealed partial class TestRoomMod
    {
        private static PointerEventData Hit(GameObject target, Vector2 point)
        {
            var hits = new List<RaycastResult>();
            Dew.RaycastAllUIElementsBelowScreenPoint(point, hits);
            if (hits.Count == 0 || ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) != target ||
                !target.GetComponent<Button>().IsInteractable())
                throw new InvalidOperationException($"{target.name} unavailable at {point}, hit {(hits.Count == 0 ? "nothing" : hits[0].gameObject.name)}.");
            Log($"{target.name} reachable at {point} via {hits[0].gameObject.name}.");
            return new PointerEventData(EventSystem.current)
            {
                position = point, pointerCurrentRaycast = hits[0], button = PointerEventData.InputButton.Left
            };
        }

        private static bool ClickAtCenter(string name)
        {
            var target = GameObject.Find(name);
            return ExecuteEvents.Execute(target, Hit(target, ScreenBounds((RectTransform)target.transform).center),
                ExecuteEvents.pointerClickHandler);
        }

        private static float VisibleAlpha(Graphic graphic) =>
            graphic == null || !graphic.isActiveAndEnabled || graphic.canvasRenderer.cull ? 0 :
            graphic.color.a * graphic.canvasRenderer.GetColor().a * graphic.canvasRenderer.GetInheritedAlpha();

        private void CheckLauncher(bool open)
        {
            try
            {
                var stats = UI_InGame_HeroDetailWindow.softInstance;
                var target = GameObject.Find("RunStatisticsLauncher");
                if (!stats.isShown || target == null)
                    throw new InvalidOperationException($"Missing pinned HUD or launcher, open={open}.");
                var rect = (RectTransform)target.transform;
                var bounds = ScreenBounds(rect);
                var stars = stats.transform.Find("Constellations");
                bool paired = Array.Exists(AppDomain.CurrentDomain.GetAssemblies(),
                    assembly => assembly.GetType("ConstellationViewer.ConstellationViewerMod") != null);
                if (paired != (stars != null && stars.gameObject.activeInHierarchy) ||
                    paired && VisibleAlpha(stars.GetComponent<Button>().targetGraphic) <= 0)
                    throw new InvalidOperationException($"Unexpected Constellations visibility, loaded={paired}, open={open}.");
                if (open && bounds.Overlaps(ScreenBounds((RectTransform)GameObject.Find("RunStatisticsPanel").transform)))
                    throw new InvalidOperationException("Statistics panel covers the HUD launcher.");
                var button = target.GetComponent<Button>();
                var label = target.GetComponentInChildren<TextMeshProUGUI>();
                if (rect.parent != stats.transform || rect.anchorMin != Vector2.one || rect.anchorMax != Vector2.one ||
                    rect.pivot != Vector2.up || rect.sizeDelta != new Vector2(154, 36) ||
                    rect.anchoredPosition.x != 8 || (!paired && rect.anchoredPosition.y != 0) ||
                    VisibleAlpha(button.targetGraphic) <= 0 || VisibleAlpha(label) <= 0 ||
                    string.IsNullOrWhiteSpace(label.GetParsedText()) || !Array.Exists(label.textInfo.meshInfo, mesh => mesh.vertexCount > 0) ||
                    button.colors.normalColor != (Color)new Color32(41, 44, 66, 255) ||
                    button.colors.highlightedColor != (Color)new Color32(62, 64, 100, 255) ||
                    button.colors.pressedColor != (Color)new Color32(24, 26, 42, 255) ||
                    !label.enableAutoSizing || label.fontSizeMin != 14 || label.fontSizeMax != 18 ||
                    label.alignment != TextAlignmentOptions.Center || label.color != Color.white)
                    throw new InvalidOperationException($"Invalid launcher layout or style, position={rect.anchoredPosition}.");
                if (paired && (bounds.Overlaps(ScreenBounds((RectTransform)stars)) ||
                    !button.colors.Equals(stars.GetComponent<Button>().colors) ||
                    label.font != stars.GetComponentInChildren<TextMeshProUGUI>().font))
                    throw new InvalidOperationException("Launcher overlaps or differs from Constellations.");
                Log($"Launcher visible with pinned HUD, open={open}, Constellations={paired}.");
            }
            catch (Exception error)
            {
                _layoutFailed = true;
                Log("HUD launcher failed: " + error);
            }
        }

        private static void Hover(GameObject target, PointerEventData pointer, bool entered)
        {
            pointer.pointerEnter = entered ? target : null;
            if (entered)
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerEnterHandler);
            else
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerExitHandler);
        }

        private IEnumerator CheckSummaryHover()
        {
            var summary = GameObject.Find("RunStatisticsSummary");
            var bounds = ScreenBounds((RectTransform)summary.transform);
            var arrow = summary.GetComponentsInChildren<RawImage>();
            var chevron = Array.Find(arrow, icon => icon.name == "Chevron");
            var pointer = Hit(summary, ScreenBounds(chevron.rectTransform).center);
            var highlight = summary.GetComponent<Button>().targetGraphic;
            Hover(summary, pointer, false);
            yield return Snapshot("result");
            var normal = highlight.canvasRenderer.GetColor();
            Hover(summary, pointer, true);
            yield return Snapshot("result-hover");
            var hovered = highlight.canvasRenderer.GetColor();
            Hover(summary, pointer, false);
            yield return new WaitForSecondsRealtime(0.25f);
            var restored = highlight.canvasRenderer.GetColor();
            Log($"Summary highlight normal={normal}, hover={hovered}, exit={restored}.");
            var area = ScreenBounds(highlight.rectTransform);
            if ((area.min - bounds.min).magnitude > 1 || (area.max - bounds.max).magnitude > 1 ||
                highlight.transform.parent != summary.transform || highlight.transform.GetSiblingIndex() != summary.transform.childCount - 1 ||
                hovered.a <= normal.a || restored != normal || highlight.color.a <= 0)
            {
                _layoutFailed = true;
                Log("Summary needs one reversible highlight over header, arrow and values.");
            }
        }

        private IEnumerator CheckSummaryClick(bool header)
        {
            var summary = GameObject.Find("RunStatisticsSummary");
            var bounds = ScreenBounds((RectTransform)summary.transform);
            var point = Rect.NormalizedToPoint(bounds, header ? new Vector2(.15f, .83f) : new Vector2(.5f, .18f));
            yield return OpenTab(header ? "SummaryHeader" : "SummaryValues", "Shields",
                () => ExecuteEvents.Execute(summary, Hit(summary, point), ExecuteEvents.pointerClickHandler));
            Click("Close");
            yield return Wait("close-summary", () => GameObject.Find("RunStatisticsPanel") == null);
        }

        private void CheckResultButtons()
        {
            try
            {
                var launcher = GameObject.Find("RunStatisticsResultLauncher");
                var ready = launcher.GetComponentInParent<UI_InGame_ResultView>().readyToggle;
                var bounds = ScreenBounds((RectTransform)launcher.transform);
                var other = ScreenBounds((RectTransform)ready.transform);
                if (bounds.Overlaps(other) || (bounds.size - other.size).magnitude > 1 ||
                    Mathf.Abs(bounds.center.y - other.center.y) > 1)
                    throw new InvalidOperationException("Result button size or position differs from Continue.");
                Hit(ready.gameObject, other.center);
                Hit(launcher, bounds.center);
                var image = launcher.GetComponent<Image>();
                var template = ready.GetComponent<Image>();
                if (image.sprite != template.sprite || image.type != template.type || image.color != template.color ||
                    !launcher.GetComponent<Button>().colors.Equals(ready.GetComponent<Button>().colors))
                    throw new InvalidOperationException("Statistics background or button colors differ from Continue.");
                var label = launcher.GetComponentInChildren<TextMeshProUGUI>();
                var reference = ready.GetComponentInChildren<TextMeshProUGUI>();
                if (label.font != reference.font || label.color != reference.color || label.alignment != reference.alignment)
                    throw new InvalidOperationException("Statistics label style differs from Continue.");
                Log($"Result buttons match, sprite={image.sprite?.name}, font={label.font.name}.");
            }
            catch (Exception error)
            {
                _layoutFailed = true;
                Log("Result buttons failed: " + error);
            }
        }

        private IEnumerator OpenResultOverview()
        {
            var launcher = GameObject.Find("RunStatisticsResultLauncher");
            var view = launcher.GetComponentInParent<UI_InGame_ResultView>();
            var ready = view.readyToggle;
            bool before = ready.isChecked;
            bool clicked = false;
            void OnContinue() => clicked = true;
            ready.onClick.AddListener(OnContinue);
            try
            {
                var pointer = Hit(launcher, ScreenBounds((RectTransform)launcher.transform).center);
                var overlay = launcher.transform.Find("Hover Overlay")?.GetComponent<Graphic>();
                Hover(launcher, pointer, false);
                yield return null;
                float normal = VisibleAlpha(overlay);
                Hover(launcher, pointer, true);
                yield return Snapshot("result-launcher-hover");
                float hovered = VisibleAlpha(overlay);
                Hover(launcher, pointer, false);
                yield return null;
                float restored = VisibleAlpha(overlay);
                Log($"Statistics hover alpha normal={normal}, hover={hovered}, exit={restored}.");
                if (normal != 0 || hovered <= normal || restored != normal)
                {
                    _layoutFailed = true;
                    Log("Statistics button hover overlay did not appear and disappear.");
                }
                yield return OpenTab("ResultLauncher", "Overview", () => ClickAtCenter("RunStatisticsResultLauncher"));
                if (clicked || !view.isShowing || ready.isChecked != before)
                    throw new InvalidOperationException("Opening Statistics triggered Continue.");
                Log($"Continue untouched, isChecked={before}.");
            }
            finally
            {
                if (ready != null)
                    ready.onClick.RemoveListener(OnContinue);
            }
        }
    }
}
