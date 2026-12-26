// Test-only event publishers for the real GuestRoster and GuestPlayer code.
// Production binds the same handlers to Dew.Core SafeAction fields.
namespace RunStatistics;

internal sealed class DewPlayer
{
    public static readonly List<DewPlayer> gamePlayers = new();
    public bool isHumanPlayer => true;
    public string guid = "player";
    public string playerName = "First";
    public Hero hero;
    public Action<int> ClientEvent_OnEarnGold, ClientEvent_OnEarnStardust;
    public Action<int, int> ClientEvent_OnDreamDustChanged;
    public Action<Hero, Hero> ClientEvent_OnHeroChanged;
}

internal class Hero
{
    private static uint _nextId;
    public uint netId = ++_nextId;
    public object Status = new();
    public DewPlayer owner;
    public bool isActive = true;
    public int level = 1;
    public Action<EventInfoKill> ClientHeroEvent_OnKillOrAssist, ClientHeroEvent_OnKnockedOut;
    public bool IsNullOrInactive() => !isActive;
    public bool CheckEnemyOrNeutral(Monster victim) => true;
}

internal sealed class ReplacementHero : Hero;
internal class Monster
{
    public enum MonsterType { Normal, MiniBoss }
    public MonsterType type => MonsterType.Normal;
    public bool isHunter => false;
}
internal sealed class BossMonster : Monster;
internal record EventInfoKill(object victim);

internal static class GuestRosterTests
{
    internal static void Run()
    {
        PreservesLevelOnRemoval();
        var estimates = new GuestEstimates();
        var roster = new GuestRoster(estimates);
        var player = new DewPlayer();
        var old = new Hero { owner = player };
        var next = new ReplacementHero { owner = player, level = 4 };
        var kill = new EventInfoKill(new BossMonster());
        DewPlayer.gamePlayers.Add(player);
        roster.AddPlayer(player);
        player.ClientEvent_OnEarnGold(3);
        var rows = new List<PlayerStats>();
        estimates.MergeInto(rows);
        var row = rows.Single();
        if (row.Name != "First" || row.Gold != 3 || row.Hero != null)
            throw new Exception("Income before hero creation lost the player's name");
        roster.AddHero(old);
        old.ClientHeroEvent_OnKillOrAssist(kill);
        player.hero = old;
        player.playerName = "New";

        // The new actor appears before the SyncVar changes and the old one
        // disappears after the replacement. No Update in between.
        roster.AddHero(next);
        roster.AddHero(next);
        roster.RemoveHero(old);
        old.ClientHeroEvent_OnKillOrAssist?.Invoke(kill);
        player.ClientEvent_OnHeroChanged(old, next);
        next.ClientHeroEvent_OnKillOrAssist(kill);
        next.ClientHeroEvent_OnKnockedOut(kill);
        player.ClientEvent_OnEarnGold(7);
        next.level = 5;
        estimates.Damage(roster.Observe(next), null, 15, 0);
        roster.RemoveHero(next);
        next.ClientHeroEvent_OnKnockedOut?.Invoke(kill);
        player.ClientEvent_OnEarnStardust(4);
        rows.Clear();
        estimates.MergeInto(rows);
        row = rows.Single();
        if (row.Kills != 2 || row.Deaths != 1 || row.Gold != 10 || row.Stardust != 4 ||
            row.Damage != 15 || row.Name != "New" || row.Hero != nameof(ReplacementHero) || row.Level != 5)
            throw new Exception("Lost, duplicated or misattributed same-frame hero events");

        var rejoined = new DewPlayer { playerName = "Rejoined" };
        DewPlayer.gamePlayers.Clear();
        DewPlayer.gamePlayers.Add(rejoined);
        roster.AddPlayer(rejoined);
        rejoined.ClientEvent_OnEarnGold(2);
        rows.Clear();
        estimates.MergeInto(rows);
        row = rows.Single();
        if (row.Name != "Rejoined" || row.Gold != 12 || row.Hero != nameof(ReplacementHero) || row.Level != 5)
            throw new Exception("Rejoining before hero creation lost the new name or previous hero data");
        var hero = new Hero { owner = rejoined, level = 8 };
        estimates.Heal(roster.Observe(hero), true, 9);
        if (estimates.AddTo(new PlayerStats { Guid = player.guid }).Level != 8)
            throw new Exception("An early heal retained the previous hero identity");
        roster.AddHero(hero);
        roster.AddPlayer(rejoined);
        roster.RemovePlayer(player);
        player.ClientEvent_OnEarnGold?.Invoke(100);
        rejoined.hero = hero;
        roster.Refresh();
        hero.ClientHeroEvent_OnKillOrAssist(kill);
        roster.Clear();
        if (hero.ClientHeroEvent_OnKillOrAssist != null || rejoined.ClientEvent_OnHeroChanged != null ||
            rejoined.ClientEvent_OnEarnGold != null || player.ClientEvent_OnEarnStardust != null)
            throw new Exception("Handlers survived replacement or cleanup");
        rows.Clear();
        estimates.MergeInto(rows);
        row = rows.Single();
        if (row.Gold != 12 || row.Kills != 3 || row.HealSelf != 9 || row.Name != "Rejoined")
            throw new Exception("A late removal detached the replacement or lost prior counters");
        DewPlayer.gamePlayers.Clear();
    }

    private static void PreservesLevelOnRemoval()
    {
        var estimates = new GuestEstimates();
        var roster = new GuestRoster(estimates);
        var player = new DewPlayer();
        var hero = new Hero { owner = player };
        PlayerStats Current() => estimates.AddTo(new PlayerStats { Guid = player.guid });

        roster.AddHero(hero);
        hero.level = 3;
        hero.isActive = false;
        roster.RemoveHero(hero);
        if (Current().Level != 3)
            throw new Exception("A level change before hero removal was lost");

        hero.isActive = true;
        roster.AddHero(hero);
        hero.level = 4;
        roster.RemovePlayer(player);
        if (Current().Level != 4)
            throw new Exception("A level change before player removal was lost");

        roster.AddHero(hero);
        var replacement = new ReplacementHero { owner = player, level = 7 };
        player.hero = hero;
        DewPlayer.gamePlayers.Add(player);
        roster.Observe(replacement);
        player.ClientEvent_OnEarnGold(5);
        roster.Refresh();
        estimates.Damage(roster.Observe(hero), null, 10, 0);
        roster.RemoveHero(hero);
        roster.Refresh();
        if (Current().Level != 7 || Current().Hero != nameof(ReplacementHero) ||
            Current().Gold != 5 || Current().Damage != 10)
            throw new Exception("A late removal overwrote a newly observed hero");

        roster.AddHero(replacement);
        estimates.Heal(roster.Observe(hero), true, 6);
        if (Current().Level != 7 || Current().HealSelf != 6)
            throw new Exception("A delayed heal restored a replaced hero");
        var other = new DewPlayer { guid = "other" };
        replacement.owner = other;
        replacement.level = 2;
        replacement.ClientHeroEvent_OnKnockedOut(new EventInfoKill(null));
        player.ClientEvent_OnEarnGold(4);
        if (Current().Deaths != 0 || Current().Level != 7 || Current().Gold != 9)
            throw new Exception("An ownership transfer updated the previous player's hero");
        replacement.owner = player;
        replacement.netId++;
        replacement.level = 1;
        roster.RemoveHero(replacement);
        if (Current().Level != 7)
            throw new Exception("A reused actor overwrote the last known level");

        var rejoined = new DewPlayer { playerName = "Returned" };
        var fresh = new Hero { owner = rejoined, level = 9 };
        rejoined.hero = fresh;
        DewPlayer.gamePlayers.Clear();
        DewPlayer.gamePlayers.Add(rejoined);
        roster.AddPlayer(rejoined);
        roster.Refresh();
        if (Current().Level != 9 || Current().Name != "Returned" || Current().Gold != 9)
            throw new Exception("Reconnecting failed to register a new hero or lost prior counters");
        DewPlayer.gamePlayers.Clear();
        estimates.Clear();
        roster.Clear();
        var rows = new List<PlayerStats>();
        estimates.MergeInto(rows);
        if (rows.Count != 0)
            throw new Exception("Cleanup recreated a player after a room correction");
    }
}
