using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EffectBreakdown
{
    internal sealed class TooltipScrollBody
    {
        private readonly RectTransform _frame;
        private readonly VerticalLayoutGroup _section;
        private readonly object[] _tooltipObjects;
        private readonly RectTransform[] _rows;
        private readonly int _firstRow;
        private readonly Canvas _canvas;
        private bool _needsLayout = true;

        private RectTransform _viewport;
        private LayoutElement _viewportSize;
        private Mask _mask;
        private RectTransform _content;
        private RectTransform _thumb;
        private TooltipPointerShield _pointerShield;
        private (RectTransform.Axis Axis, float Edge, bool AlignMin)? _sourceAlignment;

        internal UI_TooltipManager Manager { get; }
        private float ScrollRange => _viewport == null ? 0f : Mathf.Max(0f, _content.rect.height - _viewport.rect.height);
        internal bool CanScroll => ScrollRange > 0.1f;
        internal float ScrollOffset => _content != null ? _content.anchoredPosition.y : 0f;

        private TooltipScrollBody(UI_TooltipManager manager, VerticalLayoutGroup section, int firstRow, int lastRow)
        {
            Manager = manager;
            _frame = (RectTransform)manager.transform;
            _canvas = manager.GetComponentInParent<Canvas>()?.rootCanvas;
            _section = section;
            _tooltipObjects = manager.currentObjects.ToArray();
            _firstRow = firstRow;
            _rows = new RectTransform[lastRow - firstRow];
            for (int i = 0; i < _rows.Length; i++)
                _rows[i] = (RectTransform)section.transform.GetChild(firstRow + i);
        }

        internal bool MatchesContent(TooltipScrollBody previous)
        {
            if (_section != previous._section || _tooltipObjects.Length != previous._tooltipObjects.Length)
                return false;

            for (int i = 0; i < _tooltipObjects.Length; i++)
            {
                if (!Equals(_tooltipObjects[i], previous._tooltipObjects[i]))
                    return false;
            }
            return true;
        }

        internal static TooltipScrollBody Create(UI_TooltipManager manager, GameObject section, bool comparison)
        {
            var layout = section.GetComponent<VerticalLayoutGroup>();
            if (layout == null)
                return null;

            if (comparison)
            {
                int first = section.transform.childCount;
                int end = 0;
                foreach (var item in section.GetComponentsInChildren<UI_Tooltip_BaseObj>(true))
                {
                    if (!(item is UI_Tooltip_SkillDescription) && !(item is UI_Tooltip_GemDescription))
                        continue;

                    Transform row = item.transform;
                    while (row.parent != section.transform)
                        row = row.parent;
                    int index = row.GetSiblingIndex();
                    first = Mathf.Min(first, index);
                    end = Mathf.Max(end, index + 1);
                }
                return first < end ? new TooltipScrollBody(manager, layout, first, end) : null;
            }

            UI_Tooltip_BaseObj description = section.GetComponentInChildren<UI_Tooltip_SkillDescription>(true);
            if (description == null)
                description = section.GetComponentInChildren<UI_Tooltip_GemDescription>(true);

            var shrine = section.GetComponentInChildren<UI_Tooltip_EditSkillShrineTooltip>(true);
            var actions = section.GetComponentInChildren<UI_Tooltip_ObjEditSkillActions>(true);
            if (description == null || description.transform.parent != section.transform ||
                shrine == null || shrine.transform.parent != section.transform ||
                actions == null || actions.transform.parent != section.transform)
                return null;

            int firstRow = description.transform.GetSiblingIndex();
            int lastRow = Mathf.Min(shrine.transform.GetSiblingIndex(), actions.transform.GetSiblingIndex());
            return firstRow < lastRow ? new TooltipScrollBody(manager, layout, firstRow, lastRow) : null;
        }

        internal void InvalidateLayout() => _needsLayout = true;

        internal bool UpdateLayout(RectTransform source, bool preferAbove)
        {
            if (_needsLayout)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_frame);
                _needsLayout = false;
            }

            RectTransform safeZone = Manager.safeZone;
            float safeHeight = _frame.InverseTransformVector(safeZone.TransformVector(Vector3.up * safeZone.rect.height)).y;
            float frameHeight = LayoutUtility.GetPreferredHeight(_frame);
            if (safeHeight <= 1f || (_viewport == null && frameHeight <= safeHeight))
                return false;

            if (_viewport == null)
            {
                CreateViewport();
                frameHeight = LayoutUtility.GetPreferredHeight(_frame);
            }

            // The frame also contains the title, action hints and its own padding.
            float fixedHeight = Mathf.Max(0f, frameHeight - _viewportSize.preferredHeight);
            _sourceAlignment = null;
            if (source != null)
                safeHeight = FitAroundSource(source, safeZone, preferAbove, safeHeight, fixedHeight);
            float visibleHeight = Mathf.Min(LayoutUtility.GetPreferredHeight(_content),
                Mathf.Max(1f, safeHeight - fixedHeight));
            bool changed = SetViewportSize(visibleHeight);
            if (changed)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_frame);

            UpdateThumb();
            return changed;
        }

        private float FitAroundSource(RectTransform source, RectTransform safeZone, bool preferAbove,
            float safeHeight, float fixedHeight)
        {
            Vector3 sourceMin = source.TransformPoint(source.rect.min);
            Vector3 sourceMax = source.TransformPoint(source.rect.max);
            Vector3 safeMin = safeZone.TransformPoint(safeZone.rect.min);
            Vector3 safeMax = safeZone.TransformPoint(safeZone.rect.max);
            if (!preferAbove)
            {
                float width = _frame.TransformVector(Vector3.right * _frame.rect.width).x;
                float left = _frame.TransformPoint(_frame.rect.min).x;
                float clampedLeft = Mathf.Clamp(left, safeMin.x, Mathf.Max(safeMin.x, safeMax.x - width));
                if (clampedLeft >= sourceMax.x || clampedLeft + width <= sourceMin.x)
                    return safeHeight;

                float roomLeft = sourceMin.x - safeMin.x;
                float roomRight = safeMax.x - sourceMax.x;
                if (Mathf.Max(roomLeft, roomRight) >= width)
                {
                    _sourceAlignment = roomRight >= roomLeft
                        ? (RectTransform.Axis.Horizontal, sourceMax.x, true)
                        : (RectTransform.Axis.Horizontal, sourceMin.x, false);
                    return safeHeight;
                }
            }

            float roomAbove = _frame.InverseTransformVector(Vector3.up * (safeMax.y - sourceMax.y)).y;
            float roomBelow = _frame.InverseTransformVector(Vector3.up * (sourceMin.y - safeMin.y)).y;
            bool above = roomAbove >= roomBelow || (preferAbove && roomAbove > fixedHeight + 1f);
            float height = above ? roomAbove : roomBelow;
            if (height <= fixedHeight + 1f || height >= safeHeight)
                return safeHeight;

            _sourceAlignment = above
                ? (RectTransform.Axis.Vertical, sourceMax.y, true)
                : (RectTransform.Axis.Vertical, sourceMin.y, false);
            return height;
        }

        internal void AlignToSource()
        {
            if (!CanScroll || !_sourceAlignment.HasValue)
                return;

            var alignment = _sourceAlignment.Value;
            int axis = (int)alignment.Axis;
            Vector3 edge = _frame.TransformPoint(alignment.AlignMin ? _frame.rect.min : _frame.rect.max);
            Vector3 position = _frame.position;
            position[axis] += alignment.Edge - edge[axis];
            _frame.position = position;
        }

        private void CreateViewport()
        {
            _viewport = CreateRect("Effect Breakdown Scroll Area", _section.transform);
            _viewport.SetSiblingIndex(_firstRow);
            _viewportSize = _viewport.gameObject.AddComponent<LayoutElement>();

            _content = CreateRect("Description Content", _viewport);
            _content.anchorMin = Vector2.up;
            _content.anchorMax = Vector2.one;
            _content.pivot = new Vector2(0.5f, 1f);
            _content.sizeDelta = Vector2.zero;
            _content.anchoredPosition = Vector2.zero;

            var layout = _content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = _section.spacing;
            layout.childAlignment = _section.childAlignment;
            layout.childControlWidth = _section.childControlWidth;
            layout.childControlHeight = _section.childControlHeight;
            layout.childForceExpandWidth = _section.childForceExpandWidth;
            layout.childForceExpandHeight = _section.childForceExpandHeight;
            foreach (RectTransform row in _rows)
                row.SetParent(_content, false);

            // The game recreates TMP rows during refresh. A stencil clips their first
            // draw too, including sprite and fallback-font submeshes created mid-frame.
            _viewport.gameObject.AddComponent<Image>().raycastTarget = false;
            _mask = _viewport.gameObject.AddComponent<Mask>();
            _mask.showMaskGraphic = false;

            _content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = _viewport;
            scroll.content = _content;
            scroll.horizontal = false;
            scroll.inertia = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            _thumb = CreateRect("Scroll Position", _viewport);
            var image = _thumb.gameObject.AddComponent<Image>();
            image.color = new Color(0.68f, 0.77f, 0.9f, 0.7f);
            image.maskable = false; // The thumb sits in the margin outside the text area.
            image.raycastTarget = false;

            _pointerShield = _frame.gameObject.AddComponent<TooltipPointerShield>();
            _pointerShield.Body = this;

            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            SetViewportSize(LayoutUtility.GetPreferredHeight(_content));
            LayoutRebuilder.ForceRebuildLayoutImmediate(_frame);
        }

        private bool SetViewportSize(float height)
        {
            float minWidth = LayoutUtility.GetMinWidth(_content);
            float width = LayoutUtility.GetPreferredWidth(_content);
            if (Mathf.Approximately(_viewportSize.preferredHeight, height) &&
                Mathf.Approximately(_viewportSize.minWidth, minWidth) &&
                Mathf.Approximately(_viewportSize.preferredWidth, width))
                return false;

            _viewportSize.minWidth = minWidth;
            _viewportSize.preferredWidth = width;
            _viewportSize.minHeight = height;
            _viewportSize.preferredHeight = height;
            return true;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var item = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)item.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal bool Contains(Vector2 pointer)
        {
            Camera camera = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? _canvas.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(_frame, pointer, camera);
        }

        internal bool CanScrollWithMouse =>
            TooltipScrollPatch.MouseWheelRoutingAvailable &&
            Manager != null && Manager.isActiveAndEnabled && Manager.isShowing && CanScroll &&
            DewInput.currentMode == InputMode.KeyboardAndMouse && !TooltipScrollPatch.MovingEssence;

        internal bool CapturesMouse(Vector2 pointer) =>
            CanScrollWithMouse && !IsShrineSlotTooltip() && Contains(pointer);

        private bool IsShrineSlotTooltip() =>
            (Manager.lastTarget is UI_InGame_SkillButton || Manager.lastTarget is UI_InGame_GemSlot) &&
            ManagerBase<EditSkillManager>.softInstance?.mode == EditSkillManager.ModeType.EditSkillShrine;

        internal void Scroll(float amount)
        {
            var position = _content.anchoredPosition;
            position.y = Mathf.Clamp(position.y + amount, 0f, ScrollRange);
            _content.anchoredPosition = position;
            UpdateThumb();
        }

        private void UpdateThumb()
        {
            float range = ScrollRange;
            var position = _content.anchoredPosition;
            float offset = Mathf.Clamp(position.y, 0f, range);
            if (offset != position.y)
                _content.anchoredPosition = new Vector2(0f, offset);

            bool show = range > 0.1f;
            _thumb.gameObject.SetActive(show);
            if (!show)
                return;

            float fraction = Mathf.Clamp(_viewport.rect.height / _content.rect.height, 0.04f, 1f);
            float top = 1f - offset / range * (1f - fraction);
            _thumb.anchorMin = new Vector2(1f, top - fraction);
            _thumb.anchorMax = new Vector2(1f, top);
            _thumb.offsetMin = new Vector2(8f, 0f);
            _thumb.offsetMax = new Vector2(12f, 0f);
        }

        internal void Restore()
        {
            if (_viewport == null)
                return;

            // Notify every descendant before the rows leave the mask hierarchy.
            _mask.enabled = false;
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i].SetParent(_section.transform, false);
                _rows[i].SetSiblingIndex(_firstRow + i);
            }
            _viewport.gameObject.SetActive(false);
            _viewport.SetParent(null, false);
            Object.Destroy(_viewport.gameObject);
            _pointerShield.enabled = false;
            Object.Destroy(_pointerShield);
        }
    }

    internal sealed class TooltipPointerShield : BaseRaycaster
    {
        internal TooltipScrollBody Body { get; set; }
        public override Camera eventCamera => null;
        public override int sortOrderPriority => int.MaxValue;

        public override void Raycast(PointerEventData eventData, List<RaycastResult> results)
        {
            if (Body?.CapturesMouse(eventData.position) != true)
                return;

            results.Add(new RaycastResult
            {
                gameObject = gameObject,
                module = this,
                index = results.Count,
                screenPosition = eventData.position
            });
        }
    }
}
