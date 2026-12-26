using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static RunStatistics.Ui;

namespace RunStatistics
{
    // Continue owns a UI_Toggle and game callbacks. Borrow only its artwork
    // and typography, keeping our button, focus and click entirely separate.
    internal sealed class UiResultButton : Button
    {
        private Image _hover;
        private Image _press;
        private Image _outline;

        internal static void Attach(RectTransform root, RectTransform ready, Action open)
        {
            root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var source = ready.GetComponent<Image>();
            var background = Paint(root, source.color, true);
            background.sprite = source.sprite;
            background.material = source.material;
            background.type = source.type;
            background.fillCenter = source.fillCenter;
            background.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;

            var text = ready.GetComponentInChildren<TextMeshProUGUI>(true);
            var label = Label(root, 0, 0, root.rect.width, root.rect.height, T("Launcher"),
                text.enableAutoSizing ? text.fontSizeMax : text.fontSize, text.color, text.alignment);
            label.font = text.font;
            label.fontSharedMaterial = text.fontSharedMaterial;
            label.enableAutoSizing = text.enableAutoSizing;
            label.fontSizeMin = text.fontSizeMin;
            label.fontWeight = text.fontWeight;
            label.fontStyle = text.fontStyle;
            label.characterSpacing = text.characterSpacing;
            label.margin = text.margin;
            label.rectTransform.pivot = text.rectTransform.pivot;
            Fill(label.rectTransform);

            var button = root.gameObject.AddComponent<UiResultButton>();
            button.targetGraphic = background;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.colors = ready.GetComponent<Button>().colors;
            button.onClick.AddListener(() => open());
            button._hover = CopyLayer(ready, root, "Hover Overlay");
            button._press = CopyLayer(ready, root, "Press Overlay");
            button._outline = CopyLayer(ready, root, "New Outline");
            button.DoStateTransition(button.currentSelectionState, true);
            root.gameObject.AddComponent<UiEntryFocus>();
        }

        private static Image CopyLayer(Transform ready, Transform parent, string name)
        {
            var layer = ready.Find(name);
            if (layer == null || !layer.TryGetComponent<Image>(out var source))
                return null;
            var image = Instantiate(source, parent, false);
            image.name = name;
            image.raycastTarget = false;
            return image;
        }

        // Match the instant overlay transitions in both result scenes.
        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            if (_hover != null)
                _hover.canvasRenderer.SetAlpha(state is SelectionState.Normal or SelectionState.Disabled ? 0 : 1);
            if (_press != null)
                _press.canvasRenderer.SetAlpha(state == SelectionState.Pressed ? 1 : 0);
            if (_outline != null)
                _outline.canvasRenderer.SetColor(state switch
                {
                    SelectionState.Highlighted => Color.white,
                    SelectionState.Pressed => Rgb(0xa6a6a6),
                    SelectionState.Selected => Rgb(0xf5f5f5),
                    _ => Color.black
                });
        }
    }
}
