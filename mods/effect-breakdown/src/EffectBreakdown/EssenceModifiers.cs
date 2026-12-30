using System;
using System.Collections.Generic;
using System.Globalization;
using DewInternal;
using ShapeOfDreamsMods;

namespace EffectBreakdown
{
    internal static class EssenceModifiers
    {
        internal static ElementalType? Collect(EffectVariants variants, Hero hero, Actor item,
            EffectKind kind, ElementalType? element, CultureInfo culture, ExpressionData expression,
            List<string> inheritedSources)
        {
            bool damage = kind == EffectKind.Damage;
            bool copied = kind == EffectKind.CopiedDamage;
            bool fromDamage = kind == EffectKind.Heal && EffectExpressions.InheritsDamageModifiers(expression);
            var skill = item as SkillTrigger;
            bool castEffect = skill != null && EffectExpressions.IsCastEffect(expression);
            if (item is Gem socket && socket.isValid && socket.owner == hero)
            {
                // HeroSkill.EquipGem makes the Memory the gem's parent. Its
                // passive processors also see effects created by the gem.
                // Snow computes its shield cap via its own processors only.
                if (kind != EffectKind.Barrier || socket is not Gem_R_Snow)
                    skill = socket.skill;
                castEffect = fromDamage || EffectExpressions.UsesMemoryCast(expression);
                if (kind == EffectKind.Heal && socket is Gem_U_GlacialCore core && core.chillAmp > 0f)
                    variants.ColdHit = ("HealOnColdHit", new EffectModifier(DewLocalization.GetGemName(core), 1f + core.chillAmp));
                if (kind == EffectKind.Barrier && socket is Gem_R_Rigidity rigidity)
                    variants.ColdHit = ("ShieldOnColdHit", new EffectModifier(DewLocalization.GetGemName(rigidity), rigidity.coldDamageMultiplier));
                if (kind == EffectKind.Heal && socket is Gem_E_Crimson)
                {
                    float bonus = DewResources.GetByType<Ai_Gem_E_Crimson>(ResourceLoadSettings.Light)?.bossHealAmp ?? 0f;
                    if (bonus > 0f)
                        variants.Boss.Add(new EffectModifier(DewLocalization.GetGemName(socket), 1f + bonus));
                }
                if (damage && socket is Gem_R_Hedgehog aura && (aura.isServer ? aura.IsEmpowered() : aura.fillAmount > 0f))
                {
                    float bonus = DewResources.GetByType<Se_Gem_R_Hedgehog_Aura>(ResourceLoadSettings.Light)?.empoweredAmp ?? 0f;
                    AddNormal(aura, 1f + bonus);
                }
                if (damage && socket is Gem_E_Fever)
                {
                    var bomb = DewResources.GetByType<Se_Gem_E_Fever_LivingBomb>(ResourceLoadSettings.Light);
                    if (bomb != null)
                        AddCondition(socket, "BombFireStack", bomb.dmgAmpPerStack);
                }
            }
            bool equipped = skill != null && skill.owner == hero;
            // Pain and Ricochet choose another enemy. Accuracy and Pure White
            // home in on the original victim and cannot collide mid-flight.
            bool newTarget = copied && equipped && item is Gem_E_Pain or Gem_R_Ricochet;
            if (newTarget)
                EffectModifiers.AddBossDamageModifiers(hero, variants.Boss);
            // A gem's secondary hit may have a different element than its Memory.
            var tags = equipped && item is SkillTrigger ? skill.tags : DescriptionTags.None;
            if (damage && equipped && item is St_Q_Fleche)
            {
                // Fleche always has a Light tag. The dash itself is untyped until
                // Lightning Breath sets empoweredWithLightning on the cast.
                tags = DescriptionTags.None;
                element = hero.Status.TryGetStatusEffect<Se_Star_Mist_F_FL_Lightning>(out var lightning) &&
                    lightning != null && lightning.isActive ? ElementalType.Light : null;
            }
            bool canEmpower = equipped && castEffect && skill.currentConfig.canConsumeCastBonus;
            bool sulfur = false, abyss = false, invert = false;
            Gem_C_Shatter shatter = null;
            Gem_R_Lava lava = null;

            foreach (var slot in hero.Skill.gems)
            {
                Gem gem = slot.Value;
                if (gem == null || !gem.isValid || gem.owner != hero || gem.skill == null)
                    continue;

                // Apathy installs its penalty on the hero, including other Memories.
                if (damage && gem is Gem_E_Apathy apathy)
                    AddNormal(gem, EffectModifiers.Reduction(apathy.reducedDamageRatio));
                // Lava modifies damage received by the target, even from another Memory.
                if ((damage || newTarget) && gem is Gem_R_Lava field)
                    lava = field;

                if (!equipped || gem.skill != skill)
                    continue;

                if (damage || newTarget)
                {
                    sulfur |= gem is Gem_C_Sulfur;
                    abyss |= gem is Gem_R_Abyss;
                    invert |= gem is Gem_E_Inversion;
                }

                // SetAmountOrigin carries the first hit's flags. Blossom runs
                // unconditionally. Target bonuses can trigger for the first time
                // on another victim. Contempt marks even a zero bonus.
                if (copied)
                {
                    if (gem is Gem_E_Blossom repeat)
                        AddNormal(gem, EffectModifiers.Reduction(repeat.damageReduction));
                    else if (newTarget)
                        AddTargetBonus(gem);
                    continue;
                }

                if (kind == EffectKind.Barrier)
                {
                    if (gem is Gem_L_SuppressedArcanum arcanum)
                    {
                        // Its own shield is applied after the sacrifice. The actual
                        // HP cost depends on damage processors and other effects.
                        if (hero.normalizedHealth <= arcanum.hpThresholdRatio)
                            AddNormal(gem, 1f + arcanum.shieldAmpOnLowHp);
                        else if (item == arcanum)
                            AddCondition(gem, "AfterSacrifice", arcanum.shieldAmpOnLowHp, Percent(arcanum.hpThresholdRatio));
                    }
                    continue;
                }

                if (kind == EffectKind.Heal)
                {
                    if (gem is Gem_C_Guidance guidance)
                        AddNormal(gem, 1f + gem.GetValue(guidance.healAmp));
                    else if (gem is Gem_R_Glass glass)
                        AddNormal(gem, 1f + ColdSkills(hero.Skill) * gem.GetValue(glass.healAmpPerColdSkill));
                }

                var (amp, empowered) = DualBonus(gem, hero, castEffect, canEmpower);
                if (EffectModifiers.IsModifier(1f + amp))
                {
                    if (fromDamage)
                        inheritedSources.Add(DewLocalization.GetGemName(gem));
                    else if (empowered)
                        AddEmpowered(gem, amp, approximate: gem is Gem_L_HeartOfGold);
                    else
                        AddNormal(gem, 1f + amp);
                }

                if (!damage)
                    continue;
                switch (gem)
                {
                    case Gem_C_Sulfur fire:
                        AddNormal(gem, 1f + gem.GetValue(fire.ampAmount));
                        break;
                    case Gem_E_Inversion inversion:
                        AddNormal(gem, 1f + gem.GetValue(inversion.dmgAmp));
                        break;
                    case Gem_E_Blossom blossom:
                        AddNormal(gem, EffectModifiers.Reduction(blossom.damageReduction));
                        break;
                    case Gem_R_Lightweight lightweight:
                        AddNormal(gem, EffectModifiers.Reduction(lightweight.damageReduction));
                        break;
                    case Gem_E_Might might:
                        AddNormal(gem, 1f + might.currentDamageAmp);
                        break;
                    case Gem_E_Umbra umbra:
                        AddNormal(gem, 1f + hero.Status.critChance * gem.GetValue(umbra.dmgAmpCritConversionRatio));
                        break;
                    case Gem_R_Slippery slippery:
                        float speed = Math.Max(0f, hero.Status.movementSpeedMultiplier - 1f);
                        AddNormal(gem, 1f + speed * gem.GetValue(slippery.dmgPerMoveSpeedRatio));
                        break;
                    case Gem_C_Shatter cast when canEmpower:
                        shatter = cast;
                        break;
                    case Gem_E_Omega omega when canEmpower:
                        AddEmpowered(gem, omega.Network_currentChargeRate);
                        break;
                    case Gem_C_Talc talc when canEmpower && EffectExpressions.CanReceiveFirstHitBonus(expression):
                        bool ready = talc.IsReady();
                        variants.FirstHit = (new EffectModifier(CastName(talc, ready), 1f,
                            flat: gem.GetValue(talc.addedDamage)), ready);
                        break;
                    case Gem_R_Contempt contempt:
                        AddCondition(gem, "TargetHealth", gem.GetValue(contempt.amp),
                            "≤ " + Percent(contempt.maxAmpThreshold));
                        break;
                    default:
                        AddTargetBonus(gem);
                        break;
                }
            }

            // The game runs element overrides before Inversion and only then evaluates Shatter.
            var converted = EffectExpressions.ConvertedElement(element, sulfur, abyss, invert);
            if (lava != null && EffectExpressions.LavaCondition(converted, newTarget, sulfur, abyss, invert)
                is string lavaCondition)
            {
                var debuff = DewResources.GetByType<Se_R_Lava_Debuff>(ResourceLoadSettings.Light);
                if (debuff != null)
                    AddCondition(lava, lavaCondition, lava.GetValue(debuff.fireDamageAmp));
            }
            if (shatter != null && EffectExpressions.ShatterUsesLight(converted, tags, sulfur, abyss, invert)
                is bool light)
                AddEmpowered(shatter, shatter.GetValue(light ? shatter.dmgAmpLight : shatter.dmgAmp),
                    ready: shatter.IsReady());
            return converted;

            string Percent(float value) => TooltipBreakdown.FormatNumber(value * 100f, culture) + "%";

            void AddTargetBonus(Gem source)
            {
                switch (source)
                {
                    case Gem_E_Predation predation:
                        variants.Predation = new EffectModifier(DewLocalization.GetGemName(source), 1f + source.GetValue(predation.amp));
                        break;
                    case Gem_C_Confidence confidence:
                        AddCondition(source, "NearbyTarget", source.GetValue(confidence.dmgAmp));
                        break;
                    case Gem_C_Lethality lethality:
                        AddCondition(source, "TargetHealth", source.GetValue(lethality.dmgAmp),
                            "≥ " + Percent(lethality.healthThreshold));
                        break;
                    case Gem_R_Bleak bleak:
                        AddCondition(source, "ColdOrControlled", source.GetValue(bleak.dmgAmp));
                        break;
                    case Gem_U_EternalFlame flame:
                        AddCondition(source, "OneFireStack", source.GetValue(flame.ampPerFireStack));
                        break;
                }
            }

            string CastName(Gem source, bool ready)
            {
                string name = DewLocalization.GetGemName(source);
                return ready ? name : TooltipText.Format(culture, "EssenceOnCooldown", name);
            }

            void AddNormal(Gem source, float multiplier)
            {
                if (EffectModifiers.IsModifier(multiplier))
                    variants.Normal.Add(new EffectModifier(DewLocalization.GetGemName(source), multiplier));
            }

            void AddEmpowered(Gem source, float amp, bool ready = true, bool approximate = false)
            {
                if (!EffectModifiers.IsModifier(1f + amp))
                    return;
                string name = CastName(source, ready) + (approximate ? " ≈" : "");
                var modifier = new EffectModifier(name, 1f + amp);
                if (ready)
                    variants.Empowered.Add(modifier);
                else
                    variants.Recharging = modifier;
            }

            void AddCondition(Gem source, string key, float amp, string threshold = null)
            {
                if (EffectModifiers.IsModifier(1f + amp))
                    variants.Conditional.Add((TooltipText.Format(culture, key, threshold),
                        new EffectModifier(DewLocalization.GetGemName(source), 1f + amp)));
            }
        }

        // These six sources mark both DamageData and HealData with the same
        // gem identity. A copied hit carries that mark into its conversion heal.
        private static (float Amp, bool Empowered) DualBonus(Gem gem, Hero hero, bool castEffect, bool canEmpower) =>
            gem switch
            {
                Gem_L_DivineFaith faith => (faith.currentStack * faith.dmgAmpPerStack, false),
                Gem_C_Vengeance vengeance when vengeance.Network_isAmpActive =>
                    (gem.GetValue(vengeance.ampAmount), false),
                Gem_L_Embertail tail => ((tail.numberDisplay ?? 0) * gem.GetValue(tail.ampPerBurning), false),
                Gem_E_Overload overload when canEmpower => (gem.GetValue(overload.amp), true),
                // Crucible spends stacks even when the cast cannot consume other bonuses.
                Gem_R_Crucible crucible when castEffect =>
                    (EffectVariants.CrucibleAmp(crucible.numberDisplay ?? 0,
                        gem.GetValue(crucible.ampPerStack), gem.GetValue(crucible.maxAmp)), true),
                Gem_L_HeartOfGold heart when canEmpower && hero.owner != null =>
                    (EffectVariants.GoldAmp(hero.owner.gold, gem.GetValue(heart.spentGoldRatio),
                        gem.GetValue(heart.ampPerHundredGold)), true),
                _ => default
            };

        internal static bool CarriesBonusIntoHeal(Gem gem, Hero hero)
        {
            if (hero == null || !hero.isActive || !gem.isValid || gem.owner != hero ||
                gem.skill is not St_C_IceClaw skill || skill == null || skill.owner != hero)
                return false;
            return EffectModifiers.IsModifier(1f + DualBonus(gem, hero, true, skill.currentConfig.canConsumeCastBonus).Amp);
        }

        private static int ColdSkills(HeroSkill skills)
        {
            int Cold(SkillTrigger s) => s != null && s.isActive && (s.tags & DescriptionTags.Cold) != 0 ? 1 : 0;
            return Cold(skills.Q) + Cold(skills.W) + Cold(skills.E) + Cold(skills.R) + Cold(skills.Identity);
        }
    }
}
