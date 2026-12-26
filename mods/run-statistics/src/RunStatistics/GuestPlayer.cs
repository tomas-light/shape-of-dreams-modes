using System.Collections.Generic;

namespace RunStatistics
{
    // Player currency events outlive individual heroes. ActorManager can announce a
    // new hero before the corresponding DewPlayer.hero network field catches up.
    internal sealed class GuestRoster
    {
        private readonly List<GuestPlayer> _players = new List<GuestPlayer>();
        private readonly GuestEstimates _estimates;

        internal GuestRoster(GuestEstimates estimates) => _estimates = estimates;

        private GuestPlayer Bind(DewPlayer player, bool replace)
        {
            if (player == null || !player.isHumanPlayer || string.IsNullOrEmpty(player.guid))
                return null;

            for (int i = _players.Count - 1; i >= 0; i--)
            {
                var guest = _players[i];
                if (guest.Guid != player.guid)
                    continue;
                if (ReferenceEquals(guest.Player, player))
                    return guest;
                if (!replace)
                    return null;
                guest.Detach();
                _players.RemoveAt(i);
            }

            var added = new GuestPlayer(player, _estimates);
            _players.Add(added);
            return added;
        }

        internal void AddPlayer(DewPlayer player) => Bind(player, true)?.Refresh();

        internal void RemovePlayer(DewPlayer player)
        {
            for (int i = _players.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_players[i].Player, player))
                {
                    _players[i].Detach();
                    _players.RemoveAt(i);
                }
        }

        internal void AddHero(Hero hero)
        {
            if (hero != null)
                Bind(hero.owner, true)?.AttachHero(hero);
        }

        internal void RemoveHero(Hero hero)
        {
            foreach (var guest in _players)
                guest.RemoveHero(hero);
        }

        internal string Observe(Hero hero)
        {
            var owner = hero != null ? hero.owner : null;
            if (owner == null || !owner.isHumanPlayer || string.IsNullOrEmpty(owner.guid))
                return null;
            foreach (var guest in _players)
                if (guest.Matches(owner, hero))
                    return guest.Remember();

            // A new hero can deal damage before its add notification. Late hits
            // from a replaced hero still count but cannot restore its identity.
            if (!_estimates.WasReplaced(owner.guid, hero.netId))
                _estimates.Remember(owner.guid, owner.playerName, hero.GetType().Name, hero.level, hero.netId);
            return owner.guid;
        }

        internal void Refresh()
        {
            for (int i = _players.Count - 1; i >= 0; i--)
            {
                var guest = _players[i];
                if (guest.Player != null && guest.Player.guid == guest.Guid &&
                    DewPlayer.gamePlayers.Contains(guest.Player))
                    continue;
                guest.Detach();
                _players.RemoveAt(i);
            }
            foreach (var player in DewPlayer.gamePlayers)
                Bind(player, false)?.Refresh();
        }

        internal void Clear()
        {
            foreach (var guest in _players)
                guest.Detach(remember: false);
            _players.Clear();
        }
    }

    internal sealed class GuestPlayer
    {
        internal readonly string Guid;
        internal readonly DewPlayer Player;
        private Hero _hero;
        private uint _heroNetId;
        private string _heroType;
        private readonly GuestEstimates _estimates;

        internal GuestPlayer(DewPlayer player, GuestEstimates estimates)
        {
            Guid = player.guid;
            Player = player;
            _estimates = estimates;
            Player.ClientEvent_OnEarnGold += OnGold;
            Player.ClientEvent_OnEarnStardust += OnStardust;
            Player.ClientEvent_OnDreamDustChanged += OnDreamDust;
            Player.ClientEvent_OnHeroChanged += OnHeroChanged;
        }

        internal bool Matches(DewPlayer player, Hero hero) =>
            ReferenceEquals(Player, player) && ReferenceEquals(_hero, hero) && _heroNetId == hero.netId;

        private bool OwnsHero => _hero != null && _hero.netId == _heroNetId &&
            Player != null && Player.guid == Guid && ReferenceEquals(_hero.owner, Player);

        internal void Refresh()
        {
            if (!OwnsHero || !_hero.isActive)
            {
                RemoveHero(_hero);
                if (Player.hero != null && Player.hero.isActive && ReferenceEquals(Player.hero.owner, Player) &&
                    !_estimates.WasReplaced(Guid, Player.hero.netId))
                {
                    AttachHero(Player.hero);
                    return;
                }
            }
            Remember();
        }

        private void OnHeroChanged(Hero previous, Hero next)
        {
            if (next != null)
                AttachHero(next);
            else
                RemoveHero(previous);
        }

        internal void AttachHero(Hero hero)
        {
            if (!ReferenceEquals(hero.owner, Player))
                return;
            if (!ReferenceEquals(_hero, hero) || _heroNetId != hero.netId)
            {
                RemoveHero(_hero);
                _hero = hero;
                _heroNetId = hero.netId;
                _heroType = hero.GetType().Name;
                _hero.ClientHeroEvent_OnKillOrAssist += OnKillOrAssist;
                _hero.ClientHeroEvent_OnKnockedOut += OnKnockedOut;
            }
            _estimates.Remember(Guid, Player.playerName, _heroType, hero.level, _heroNetId);
        }

        internal void RemoveHero(Hero hero, bool remember = true)
        {
            if (ReferenceEquals(hero, null) || !ReferenceEquals(_hero, hero))
                return;
            // OnHeroRemove can run after isActive changes but before pooling.
            // A combat event may already have recorded a different hero for this GUID.
            if (remember && _estimates.IsCurrentHero(Guid, _heroNetId) && OwnsHero && hero.Status != null)
                Remember();
            _hero.ClientHeroEvent_OnKillOrAssist -= OnKillOrAssist;
            _hero.ClientHeroEvent_OnKnockedOut -= OnKnockedOut;
            _hero = null;
        }

        internal string Remember()
        {
            if (Player != null && Player.guid == Guid)
            {
                if (!OwnsHero)
                    _estimates.Remember(Guid, Player.playerName, null, 0);
                else if (!_estimates.HasIdentity(Guid) || _estimates.IsCurrentHero(Guid, _heroNetId))
                    _estimates.Remember(Guid, Player.playerName, _heroType, _hero.level, _heroNetId);
            }
            return Guid;
        }

        internal void Detach(bool remember = true)
        {
            RemoveHero(_hero, remember);
            Player.ClientEvent_OnEarnGold -= OnGold;
            Player.ClientEvent_OnEarnStardust -= OnStardust;
            Player.ClientEvent_OnDreamDustChanged -= OnDreamDust;
            Player.ClientEvent_OnHeroChanged -= OnHeroChanged;
        }

        private void OnGold(int amount) => _estimates.Gold(Remember(), amount);
        private void OnStardust(int amount) => _estimates.Stardust(Remember(), amount);
        private void OnDreamDust(int from, int to) => _estimates.DreamDust(Remember(), from, to);
        private void OnKnockedOut(EventInfoKill info)
        {
            if (OwnsHero)
                _estimates.Knockout(Remember());
        }

        private void OnKillOrAssist(EventInfoKill info)
        {
            if (!OwnsHero || _hero.IsNullOrInactive() || info.victim is not Monster monster || monster == null
                || !_hero.CheckEnemyOrNeutral(monster))
                return;
            _estimates.KillOrAssist(Remember(), monster is BossMonster,
                monster.type == Monster.MonsterType.MiniBoss, monster.isHunter);
        }
    }
}
