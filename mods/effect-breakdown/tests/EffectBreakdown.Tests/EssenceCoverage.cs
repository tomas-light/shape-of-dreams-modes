using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DewInternal;
using EffectBreakdown;

internal static class EssenceCoverage
{
    internal static void Verify(EffectExpressions expressions, Action<bool, string> check)
    {
        // Group the fields used by the game descriptions by the actor that
        // dispatches the effect. Both groups can benefit from passive bonuses.
        void VerifyFields(EffectKind kind, bool fromCast, params string[] fields)
        {
            foreach (string field in fields)
            {
                var expression = new ExpressionData
                {
                    nodes = new List<ExpressionChildNode>
                    {
                        new ExpressionChildNode { type = ExpressionChildNodeType.FieldName, value = field }
                    }
                };
                check(expressions.Classify(expression) == kind &&
                    EffectExpressions.UsesMemoryCast(expression) == fromCast,
                    $"Expected {field} to be {kind}, from cast = {fromCast}.");
            }
        }

        VerifyFields(EffectKind.Damage, false,
            "Gem_C_Responsibility::totalDamage", "Ai_Gem_C_Vengence_Projectile::damage",
            "Ai_Gem_E_Crimson::dmgFactor", "Ai_Gem_E_Fangs_Projectile::damage",
            "Ai_Gem_E_Reflex_IceJet::dmgFactor", "Ai_Gem_L_Embertail_Projectile::damage",
            "Ai_Gem_R_Shock_Lightning::chainDamage", "Ai_Gem_R_Snow_Projectile::damage",
            "Ai_Gem_R_Spiral_Fireball::damage", "Gem_U_GlacialCore::healToDamageRatio");
        VerifyFields(EffectKind.Damage, true,
            "Ai_Gem_U_LastStarlight::tickDamage",
            "Ai_Gem_C_Charcoal_Projectile::normalDamage", "Ai_Gem_C_Charcoal_Projectile::fireDamage",
            "Ai_Gem_C_Sharp_Arrow::arrowDamage", "Ai_Gem_C_Void_Explosion::damage",
            "Ai_E_Aftershock_Damage::dmgFactor", "Ai_Gem_E_Fever_Explosion::dmgFactor",
            "Ai_Gem_E_Insensitivity_Bomb::dmgFactor", "Ai_Gem_E_Insight_Damage::damage",
            "Se_Gem_E_Obsidian_EmpowerAttack::damage", "Ai_Gem_E_Thunder::damage",
            "Gem_E_Twilight::dmgPerStack", "Ai_Gem_L_SolarEye::dmgFactor",
            "Ai_Gem_L_SuppressedArcanum::damage", "Ai_Gem_R_Blade::dmgFactor",
            "Ai_Gem_R_Celestial::starDamage", "Ai_Gem_R_Dusk_Projectile::damage",
            "Gem_R_Frost::damageRatio", "Ai_Gem_R_Glaciate::damage",
            "Se_Gem_R_Hedgehog_Aura::dmgFactor", "Ai_R_Lava_LavaField::dmgFactor",
            "Ai_Gem_R_Scorched_Meteor::dmgFactor", "Ai_Gem_R_Stillness::damage",
            "Se_Gem_R_Wound_Wounded::hitDamage", "Se_Gem_R_Wound_Wounded::explodeDamage");
        VerifyFields(EffectKind.Heal, false,
            "Ai_Gem_E_Crimson::healPerHit", "Gem_R_Blood::healMaxHpRatio", "Gem_R_Glass::healByShieldRatio",
            "Se_Gem_U_SoulPrison_DeathInterrupt::healPerQuality");
        VerifyFields(EffectKind.Heal, true,
            "Se_Gem_Regeneration::healPerTick", "Gem_E_Twilight::healPerStack", "Se_Gem_R_Insatiable::healAmount",
            "Gem_R_Purity::healPerElemental", "Gem_U_GlacialCore::healMaxHealthRatio");
        VerifyFields(EffectKind.Barrier, false,
            "Gem_C_Guidance::shieldRatio", "Gem_R_Rigidity::shieldAmount", "Gem_R_Snow::shieldAmount",
            "Gem_L_Supersymmetry::shieldHpRatio");
        VerifyFields(EffectKind.Barrier, true, "Ai_Gem_L_SuppressedArcanum::shieldAmount");
        VerifyFields(EffectKind.CopiedDamage, false,
            "Ai_Gem_R_Ricochet::ricochetRatio", "Ai_Gem_R_Accuracy_Projectile::damageRatio",
            "Ai_Gem_L_PureWhite_Projectile::damageMultiplier", "Gem_E_Pain::damageRatio");
        VerifyFields(EffectKind.None, false,
            "Gem_R_Rigidity::coldDamageMultiplier", "Gem_R_Rigidity::procCoefficientPower",
            "Gem_L_Supersymmetry::castDamageHpRatio", "Ai_Gem_L_SuppressedArcanum::currentHpSacrificeRatio",
            "Gem_E_Flexibility::divMultiplier", "Gem_E_Flexibility::dmgReduceAmount");
        VerifyFields(EffectKind.CooldownSeconds, false,
            "Gem_E_Fangs::cooldownReductionOnCrit", "Gem_E_Metal::cooldownReduction",
            "Se_Gem_E_Obsidian_EmpowerAttack::reducedCooldown", "Gem_E_Opportunity::reductionAmount",
            "Gem_R_Momentum::reductionAmount");
        VerifyFields(EffectKind.CooldownRatio, false,
            "Gem_R_Epiphany::refundCooldownRatio", "Gem_R_Flow::reduceRatio", "Gem_R_Flow::ultRatio");
        VerifyFields(EffectKind.CooldownMultiplier, false,
            "Gem_C_Efficiency::skillHaste", "Gem_C_Efficiency::reducedRatio", "Gem_E_Direness::maxReducedRatio",
            "Gem_E_Inversion::cooldownAmp", "Gem_L_Embertail::skillHastePerBurning", "Gem_L_Paranoia::skillHaste",
            "Gem_L_Paranoia::reducedRatio", "Gem_R_Lightweight::skillHaste", "Se_Gem_R_Panic::memoryHaste");

        var shield = new EffectVariants(new List<EffectModifier> { new EffectModifier("Arcanum", 1.5f) })
        {
            ColdHit = ("ShieldOnColdHit", new EffectModifier("Rigidity", 1.8f))
        };
        var rows = shield.Rows("Щит на себя", "", CultureInfo.GetCultureInfo("ru-RU")).ToArray();
        check(rows.Length == 2 && rows[0].Modifiers.Count == 1 && rows[1].Label == "Щит при уроне холодом" &&
            rows[1].Modifiers.Count == 2, "A cold hit adds Rigidity once, alongside the low-health shield bonus.");
        shield.Normal.Clear();
        check(shield.Rows("Щит", "", CultureInfo.GetCultureInfo("ru-RU")).Single().Modifiers.Single().Multiplier == 1.8f,
            "The cold shield bonus is visible without another modifier.");
        check(EffectVariants.BloodHealFactor(10, 80) == 0f && EffectVariants.BloodHealFactor(50, 80) == .5f &&
            EffectVariants.BloodHealFactor(90, 80) == 1f && EffectVariants.BloodHealFactor(300, 80) == 1f,
            "Blood cannot spend the last ten quality points, or more than 80 per trigger.");
    }
}
