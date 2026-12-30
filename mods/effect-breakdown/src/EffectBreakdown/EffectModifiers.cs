using System;
using System.Collections.Generic;
using System.Globalization;
using DewInternal;
using ShapeOfDreamsMods;
using UnityEngine;

namespace EffectBreakdown
{
    internal static class EffectModifiers
    {
        internal static List<EffectModifier> ForEffect(Hero hero, EffectKind kind, bool receivedOnly)
        {
            bool isHeal = kind == EffectKind.Heal;
            var modifiers = new List<EffectModifier>();
            if (kind == EffectKind.CooldownSeconds)
            {
                var dream = GetJellyfish(false);
                if (dream != null)
                    AddStatus(modifiers, nameof(LucidDream_PrudentJellyfish), dream.cooldownReductionStrength);
                return modifiers;
            }

            if (kind == EffectKind.Damage)
            {
                foreach (var star in hero.Status.GetStatusEffects<StarEffect>())
                    if (star is Se_Star_Cetus_L_MaxHpDamagePenalty cetus && cetus != null && cetus.isActive)
                        AddStar(modifiers, cetus, Reduction(cetus.damagePenaltyReduction));

                return modifiers;
            }

            foreach (var star in hero.Status.GetStatusEffects<StarEffect>())
            {
                if (star == null || !star.isActive)
                    continue;

                AddStar(modifiers, star, StarMultiplier(star, isHeal, scaling => star.GetValue(scaling),
                    star is Se_Star_Aurena_L_HealAmpOnLowHp lowHealth && lowHealth.isLowHealth, receivedOnly));
            }

            foreach (var status in hero.Status.GetStatusEffects<StatusEffect>())
            {
                if (status == null || !status.isActive)
                    continue;

                switch (status)
                {
                    case Se_RoomMod_ToxicArea_Debuff toxicArea:
                        AddStatus(modifiers, "RoomMod_ToxicArea", Reduction(isHeal ? toxicArea.healReduction : toxicArea.shieldReduction));
                        break;
                    case Se_Mon_Special_BossPolaris_CleansingFlame flame:
                        AddStatus(modifiers, nameof(Se_Mon_Special_BossPolaris_CleansingFlame),
                            Reduction(isHeal ? flame.healReduction : flame.shieldReduction));
                        break;
                    case Se_StarlessPath_PowerOfGuidance guidance when isHeal:
                        AddStatus(modifiers, nameof(Se_StarlessPath_PowerOfGuidance), 1f + guidance.healAmpPerStack * guidance.stack);
                        break;
                    case Se_Curse_DreamAfflictionHallucinatory curse when isHeal:
                        float multiplier = Reduction(curse.GetValue(curse.reductionRatios));
                        if (IsModifier(multiplier))
                            modifiers.Add(new EffectModifier(DewLocalization.GetCurseName("DreamAfflictionHallucinatory"), multiplier));
                        break;
                }
            }

            if (isHeal)
            {
                var manager = GameManager.softInstance;
                var difficulty = manager != null ? manager.difficulty : null;
                if (difficulty != null)
                    AddDifficulty(modifiers, difficulty.healRawMultiplier);
            }

            var actors = ActorManager.softInstance;
            if (actors != null)
            {
                foreach (var actor in actors.allActors)
                {
                    if (actor is LucidDream_GrievousWounds wounds && wounds != null && wounds.isActive)
                        AddStatus(modifiers, nameof(LucidDream_GrievousWounds), isHeal ? wounds.healMultiplier : wounds.shieldMultiplier);
                }
            }

            return modifiers;
        }

        internal static LucidDream_PrudentJellyfish GetJellyfish(bool lobby)
        {
            if (lobby)
            {
                var settings = GameSettingsManager.softInstance;
                return settings != null && settings.activeLucidDreams.Contains(nameof(LucidDream_PrudentJellyfish))
                    ? DewResources.GetByShortTypeName<LucidDream_PrudentJellyfish>(
                        nameof(LucidDream_PrudentJellyfish), ResourceLoadSettings.Light)
                    : null;
            }

            var actors = ActorManager.softInstance;
            if (actors != null)
                foreach (var actor in actors.allActors)
                    if (actor is LucidDream_PrudentJellyfish dream && dream != null && dream.isActive)
                        return dream;
            return null;
        }

        internal static float StarMultiplier(StarEffect star, bool isHeal, Func<StarScalingValue, float> scaling,
            bool isLowHealth, bool receivedOnly)
        {
            switch (star)
            {
                case Se_Star_L_ReceivedHealingAndShieldBonus skin:
                    return 1f + scaling(skin.ampAmount);
                case Se_Star_Nachia_L_HealAndShieldAmp nachia when !receivedOnly:
                    return 1f + scaling(nachia.healShieldAmpSelf);
                case Se_Star_Cetus_L_IncreaseDealtShield cetus when !isHeal && !receivedOnly:
                    return 1f + scaling(cetus.shieldBonusAmp);
                case Se_Star_Aurena_L_HealAmpOnLowHp lowHealth when isHeal && isLowHealth:
                    return 1f + scaling(lowHealth.healAmp);
                case Se_Star_Aurena_L_HealAmpWithPenalty aurena when isHeal:
                    return 1f + scaling(aurena.healAmp);
                case Se_Star_L_MaxHealthUpHealDown maxHealth when isHeal:
                    return Reduction(maxHealth.healReduction);
                case Se_Star_Husk_D_DamageOverTimeCritWithPenalty husk when isHeal:
                    return Reduction(husk.healReduction);
                default:
                    return 1f;
            }
        }

        internal static void AddStar(List<EffectModifier> modifiers, StarEffect star, float multiplier)
        {
            if (IsModifier(multiplier))
                modifiers.Add(new EffectModifier(DewLocalization.GetStarName(star.GetType()), multiplier));
        }

        internal static void AddMemoryModifiers(SkillTrigger skill, ExpressionData expression, EffectVariants variants,
            Hero hero, CultureInfo culture)
        {
            // Only the specified hit gets the Memory's own boss bonus. For example,
            // Frozen Fists boosts its dash, but not the extra damage on basic attacks.
            foreach (var node in expression.nodes)
            {
                if (node.type != ExpressionChildNodeType.FieldName)
                    continue;

                float bossAmp;
                float healthAmp = 0f;
                string healthCondition = null;
                bool beforeFlat = false;
                switch (node.value)
                {
                    case "Ai_R_ChainReaction::dmgFactor":
                    case "Ai_R_ChainReaction::healPerEnemy":
                        bossAmp = DewResources.GetByShortTypeName<Ai_R_ChainReaction>(
                            nameof(Ai_R_ChainReaction), ResourceLoadSettings.Light)?.bossAmp ?? 0f;
                        break;
                    case "Ai_R_FrozenFists_PunchDash::dmgFactor":
                    case "Ai_R_FrozenFists_PunchDash::shieldPerHit":
                        bossAmp = DewResources.GetByShortTypeName<Ai_R_FrozenFists_PunchDash>(
                            nameof(Ai_R_FrozenFists_PunchDash), ResourceLoadSettings.Light)?.bossAmp ?? 0f;
                        break;
                    case "St_D_DisintegratingClaw::damageAmount" or "St_D_DisintegratingClaw::healAmount"
                        when skill is St_D_DisintegratingClaw claw:
                        bossAmp = claw.GetValue(claw.bossAmp);
                        if (hero != null && hero.maxHealth > 0f)
                        {
                            float health = hero.currentHealth / hero.maxHealth;
                            healthAmp = EffectVariants.ClawAmp(health, claw.maxAmpHpThreshold, claw.maxAmp);
                            healthCondition = Percent(health);
                        }
                        break;
                    case "Se_R_DangerousTheory::damageAmount" or "Se_R_DangerousTheory::healAmount"
                        when skill is St_R_DangerousTheory theory:
                        var effect = DewResources.GetByShortTypeName<Se_R_DangerousTheory>(
                            nameof(Se_R_DangerousTheory), ResourceLoadSettings.Light);
                        if (effect == null)
                            return;
                        bossAmp = effect.bossAmp;
                        // The heal is only dispatched by the empowered hit. It
                        // receives the boss bonus but not the low-health damage bonus.
                        if (node.value == "Se_R_DangerousTheory::healAmount")
                            break;
                        beforeFlat = true; // ApplyRawMultiplier changes originalAmount before Talc.
                        if (hero != null && hero.maxHealth > 0f && EffectVariants.TheoryEmpowered(
                            hero.currentHealth / hero.maxHealth, theory.healHpThreshold, theory.preventCastWhenNotEmpowered))
                        {
                            healthAmp = effect.lowAmp;
                            healthCondition = theory.preventCastWhenNotEmpowered
                                ? "< " + Percent(theory.healHpThreshold) : Percent(hero.currentHealth / hero.maxHealth);
                        }
                        break;
                    default:
                        continue;
                }
                string name = DewLocalization.GetSkillName(skill, skill.currentConfigIndex);
                if (IsModifier(1f + healthAmp))
                {
                    string source = name + " (" + TooltipText.Format(culture, "OwnerHealth", healthCondition) + ")";
                    variants.Normal.Add(new EffectModifier(source, 1f + healthAmp, beforeFlat: beforeFlat));
                }
                if (IsModifier(1f + bossAmp))
                    variants.Boss.Add(new EffectModifier(name, 1f + bossAmp, beforeFlat: beforeFlat));
                return;
            }

            string Percent(float value) => TooltipBreakdown.FormatNumber(value * 100f, culture) + "%";
        }

        internal static void AddBossDamageModifiers(Hero hero, List<EffectModifier> modifiers)
        {
            foreach (var star in hero.Status.GetStatusEffects<StarEffect>())
                if (star is Se_Star_D_BossDamageAmp boss && boss != null && boss.isActive)
                    AddStar(modifiers, boss, 1f + boss.GetValue(boss.damageToBossAmp));
        }

        internal static void AddDifficulty(List<EffectModifier> modifiers, float multiplier)
        {
            if (IsModifier(multiplier))
                modifiers.Add(new EffectModifier(TooltipText.Get(DescriptionPatch.TooltipCulture(), "Difficulty"), multiplier));
        }

        internal static void AddStatus(List<EffectModifier> modifiers, string typeName, float multiplier)
        {
            if (IsModifier(multiplier))
                modifiers.Add(new EffectModifier(DewLocalization.GetUIValue(typeName + "_Name"), multiplier));
        }

        internal static float Reduction(float amount) => 1f - Mathf.Clamp01(amount);

        internal static bool IsModifier(float multiplier) =>
            multiplier >= 0f && !float.IsInfinity(multiplier) && Math.Abs(multiplier - 1f) > 0.000001f;

    }
}
