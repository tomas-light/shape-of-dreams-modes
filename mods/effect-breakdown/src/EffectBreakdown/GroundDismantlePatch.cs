using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace EffectBreakdown
{
    // Change only the existing action. Its binding, lock state and progress belong to the game.
    [HarmonyPatch]
    internal static class GroundDismantlePatch
    {
        private static UI_InGame_Interact_Base _panel;
        private static TextMeshProUGUI _text;
        private static Actor _item;
        private static string _original;
        private static FateHint _hint;
        private static GameObject _hiddenReward;
        private static float _nextRefresh;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UI_InGame_Interact_Skill), "UpdateActions");
            yield return AccessTools.Method(typeof(UI_InGame_Interact_Gem), "UpdateActions");
        }

        private static void Postfix(UI_InGame_Interact_Base __instance, ActionDisplay ___dismantleObject,
            CostDisplay ____dismantleCost)
        {
            var item = __instance.interactable as Actor;
            if (_panel != __instance || _item != item)
                Clear();
            if (!___dismantleObject.gameObject.activeSelf || ___dismantleObject.text == null ||
                TooltipScrollPatch.MovingEssence)
            {
                Clear();
                return;
            }
            if (_panel == __instance && Time.unscaledTime < _nextRefresh)
                return;

            if (_panel == null)
            {
                _panel = __instance;
                _item = item;
                _text = ___dismantleObject.text;
            }

            _nextRefresh = Time.unscaledTime + 0.2f;
            var hint = DismantlePreview.Get(item, DewPlayer.local?.hero);
            if (!hint.CanReplace)
            {
                RestoreAction();
                return;
            }

            // OnActivate can run before DewLocalizedText.Start populates this label.
            _original ??= string.IsNullOrEmpty(_text.text) ? DewLocalization.GetUIValue(
                item is Gem ? "InGame_Interact_GemDismantle" : "InGame_Interact_SkillDismantle") : _text.text;
            _hint = hint;
            _text.text = hint.GroundAction(_original, DescriptionPatch.TooltipCulture());
            if (____dismantleCost != null)
            {
                var reward = ____dismantleCost.dreamDustObject;
                if (reward != null && reward.activeSelf)
                {
                    _hiddenReward = reward;
                    reward.SetActive(false);
                }
            }
        }

        [HarmonyPatch(typeof(DewLocalizedText), nameof(DewLocalizedText.UpdateText))]
        private static class LocalizedAction
        {
            private static void Postfix(TextMeshProUGUI ____text)
            {
                if (!_hint.CanReplace || ____text == null || ____text != _text)
                    return;
                _original = _text.text;
                _text.text = _hint.GroundAction(_original, DescriptionPatch.TooltipCulture());
            }
        }

        [HarmonyPatch(typeof(UI_InGame_Interact_Base), nameof(UI_InGame_Interact_Base.OnDeactivate))]
        private static class OnDeactivate
        {
            private static void Prefix(UI_InGame_Interact_Base __instance)
            {
                if (_panel == __instance)
                    Clear();
            }
        }

        private static void RestoreAction()
        {
            if (_text != null && _original != null)
                _text.text = _original;
            _hint = default;
            _original = null;
            if (_hiddenReward != null)
                _hiddenReward.SetActive(true);
            _hiddenReward = null;
        }

        internal static void Clear()
        {
            RestoreAction();
            _panel = null;
            _text = null;
            _item = null;
            _nextRefresh = 0;
        }
    }
}
