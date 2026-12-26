using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace RunStatistics
{
    // DewPersistence serializes all components on the manager by type name.
    // The game ignores this component's key when loading without the mod.
    internal sealed class RunStatisticsShields : MonoBehaviour
    {
        [SaveVar(SaveVarFlags.Default)]
        public ShieldHistory History = new ShieldHistory();

        private void OnDestroy() => ShieldTracker.Detach(this);
    }

    [HarmonyPatch]
    internal static class ShieldTracker
    {
        private static GameResultManager _manager;
        private static RunStatisticsShields _save;
        private static readonly List<WeakReference<Entity>> Subscribed = new List<WeakReference<Entity>>();
        private static ConditionalWeakTable<ShieldEffect, ShieldCredit> _credits = new ConditionalWeakTable<ShieldEffect, ShieldCredit>();

        private static readonly AccessTools.FieldRef<Gem_R_Snow, float> SnowLimit =
            AccessTools.FieldRefAccess<Gem_R_Snow, float>("_maxShield");

        internal static ShieldTotals Get(GameResultManager manager, string playerGuid)
        {
            if (manager == null || manager != _manager || _save == null || string.IsNullOrEmpty(playerGuid))
                return null;
            return _save.History.Players.TryGetValue(playerGuid, out var totals) ? totals : new ShieldTotals();
        }

        internal static bool IsPartial(GameResultManager manager) =>
            manager == _manager && _save != null && _save.History.Partial;

        internal static void Detach(RunStatisticsShields save)
        {
            if (ReferenceEquals(save, _save))
                Reset();
        }

        internal static void Reset()
        {
            foreach (var subscription in Subscribed)
                if (subscription.TryGetTarget(out var target) && target != null)
                    target.EntityEvent_OnDamageNegatedByShield -= OnAbsorbed;
            Subscribed.Clear();
            _manager = null;
            _save = null;
            _credits = new ConditionalWeakTable<ShieldEffect, ShieldCredit>();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameResultManager), nameof(GameResultManager.OnStartServer))]
        private static void StartRun(GameResultManager __instance)
        {
            Reset();
            _manager = __instance;
            _save = __instance.GetComponent<RunStatisticsShields>() ?? __instance.gameObject.AddComponent<RunStatisticsShields>();
            _save.History = new ShieldHistory();
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DewPersistence), nameof(DewPersistence.ApplyGameData))]
        private static void BeforeRestore()
        {
            // Only a save made with this mod will overwrite this fallback.
            if (_save != null)
                _save.History = new ShieldHistory { Partial = true };
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EntityStatus), "AddBasicEffect")]
        private static void Register(BasicEffect eff)
        {
            if (eff is not ShieldEffect shield || !shield.isAlive || _save == null ||
                shield.victim is not (Hero or Summon) || shield.victim == null || shield.parent == null ||
                _credits.TryGetValue(shield, out _))
                return;

            try
            {
                // Mist reattaches a saved shield to its owner without its original actor chain.
                bool restored = shield.parent is Se_Star_Mist_L_PotionShield_PersistentShield && !shield.parent.isNewInstance;
                var target = shield.victim;
                Entity source = restored ? target : shield.parent.firstEntity;
                if (source == null || source.owner == null || !source.owner.isHumanPlayer ||
                    target.owner == null || !target.owner.isHumanPlayer ||
                    source.GetTeamRelation(target.owner) is not (TeamRelation.Own or TeamRelation.Ally))
                    return;

                var credit = _save.History.Register(source.owner.guid, target.owner.guid, shield.amount, restored, target is Summon);
                if (credit == null)
                    return;
                _credits.Add(shield, credit);
                if (target.EntityEvent_OnDamageNegatedByShield?.Contains(OnAbsorbed) != true)
                {
                    // Pooled entities clear their handlers and may return as a new summon.
                    Subscribed.RemoveAll(IsUnsubscribed);
                    target.EntityEvent_OnDamageNegatedByShield += OnAbsorbed;
                    Subscribed.Add(new WeakReference<Entity>(target));
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        private static bool IsUnsubscribed(WeakReference<Entity> subscription)
        {
            if (!subscription.TryGetTarget(out var target) || target == null)
                return true;
            if (target.isActive)
                return target.EntityEvent_OnDamageNegatedByShield?.Contains(OnAbsorbed) != true;
            target.EntityEvent_OnDamageNegatedByShield -= OnAbsorbed;
            return true;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ShieldEffect), nameof(ShieldEffect.amount), MethodType.Setter)]
        private static void OnAmountChanging(ShieldEffect __instance, float value)
        {
            if (value <= __instance.amount || !__instance.isAlive || !_credits.TryGetValue(__instance, out var credit))
                return;

            // Snow clamps after AddAmount returns. Do not count the transient overflow.
            float limit = __instance.parent != null && __instance.parent.parentActor is Gem_R_Snow snow && snow != null
                ? SnowLimit(snow)
                : float.PositiveInfinity;
            credit.Grant(__instance.amount, value, limit);
        }

        private static void OnAbsorbed(EventInfoDamageNegatedByShield info)
        {
            // OneShot may already have removed the effect before this notification.
            if (info.shield != null && _credits.TryGetValue(info.shield, out var credit))
                credit.Absorb(info.negatedAmount, ShieldDamage.Multiplier(info.actor, info.victim));
        }
    }

    [HarmonyPatch]
    internal static class ShieldDamage
    {
        [ThreadStatic] private static ShieldHitContext _current;

        internal static float Multiplier(Actor actor, Entity target) =>
            _current.Multiplier(actor, target);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(Actor), nameof(Actor.DealDamage))]
        private static void Begin(Actor __instance, Entity target, out ShieldHitContext __state) =>
            __state = _current.Begin(__instance, target);

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Entity), nameof(Entity.ProcessReceivedDamage))]
        private static void Processed(Entity __instance, Actor actor, ref DamageData data)
        {
            _current.Process(actor, __instance, data.damageToShieldMultiplier,
                data.HasAttr(DamageAttribute.DamageShieldOnly), data.HasAttr(DamageAttribute.NoTracking));
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(Actor), nameof(Actor.DealDamage))]
        private static void End(ShieldHitContext __state) => _current.End(__state);
    }
}
