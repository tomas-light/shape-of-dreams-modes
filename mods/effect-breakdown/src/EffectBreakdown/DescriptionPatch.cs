using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using DewInternal;
using HarmonyLib;
using ShapeOfDreamsMods;
using TMPro;

namespace EffectBreakdown
{
    [HarmonyPatch(typeof(DewLocalization), nameof(DewLocalization.ConvertDescriptionNodesToText))]
    internal static class DescriptionPatch
    {
        private static EffectExpressions _expressions;
        [ThreadStatic]
        private static Layout _layout;
        [ThreadStatic]
        private static string _scalingPercentFormat;
        [ThreadStatic]
        private static (Actor Primary, TooltipBreakdown Breakdown) _section;

        [HarmonyPatch(typeof(UI_TooltipSection), "SetupObjects")]
        private static class TooltipSection
        {
            private static void Prefix(UI_TooltipSection __instance, out (Actor, TooltipBreakdown) __state)
            {
                __state = _section;
                _section = default;
                var objects = __instance.currentObjects;
                for (int i = 0; i < objects.Count; i++)
                {
                    if (objects[i] is SkillTrigger || objects[i] is Gem)
                    {
                        _section = ((Actor)objects[i], new TooltipBreakdown());
                        break;
                    }
                }
            }

            private static void Finalizer((Actor, TooltipBreakdown) __state) => _section = __state;
        }

        private sealed class Layout
        {
            internal readonly IReadOnlyList<LocaleNode> Nodes;
            internal readonly List<TooltipRow> Rows = new List<TooltipRow>();
            internal readonly List<string> InheritedSources = new();
            internal readonly CultureInfo Culture = TooltipCulture();

            internal Layout(IReadOnlyList<LocaleNode> nodes) => Nodes = nodes;
        }

        private static void Prefix(IReadOnlyList<LocaleNode> nodes, DewLocalization.DescriptionSettings settings, out Layout __state)
        {
            __state = _layout;
            _layout = settings.capturedFields == null && (settings.contextObject is SkillTrigger || settings.contextObject is Gem)
                ? new Layout(nodes) : null;
            if (_layout != null && settings.contextObject is SkillTrigger skill)
                CooldownBreakdown.AddRows(_layout.Rows, skill, settings.currentLevel, settings.previousLevel, _layout.Culture);
        }

        private static void Postfix(DewLocalization.DescriptionSettings settings, ref string __result)
        {
            if (_layout == null)
                return;

            var item = (Actor)settings.contextObject;
            if (!LobbyPreview.IsRendering && item is Gem gem && settings.contextEntity is Hero owner &&
                EssenceModifiers.CarriesBonusIntoHeal(gem, owner))
                _layout.InheritedSources.Add(DewLocalization.GetGemName(gem));
            // A socket can be the first item in the section with a calculation.
            if (_layout.Rows.Count > 0 || _layout.InheritedSources.Count > 0)
                __result = (_section.Breakdown ?? new TooltipBreakdown()).Append(__result, _layout.Rows,
                    _layout.Culture, _layout.InheritedSources);
            if (_section.Primary == item && item != null && settings.contextEntity is Hero hero)
                __result = EquippedHint(item, hero).MarkEquipped(__result, _layout.Culture);
        }

        private static FateHint EquippedHint(Actor item, Hero hero)
        {
            if (LobbyPreview.IsRendering || hero == null || hero != DewPlayer.local?.hero)
                return default;
            return item is IItem owned && owned.owner == hero ? DismantlePreview.Get(item, hero) : default;
        }

        // The action bar and the scoreboard both have independent gem tooltips.
        // Keep the socket list in comparisons and upgrade previews.
        [HarmonyPatch(typeof(UI_Tooltip_EquippedGemDescriber), "DoInGameTooltip")]
        private static class SocketList
        {
            private static bool Prefix(UI_Tooltip_EquippedGemDescriber __instance)
            {
                var items = __instance.currentObjects;
                if (items.Count == 0 || !(items[0] is SkillTrigger skill) || skill == null ||
                    !(skill.owner is Hero hero) || !hero.Skill.TryGetSkillLocation(skill, out _))
                    return true;
                if (items.Count != 1 && !(items.Count == 2 && items[1] is Hero))
                    return true;
                __instance.gameObject.SetActive(false);
                return false;
            }
        }

        // The game wraps each socket's description in a localized template. Work on
        // the complete text so the closing parenthesis stays with the description.
        [HarmonyPatch(typeof(UI_Tooltip_EquippedGemDescriber_Item),
            nameof(UI_Tooltip_EquippedGemDescriber_Item.Setup), typeof(Gem), typeof(Hero))]
        private static class EquippedGem
        {
            private static void Postfix(UI_Tooltip_EquippedGemDescriber_Item __instance, Gem gem, Hero hero)
            {
                if (_section.Breakdown == null)
                    return;
                var label = __instance.GetComponent<TextMeshProUGUI>();
                label.text = _section.Breakdown.Socket(EquippedHint(gem, hero).MarkEquipped(label.text, TooltipCulture()));
            }
        }

        private static System.Exception Finalizer(Layout __state, System.Exception __exception)
        {
            _layout = __state;
            return __exception;
        }

        internal static void Initialize(string contentsPath) =>
            _expressions = new EffectExpressions(EffectDiscovery.Read(contentsPath,
                message => UnityEngine.Debug.LogWarning("[Effect Breakdown] " + message)));

        // The game hard-codes P0 for the scaling term, ignoring exp.format.
        // Request precision only while collecting coefficients for our own grid.
        [HarmonyPatch]
        private static class ScalingPercent
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var method in typeof(DewLocalization).GetMethods(BindingFlags.NonPublic | BindingFlags.Static))
                    if (method.Name.StartsWith("<EvaluateAndRenderExpression>g__AppendRender|", StringComparison.Ordinal))
                        yield return method;
            }

            private static string Format() => _scalingPercentFormat ?? "P0";

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                foreach (var instruction in instructions)
                {
                    if (instruction.opcode == OpCodes.Ldstr && instruction.operand is "P0")
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(ScalingPercent), nameof(Format));
                    }
                    yield return instruction;
                }
            }
        }

        private static string ScalingFormula(ExpressionData expression, DewLocalization.DescriptionSettings settings)
        {
            string previous = _scalingPercentFormat;
            try
            {
                _scalingPercentFormat = _layout.Culture.TwoLetterISOLanguageName == "tr" ? "%#,##0.#" : "#,##0.#%";
                return DewLocalization.EvaluateAndRenderExpression(expression, settings, true);
            }
            finally
            {
                _scalingPercentFormat = previous;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(DewLocalization), nameof(DewLocalization.EvaluateAndRenderExpression));
            var replacement = AccessTools.Method(typeof(DescriptionPatch), nameof(Render));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                    instruction.operand = replacement;
                yield return instruction;
            }
        }

        internal static string Render(ExpressionData expression, DewLocalization.DescriptionSettings settings,
            bool showDetails)
        {
            string original = DewLocalization.EvaluateAndRenderExpression(expression, settings, showDetails);
            if (_layout == null)
                return original;

            var kind = _expressions.Classify(expression);
            var hero = settings.contextEntity as Hero;
            if (kind == EffectKind.None || (hero == null || !hero.isActive) && !LobbyPreview.IsRendering)
                return original;

            var skill = settings.contextObject as SkillTrigger;
            var culture = _layout.Culture;
            bool copied = kind == EffectKind.CopiedDamage;
            if (copied && (LobbyPreview.IsRendering || settings.contextObject is not Gem))
                return original;
            string label = EffectLabel(expression, kind, culture, out var element);
            string form = EffectExpressions.FormLabel(expression, culture);
            var gameExpression = expression;
            expression = EffectExpressions.CalculationPrecision(expression, culture, kind);
            string baseline = ReferenceEquals(expression, gameExpression) ? original :
                DewLocalization.EvaluateAndRenderExpression(expression, settings, showDetails);
            if (kind == EffectKind.CooldownRatio || kind == EffectKind.CooldownMultiplier ||
                kind == EffectKind.GemCooldownSeconds)
            {
                AddUnchangedRow(label + form, baseline, culture);
                return original;
            }

            bool shared = kind == EffectKind.SharedCooldownSeconds;
            if (shared)
                kind = EffectKind.CooldownSeconds;
            bool receivedOnly = kind == EffectKind.Barrier && settings.contextObject is Gem_R_Snow;
            var modifiers = copied ? new List<EffectModifier>() : LobbyPreview.IsRendering
                ? LobbyPreview.Modifiers(kind, receivedOnly)
                : EffectModifiers.ForEffect(hero, kind, receivedOnly);
            if (copied || kind == EffectKind.Damage || kind == EffectKind.Heal || kind == EffectKind.Barrier)
            {
                var variants = new EffectVariants(modifiers);
                if (kind == EffectKind.Heal && settings.contextObject is Gem_R_Blood blood)
                {
                    int quality = settings.currentLevel.HasValue ? settings.currentLevel.Value - 1 : blood.quality;
                    float factor = EffectVariants.BloodHealFactor(quality, blood.sacrificedQuality);
                    if (factor == 0f)
                    {
                        AddEffectRow(label, baseline, expression, settings, showDetails,
                            new List<EffectModifier> { new EffectModifier(TooltipText.Get(culture, "BloodQuality"), 0f) }, culture);
                        return original;
                    }
                    if (EffectModifiers.IsModifier(factor))
                        modifiers.Insert(0, new EffectModifier(TooltipText.Get(culture, "BloodQuality"), factor));
                }
                if (!LobbyPreview.IsRendering)
                {
                    var actual = EssenceModifiers.Collect(variants, hero, (Actor)settings.contextObject,
                        kind, element, culture, expression, _layout.InheritedSources);
                    if (actual != element)
                        label = DamageLabel(actual, culture);
                }
                if (skill != null && (kind == EffectKind.Damage || kind == EffectKind.Heal || kind == EffectKind.Barrier))
                {
                    EffectModifiers.AddMemoryModifiers(skill, expression, variants,
                        LobbyPreview.IsRendering ? null : hero, culture);
                    if (kind == EffectKind.Heal && skill is St_R_DangerousTheory)
                        label = TooltipText.Format(culture, "EmpoweredCast", label);
                }
                if (kind == EffectKind.Damage)
                {
                    if (LobbyPreview.IsRendering)
                        LobbyPreview.AddBossDamageModifiers(variants.Boss);
                    else
                        EffectModifiers.AddBossDamageModifiers(hero, variants.Boss);
                }
                bool hasVariants = variants.Boss.Count > 0 || variants.Predation.HasValue ||
                    variants.Empowered.Count > 0 || variants.Recharging.HasValue ||
                    variants.FirstHit.HasValue || variants.Conditional.Count > 0;
                var scaling = hasVariants || variants.Normal.Count > 0 || variants.ColdHit.HasValue
                    ? ReadScaling(expression, settings, showDetails, ref baseline) : null;
                if (scaling != null || (kind == EffectKind.Damage || copied) && hasVariants)
                {
                    if (variants.ColdHit is { } cold)
                        variants.Conditional.Add((TooltipText.Get(culture, cold.LabelKey), cold.Modifier));
                    var table = new DamageBreakdown(variants, EffectExpressions.DamagePart(expression, culture),
                        baseline, culture, modifiers =>
                        {
                            var scaled = EffectExpressions.Scale(expression, modifiers, out bool penalty);
                            string total = DewLocalization.EvaluateAndRenderExpression(scaled, settings,
                                showDetails && scaling == null);
                            string details = showDetails && scaling != null ? ScalingFormula(scaled, settings) : null;
                            return (total, penalty, details);
                        }, copied, scaling);
                    if (table.HasValues)
                    {
                        _layout.Rows.Add(new TooltipRow(label + form, table));
                        // Keep the prose above the table at its normal height.
                        if (scaling != null && showDetails)
                            return ReferenceEquals(expression, gameExpression) ? baseline :
                                DewLocalization.EvaluateAndRenderExpression(gameExpression, settings, false);
                    }
                    return original;
                }
                foreach (var row in variants.Rows(label, form, culture))
                    AddEffectRow(row.Label, baseline, expression, settings, showDetails, row.Modifiers, culture);
                return original;
            }

            AddEffectRow(label + form, baseline, expression, settings, showDetails, modifiers, culture);
            if (shared && modifiers.Count != 0 && AppliesReductionToEssences(hero, skill))
                AddUnchangedRow(TooltipText.Get(culture, "EssenceReduction"), baseline, culture);

            return original;
        }

        // Upgrade comparisons contain multiple levels in a single expression.
        // Without a character's stats the game only provides a formula, not a total.
        private static DamageScaling ReadScaling(ExpressionData expression, DewLocalization.DescriptionSettings settings,
            bool showDetails, ref string baseline)
        {
            if (settings.previousLevel.HasValue || settings.starLevels != null ||
                (settings.contextEntity == null && !settings.stats.HasValue) ||
                string.IsNullOrEmpty(baseline) || !baseline.Contains("<sprite="))
                return null;
            string compact = showDetails
                ? DewLocalization.EvaluateAndRenderExpression(expression, settings, false) : baseline;
            if (!TooltipBreakdown.CleanValue(compact).StartsWith("<sprite=", StringComparison.Ordinal))
                return null;

            var scaling = DamageScaling.Create(ScalingFormula(expression, settings), showDetails);
            if (scaling != null)
                baseline = compact;
            return scaling;
        }

        private static string DamageLabel(ElementalType? element, CultureInfo culture) =>
            TooltipText.Get(culture, element.HasValue ? element.Value + "Damage" : "Damage");

        private static string EffectLabel(ExpressionData expression, EffectKind kind, CultureInfo culture,
            out ElementalType? element)
        {
            element = null;
            switch (kind)
            {
                case EffectKind.Damage:
                    element = EffectExpressions.DamageElement(AdjacentText(expression), culture);
                    return DamageLabel(element, culture);
                case EffectKind.CopiedDamage:
                    return TooltipText.Get(culture, "CopiedDamage");
                case EffectKind.Heal:
                    if (EffectExpressions.InheritsDamageModifiers(expression))
                        return TooltipText.Get(culture, "DamageConversion");
                    var (healBefore, healAfter) = AdjacentText(expression);
                    return TooltipText.Get(culture, TooltipText.Matches(culture, "DamageDealtToken", healAfter) ||
                        TooltipText.Matches(culture, "DamageDealtToken", healBefore) ? "HealFromDamage" : "SelfHeal");
                case EffectKind.Barrier:
                    return TooltipText.Get(culture, "SelfBarrier");
                case EffectKind.CooldownMultiplier:
                    return TooltipText.Get(culture, "CooldownMultiplier");
                case EffectKind.GemCooldownSeconds:
                    return TooltipText.Get(culture, "EssenceReduction");
                case EffectKind.SharedCooldownSeconds:
                    return TooltipText.Get(culture, "MemoryReduction");
                default:
                    return EffectExpressions.CooldownReductionLabel(expression, culture);
            }
        }

        private static readonly char[] SentenceEnds = { '.', '!', '?', '\n', '。', '！', '？' };

        private static (string Before, string After) AdjacentText(ExpressionData expression)
        {
            var before = new StringBuilder();
            var after = new StringBuilder();
            bool found = false;
            foreach (var node in _layout.Nodes)
            {
                if (node.type == LocaleNodeType.Expression)
                {
                    if (found)
                        break;
                    found = ReferenceEquals(node.expressionData, expression);
                    if (!found)
                        before.Clear();
                }
                else if (node.type == LocaleNodeType.Text)
                {
                    string part = node.textData ?? "";
                    if (found)
                    {
                        int stop = part.IndexOfAny(SentenceEnds);
                        after.Append(stop == -1 ? part : part.Substring(0, stop));
                        if (stop != -1 || after.Length >= 90)
                            break;
                    }
                    else
                    {
                        int previousStop = part.LastIndexOfAny(SentenceEnds);
                        if (previousStop != -1)
                            before.Clear();
                        before.Append(part.Substring(previousStop + 1));
                    }
                }
            }
            return found ? (before.ToString(Math.Max(0, before.Length - 90), Math.Min(90, before.Length)), after.ToString())
                : ("", "");
        }

        private static bool AppliesReductionToEssences(Hero hero, SkillTrigger skill)
        {
            if (LobbyPreview.IsRendering)
                return LobbyPreview.AppliesTranquilityToEssences(skill);
            if (hero == null || skill == null)
                return false;

            foreach (var star in hero.Status.GetStatusEffects<Se_Star_Yubar_F_TQ_EssenceCooldown>())
                if (star != null && star.isActive && star.IsSkillRelated(skill))
                    return true;
            return false;
        }

        private static void AddUnchangedRow(string label, string value, CultureInfo culture)
        {
            if (EffectModifiers.GetJellyfish(LobbyPreview.IsRendering) == null)
                return;
            string name = DewLocalization.GetUIValue(nameof(LucidDream_PrudentJellyfish) + "_Name");
            string source = name + " · " + TooltipText.Get(culture, "NoEffect");
            _layout.Rows.Add(new TooltipRow(label, value, value, new[] { source }, false));
        }

        private static void AddEffectRow(string label, string baseline, ExpressionData expression,
            DewLocalization.DescriptionSettings settings, bool showDetails, List<EffectModifier> modifiers, CultureInfo culture)
        {
            if (modifiers.Count == 0)
                return;

            var adjusted = EffectExpressions.Scale(expression, modifiers, out bool penalty);
            string value = DewLocalization.EvaluateAndRenderExpression(adjusted, settings, showDetails);
            if (string.IsNullOrWhiteSpace(value))
                return;

            var sources = new List<string>(modifiers.Count);
            foreach (var modifier in modifiers)
                sources.Add(TooltipBreakdown.FormatModifier(modifier, culture));
            _layout.Rows.Add(new TooltipRow(label, baseline, value, sources, penalty));
        }

        internal static CultureInfo TooltipCulture() => TooltipText.GetCulture(DewSave.profileMain?.language);
    }
}
