using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DewInternal;
using EffectBreakdown;
using ShapeOfDreamsMods;

int checks = 0;
var russian = CultureInfo.GetCultureInfo("ru-RU");
var english = CultureInfo.GetCultureInfo("en-US");
var french = TooltipText.GetCulture("fr-FR");
var japanese = TooltipText.GetCulture("ja-JP");
Check(TooltipBreakdown.FormatModifier(new EffectModifier("Brise", 1f / 1.15f, 15f), french) ==
    "Brise : +15 d’accélération → −13% au temps de recharge", "Haste points and cooldown reduction are formatted in French.");
Check(TooltipText.Get(japanese, "Heading") == "補正込みの計算" && TooltipText.Format(japanese, "Seconds", "4.21") == "4.21秒",
    "Japanese tooltip text and seconds must use the Japanese catalog.");
Check(TooltipText.Get(TooltipText.GetCulture("zh-HK"), "AbilityCooldown") == "技能冷卻時間" &&
    TooltipText.Get(TooltipText.GetCulture("zh-CN"), "AbilityCooldown") == "技能冷却时间" &&
    TooltipText.Get(TooltipText.GetCulture(null), "Heading") == "Modifier breakdown",
    "Chinese script variants and the default language must resolve independently.");
Check(TooltipText.Matches(french, "DarkToken", "Dégâts de Ténèbres") &&
    TooltipText.Matches(japanese, "DamageDealtToken", "ダメージ量の") &&
    TooltipText.Matches(TooltipText.GetCulture("tr-TR"), "LightToken", "Işık Hasarı"),
    "Element and damage-based healing keywords must follow the language of the game description.");
var wounds = new[]
{
    new EffectModifier("Регенерация кожи", 1.18f),
    new EffectModifier("Смертельные раны", 0.5f)
};

var multiplier = TooltipBreakdown.Combine(wounds);
Check(Math.Abs(73 * multiplier - 43.07f) < 0.0001f, "Healing modifiers must multiply.");
string healing = Render(russian, new TooltipRow("Исцеление на себя", "<color=#abcdef>73</color>",
    "<gradient=AP>43</gradient>", new[] { "Регенерация кожи +18%", "Смертельные раны −50%" }, true));
Check(healing.StartsWith("Описание.\n\n<b>Расчёт с модификаторами</b>\n<b>Исцеление на себя</b>  73 → <color=#ff6565>43</color>\n"),
    "Append the calculation below the original description and color only the penalty result.");
Check(healing.IndexOf("Регенерация кожи", StringComparison.Ordinal) > healing.IndexOf("43", StringComparison.Ordinal),
    "Source names go below the result.");

var canceled = new[] { new EffectModifier("Bonus", 2f), new EffectModifier("Penalty", 0.5f) };
Check(TooltipBreakdown.Combine(canceled) == 1f &&
    Render(english, new TooltipRow("Self-healing", "73", "73", new[] { "Bonus +100%", "Penalty −50%" }, false))
        .Contains("Bonus +100% · Penalty −50%"),
    "Canceled effects still appear as separate sources.");
var socketsOnly = new TooltipBreakdown();
Check(socketsOnly.Append("Описание.", new List<TooltipRow>(), russian) == "Описание.",
    "An empty breakdown must leave the tooltip untouched.");
var socketRows = new List<TooltipRow>
{
    new TooltipRow("Исцеление на себя", "17%", "11%", new[] { "Сложность −45%" }, true)
};
var withMemory = new TooltipBreakdown();
string memory = withMemory.Append("Воспоминание.", socketRows, russian);
string socket = withMemory.Append("Эссенция.", socketRows, russian);
Check(socket.StartsWith("Эссенция.\n<b>Исцеление на себя</b>  17% → <color=#ff6565>11%</color>") &&
    socket.Contains("Сложность −45%") &&
    (memory + socket + withMemory.Append("Вторая.", socketRows, russian)).Split("Расчёт с модификаторами").Length == 2,
    "A Memory with multiple sockets keeps one heading and each Essence's calculations.");
Check(socketsOnly.Append("Первая.", socketRows, russian).Contains("Расчёт с модификаторами") &&
    !socketsOnly.Append("Вторая.", socketRows, russian).Contains("Расчёт с модификаторами"),
    "With no Memory rows the first Essence with a calculation owns the only heading.");
Check(new TooltipBreakdown().Append("Эссенция.", socketRows, russian).Contains("Расчёт с модификаторами"),
    "A standalone Essence retains its own heading.");

Check(default(FateHint).MarkEquipped("Описание", russian) == "Описание" &&
    default(FateHint).GroundAction("Разобрать", russian) == "Разобрать",
    "A hero without the star sees the unmodified description and native action.");
Check(FateHint.CheckPool("A", new[] { "A" }) == FateStatus.NoAlternative &&
    FateHint.CheckPool("A", new[] { "B" }) == FateStatus.Replace &&
    FateHint.CheckPool("A", null) == FateStatus.Unknown,
    "A reroll needs another item of the same rarity and a known pool.");
Check(FateHint.CheckPool("A", new[] { "A", "B" }, new HashSet<string> { "B" }) == FateStatus.NoAlternative,
    "An exclusive starting trait cannot replace an Identity Memory.");
var replacement = new FateHint(FateStatus.Replace, 2);
string marked = replacement.MarkEquipped("[Мел] (Урон.)", russian);
const string fateLine = "<size=90%><color=#80ebbe>Можно заменить</color></size>";
string markedMemory = replacement.MarkEquipped(new TooltipBreakdown().Append("Взмах.", socketRows, russian), russian);
Check(markedMemory.StartsWith(fateLine + "\n\nВзмах.\n\n<b>Расчёт с модификаторами</b>") &&
    replacement.MarkEquipped("\nВзмах.", russian) == fateLine + "\n\nВзмах." &&
    replacement.MarkEquipped("", russian) == fateLine,
    "Place the hint before the description and leave exactly one blank line when a description follows.");
Check(marked == fateLine + "\n\n[Мел] (Урон.)" &&
    replacement.GroundAction("Разобрать", russian) == "Заменить" &&
    new FateHint(FateStatus.Replace, 3).MarkEquipped("[Мел] (Урон.)", russian) == marked,
    "An eligible item has a short marker outside the parentheses and no per-item charge counter.");
var separated = new TooltipBreakdown();
Check(separated.Socket(marked) == marked && separated.Socket("Вторая") == "\nВторая" &&
    separated.Socket(marked) == "\n" + marked && new TooltipBreakdown().Socket("Первая") == "Первая",
    "Insert one blank line between socket blocks, with or without a marker, and reset each section.");
Check(new FateHint(FateStatus.AlreadyReplaced, 2).Status == FateStatus.AlreadyReplaced &&
    !new FateHint(FateStatus.AlreadyReplaced, 0).CanReplace,
    "The per-item mark survives exhaustion and the next world's charge refill.");
Check(!new FateHint(FateStatus.CharacterSkill, 2).CanReplace &&
    new FateHint(FateStatus.CharacterSkill, 0).Status == FateStatus.CharacterSkill,
    "Removable Traveler Memories are dismantled even if the star has charges.");
Check(new FateHint(FateStatus.Replace, 0).Status == FateStatus.Exhausted &&
    new FateHint(FateStatus.Unknown, 0).Status == FateStatus.Exhausted &&
    new FateHint(FateStatus.NoAlternative, 2).Status == FateStatus.NoAlternative,
    "Exhausted charges and empty pools never promise a replacement.");
Check(new FateHint(FateStatus.Replace, null).Status == FateStatus.Unknown &&
    !new FateHint(FateStatus.Unknown, 2).CanReplace,
    "A missing counter or an unanswered host query must not imply a replacement.");
var cache = new FateCache();
Check(cache.Query(12, 5, 1, 2, 0f, out var query) == FateStatus.Unknown &&
    query is { ItemId: 12, StarId: 5, Zone: 1, Uses: 2 }, "The first lookup must ask the host.");
var beforeDismantle = new EffectBreakdownFateV1
{
    ItemId = 12, StarId = 5, Zone = 1, Uses = 2, Status = FateStatus.Replace
};
cache.Receive(beforeDismantle, 0.1f);
Check(cache.Query(12, 5, 1, 2, 0.2f, out query) == FateStatus.Replace && query == null,
    "Repeated tooltip refreshes must reuse the host's answer.");
Check(cache.Query(12, 5, 1, 1, 0.3f, out query) == FateStatus.Unknown && query?.Uses == 1,
    "Spending a charge invalidates the previous Identity pool immediately.");
cache.Receive(beforeDismantle, 0.4f);
Check(cache.Query(12, 5, 1, 1, 0.5f, out _) == FateStatus.Unknown,
    "A delayed reply from before a dismantle must not restore a stale replacement.");
cache.Receive(new EffectBreakdownFateV1
    { ItemId = 12, StarId = 5, Zone = 1, Uses = 1, Status = FateStatus.NoAlternative }, 0.6f);
Check(cache.Query(12, 5, 1, 1, 0.7f, out _) == FateStatus.NoAlternative &&
    cache.Query(12, 5, 2, 1, 0.8f, out query) == FateStatus.Unknown && query?.Zone == 2 &&
    cache.Query(12, 6, 2, 1, 0.9f, out query) == FateStatus.Unknown && query?.StarId == 6,
    "A new world or star must trigger a fresh lookup even at the same charge count.");
cache.Receive(new EffectBreakdownFateV1
    { ItemId = 12, StarId = 6, Zone = 2, Uses = 1, Status = FateStatus.Replace }, 1f);
Check(cache.Query(12, 6, 2, 1, 8f, out query) == FateStatus.Unknown && query != null,
    "Without a new confirmation an old answer must expire.");
foreach (string locale in new[] { "en-US", "ru-RU", "de-DE", "es-MX", "fr-FR", "it-IT", "ja-JP", "ko-KR",
             "pl-PL", "pt-BR", "tr-TR", "zh-CN", "zh-TW" })
{
    var culture = TooltipText.GetCulture(locale);
    Check(!TooltipText.Get(culture, "FateAvailable").Any(char.IsDigit) &&
        replacement.GroundAction("", culture).Length > 0 &&
        Enum.GetValues<FateStatus>().Where(s => s != FateStatus.Replace)
            .All(s => new FateHint(s, 2).MarkEquipped("x", culture) == "x" &&
                new FateHint(s, 2).GroundAction("y", culture) == "y"),
        $"Only confirmed replacements change the description and ground action in {locale}.");
    Check(TooltipText.Format(culture, "HealingAlreadyBoosted", "Overload").Contains("Overload") &&
        TooltipText.Get(culture, "DamageConversion").Length > 0 &&
        TooltipText.Get(culture, "HealOnColdHit").Length > 0 &&
        TooltipText.Get(culture, "ShieldOnColdHit").Length > 0,
        $"The damage-based healing note must identify its source in {locale}.");
    Check(new[] { "EmpoweredCast", "EssenceOnCooldown", "AfterRecharge", "EmpoweredFirstHit",
            "AgainstHunter", "BossOrHunter", "TargetHealth", "OwnerHealth", "AfterSacrifice" }
        .All(key => TooltipText.Format(culture, key, "123").Contains("123")) &&
        new[] { "NearbyTarget", "ColdOrControlled", "OneFireStack", "InLava", "FireInLava", "BombFireStack", "CopiedDamage", "NewTargetBonus", "BloodQuality", "FullStrength" }
            .All(key => TooltipText.Get(culture, key).Length > 0),
        $"The cast and target labels must preserve their arguments in {locale}.");
}
var unreadable = new List<string>();
var discovered = EffectDiscovery.Read(Path.Combine(AppContext.BaseDirectory, "Dew.Contents.dll"), unreadable.Add);
var expressions = new EffectExpressions(discovered);
EssenceCoverage.Verify(expressions, Check);
Check(expressions.Classify(Expression("Ai_C_BeamOfLight::tickHeal", "Ai_C_BeamOfLight::tickInterval")) ==
    EffectKind.Heal, "The per-second healing expression must be recognized.");
Check(expressions.Classify(Expression("Se_Gem_Regeneration::healPerTick", "Se_Gem_Regeneration::totalTicks")) ==
    EffectKind.Heal, "The essence healing expression must be recognized.");
Check(expressions.Classify(Expression("Ai_C_FlashFreeze::shieldAmount")) ==
    EffectKind.Barrier, "The barrier amount must be recognized.");
Check(expressions.Classify(Expression("Ai_C_BeamOfLight::tickDamage", "Ai_C_BeamOfLight::tickInterval")) ==
    EffectKind.Damage, "The adjacent expression must be classified independently as damage.");
Check(expressions.Classify(Expression("Ai_C_FlashFreeze::shieldDuration")) ==
    EffectKind.None, "Barrier duration must remain untouched.");

Check(expressions.Classify(Expression("Ai_R_SanctuaryOfEl_Ground::startShield")) ==
    EffectKind.Barrier, "Sanctuary of El's initial barrier must be recognized.");
Check(expressions.Classify(Expression("Ai_R_SanctuaryOfEl_Ground::shieldDuration")) ==
    EffectKind.None, "Sanctuary of El's barrier duration must remain untouched.");

Check(expressions.Classify(Expression("Gem_R_Snow::shieldAmount")) ==
    EffectKind.Barrier, "Snow's HealData feeds the barrier processors.");

DiscoveryFixture.Verify();
static float JellyfishHasteFactor(float points) => 0.5f + 0.5f / (1f + points * 0.01f);
var breezeModifiers = TooltipBreakdown.HasteModifiers(new[] { ("Лёгкий ветерок", 15f) }, JellyfishHasteFactor).ToArray();
string breeze = TooltipBreakdown.FormatModifier(breezeModifiers[0], russian);
Check(breeze == "Лёгкий ветерок: +15 к ускорению → −6,5% ко времени перезарядки",
    "A haste source must display both its flat points and its effective reduction.");
var combinedHaste = TooltipBreakdown.HasteModifiers(new[] { ("Breeze", 15f), ("Second star", 10f) }, JellyfishHasteFactor).ToArray();
Check(TooltipBreakdown.FormatModifier(combinedHaste[1], english) ==
    "Second star: +10 haste → −3.7% cooldown time" &&
    Math.Abs(TooltipBreakdown.Combine(combinedHaste) - JellyfishHasteFactor(25f)) < 0.000001f,
    "Successive haste contributions must describe the combined result without stacking independent percentages.");
var liveHaste = TooltipBreakdown.HasteModifiers(new[] { ("Breeze", 15f) }, JellyfishHasteFactor, 10f, "Other haste").ToArray();
Check(TooltipBreakdown.FormatModifier(liveHaste[1], english) == "Breeze: +15 haste → −5.7% cooldown time" &&
    Math.Abs(TooltipBreakdown.Combine(liveHaste) - JellyfishHasteFactor(25f)) < 0.000001f,
    "A star's contribution must account for haste the hero already has from other sources.");
string cooldowns = Render(russian,
    new TooltipRow("Перезарядка навыка", "4,5 с", "4,2 с", new[] { breeze }, false),
    new TooltipRow("Урон тьмы по боссу", "245%", "284,2%", new[] { "Отважный претендент +16%" }, false),
    new TooltipRow("Сокращение перезарядки при усилении", "50%", "50%", new[] { "Осторожная медуза · не влияет" }, false));
Check(cooldowns.Contains("Перезарядка навыка</b>  4,5 с → 4,2 с") &&
    !cooldowns.Contains("#ff6565"), "A shorter cooldown and an increased damage result must use the default color.");
Check(cooldowns.Contains("Урон тьмы по боссу</b>  245% → 284,2%"), "A boss condition belongs in the row label.");
Check(cooldowns.Contains("Сокращение перезарядки при усилении</b>  50% → 50%") &&
    cooldowns.Contains("Осторожная медуза · не влияет"), "An unchanged proc reduction must have its own row and source.");
Check(EffectExpressions.FormLabel(Expression("Ai_Q_Laceration_Dash::dmgFactor"), russian) == " · красная форма" &&
    EffectExpressions.FormLabel(Expression("Ai_Q_Laceration_Circle::slashDamage"), russian) == " · синяя форма" &&
    EffectExpressions.FormLabel(Expression("Ai_Q_Laceration_Circle::slashDamage"), japanese) == " · 青型",
    "Laceration's damage lines must keep their form names.");
var onCrit = Expression("Gem_E_Fangs::cooldownReductionOnCrit");
onCrit.raw = "cooldownReductionOnCrit";
var onEmpoweredCast = Expression("Ai_C_DarkBolt::empoweredCooldownReductionRatio");
onEmpoweredCast.raw = "empoweredCooldownReductionRatio";
Check(EffectExpressions.CooldownReductionLabel(onCrit, russian) == "Сокращение перезарядки при критическом ударе" &&
    EffectExpressions.CooldownReductionLabel(onEmpoweredCast, english) == "Cooldown reduction on empowered cast",
    "Critical hits and empowered casts must have distinct trigger labels.");
var perHit = Expression("Ai_Q_Laceration_Circle::cooldownReductionPerHit");
var maximum = Expression("Ai_Q_Laceration_Circle::cooldownReductionMax");
var jellyfish = new[] { "Осторожная медуза · не влияет" };
string blueForm = Render(russian,
    new TooltipRow(EffectExpressions.CooldownReductionLabel(perHit, russian) + EffectExpressions.FormLabel(perHit, russian),
        "15%", "15%", jellyfish, false),
    new TooltipRow(EffectExpressions.CooldownReductionLabel(maximum, russian) + EffectExpressions.FormLabel(maximum, russian),
        "60%", "60%", jellyfish, false));
Check(expressions.Classify(perHit) == EffectKind.CooldownRatio && expressions.Classify(maximum) == EffectKind.CooldownRatio &&
    blueForm.Contains("Сокращение за каждого поражённого врага · синяя форма</b>  15% → 15%") &&
    blueForm.Contains("Максимальное сокращение · синяя форма</b>  60% → 60%") && !blueForm.Contains("· эффект "),
    "Laceration's per-hit reduction and cap must have distinct labels and keep their values.");
Check(Render(english, new TooltipRow("Ability cooldown", "8 s", "10 s", new[] { "Penalty +25%" }, true))
    .Contains("→ <color=#ff6565>10 s</color>"), "A longer cooldown must be red.");
Check(Render(english, new TooltipRow("Cooldown reduction on trigger", "4 s", "2,8 s", new[] { "Penalty −30%" }, true))
    .Contains("→ <color=#ff6565>2,8 s</color>"), "A smaller reduction must be red even though its result is shorter.");
Check(Render(english, new TooltipRow("Cold damage", "100%", "120%", new[] { "Bonus +20%" }, false),
    new TooltipRow("Cold damage", "200%", "240%", new[] { "Bonus +20%" }, false))
    .Contains("Cold damage · effect 2"), "Separate hits must not share an ambiguous label.");
Check(expressions.Classify(Expression("Gem_R_Flow::reduceRatio")) == EffectKind.CooldownRatio,
    "Flow passes a ratio to the game, so flat cooldown reduction penalties do not apply.");
Check(expressions.Classify(Expression("Ai_C_DarkSpear::dmgFactor")) == EffectKind.Damage,
    "Dark Spear's tooltip references a damage field inherited from a base class.");
Check(expressions.Classify(Expression("Ai_C_Starfall::dmgPerStar")) == EffectKind.Damage,
    "Starfall passes its tooltip damage to a projectile field before the hit.");
Check(expressions.Classify(Expression("Ai_C_Starfall::baseCount")) == EffectKind.None,
    "Starfall's projectile count must remain separate from damage.");
Check(EffectExpressions.DamageElement(("наносит ", " урона от света"), russian) == ElementalType.Light &&
    EffectExpressions.DamageElement(("Dégâts de lumière ", ""), french) == ElementalType.Light &&
    EffectExpressions.DamageElement(("наносит ", " урона светом"), russian) == ElementalType.Light &&
    EffectExpressions.DamageElement(("наносит ", " урона"), russian) == null,
    "Light damage is recognized on either side of the amount. Unspecified damage keeps its generic label.");
Check(EffectExpressions.ShatterUsesLight(ElementalType.Light, DescriptionTags.Fire, false, false, false) == true &&
    EffectExpressions.ShatterUsesLight(ElementalType.Dark, DescriptionTags.Light, false, false, false) == false &&
    EffectExpressions.ShatterUsesLight(null, DescriptionTags.Light | DescriptionTags.Heal, false, false, false) == true &&
    EffectExpressions.ShatterUsesLight(null, DescriptionTags.Light | DescriptionTags.Fire, false, false, false) == null &&
    EffectExpressions.ShatterUsesLight(null, DescriptionTags.None, false, false, false) == false,
    "Shatter checks the hit element first and never guesses between two plausible bonuses.");
Check(EffectExpressions.ConvertedElement(ElementalType.Light, true, false, true) == ElementalType.Cold &&
    EffectExpressions.ConvertedElement(ElementalType.Fire, false, true, true) == ElementalType.Light &&
    EffectExpressions.ConvertedElement(ElementalType.Light, false, false, true) == ElementalType.Dark &&
    EffectExpressions.ConvertedElement(ElementalType.Light, true, true, false) == null &&
    EffectExpressions.ShatterUsesLight(null, DescriptionTags.Dark, false, false, true) == true &&
    EffectExpressions.ShatterUsesLight(null, DescriptionTags.Light, true, true, true) == null,
    "Sulfur and Abyss precede Inversion. Conflicting overrides cannot imply a guaranteed Light hit.");

var stars = new EffectVariants(new List<EffectModifier>());
stars.Boss.Add(new EffectModifier("Отважный претендент", 1.16f));
var shatter = new EffectModifier("Эссенция повреждения", 1.72f);
var unmodified = stars.Rows("Урон света", "", russian).Single();
Check(unmodified.Label == "Урон света по боссу" && TooltipBreakdown.Combine(unmodified.Modifiers) == 1.16f,
    "A boss-only bonus needs no duplicate row against a normal target.");
stars.Empowered.Add(shatter);
var starRows = stars.Rows("Урон света", "", russian).ToArray();
Check(starRows.Select(r => r.Label).SequenceEqual(new[] { "Урон света по боссу",
        "Урон света · усиленное применение", "Урон света по боссу · усиленное применение" }) &&
    Math.Abs(688f * TooltipBreakdown.Combine(starRows[1].Modifiers) - 1183.36f) < .001f &&
    Math.Abs(TooltipBreakdown.Combine(starRows[2].Modifiers) - 1.9952f) < .0001f &&
    stars.Normal.Count == 0 && stars.Boss.Count == 1 && starRows[0].Modifiers.Count == 1,
    "Shatter at 100% quality multiplies a single Light star and stacks with the boss bonus only when empowered.");
stars.Empowered.Clear();
stars.Recharging = new EffectModifier(TooltipText.Format(russian, "EssenceOnCooldown", shatter.Name), 1.72f);
Check(TooltipBreakdown.FormatModifier(stars.Rows("Урон света", "", russian).ElementAt(1).Modifiers.Single(), russian)
    == "Эссенция повреждения (перезаряжается) +72%", "Show the preview and its cooldown together.");
var stacked = new EffectVariants(new List<EffectModifier> { new EffectModifier("Faith", 4.592f) });
stacked.Empowered.Add(new EffectModifier("Overload", 1.45f));
stacked.Recharging = stars.Recharging;
var castRows = stacked.Rows("Damage", "", english).ToArray();
Check(castRows.Length == 3 && castRows[0].Modifiers.Count == 1 && castRows[1].Modifiers.Count == 2 &&
    castRows[2].Modifiers.Count == 3 && castRows[2].Label == "Damage · after recharge" &&
    Math.Abs(TooltipBreakdown.Combine(castRows[2].Modifiers) - 4.592f * 1.45f * 1.72f) < .0001f,
    "Faith persists on every hit. A recharging Shatter cannot be counted in the currently empowered cast.");
var predator = new EffectVariants(new List<EffectModifier> { new EffectModifier("Lightweight", .6f) })
    { Predation = new EffectModifier("Predation", 1.4f) };
Check(predator.Rows("Урон", "", russian).Last().Label == "Урон по боссу или охотнику",
    "Predation alone groups bosses and hunters.");
predator.Boss.AddRange(stars.Boss);
predator.Conditional.Add(("nearby", new EffectModifier("Confidence", 1.4f)));
predator.Conditional.Add(("low HP", new EffectModifier("Contempt", 1.5f)));
var targets = predator.Rows("Урон", "", russian).ToArray();
Check(targets.Length == 5 && targets[1].Label == "Урон по боссу" && targets[2].Label == "Урон по охотнику" &&
    Math.Abs(TooltipBreakdown.Combine(targets[1].Modifiers) - .6f * 1.16f * 1.4f) < .0001f &&
    targets.Skip(2).All(r => r.Modifiers.Count == 2),
    "Hunters do not receive the boss star. Independent target conditions preserve global damage penalties.");
var closeHit = new EffectVariants(new List<EffectModifier> { new EffectModifier("Faith", 4.592f) });
closeHit.Empowered.Add(new EffectModifier("Overload", 2.17f));
closeHit.Conditional.Add(("nearby", new EffectModifier("Confidence", 1.4f)));
closeHit.Conditional.Add(("in lava", new EffectModifier("Lava", 1.3f)));
var examples = closeHit.Rows("Damage", "", english).ToArray();
Check(examples.Length == 6 && examples[4].Label == "Damage · nearby · empowered cast" &&
    Math.Abs(TooltipBreakdown.Combine(examples[4].Modifiers) - 4.592f * 2.17f * 1.4f) < .0001f &&
    examples[5].Modifiers.All(m => m.Name != "Confidence") && examples[1].Modifiers.Count == 2,
    "Each condition has a separate empowered example, without assuming the other condition also applies.");
Check(EffectExpressions.FormLabel(Expression("Gem_R_Rigidity::shieldAmount"), russian).Contains("полной силе") &&
    EffectExpressions.FormLabel(Expression("Gem_R_Rigidity::shieldDuration"), russian).Length == 0,
    "Label the shield amount as a full-strength proc, not the duration.");
var chainReaction = new EffectVariants(new List<EffectModifier>()) { Predation = predator.Predation };
chainReaction.Boss.Add(new EffectModifier("Цепная реакция", 3f));
var chainTargets = chainReaction.Rows("Урон", "", russian).ToArray();
Check(chainTargets.Length == 2 && chainTargets[0].Label == "Урон по боссу" &&
    Math.Abs(TooltipBreakdown.Combine(chainTargets[0].Modifiers) - 4.2f) < .0001f &&
    chainTargets[1].Label == "Урон по охотнику" && TooltipBreakdown.Combine(chainTargets[1].Modifiers) == 1.4f,
    "Chain Reaction's own boss bonus stacks with Predation, even with no boss star. Hunters only receive Predation.");
Check(expressions.Classify(Expression("Ai_R_ChainReaction::dmgFactor", "Ai_R_ChainReaction::tickInterval")) == EffectKind.Damage &&
    expressions.Classify(Expression("Ai_R_ChainReaction::healPerEnemy")) == EffectKind.Heal &&
    expressions.Classify(Expression("Ai_R_FrozenFists_PunchDash::shieldPerHit")) == EffectKind.Barrier &&
    expressions.Classify(Expression("Se_R_DangerousTheory::healAmount")) == EffectKind.Heal &&
    expressions.Classify(Expression("Se_R_DangerousTheory::bossAmp")) == EffectKind.None &&
    expressions.Classify(Expression("Ai_R_FrozenFists_PunchDash::dmgFactor")) == EffectKind.Damage &&
    expressions.Classify(Expression("Ai_R_ChainReaction::bossAmp")) == EffectKind.None &&
    expressions.Classify(Expression("Ai_R_FrozenFists_PunchDash::bossAmp")) == EffectKind.None,
    "Bonus percentages must not appear as healing or shield amounts in the same tooltip.");
Check(Math.Abs(EffectVariants.CrucibleAmp(13, .042f, .42f) - .126f) < .0001f &&
    EffectVariants.CrucibleAmp(0, .042f, .42f) == 0 && EffectVariants.CrucibleAmp(44, .042f, .42f) == .42f,
    "Crucible recovers stacks from the rounded synced display and respects its cap.");
Check(EffectVariants.GoldAmp(1, .03f, .12f) == 0 &&
    Math.Abs(EffectVariants.GoldAmp(1000, .03f, .12f) - 1.164f) < .0001f,
    "Heart of Gold uses the gold left after paying the cast cost, including the minimum of one.");
var chalk = new EffectModifier("Talc", 1f, flat: 240f);
var talc = new EffectVariants(new List<EffectModifier>()) { FirstHit = (chalk, true) };
var firstHit = talc.Rows("Damage", "", english).Single();
Check(firstHit.Label.Contains("first empowered hit per target") &&
    TooltipBreakdown.FormatModifier(firstHit.Modifiers.Single(), english) == "Talc +240",
    "Talc adds damage once per target and never displays its AP coefficient as a multiplier.");
talc.Recharging = shatter;
var independent = talc.Rows("Damage", "", english).ToArray();
Check(independent.Length == 3 && independent[0].Modifiers.Single().Flat == 240f &&
    independent[2].Label.EndsWith("after recharge") && independent[2].Modifiers.Count == 2,
    "When Talc is ready, its first hit is available before Shatter finishes recharging.");
talc.FirstHit = (chalk, false);
Check(talc.Rows("Damage", "", english).Count() == 2 &&
    talc.Rows("Damage", "", english).Last().Label.EndsWith("after recharge"),
    "A recharging Talc only participates in the preview after recharge.");
var originalStar = Expression("Ai_C_Starfall::dmgPerStar");
originalStar.format = "#,##0";
var scaled = EffectExpressions.Scale(originalStar, new[] { shatter, chalk }, out bool penalty);
Check(scaled.nodes.First().value == "(" && scaled.nodes.Last().value == "+240)*1.72" &&
    !penalty && scaled.format == "#,##0" && originalStar.nodes.Count == 1 && originalStar.format == "#,##0",
    "The expression must add Talc before Shatter, use a decimal point, and preserve the original tooltip.");
Check(EffectExpressions.Scale(originalStar, predator.Normal, out penalty).nodes.Last().value == ")*0.6" && penalty,
    "Flat damage is absent on subsequent hits.");
var theory = EffectExpressions.Scale(Expression("Se_R_DangerousTheory::damageAmount"),
    new[] { chalk, shatter, new EffectModifier("Dangerous Theory", 2f, beforeFlat: true) }, out _);
Check(theory.nodes.First().value == "((" && theory.nodes.Last().value == ")*2+240)*1.72",
    "Dangerous Theory multiplies its own base damage before Talc. Shatter scales the whole hit.");
Check(EffectVariants.TheoryEmpowered(.3f, .6f, false) && EffectVariants.TheoryEmpowered(.61f, .6f, false) &&
    !EffectVariants.TheoryEmpowered(.63f, .6f, false) && !EffectVariants.TheoryEmpowered(.5f, .4f, false) &&
    EffectVariants.TheoryEmpowered(.9f, .4f, true),
    "Dangerous Theory uses the equipped threshold and the effect's tolerance. Restricted casts are always empowered.");
var lowHealthTheory = EffectExpressions.Scale(Expression("Se_R_DangerousTheory::damageAmount"),
    new[] { new EffectModifier("Low HP", 2f, beforeFlat: true), chalk,
        new EffectModifier("Boss", 2f, beforeFlat: true), shatter }, out _);
Check(lowHealthTheory.nodes.Last().value == ")*4+240)*1.72",
    "At low health, both Dangerous Theory multipliers must apply before Talc and Shatter.");
Check(EffectVariants.ClawAmp(1f, .3f, 2f) == 0f &&
    Math.Abs(EffectVariants.ClawAmp(.65f, .3f, 2f) - 1f) < .0001f &&
    EffectVariants.ClawAmp(.1f, .3f, 2f) == 2f,
    "Disintegrating Claw scales damage and healing with missing health and caps at its threshold.");
var beamDps = Expression("Ai_C_BeamOfLight::tickDamage", "Ai_C_BeamOfLight::tickInterval");
beamDps.nodes.Insert(1, new ExpressionChildNode { type = ExpressionChildNodeType.Expression, value = "/" });
var multiHit = Expression("Ai_C_Whirlwind::dmgFactor");
multiHit.nodes.Add(new ExpressionChildNode { type = ExpressionChildNodeType.Expression, value = "*2" });
var ratio = Expression("Ai_C_Example::damageRatio");
ratio.format = "P0";
Check(!EffectExpressions.CanReceiveFirstHitBonus(Expression("Ai_Gem_R_Celestial::starDamage")) &&
    !EffectExpressions.CanReceiveFirstHitBonus(Expression("Se_Gem_R_Wound_Wounded::hitDamage")) &&
    EffectExpressions.CanReceiveFirstHitBonus(Expression("Se_Gem_R_Wound_Wounded::explodeDamage")),
    "Only the explosion can reach a new target after the hit that triggered the mark or star.");
Check(EffectExpressions.CanReceiveFirstHitBonus(originalStar) && !EffectExpressions.CanReceiveFirstHitBonus(beamDps) &&
    !EffectExpressions.CanReceiveFirstHitBonus(multiHit) && !EffectExpressions.CanReceiveFirstHitBonus(ratio) &&
    !EffectExpressions.CanReceiveFirstHitBonus(Expression("Se_C_Hemorrhage::totalDamage")) &&
    !EffectExpressions.CanReceiveFirstHitBonus(Expression("Ai_U_BeamOfBalance::enemyDamagePerSecond")),
    "A flat amount per first hit must never be added to a percentage, a total, or damage per second.");
foreach (var (initial, followUp) in new[]
{
    ("Ai_E_SearingCharge::firstHitDmgAmount", "Ai_E_SearingCharge::secondHitDmgAmount"),
    ("Ai_E_ClutchesOfMalice_ReachAndPull::firstDmgFactor", "Ai_E_ClutchesOfMalice_ReachAndPull::secondDmgFactor"),
    ("Ai_L_MentalCorruption_Projectile::initDamageAmount", "Se_L_MentalCorruption::tickDamageAmount")
})
{
    Check(expressions.Classify(Expression(initial)) == EffectKind.Damage &&
        expressions.Classify(Expression(followUp)) == EffectKind.Damage &&
        EffectExpressions.CanReceiveFirstHitBonus(Expression(initial)) &&
        !EffectExpressions.CanReceiveFirstHitBonus(Expression(followUp)),
        $"Talc must not be applied a second time to {followUp}. Shatter still applies.");
}
Check(EffectExpressions.CanReceiveFirstHitBonus(Expression("Se_R_Frostbite_EmpowerAttacks::secondDmg")),
    "Frostbite's second attack can strike a new enemy for the first time.");
Check(EffectExpressions.IsCastEffect(originalStar) &&
    EffectExpressions.IsCastEffect(Expression("Ai_Q_MoonlightPact_Land::dmgFactor")) &&
    !EffectExpressions.IsCastEffect(Expression("Ai_Q_MoonlightPact_Fenrir_Atk::dmgFactor")) &&
    !EffectExpressions.IsCastEffect(Expression("Ai_L_SmallMoltenCore_Dragon_Atk::damage")) &&
    !EffectExpressions.IsCastEffect(Expression("Ai_L_SmallMoltenCore_Dragon_Atk::healMaxHpRatio")),
    "Passive companion attacks and heals are independent of a Memory cast. Fenrir's landing is part of the cast.");
Check(expressions.Classify(Expression("Gem_L_Supersymmetry::castDamageHpRatio")) == EffectKind.None &&
    expressions.Classify(Expression("Gem_E_Flexibility::dmgReduceAmount")) == EffectKind.None &&
    expressions.Classify(Expression("Gem_E_Flexibility::divMultiplier")) == EffectKind.None,
    "Apathy and boss damage bonuses must not modify a shield cost or deferred incoming damage.");
Check(expressions.Classify(Expression("Ai_C_IceClaw::dmgFactor")) == EffectKind.Damage &&
    expressions.Classify(Expression("Ai_C_IceClaw_Second::dmgFactor")) == EffectKind.Damage,
    "Both Ice Claw stages inherit the damage field.");
var paired = new EffectVariants(new List<EffectModifier>()) { FirstHit = (chalk, true) };
paired.Empowered.Add(new EffectModifier("Перегрузка", 2f));
paired.Boss.Add(new EffectModifier("Претендент", 1.16f));
DamageScalingTests.Run(Check);
Check(TooltipBreakdown.GroupThousands("<sprite=1>2045% / 1,234,567.8% / 1.235,5%") ==
    "<sprite=1>2 045% / 1 234 567.8% / 1 235,5%" &&
    TooltipBreakdown.GroupThousands("1 763% / %2045 / 999,9%") == "1 763% / %2 045 / 999,9%",
    "Use non-breaking groups of three without changing the decimal separator, icon tags or percent order.");
Check(TooltipBreakdown.FormatModifier(new EffectModifier("Мел", 1f, flat: 270.6f), russian) == "Мел +271" &&
    TooltipBreakdown.FormatModifier(new EffectModifier("Вера", 4.592f), russian) == "Вера +359,2%" &&
    TooltipBreakdown.FormatNumber(1.83f, russian) == "1,8" && TooltipBreakdown.FormatNumber(4f, english) == "4",
    "Round flat bonuses to whole values and omit trailing zeros on percentages and seconds.");
string Display(string format, EffectKind kind, float value)
{
    var input = Expression("Amount");
    input.format = format;
    return value.ToString(EffectExpressions.CalculationPrecision(input, russian, kind).format, russian);
}
Check(Display("#,##0.##", EffectKind.Damage, 838.5f) == "839" &&
    Display("#,##0.#", EffectKind.Barrier, 103.9f) == "104" &&
    Display("#,##0", EffectKind.CooldownSeconds, 2.83f) == "2,8" &&
    Display("#,##0.##", EffectKind.SharedCooldownSeconds, .35f) == "0,4" &&
    Display("#,##0'%'", EffectKind.CopiedDamage, 64.96f) == "65%" &&
    Display("'%'#,##0.#", EffectKind.CooldownRatio, 30.19f) == "%30,2" &&
    Display("#,##0.##%", EffectKind.Heal, .1858f) == "18,6%",
    "Use the correct units for hit points, seconds, percent ratios and already scaled percentages.");
TooltipRow Damage(EffectVariants effects, float value, string field = "", string label = "Урон холода",
    string prefix = "<sprite=1><sprite=3>") =>
    new TooltipRow(label, new DamageBreakdown(effects, EffectExpressions.DamagePart(Expression(field), russian),
        prefix + value.ToString(russian), russian, mods =>
        {
            var factor = TooltipBreakdown.Combine(mods);
            return (prefix + ((value + mods.Sum(m => m.Flat)) * factor).ToString("#,##0", russian), factor < 1f, null);
        }));
string clawTable = Render(russian, Damage(paired, 100, "Ai_C_IceClaw::dmgFactor"),
    Damage(paired, 200, "Ai_C_IceClaw_Second::dmgFactor"));
string spaced = Render(russian,
    new TooltipRow("Перезарядка", "8", "4", new[] { "Ускорение" }, false),
    Damage(paired, 100), Damage(paired, 200), socketRows[0]);
const string groupGap = "\n<line-height=55%>\n</line-height>";
Check(spaced.Split(groupGap).Length == 3 &&
    spaced.Contains("Ускорение</color></size>" + groupGap + "<b>Урон холода") &&
    spaced.Contains(groupGap + "<b>Исцеление на себя") &&
    !clawTable.Contains(groupGap),
    "Add a half-line only between groups, never inside the damage table or before a source.");
Check(clawTable.Contains("1-й взмах") && clawTable.Contains("2-й взмах") &&
    clawTable.Split("<pos=32%>").Length == 5 && clawTable.Split("Претендент").Length == 2 &&
    clawTable.Split("Перегрузка").Length == 2 && clawTable.Split("Talc").Length == 2 &&
    clawTable.Split("<sprite=1>").Length == 2 && !clawTable.Contains("эффект "),
    "Two swings share three cast rows, stat icons and a single list of modifiers.");
Check(clawTable.Contains("100 / <color=#ffd281>116</color>") &&
    clawTable.Contains("400 / <color=#ffd281>464</color>") &&
    clawTable.Contains("680 / <color=#ffd281>789</color>") &&
    clawTable.Contains("880 / <color=#ffd281>1 021</color>"),
    "Normal, empowered and first hits must keep the matching boss values for each swing.");
string generic = Render(russian, Damage(paired, 10), Damage(paired, 20), Damage(paired, 30));
Check(generic.Contains("эффект 1") && generic.Contains("эффект 2") && generic.Contains("эффект 3") &&
    generic.Split("Урон холода").Length == 3, "Unnamed effects use the same layout and stable numbering.");
string different = Render(russian, Damage(paired, 10), Damage(chainReaction, 20));
Check(!different.Contains("<pos=") && different.Contains("Босс") && different.Contains("Охотник") &&
    different.Contains("84</color> / <color=#9edaff>28</color>") && different.Split("Predation").Length == 2,
    "The Hunter column excludes the boss bonus. Hits with different modifiers cannot share a table.");
string wide = Render(russian, Damage(paired, 1000000000), Damage(paired, 2000000000));
var copy = new EffectVariants(new List<EffectModifier>()) { Predation = new EffectModifier("Хищник", 1.4f) };
string CopyPreview() => Render(russian, new TooltipRow("Повторный урон",
    new DamageBreakdown(copy, null, "40%", russian, mods =>
        ((40f * TooltipBreakdown.Combine(mods)).ToString("0.#", russian) + "%", false, null), copied: true)));
string newTarget = CopyPreview();
Check(newTarget.Contains("40% / <color=#ffd281>56%</color>") &&
    newTarget.Contains(TooltipText.Get(russian, "NewTargetBonus")) &&
    copy.Scenarios().Single().Common.Count == 0,
    "Predation applies only to a new qualifying target, never to the copy's baseline.");
string LavaCopy(bool sulfur, bool abyss, bool invert) => EffectExpressions.LavaCondition(
    EffectExpressions.ConvertedElement(null, sulfur, abyss, invert), true, sulfur, abyss, invert);
Check(LavaCopy(false, false, false) == "FireInLava" && LavaCopy(false, false, true) == "FireInLava" &&
    LavaCopy(true, false, false) == "InLava" && LavaCopy(true, false, true) == null &&
    LavaCopy(false, true, false) == null && LavaCopy(false, true, true) == null &&
    LavaCopy(true, true, true) == null && LavaCopy(true, true, false) == "FireInLava",
    "Lava depends on the final element of the redirected hit, with no repeat of the conversion bonus.");
copy.Conditional.Add((TooltipText.Get(russian, "FireInLava"), new EffectModifier("Лава", 1.3f)));
Check(CopyPreview().Contains("огненный удар по цели в лаве  52%"), "A new victim's Lava applies to a 40% fire copy.");
copy.Normal.Add(new EffectModifier("Цветение", .3f));
Check(CopyPreview().Contains("40% → 12% / <color=#ffd281>16,8%</color>"),
    "Blossom repeats even if all target bonuses were already present in the original hit.");
Check(!wide.Contains("<pos=") && wide.Contains("эффект 2"), "Long values must flow instead of overlapping.");
string conditional = Render(russian, Damage(predator, 100));
Check(conditional.Contains("<color=#ff6565>60</color>") && conditional.Contains("nearby") &&
    conditional.Contains("low HP") && conditional.Split("Lightweight").Length == 2,
    "Independent conditions retain the penalty and list shared modifiers once.");
Check(Render(russian, Damage(stacked, 100)).Contains("После перезарядки") &&
    Render(russian, Damage(talc, 100)).Contains("Первый по цели после перезарядки"),
    "Current and recharged effects remain distinct in compact damage rows.");
Check(expressions.Classify(Expression("Ai_C_IceClaw::healRatio")) == EffectKind.Heal &&
    EffectExpressions.InheritsDamageModifiers(Expression("Ai_C_IceClaw::healRatio")) &&
    EffectExpressions.InheritsDamageModifiers(Expression("Ai_C_IceClaw_Second::healRatio")) &&
    !EffectExpressions.InheritsDamageModifiers(Expression("Ai_C_BeamOfLight::tickHeal")) &&
    !EffectExpressions.InheritsDamageModifiers(Expression("Ai_C_IceClaw::dmgFactor")),
    "Ice Claw healing inherits modifiers from the original hit. Ordinary healing and damage still use their own bonuses.");
foreach (string source in new[] { "Gem_E_Blossom", "Gem_E_Clemency", "Gem_E_Umbra", "Gem_R_Rejuvenation" })
{
    var conversion = Expression(source + "::conversionRatio");
    Check(expressions.Classify(conversion) == EffectKind.Heal && EffectExpressions.InheritsDamageModifiers(conversion),
        $"{source} copies the original hit's modifier flags when converting damage to healing.");
}
Check(!EffectExpressions.InheritsDamageModifiers(Expression("Gem_U_GlacialCore::healMaxHealthRatio")) &&
    !EffectExpressions.InheritsDamageModifiers(Expression("Gem_R_Glass::healByShieldRatio")) &&
    !EffectExpressions.InheritsDamageModifiers(Expression("Ai_Gem_R_Ricochet::ricochetRatio")) &&
    !EffectExpressions.InheritsDamageModifiers(Expression("Gem_E_Umbra::dmgAmpCritConversionRatio")),
    "Max health, shields, repeated heals and damage coefficients must not be treated as damage conversions.");
foreach (var (field, kind) in new[]
{
    ("Ai_Gem_L_SuppressedArcanum::damage", EffectKind.Damage),
    ("Ai_Gem_L_SuppressedArcanum::shieldAmount", EffectKind.Barrier),
    ("Se_Gem_R_Insatiable::healAmount", EffectKind.Heal),
    ("Gem_U_GlacialCore::healMaxHealthRatio", EffectKind.Heal),
    ("Gem_E_Twilight::healPerStack", EffectKind.Heal),
    ("Se_Gem_Regeneration::healPerTick", EffectKind.Heal),
    ("Gem_R_Purity::healPerElemental", EffectKind.Heal),
    ("Ai_Gem_E_Thunder::damage", EffectKind.Damage)
})
{
    var effect = Expression(field);
    Check(expressions.Classify(effect) == kind && EffectExpressions.UsesMemoryCast(effect) &&
        !EffectExpressions.InheritsDamageModifiers(effect), $"{field} is its own effect of the source cast.");
}
Check(!EffectExpressions.UsesMemoryCast(Expression("Ai_Gem_L_SuppressedArcanum::currentHpSacrificeRatio")) &&
    !EffectExpressions.UsesMemoryCast(Expression("Gem_R_Glass::healByShieldRatio")) &&
    !EffectExpressions.UsesMemoryCast(Expression("Gem_E_Clemency::conversionRatio")) &&
    !EffectExpressions.UsesMemoryCast(Expression("Ai_Gem_R_Accuracy_Projectile::damageRatio")),
    "Costs, direct gem heals and copied damage must not pick up cast bonuses as separate amounts.");
var conversionRate = Expression("Gem_E_Clemency::conversionRatio");
conversionRate.format = "P0";
var precise = EffectExpressions.CalculationPrecision(conversionRate, russian, EffectKind.Heal);
var preciseBoost = EffectExpressions.Scale(precise, new[] { new EffectModifier("Guidance", 1.8f) }, out _);
Check(.054f.ToString(precise.format, russian) == "5,4%" && .0972f.ToString(preciseBoost.format, russian) == "9,7%" &&
    conversionRate.format == "P0", "Keep fractional healing on both sides without changing the base description.");
Check(.054f.ToString(EffectExpressions.CalculationPrecision(conversionRate, CultureInfo.GetCultureInfo("tr-TR"), EffectKind.Heal).format,
    CultureInfo.GetCultureInfo("tr-TR")) == "%5,4", "Keep the leading percent sign in Turkish.");
var guidance = new EffectModifier("Эссенция проводника", 1.8f);
var guided = new EffectVariants(new List<EffectModifier> { guidance });
var insatiable = Expression("Se_Gem_R_Insatiable::healAmount");
insatiable.format = "#,##0";
var hitHeal = EffectExpressions.CalculationPrecision(insatiable, russian, EffectKind.Heal);
var attack = guided.Rows("Исцеление на себя", "", russian).Single();
var attackHeal = EffectExpressions.Scale(hitHeal, attack.Modifiers, out _);
Check(36.88f.ToString(hitHeal.format, russian) == "37" &&
    (36.88f * attack.Modifiers.Single().Multiplier).ToString(attackHeal.format, russian) == "66" &&
    attackHeal.nodes.Last().value == ")*1.8", "Guidance applies to Insatiable per attack at full strength.");
var coreHeal = Expression("Gem_U_GlacialCore::healMaxHealthRatio");
coreHeal.format = "#,##0.#%";
var corePercent = EffectExpressions.CalculationPrecision(coreHeal, russian, EffectKind.Heal);
guided.ColdHit = ("HealOnColdHit", new EffectModifier("Ядро ледника", 2f));
var coreRows = guided.Rows("Исцеление на себя", "", russian).ToArray();
string CoreValue(List<EffectModifier> mods) => mods.Aggregate(.0516f, (rate, mod) => rate * mod.Multiplier)
    .ToString(EffectExpressions.Scale(corePercent, mods, out _).format, russian);
Check(coreRows.Length == 2 && .0516f.ToString(corePercent.format, russian) == "5,2%" &&
    CoreValue(coreRows[0].Modifiers) == "9,3%" &&
    CoreValue(coreRows[1].Modifiers) == "18,6%" && coreRows[1].Label == "Исцеление при уроне холодом" &&
    coreRows.All(row => row.Modifiers.Count(m => m.Name == guidance.Name) == 1),
    "Glacial Core multiplies the guided max-health heal by its cold bonus exactly once.");
guided.Empowered.Add(new EffectModifier("Эссенция перегрузки", 2.17f));
var coreCasts = guided.Rows("Исцеление на себя", "", russian).ToArray();
Check(coreCasts.Length == 4 && coreCasts[2].Modifiers.Count == 2 && coreCasts[3].Modifiers.Count == 3 &&
    coreCasts[3].Label.Contains("усиленное применение") && coreCasts[0].Modifiers.Count == 1,
    "A fresh Glacial Core heal receives the empowered cast multiplier on both hit types.");
var notice = new TooltipBreakdown();
string warning = notice.Append("Лечение.", new List<TooltipRow>(), russian,
    new[] { "Перегрузка", "Перегрузка", "Божественная вера" });
Check(warning.Contains("<color=#ff6565>Перегрузка, Божественная вера — бонус уже учтён в уроне") &&
    warning.Split("Перегрузка").Length == 2 && warning.EndsWith("повторно.</color>") &&
    !warning.Contains("Расчёт с модификаторами") && !warning.Contains("→"),
    "A single red note identifies all inherited bonuses without a fictitious second increase.");
string realHeal = notice.Append("Лечение.", socketRows, russian, new[] { "Перегрузка" });
Check(realHeal.Contains("Расчёт с модификаторами") && realHeal.Contains("Сложность −45%") &&
    realHeal.IndexOf("Сложность", StringComparison.Ordinal) < realHeal.IndexOf("Перегрузка", StringComparison.Ordinal) &&
    new TooltipBreakdown().Append("Описание.", new List<TooltipRow>(), russian, Array.Empty<string>()) == "Описание.",
    "An explanation must leave genuine healing adjustments visible and keep unrelated tooltips unchanged.");
Check(expressions.Classify(Expression("Gem_C_Efficiency::reducedRatio")) == EffectKind.CooldownMultiplier,
    "Efficiency's displayed ratio is a persistent cooldown multiplier, so Jellyfish does not scale it.");
Check(expressions.Classify(Expression("Gem_C_Efficiency::skillHaste")) == EffectKind.CooldownMultiplier,
    "Efficiency's haste field feeds the same multiplier through its getter.");
Check(expressions.Classify(Expression("Ai_Q_Lunge::dodgeCooldownReductionRatioOnHit")) == EffectKind.CooldownRatio,
    "Lunge sends a percentage through CooldownReductionByRatioSettings.");
Check(expressions.Classify(Expression("Se_R_Tranquility::totalReducedSeconds")) == EffectKind.SharedCooldownSeconds,
    "Tranquility uses the same magnitude for Memories and Essence cooldowns.");
Check(expressions.Classify(Expression("Se_R_Tranquility::ticks")) == EffectKind.None,
    "The tick count is a divisor, not an amount in seconds.");
Check(expressions.Classify(Expression("Gem_E_Flexibility::dmgTickCount")) == EffectKind.None,
    "The number of damage ticks is not the amount of damage.");
Check(expressions.Classify(Expression("Gem_U_GlacialCore::maxShootCount")) == EffectKind.None,
    "The projectile count does not inherit the damage classification.");
Check(expressions.Classify(Expression("Gem_E_Direness::maxAbilityHasteHpThreshold")) == EffectKind.None &&
    expressions.Classify(Expression("Gem_E_Direness::maxReducedRatio")) == EffectKind.CooldownMultiplier,
    "A health threshold is not a cooldown multiplier.");
Check(expressions.Classify(Expression("Gem_L_Embertail::skillHastePerBurning")) == EffectKind.CooldownMultiplier,
    "Embertail's cooldown formula uses 100 as its reciprocal numerator.");
Check(expressions.Classify(Expression("Se_Gem_R_Panic::memoryHaste")) == EffectKind.CooldownMultiplier,
    "Panic's cooldown formula uses 100 as its reciprocal numerator.");
Check(expressions.Classify(Expression("Ai_E_FinalExplosion_Explosion::selfDamageRatioCalculated")) == EffectKind.None,
    "The explosion's health cost damages the caster and is not boosted by boss damage bonuses.");
foreach (string diagnostic in unreadable)
    Console.WriteLine(diagnostic);
Console.WriteLine($"{checks} checks passed. Discovered {discovered.Count} numeric fields, skipped {unreadable.Count} methods with malformed exception handlers.");

static string Render(CultureInfo culture, params TooltipRow[] rows) =>
    new TooltipBreakdown().Append("Описание.", new List<TooltipRow>(rows), culture);

static ExpressionData Expression(params string[] fields)
{
    var nodes = new List<ExpressionChildNode>();
    foreach (var field in fields)
        nodes.Add(new ExpressionChildNode { type = ExpressionChildNodeType.FieldName, value = field });
    return new ExpressionData { nodes = nodes };
}

void Check(bool condition, string failure)
{
    if (!condition)
        throw new InvalidOperationException(failure);
    checks++;
}
