namespace RunStatistics
{
    internal static class StatsProjection
    {
        internal static PlayerStats Read(DewGameResult.PlayerData data) =>
            new PlayerStats
            {
                Guid = data.playerGuid,
                Name = data.playerProfileName,
                Hero = data.heroType,
                Level = data.level,
                Kills = data.kills,
                BossKills = data.heroicBossKills,
                MiniBossKills = data.miniBossKills,
                HunterKills = data.hunterKills,
                Gold = data.totalGoldIncome,
                DreamDust = data.totalDreamDustIncome,
                Stardust = data.totalStardustIncome,
                Deaths = data.deaths,
                CombatTime = data.combatTime,
                Damage = data.dealtDamageToEnemies,
                MaxDamage = data.maxDealtSingleDamageToEnemy,
                HealSelf = data.healToSelf,
                HealOthers = data.healToOthers,
                Received = data.receivedDamage
            };
    }
}
