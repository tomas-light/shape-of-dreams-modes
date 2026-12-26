using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;

namespace RunStatistics
{
    [HarmonyPatch(typeof(GameResultManager), "UserCode_RpcRegisterResult__DewGameResult__Boolean")]
    internal static class StatsReader
    {
        private static readonly GuestEstimates Estimates = new GuestEstimates();
        private static readonly GuestRoster Guests = new GuestRoster(Estimates);
        private static DewGameResult _final;

        // The client method sets current and may open the results screen synchronously.
        [HarmonyPrefix]
        private static void Register(DewGameResult result, bool didGameEnd)
        {
            Estimates.Clear();
            _final = didGameEnd ? result : null;
            if (didGameEnd)
                Guests.Clear();
        }

        internal static void Reset()
        {
            Guests.Clear();
            Estimates.Clear();
            _final = null;
        }

        private static bool IsGuest => NetworkClient.isConnected && !NetworkServer.active && _final == null;

        internal static void UpdateGuests()
        {
            if (IsGuest)
                Guests.Refresh();
            else
                Guests.Clear();
        }

        private static void OnPlayerAdded(DewPlayer player)
        {
            if (IsGuest && DewPlayer.gamePlayers.Contains(player))
                Guests.AddPlayer(player);
        }

        private static void OnHeroAdded(Hero hero)
        {
            if (IsGuest)
                Guests.AddHero(hero);
        }

        internal static Action ListenActors(ActorManager actors)
        {
            actors.ClientEvent_OnHeroAdd += OnHeroAdded;
            actors.ClientEvent_OnHeroRemove += Guests.RemoveHero;
            DewPlayer.onGamePlayerAdded += OnPlayerAdded;
            DewPlayer.onHumanPlayerAdded += OnPlayerAdded;
            DewPlayer.onGamePlayerRemoved += Guests.RemovePlayer;
            DewPlayer.onHumanPlayerRemoved += Guests.RemovePlayer;
            UpdateGuests();
            foreach (var hero in actors.allHeroes)
                OnHeroAdded(hero);
            return () =>
            {
                actors.ClientEvent_OnHeroAdd -= OnHeroAdded;
                actors.ClientEvent_OnHeroRemove -= Guests.RemoveHero;
                DewPlayer.onGamePlayerAdded -= OnPlayerAdded;
                DewPlayer.onHumanPlayerAdded -= OnPlayerAdded;
                DewPlayer.onGamePlayerRemoved -= Guests.RemovePlayer;
                DewPlayer.onHumanPlayerRemoved -= Guests.RemovePlayer;
                Guests.Clear();
            };
        }

        internal static Action Listen(ClientEventManager events)
        {
            events.OnTakeDamage += OnDamage;
            events.OnTakeHeal += OnHeal;
            return () =>
            {
                events.OnTakeDamage -= OnDamage;
                events.OnTakeHeal -= OnHeal;
                Reset();
            };
        }

        private static Hero FindHero(Actor actor)
        {
            for (; actor != null; actor = actor.parentActor)
                if (actor is Hero hero)
                    return hero;
            return null;
        }

        private static void OnDamage(EventInfoDamage info)
        {
            if (NetworkServer.active || _final != null || info.damage.HasAttr(DamageAttribute.DamageShieldOnly)
                || info.damage.HasAttr(DamageAttribute.NoTracking))
                return;

            var hero = FindHero(info.actor);
            var enemy = hero != null && !hero.IsNullOrInactive() && hero.GetRelation(info.victim) == EntityRelation.Enemy;
            Estimates.Damage(enemy ? Guests.Observe(hero) : null, Guests.Observe(info.victim as Hero),
                info.damage.amount, info.damage.discardedAmount);
        }

        private static void OnHeal(EventInfoHeal info)
        {
            if (NetworkServer.active || _final != null)
                return;

            var hero = FindHero(info.actor);
            Estimates.Heal(Guests.Observe(hero), info.target == hero, info.amount);
        }

        internal static PlayerStats Read(GameResultManager manager, DewGameResult.PlayerData data)
        {
            var row = StatsProjection.Read(data);
            row.Shields = ShieldTracker.Get(manager, data.playerGuid)?.Copy();
            row.HasShields = row.Shields != null;
            row.PartialShields = row.HasShields && ShieldTracker.IsPartial(manager);
            return row;
        }

        internal static PlayerStats[] Capture()
        {
            var manager = GameResultManager.softInstance;
            if (manager == null)
                return Array.Empty<PlayerStats>();

            var host = NetworkServer.active;
            var result = host && manager.tracked != null ? manager.tracked : manager.current;
            var final = result != null && result == _final;
            var game = GameManager.softInstance;
            var runId = game != null ? game.runId : result?.runId;
            var synced = final ? Sync.FinalRows(runId) : host ? null : Sync.Get(runId);
            if (!final && synced != null)
            {
                var copy = (PlayerStats[])synced.Clone();
                for (var i = 0; i < copy.Length; i++)
                    copy[i].Source = StatsSource.Synced;
                return copy;
            }

            var rows = new List<PlayerStats>();
            if (result != null)
            {
                foreach (var data in result.players)
                {
                    if (string.IsNullOrEmpty(data.playerGuid))
                        continue;

                    var row = host && !final ? Read(manager, data) : StatsProjection.Read(data);
                    if (final)
                    {
                        row.Source = StatsSource.Final;
                        row.ApplyFinalShields(synced);
                    }
                    else if (host)
                        row.Source = StatsSource.Host;
                    else
                        row.Source = StatsSource.RoomEstimate;
                    rows.Add(row);
                }
            }

            // A guest joining a saved run can receive combat events before
            // the first vanilla result, or before a new hero appears in it.
            if (!host && !final)
            {
                UpdateGuests();
                Estimates.MergeInto(rows);
            }
            return rows.ToArray();
        }
    }
}
