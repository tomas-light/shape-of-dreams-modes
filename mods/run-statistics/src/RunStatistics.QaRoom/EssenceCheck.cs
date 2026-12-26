using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace RunStatistics.QaRoom
{
    public sealed partial class TestRoomMod
    {
        private string _liveBonuses;

        private static GemLocation FindGemSlot(Hero hero)
        {
            foreach (var skill in new[] { HeroSkillLocation.Q, HeroSkillLocation.R, HeroSkillLocation.W,
                         HeroSkillLocation.E, HeroSkillLocation.Identity, HeroSkillLocation.Movement })
            {
                if (!hero.Skill.TryGetSkill(skill, out _))
                    continue;
                int index = hero.Skill.GetEmptyGemSlot(skill);
                if (index >= 0 && index < hero.Skill.GetMaxGemCount(skill))
                    return new GemLocation(skill, index);
            }
            throw new InvalidOperationException("No empty gem slot on an equipped skill.");
        }

        private IEnumerator PrepareEssence(GemLocation location)
        {
            RequireRoom(_room);
            var hero = DewPlayer.local.hero;
            var gem = Dew.CreateGem<Gem_E_Predation>(hero.position, 10);
            hero.Skill.EquipGem(location, gem);
            yield return null;
            yield return Wait("Predation equipped", () => gem.isActive && gem.owner == hero &&
                hero.Skill.GetGem(location) == gem, 3);
            RequireRoom(_room);

            // Apply all three possible pickup rewards deterministically.
            if (!hero.Status.TryGetStatusEffect<Se_Gem_E_Predation_StatBonus>(out var effect))
                effect = hero.CreateStatusEffect<Se_Gem_E_Predation_StatBonus>(hero, new CastInfo(hero));
            effect.bonus.attackDamageFlat += 17;
            effect.bonus.abilityPowerFlat += 23;
            effect.bonus.maxHealthFlat += 55;
            yield return null;
            RequireRoom(_room);
            gem.UpdateStack();
            if (gem.boostedAd != 17 || gem.boostedAp != 23 || gem.boostedHealth != 55)
                throw new InvalidOperationException($"Predation stack: {gem.boostedAd}/{gem.boostedAp}/{gem.boostedHealth}.");
            var nodes = DewLocalization.GetGemDescription(DewLocalization.GetGemKey(gem.GetType()));
            _liveBonuses = CheckBonusText("live", DewLocalization.ConvertDescriptionNodesToText(nodes,
                new DewLocalization.DescriptionSettings { contextEntity = hero, contextObject = gem }));
        }

        private IEnumerator CheckEssenceResult(GemLocation location)
        {
            foreach (var item in FindObjectsByType<UI_InGame_Result_HeroGemItem>(FindObjectsSortMode.None))
            {
                if (!item.isActiveAndEnabled || !item.icon.isActiveAndEnabled || item.index != location.index ||
                    item.parent.type != location.skill || item.currentData == null ||
                    !item.currentData.players[item.currentPlayerIndex].TryGetGemData(location, out var data) ||
                    data.name != nameof(Gem_E_Predation))
                    continue;

                var manager = UI_TooltipManager.instance;
                try
                {
                    item.ShowTooltip(manager);
                    yield return Snapshot("essence-result");
                    var description = manager.gemTooltip.GetComponentInChildren<UI_Tooltip_GemDescription>();
                    if (!manager.isShowing || description == null || description.currentObject != item.currentData ||
                        !description.text.isActiveAndEnabled || description.text.canvasRenderer.cull ||
                        description.text.canvasRenderer.GetInheritedAlpha() <= 0 || description.text.textInfo.characterCount == 0)
                        throw new InvalidOperationException("Predation result tooltip is not visible.");
                    CheckTooltipBounds(description.text);
                    var text = description.text.GetParsedText();
                    if (CheckBonusText("result", text) != _liveBonuses)
                        throw new InvalidOperationException("Predation result bonuses differ from the live tooltip.");
                    foreach (var (key, bonus) in new[] { ("boostedAd", "17"), ("boostedAp", "23"), ("boostedHealth", "55") })
                    {
                        if (data.capturedTooltipFields == null || !data.capturedTooltipFields.TryGetValue(key, out var value) || value != bonus)
                            throw new InvalidOperationException($"Expected saved Predation field {key}={bonus}.");
                        Log($"Saved Predation {key}={value}.");
                    }
                }
                finally
                {
                    manager.Hide();
                }
                yield break;
            }
            throw new InvalidOperationException($"Missing Predation result icon at {location.skill}/{location.index}.");
        }

        private static void CheckTooltipBounds(TextMeshProUGUI text)
        {
            var canvas = text.canvas.rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            var info = text.textInfo;
            for (int i = 0; i < info.characterCount; i++)
            {
                var glyph = info.characterInfo[i];
                if (!glyph.isVisible)
                    continue;
                var vertices = info.meshInfo[glyph.materialReferenceIndex].vertices;
                for (int corner = 0; corner < 4; corner++)
                {
                    var world = text.rectTransform.TransformPoint(vertices[glyph.vertexIndex + corner]);
                    var point = RectTransformUtility.WorldToScreenPoint(camera, world);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }
            Log($"Predation tooltip glyph bounds {min} – {max} on {Screen.width}x{Screen.height}.");
            if (!(min.x < max.x && min.y < max.y) || min.x < -0.5f || min.y < -0.5f ||
                max.x > Screen.width + 0.5f || max.y > Screen.height + 0.5f)
                throw new InvalidOperationException($"Predation tooltip text missing or outside the screen: {min} – {max}.");
        }

        private static string CheckBonusText(string stage, string text)
        {
            string plain = Regex.Replace(text, "<[^>]+>", "");
            Log($"Predation {stage}: {plain}");
            foreach (string line in plain.Split('\n'))
            {
                // Digits can touch localized words, so word boundaries are unreliable.
                var numbers = Regex.Matches(line, @"\d+").Cast<Match>().Select(match => match.Value).OrderBy(n => n);
                if (numbers.SequenceEqual(new[] { "17", "23", "55" }))
                    return line.Trim();
            }
            throw new InvalidOperationException($"Missing Predation bonuses in {stage} tooltip.");
        }
    }
}
