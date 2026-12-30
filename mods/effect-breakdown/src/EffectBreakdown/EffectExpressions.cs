using System;
using System.Collections.Generic;
using System.Globalization;
using DewInternal;
using ShapeOfDreamsMods;

namespace EffectBreakdown
{
    [Flags]
    internal enum EffectKind
    {
        None = 0,
        Heal = 1,
        Barrier = 2,
        Damage = 4,
        CooldownSeconds = 8,
        CooldownRatio = 16,
        CooldownMultiplier = 32,
        GemCooldownSeconds = 64,
        SelfDamage = 128,
        CopiedDamage = 256,
        SharedCooldownSeconds = CooldownSeconds | GemCooldownSeconds
    }

    internal sealed class EffectExpressions
    {
        private readonly IReadOnlyDictionary<string, EffectKind> _kinds;

        internal EffectExpressions(IReadOnlyDictionary<string, EffectKind> kinds) => _kinds = kinds;

        private static readonly ElementalType[] DamageElements =
            { ElementalType.Dark, ElementalType.Light, ElementalType.Cold, ElementalType.Fire };

        internal static ElementalType? DamageElement((string Before, string After) text, CultureInfo culture)
        {
            foreach (var element in DamageElements)
                if (TooltipText.Matches(culture, element + "Token", text.After))
                    return element;
            foreach (var element in DamageElements)
                if (TooltipText.Matches(culture, element + "Token", text.Before))
                    return element;
            return null;
        }

        internal static ElementalType? ConvertedElement(ElementalType? element, bool sulfur, bool abyss, bool invert)
        {
            // Both overrides have priority -2000. Their registration order isn't synced.
            if (sulfur && abyss)
                return null;
            if (sulfur)
                element = ElementalType.Fire;
            if (abyss)
                element = ElementalType.Dark;
            if (!invert)
                return element;
            return element switch
            {
                ElementalType.Light => ElementalType.Dark,
                ElementalType.Dark => ElementalType.Light,
                ElementalType.Fire => ElementalType.Cold,
                ElementalType.Cold => ElementalType.Fire,
                _ => null
            };
        }

        // A redirected hit inherits the element of the original hit, then
        // runs the Memory's element overrides again. Its initial element
        // isn't known from the copy ratio alone.
        internal static string LavaCondition(ElementalType? converted, bool newTarget,
            bool sulfur, bool abyss, bool invert)
        {
            if (converted == ElementalType.Fire)
                return "InLava";
            if (!newTarget || converted.HasValue)
                return null;
            return (!sulfur && !abyss) || (sulfur && abyss && !invert) ? "FireInLava" : null;
        }

        internal static bool? ShatterUsesLight(ElementalType? converted, DescriptionTags tags,
            bool sulfur, bool abyss, bool invert)
        {
            if (converted.HasValue)
                return converted == ElementalType.Light;
            if (sulfur && abyss)
                return invert ? null : false;
            // With no localized element, only use a single unambiguous elemental tag.
            const DescriptionTags elements = DescriptionTags.Fire | DescriptionTags.Cold |
                DescriptionTags.Dark | DescriptionTags.Light;
            var lightSource = invert ? DescriptionTags.Dark : DescriptionTags.Light;
            if ((tags & lightSource) == 0)
                return false;
            return (tags & elements) == lightSource ? true : null;
        }

        // Only these heals call SetAmountOrigin(FinalDamageData). Ricochet copies
        // an earlier heal instead, and Glacial Core creates a new heal from max HP.
        internal static bool InheritsDamageModifiers(ExpressionData expression)
        {
            foreach (var node in expression.nodes)
                if (node.type == ExpressionChildNodeType.FieldName &&
                    node.value is "Ai_C_IceClaw::healRatio" or "Ai_C_IceClaw_Second::healRatio" or
                        "Gem_E_Blossom::conversionRatio" or "Gem_E_Clemency::conversionRatio" or
                        "Gem_E_Umbra::conversionRatio" or "Gem_R_Rejuvenation::conversionRatio")
                    return true;
            return false;
        }

        // The source is the cast (info.instance), a child status or the actor
        // that landed the hit. Glacial Core and Twilight dispatch fresh heals
        // through info.actor, without copying the damage's modifier flags.
        internal static bool UsesMemoryCast(ExpressionData expression)
        {
            foreach (var node in expression.nodes)
                if (node.type == ExpressionChildNodeType.FieldName && node.value is
                    "Gem_U_GlacialCore::healMaxHealthRatio" or "Gem_E_Twilight::healPerStack" or
                    "Gem_E_Twilight::dmgPerStack" or "Ai_Gem_C_Charcoal_Projectile::normalDamage" or
                    "Ai_Gem_C_Charcoal_Projectile::fireDamage" or "Ai_Gem_E_Fever_Explosion::dmgFactor" or
                    "Ai_Gem_E_Insight_Damage::damage" or "Ai_Gem_R_Blade::dmgFactor" or
                    "Ai_Gem_R_Celestial::starDamage" or "Gem_R_Frost::damageRatio" or
                    "Ai_R_Lava_LavaField::dmgFactor" or "Ai_Gem_R_Scorched_Meteor::dmgFactor" or
                    "Se_Gem_R_Wound_Wounded::hitDamage" or "Se_Gem_R_Wound_Wounded::explodeDamage" or
                    "Gem_R_Purity::healPerElemental" or "Se_Gem_Regeneration::healPerTick" or
                    "Se_Gem_R_Insatiable::healAmount" or "Ai_Gem_L_SuppressedArcanum::shieldAmount" or
                    "Ai_Gem_L_SuppressedArcanum::damage" or "Ai_Gem_L_SolarEye::dmgFactor" or
                    "Ai_Gem_C_Sharp_Arrow::arrowDamage" or "Ai_Gem_C_Void_Explosion::damage" or
                    "Ai_E_Aftershock_Damage::dmgFactor" or "Ai_Gem_E_Insensitivity_Bomb::dmgFactor" or
                    "Se_Gem_E_Obsidian_EmpowerAttack::damage" or "Ai_Gem_E_Thunder::damage" or
                    "Ai_Gem_R_Dusk_Projectile::damage" or "Ai_Gem_R_Glaciate::damage" or
                    "Se_Gem_R_Hedgehog_Aura::dmgFactor" or "Ai_Gem_R_Stillness::damage" or
                    // OnCastComplete reparents the black hole to the cast.
                    "Ai_Gem_U_LastStarlight::tickDamage")
                    return true;
            return false;
        }

        // Only change the final display format. In particular, a literal '%'
        // must not multiply an already percent-valued expression by 100.
        internal static ExpressionData CalculationPrecision(ExpressionData expression, CultureInfo culture, EffectKind kind)
        {
            string source = expression.format ?? "";
            bool seconds = (kind & EffectKind.SharedCooldownSeconds) != 0;
            string format = source switch
            {
                _ when source.StartsWith("P", StringComparison.OrdinalIgnoreCase) =>
                    culture.TwoLetterISOLanguageName == "tr" ? "%#,##0.#" : "#,##0.#%",
                _ when source.Contains("%") =>
                    System.Text.RegularExpressions.Regex.Replace(source, @"[#0,]+(?:\.[#0]+)?", "#,##0.#"),
                _ => seconds ? "#,##0.#" : "#,##0"
            };
            if (format == source)
                return expression;
            return new ExpressionData { nodes = expression.nodes, raw = expression.raw, format = format };
        }

        // These companions are spawned passively by SkillTrigger.ActiveLogicUpdate.
        // Their attacks do not descend from the instance created by the player's cast.
        internal static bool IsCastEffect(ExpressionData expression)
        {
            foreach (var node in expression.nodes)
                if (node.type == ExpressionChildNodeType.FieldName &&
                    (node.value.StartsWith("Ai_Q_MoonlightPact_Fenrir_Atk::", StringComparison.Ordinal) ||
                     node.value.StartsWith("Ai_L_SmallMoltenCore_Dragon_Atk::", StringComparison.Ordinal)))
                    return false;
            return true;
        }

        // A flat bonus on the first hit cannot be added to a percentage, DPS or a multi-hit total.
        internal static bool CanReceiveFirstHitBonus(ExpressionData expression)
        {
            if (expression.format?.StartsWith("P", StringComparison.OrdinalIgnoreCase) == true ||
                expression.format?.Contains("%") == true)
                return false;
            string field = null;
            foreach (var node in expression.nodes)
            {
                if (node.type == ExpressionChildNodeType.FieldName && field == null)
                    field = node.value;
                else if (!string.IsNullOrWhiteSpace(node.value))
                    return false;
            }
            if (field == null || field.EndsWith("::totalDamage", StringComparison.OrdinalIgnoreCase) ||
                field.EndsWith("PerSecond", StringComparison.OrdinalIgnoreCase))
                return false;

            // The same cast has already hit this exact target. Other follow-up
            // attacks (e.g. Frostbite) can hit a different target for the first time.
            return field is not ("Ai_E_SearingCharge::secondHitDmgAmount" or
                "Ai_E_ClutchesOfMalice_ReachAndPull::secondDmgFactor" or
                "Se_L_MentalCorruption::tickDamageAmount" or "Gem_E_Twilight::dmgPerStack" or
                "Ai_Gem_R_Blade::dmgFactor" or "Ai_Gem_R_Celestial::starDamage" or
                "Se_Gem_R_Wound_Wounded::hitDamage");
        }

        // DamageData applies raw multipliers to the original hit before adding
        // a flat amount. Amplification and reduction then scale the whole sum.
        internal static ExpressionData Scale(ExpressionData expression, IReadOnlyList<EffectModifier> modifiers,
            out bool penalty)
        {
            float beforeFlat = 1f, flat = 0f, multiplier = 1f;
            foreach (var modifier in modifiers)
            {
                if (modifier.BeforeFlat)
                    beforeFlat *= modifier.Multiplier;
                else
                    multiplier *= modifier.Multiplier;
                flat += modifier.Flat;
            }
            penalty = flat == 0f && beforeFlat * multiplier < 1f - 0.000001f;
            string Number(float amount) => amount.ToString("0.#########", CultureInfo.InvariantCulture);
            var nodes = new List<ExpressionChildNode>(expression.nodes.Count + 2)
            {
                new ExpressionChildNode { type = ExpressionChildNodeType.Expression, value = beforeFlat == 1f ? "(" : "((" }
            };
            nodes.AddRange(expression.nodes);
            nodes.Add(new ExpressionChildNode
            {
                type = ExpressionChildNodeType.Expression,
                value = (beforeFlat == 1f ? "" : ")*" + Number(beforeFlat)) +
                    (flat > 0f ? "+" + Number(flat) : "") + ")*" + Number(multiplier)
            });

            return new ExpressionData { raw = expression.raw, format = expression.format, nodes = nodes };
        }

        internal static string DamagePart(ExpressionData expression, CultureInfo culture)
        {
            foreach (var node in expression.nodes)
            {
                if (node.type != ExpressionChildNodeType.FieldName)
                    continue;
                if (node.value == "Ai_C_IceClaw::dmgFactor")
                    return TooltipText.Get(culture, "FirstSwipe");
                if (node.value == "Ai_C_IceClaw_Second::dmgFactor")
                    return TooltipText.Get(culture, "SecondSwipe");
            }
            return null;
        }

        internal static string FormLabel(ExpressionData expression, CultureInfo culture)
        {
            foreach (var node in expression.nodes)
            {
                if (node.type != ExpressionChildNodeType.FieldName)
                    continue;
                if (node.value is "Gem_R_Rigidity::shieldAmount" or "Se_Gem_R_Insatiable::healAmount" or
                    "Ai_Gem_C_Void_Explosion::damage" or "Ai_Gem_R_Dusk_Projectile::damage" or
                    "Ai_Gem_L_Embertail_Projectile::damage" or "Se_Gem_E_Obsidian_EmpowerAttack::damage" or
                    "Se_Gem_R_Wound_Wounded::explodeDamage" or "Gem_R_Momentum::reductionAmount")
                    return " · " + TooltipText.Get(culture, "FullStrength");
                if (node.value.StartsWith("Ai_Q_Laceration_Dash::", StringComparison.Ordinal))
                    return " · " + TooltipText.Get(culture, "RedForm");
                if (node.value.StartsWith("Ai_Q_Laceration_Circle::", StringComparison.Ordinal))
                    return " · " + TooltipText.Get(culture, "BlueForm");
            }
            return "";
        }

        internal static string CooldownReductionLabel(ExpressionData expression, CultureInfo culture)
        {
            foreach (var node in expression.nodes)
            {
                if (node.type != ExpressionChildNodeType.FieldName)
                    continue;
                switch (node.value)
                {
                    case "Ai_Q_Laceration_Circle::cooldownReductionPerHit":
                        return TooltipText.Get(culture, "ReductionPerEnemy");
                    case "Ai_Q_Laceration_Circle::cooldownReductionMax":
                        return TooltipText.Get(culture, "MaxReduction");
                }
            }

            string raw = expression.raw ?? "";
            if (raw.IndexOf("empower", StringComparison.OrdinalIgnoreCase) >= 0)
                return TooltipText.Get(culture, "ReductionEmpowered");
            if (raw.IndexOf("onCrit", StringComparison.OrdinalIgnoreCase) >= 0)
                return TooltipText.Get(culture, "ReductionOnCrit");
            return TooltipText.Get(culture, "ReductionOnTrigger");
        }

        internal EffectKind Classify(ExpressionData expression)
        {
            var result = EffectKind.None;
            foreach (var node in expression.nodes)
            {
                if (node.type != ExpressionChildNodeType.FieldName)
                    continue;
                // The vanilla tooltip reports a fraction of a previous hit. Its
                // flags follow SetAmountOrigin, and the two targets can differ.
                // Reapplying the same multipliers to this fraction is misleading.
                if (node.value is "Gem_E_Pain::damageRatio" or "Ai_Gem_L_PureWhite_Projectile::damageMultiplier"
                    or "Ai_Gem_R_Accuracy_Projectile::damageRatio" or "Ai_Gem_R_Ricochet::ricochetRatio")
                    return EffectKind.CopiedDamage;
                // Rigidity multiplies the shield amount by these coefficients.
                if (node.value is "Gem_R_Rigidity::coldDamageMultiplier" or "Gem_R_Rigidity::procCoefficientPower")
                    return EffectKind.None;
                // Glacial Core queues shards across separate healing and firing callbacks.
                if (node.value == "Gem_U_GlacialCore::healToDamageRatio")
                    result |= EffectKind.Damage;
                // These are the boss multipliers, not amounts of healing or shielding.
                if (node.value is "Ai_R_ChainReaction::bossAmp" or "Ai_R_FrozenFists_PunchDash::bossAmp" or
                    "Se_R_DangerousTheory::bossAmp" or "Se_R_DangerousTheory::lowAmp")
                    return EffectKind.None;
                // A shield cost and deferred incoming damage both reach DamageData,
                // but neither is outgoing damage to an enemy.
                if (node.value == "Gem_L_Supersymmetry::castDamageHpRatio" ||
                    node.value == "Gem_E_Flexibility::dmgReduceAmount" ||
                    node.value == "Gem_E_Flexibility::divMultiplier" ||
                    node.value == "Gem_E_Flexibility::dmgDivideAmount")
                    return EffectKind.None;
                if (_kinds.TryGetValue(node.value, out var kind))
                    result |= kind;
            }

            return result == EffectKind.Heal || result == EffectKind.Barrier || result == EffectKind.Damage ||
                result == EffectKind.CooldownSeconds || result == EffectKind.CooldownRatio ||
                result == EffectKind.CooldownMultiplier || result == EffectKind.GemCooldownSeconds ||
                result == EffectKind.SharedCooldownSeconds
                ? result
                : EffectKind.None;
        }
    }
}
