using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace RunStatistics.QaRoom
{
    internal sealed class ShieldCheck
    {
        private readonly MethodInfo _capture = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("RunStatistics.StatsReader"))
            .FirstOrDefault(type => type != null)?.GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Enable Run Statistics alongside the test room.");
        private readonly string[] _groups = { "Self", "Allies", "Summons" };
        private readonly string[] _metrics = { "Granted", "Spent", "Blocked" };
        private readonly double[,] _expected = new double[3, 3];
        private static readonly double[,] Distinct = { { 120, 60, 48 }, { 90, 45, 36 }, { 75, 30, 24 } };

        internal ShieldCheck() => Verify("baseline", baseline: true);

        internal Se_GenericShield_OneShot Grant(Hero hero, Entity target, float amount)
        {
            TestRoomMod.Log($"Granting {amount} to {target.GetType().Name}, existing shield={target.Status.currentShield}, invulnerable={target.Status.hasInvulnerable}.");
            var effect = hero.GiveShield(target, amount, 3f, false);
            if (effect == null)
                throw new InvalidOperationException($"GiveShield returned null for {target.GetType().Name}.");
            TestRoomMod.Log($"GiveShield: active={effect.isActive}, client={effect.isClient}, amount={effect.shield?.amount}, total={target.Status.currentShield}.");
            return effect;
        }

        internal ShieldEffect Hit(Hero hero, Entity target, ShieldEffect shield, float damage)
        {
            int group = target == hero ? 0 : 2;
            TestRoomMod.Log($"{_groups[group]} hit: amount={shield?.amount}, alive={shield?.isAlive}, total={target.Status.currentShield}, damage={damage}.");
            if (shield == null || !shield.isAlive || !(shield.amount > damage))
                throw new InvalidOperationException($"Insufficient {_groups[group]} shield for {damage} damage.");

            float granted = shield.amount;
            float spent = 0, blocked = 0;
            void Observe(EventInfoDamageNegatedByShield hit)
            {
                if (hit.shield != shield)
                    return;
                spent += hit.negatedAmount;
                blocked += hit.damage.amount;
            }

            target.EntityEvent_OnDamageNegatedByShield += Observe;
            try
            {
                hero.DealDamage(new DamageData(DamageData.SourceType.Pure, damage, 0f)
                    .SetAttr(DamageAttribute.IgnoreDamageImmunity), target);
            }
            finally
            {
                target.EntityEvent_OnDamageNegatedByShield -= Observe;
            }

            TestRoomMod.Log($"{_groups[group]} granted={granted}, spent={spent}, blocked={blocked}, remaining={shield.amount}");
            if (!(spent > 0 && blocked > 0 && shield.amount > 0) ||
                !Mathf.Approximately(granted - shield.amount, spent))
                throw new InvalidOperationException("Expected a partial hit on the test shield.");

            _expected[group, 1] += spent;
            _expected[group, 2] += blocked;
            Verify(_groups[group]);
            return shield;
        }

        internal void VerifyGrants(ShieldEffect self, ShieldEffect summon)
        {
            _expected[0, 0] += self.amount;
            _expected[2, 0] += summon.amount;
            Verify("grants");
        }

        internal Assembly MainAssembly => _capture.DeclaringType.Assembly;
        internal Array Capture() => (Array)_capture.Invoke(null, null);

        internal void Verify(string step, bool baseline = false, bool final = false) =>
            VerifyRows(step, Capture(), baseline, final);

        internal Array DistinctRows()
        {
            // PlayerStats is a struct, but its Shields field is a reference. Never mutate the captured totals.
            var rows = (Array)Capture().Clone();
            var row = rows.GetValue(0);
            var field = row.GetType().GetField("Shields");
            var totals = Activator.CreateInstance(field.FieldType);
            for (int i = 0; i < _groups.Length; i++)
            for (int j = 0; j < _metrics.Length; j++)
                field.FieldType.GetField(_groups[i] + _metrics[j]).SetValue(totals, Distinct[i, j]);
            field.SetValue(row, totals);
            rows.SetValue(row, 0);
            return rows;
        }

        internal void VerifyRows(string step, Array rows, bool baseline = false, bool final = false, bool distinct = false)
        {
            var row = rows?.Length == 1 ? rows.GetValue(0) : null;
            if (row == null || (string)Field(row, "Guid") != DewPlayer.local.guid || !(bool)Field(row, "HasShields"))
                throw new InvalidOperationException($"{step}: no solo shield statistics.");
            if (final && (Field(row, "Source").ToString() != "Final" || (bool)Field(row, "PartialShields")))
                throw new InvalidOperationException("Expected complete final shield statistics.");
            var totals = Field(row, "Shields");
            for (int i = 0; i < _groups.Length; i++)
            for (int j = 0; j < _metrics.Length; j++)
            {
                string field = _groups[i] + _metrics[j];
                double actual = (double)Field(totals, field);
                if (baseline)
                    _expected[i, j] = actual;
                double expected = distinct ? Distinct[i, j] : _expected[i, j];
                if (!(Math.Abs(actual - expected) < 0.001))
                    throw new InvalidOperationException($"{step}: {field} expected {expected}, got {actual}.");
            }
            TestRoomMod.Log($"{step}: verified all nine shield counters.");
        }

        private static object Field(object value, string name) => value.GetType().GetField(name).GetValue(value);
    }
}
