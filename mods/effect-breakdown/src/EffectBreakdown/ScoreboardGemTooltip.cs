using HarmonyLib;
using UnityEngine;
using ScoreboardGem = UI_InGame_Scoreboard_PlayerItem_Skill_Gem;
using ScoreboardSkill = UI_InGame_Scoreboard_PlayerItem_Skill;

namespace EffectBreakdown
{
    // Stock slots already participate in pinging, but only their parent Memory
    // implements IShowTooltip. Resolve the gem from the displayed hero on hover.
    [HarmonyPatch(typeof(ScoreboardGem), "OnEnable")]
    internal sealed class ScoreboardGemTooltip : MonoBehaviour, IShowTooltip
    {
        private ScoreboardGem _slot;
        private bool _wasTarget;

        private static void Postfix(ScoreboardGem __instance)
        {
            if (__instance.icon == null)
                return;
            if (!__instance.TryGetComponent<ScoreboardGemTooltip>(out var tooltip))
                tooltip = __instance.gameObject.AddComponent<ScoreboardGemTooltip>();
            if (tooltip._slot == null)
            {
                tooltip._slot = __instance;
                tooltip._wasTarget = __instance.icon.raycastTarget;
            }
            __instance.icon.raycastTarget = true;
        }

        public void ShowTooltip(UI_TooltipManager tooltip)
        {
            var skill = GetComponentInParent<ScoreboardSkill>();
            if (_slot == null || skill == null || skill.hero == null || !skill.hero.isActive)
                return;
            var hero = skill.hero;
            var gem = hero.Skill.GetGem(new GemLocation(skill.type, _slot.index));
            if (gem != null && gem.isActive)
                tooltip.ShowGemTooltip(Position(skill, tooltip), gem, hero);
            else if (hero.Skill.GetSkill(skill.type) != null)
                skill.ShowTooltip(tooltip);
        }

        [HarmonyPatch(typeof(ScoreboardSkill), nameof(ScoreboardSkill.ShowTooltip))]
        private static class MemoryTooltip
        {
            private static bool Prefix(ScoreboardSkill __instance, UI_TooltipManager tooltip)
            {
                var hero = __instance.hero;
                if (hero != null && hero.isActive && hero.Skill.GetSkill(__instance.type) is SkillTrigger memory &&
                    memory != null)
                    tooltip.ShowSkillTooltip(Position(__instance, tooltip), memory, hero);
                return false;
            }
        }

        // An expanded row can extend past the stock pivot. Use the actual frame
        // instead of assuming how many sockets a particular player has.
        private static TooltipSettings Position(ScoreboardSkill skill, UI_TooltipManager tooltip)
        {
            if (!(skill.transform.parent is RectTransform frame) || tooltip.safeZone == null)
                return skill.tooltipPivot.position;

            var safe = tooltip.safeZone;
            Vector2 min = safe.TransformPoint(safe.rect.min);
            Vector2 max = safe.TransformPoint(safe.rect.max);
            Vector2 low = frame.TransformPoint(frame.rect.min);
            Vector2 high = frame.TransformPoint(frame.rect.max);
            float gap = Mathf.Abs(frame.TransformVector(Vector3.up * 8f).y);
            var box = (RectTransform)tooltip.transform;
            float width = Mathf.Abs(box.TransformVector(Vector3.right * box.rect.width).x);
            float center = (high.y + low.y) * 0.5f;
            if (width > 0f && max.x - high.x >= width + gap)
                return At(high.x + gap, center, 0f, 0.5f);
            if (width > 0f && low.x - min.x >= width + gap)
                return At(low.x - gap, center, 1f, 0.5f);
            float x = skill.tooltipPivot.position.x;
            return max.y - high.y > low.y - min.y
                ? At(x, high.y + gap, 0.5f, 0f)
                : At(x, low.y - gap, 0.5f, 1f);

            static TooltipSettings At(float x, float y, float pivotX, float pivotY) => new TooltipSettings
            {
                mode = TooltipPositionMode.RawValue,
                position = new Vector2(x, y),
                pivot = new Vector2(pivotX, pivotY)
            };
        }

        internal static void Clear()
        {
            foreach (var item in FindObjectsByType<ScoreboardGemTooltip>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (item._slot != null && item._slot.icon != null)
                    item._slot.icon.raycastTarget = item._wasTarget;
                Destroy(item);
            }
        }
    }
}
