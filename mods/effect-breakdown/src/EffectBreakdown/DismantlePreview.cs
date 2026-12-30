using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace EffectBreakdown
{
    internal static class DismantlePreview
    {
        private static readonly System.Reflection.FieldInfo IdentityPool =
            AccessTools.Field(typeof(Se_Star_I_DismantleReroll), "_identityPool");
        private static readonly ConditionalWeakTable<LootManager, HashSet<string>> ExclusiveTraits = new();

        internal static Se_Star_I_DismantleReroll FindStar(Hero hero) =>
            hero != null && hero.isActive && hero.Status.TryGetStatusEffect<Se_Star_I_DismantleReroll>(out var star)
                && star != null && star.isActive ? star : null;

        internal static FateHint Get(Actor item, Hero hero)
        {
            if (item == null || !item.isActive || item.netIdentity == null || item.netId == 0)
                return default;

            var star = FindStar(hero);
            if (star == null)
                return default;

            if (star.numberDisplay <= 0)
                return new FateHint(FateStatus.Exhausted, star.numberDisplay);

            if (item is SkillTrigger skill)
            {
                // Movement and Identity slots cannot be unequipped. Starting Q/R
                // memories can be dropped, but the star never replaces them.
                if (skill.owner != null && skill.skillType is HeroSkillLocation.Movement or HeroSkillLocation.Identity)
                    return default;
                if (skill.isCharacterSkill)
                    return new FateHint(FateStatus.CharacterSkill, star.numberDisplay);
            }

            var status = item.isServer ? Inspect(item, star) : FateSync.Query(item, star);
            return new FateHint(status, star.numberDisplay);
        }

        internal static FateStatus Inspect(Actor item, Se_Star_I_DismantleReroll star)
        {
            if (item.persistentData.GetDataOrDefault(nameof(Se_Star_I_DismantleReroll), "dontTrigger", false))
                return FateStatus.AlreadyReplaced;

            var loot = NetworkedManagerBase<LootManager>.softInstance;
            if (loot == null)
                return FateStatus.Unknown;

            string current = item.GetType().Name;
            if (item is Gem gem)
            {
                loot.poolGemsByRarity.TryGetValue(gem.rarity, out var gems);
                return FateHint.CheckPool(current, gems);
            }

            if (!(item is SkillTrigger skill) || skill.isCharacterSkill)
                return FateStatus.Hidden;

            loot.poolSkillsByRarity.TryGetValue(skill.rarity, out var skills);
            if (skill.rarity != Rarity.Identity)
                return FateHint.CheckPool(current, skills);

            // The star removes entries from its private identity pool. Never populate
            // or modify that cache while previewing a dismantle.
            if (IdentityPool == null)
                return FateStatus.Unknown;
            if (IdentityPool.GetValue(star) is List<string> identities)
                return FateHint.CheckPool(current, identities);

            return FateHint.CheckPool(current, skills, ExclusiveTraits.GetValue(loot, ReadExclusiveTraits));
        }

        private static HashSet<string> ReadExclusiveTraits(LootManager loot)
        {
            var exclusive = new HashSet<string>();
            foreach (var hero in DewResources.FindAllByType<Hero>(ResourceLoadSettings.Light))
            {
                var loadout = hero.GetComponent<HeroSkill>();
                if (loadout != null && loadout.loadoutTrait != null)
                    foreach (var trait in loadout.loadoutTrait)
                        exclusive.Add(trait.typeName);
            }
            if (loot.poolSkillsByRarity.TryGetValue(Rarity.Identity, out var skills))
                foreach (string name in skills)
                    if (!Dew.IsSkillIncludedInGame(name))
                        exclusive.Add(name);
            return exclusive;
        }
    }
}
