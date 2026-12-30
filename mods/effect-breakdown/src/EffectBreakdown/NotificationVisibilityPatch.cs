using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EffectBreakdown
{
    [HarmonyPatch]
    internal static class NotificationVisibilityPatch
    {
        private static CanvasGroup _hiddenPreview;
        private static float _previewAlpha;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var notification = typeof(UI_InGame_SkillNotifications);
            yield return AccessTools.Method(notification, "ShowSkillNotification");
            yield return AccessTools.Method(notification, "ShowSkillUpgrade");
            yield return AccessTools.Method(notification, "ShowGemUpgrade");
            yield return AccessTools.Method(notification, nameof(UI_InGame_SkillNotifications.FrameUpdate));
        }

        private static void Postfix(UI_InGame_SkillNotifications __instance, CanvasGroup ____canvasGroup,
            ref float ____currentElapsedTime)
        {
            var edit = ManagerBase<EditSkillManager>.softInstance;
            bool dragging = edit != null && TooltipScrollPatch.IsDraggingEssence(edit);
            // Dragging an installed gem does not end the pending Memory selection.
            // Leave the panel's contents and lifetime intact until the drop.
            if (dragging && edit.mode == EditSkillManager.ModeType.EquipSkill)
            {
                if (_hiddenPreview != ____canvasGroup)
                {
                    _hiddenPreview = ____canvasGroup;
                    _previewAlpha = ____canvasGroup.alpha;
                }
                ____canvasGroup.alpha = 0f;
                return;
            }
            RestorePreview();
            if (____canvasGroup.alpha <= 0f || edit == null || edit.mode == EditSkillManager.ModeType.EquipSkill ||
                edit.mode == EditSkillManager.ModeType.EquipGem || (!EffectBreakdownMod.HideItemNotifications && !dragging))
                return;

            // The game also uses this panel for slot selection and plays upgrade feedback in the show methods.
            ____currentElapsedTime = float.PositiveInfinity;
            ____canvasGroup.alpha = 0f;
            __instance.skillObjects.SetActive(false);
            __instance.gemObjects.SetActive(false);
        }

        internal static void RestorePreview()
        {
            if (_hiddenPreview != null && ManagerBase<EditSkillManager>.softInstance?.mode == EditSkillManager.ModeType.EquipSkill)
                _hiddenPreview.alpha = _previewAlpha;
            _hiddenPreview = null;
        }
    }

    [HarmonyPatch]
    internal static class GemNotificationVisibilityPatch
    {
        // Both slot selection and standalone essence notices call ShowGemNotification.
        [ThreadStatic]
        private static UI_InGame_SkillNotifications _equipPreview;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UI_InGame_SkillNotifications), "OnStateChanged")]
        private static void EnterStateChange(UI_InGame_SkillNotifications __instance, EditSkillManager.ModeType mode,
            out UI_InGame_SkillNotifications __state)
        {
            __state = _equipPreview;
            _equipPreview = mode == EditSkillManager.ModeType.EquipGem ? __instance : null;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(UI_InGame_SkillNotifications), "OnStateChanged")]
        private static void LeaveStateChange(UI_InGame_SkillNotifications __state) => _equipPreview = __state;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UI_InGame_SkillNotifications), "ShowGemNotification")]
        private static bool ShowGem(UI_InGame_SkillNotifications __instance) =>
            !EffectBreakdownMod.HideItemNotifications || ReferenceEquals(__instance, _equipPreview);

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UI_InGame_SkillNotifications), "ShowGemNotification")]
        private static void ShortenEquipPreview(UI_InGame_SkillNotifications __instance)
        {
            if (!ReferenceEquals(__instance, _equipPreview))
                return;

            // Keep the picked-up gem's name, icon and cancel control during slot selection.
            var description = __instance.gemObjects.GetComponentInChildren<UI_Tooltip_GemDescription>(true);
            if (description != null && description.text != null)
                description.text.text = "";
        }
    }
}
