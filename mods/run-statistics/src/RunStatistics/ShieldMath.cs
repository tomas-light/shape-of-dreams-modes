using System;
using System.Collections.Generic;

namespace RunStatistics
{
    internal struct ShieldHitContext
    {
        private object _actor;
        private object _target;
        private float _multiplier;

        // Harmony stores the returned value in a local on each DealDamage call.
        internal ShieldHitContext Begin(object actor, object target)
        {
            var previous = this;
            this = new ShieldHitContext { _actor = actor, _target = target };
            return previous;
        }

        internal void End(ShieldHitContext previous) => this = previous;

        internal void Process(object actor, object target, float multiplier, bool damageShieldOnly, bool noTracking)
        {
            if (Matches(actor, target))
                _multiplier = damageShieldOnly || noTracking ? 0 : multiplier;
        }

        internal float Multiplier(object actor, object target) => Matches(actor, target) ? _multiplier : 0;

        private bool Matches(object actor, object target) =>
            actor != null && target != null && ReferenceEquals(_actor, actor) && ReferenceEquals(_target, target);
    }

    internal sealed class ShieldTotals
    {
        public double SelfGranted;
        public double SelfSpent;
        public double SelfBlocked;
        public double AlliesGranted;
        public double AlliesSpent;
        public double AlliesBlocked;
        public double SummonsGranted;
        public double SummonsSpent;
        public double SummonsBlocked;

        internal ShieldTotals Copy() => (ShieldTotals)MemberwiseClone();
    }

    // Only these counters are persisted. A restored effect gets a new credit.
    internal sealed class ShieldHistory
    {
        public bool Partial;
        public Dictionary<string, ShieldTotals> Players = new Dictionary<string, ShieldTotals>();

        internal ShieldCredit Register(string source, string target, float initial, bool restored, bool summon = false)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(target))
                return null;

            if (!Players.TryGetValue(source, out var totals) || totals == null)
                Players[source] = totals = new ShieldTotals();

            var recipient = summon ? ShieldRecipient.Summon : source == target ? ShieldRecipient.Self : ShieldRecipient.Ally;
            var credit = new ShieldCredit(totals, recipient);
            if (!restored)
                credit.Grant(0, initial);
            return credit;
        }
    }

    internal enum ShieldRecipient { Self, Ally, Summon }

    internal sealed class ShieldCredit
    {
        private readonly ShieldTotals _totals;
        private readonly ShieldRecipient _recipient;

        internal ShieldCredit(ShieldTotals totals, ShieldRecipient recipient)
        {
            _totals = totals;
            _recipient = recipient;
        }

        internal void Grant(float before, float after, float limit = float.PositiveInfinity)
        {
            if (!Valid(after) || before < 0 || float.IsNaN(before))
                return;

            double increase = (double)Math.Min(after, limit) - before;
            if (!(increase > 0))
                return;
            if (_recipient == ShieldRecipient.Summon)
                _totals.SummonsGranted += increase;
            else if (_recipient == ShieldRecipient.Self)
                _totals.SelfGranted += increase;
            else
                _totals.AlliesGranted += increase;
        }

        internal void Absorb(float spent, float multiplier)
        {
            if (!Valid(spent) || !Valid(multiplier))
                return;

            double blocked = (double)spent / multiplier;
            if (_recipient == ShieldRecipient.Summon)
            {
                _totals.SummonsSpent += spent;
                _totals.SummonsBlocked += blocked;
            }
            else if (_recipient == ShieldRecipient.Self)
            {
                _totals.SelfSpent += spent;
                _totals.SelfBlocked += blocked;
            }
            else
            {
                _totals.AlliesSpent += spent;
                _totals.AlliesBlocked += blocked;
            }
        }

        private static bool Valid(float value) => value > 0 && !float.IsInfinity(value);
    }
}
