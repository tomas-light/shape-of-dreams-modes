using HarmonyLib;
using UnityEngine;

namespace RunStatistics
{
    [HarmonyPatch(typeof(UI_TooltipManager), "LateUpdate")]
    internal static class ResultGemTooltipPosition
    {
        // The game's delayed clamp can run before the final tooltip size is known.
        // Let scrollable tooltips finish positioning first and leave them alone if visible.
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Postfix(UI_TooltipManager __instance)
        {
            var objects = __instance.currentObjects;
            if (!__instance.isShowing || objects.Count != 3 || objects[0] is not DewGameResult ||
                objects[1] is not int || objects[2] is not GemLocation ||
                !__instance.gemTooltip.activeInHierarchy || __instance.transform is not RectTransform frame)
                return;

            var canvas = frame.GetComponentInParent<Canvas>();
            if (canvas == null || canvas.rootCanvas.transform is not RectTransform screen)
                return;

            // The game uses a camera-space canvas. Compare the actual frame and
            // canvas in the same coordinates, including their current UI scale.
            var min = frame.TransformPoint(frame.rect.min);
            var max = frame.TransformPoint(frame.rect.max);
            var lower = screen.TransformPoint(screen.rect.min);
            var upper = screen.TransformPoint(screen.rect.max);
            var safe = __instance.safeZone != null ? __instance.safeZone : screen;
            var safeMin = safe.TransformPoint(safe.rect.min);
            var safeMax = safe.TransformPoint(safe.rect.max);
            var offset = new Vector3(
                Offset(min.x, max.x, lower.x, upper.x, safeMin.x, safeMax.x),
                Offset(min.y, max.y, lower.y, upper.y, safeMin.y, safeMax.y));
            if (offset != Vector3.zero)
                frame.position += offset;
        }

        private static float Offset(float min, float max, float lower, float upper, float safeMin, float safeMax)
        {
            if (min >= lower && max <= upper)
                return 0;

            var start = lower - min;
            var end = upper - max;
            if (start >= end)
                return (start + end) * .5f;
            return Mathf.Clamp(min < lower ? safeMin - min : safeMax - max, start, end);
        }
    }
}
