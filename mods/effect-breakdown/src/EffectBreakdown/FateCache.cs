namespace EffectBreakdown
{
    // Actor.CustomRpc serializes the public fields and dispatches by the short type name.
    internal sealed class EffectBreakdownFateV1
    {
        public uint ItemId;
        public uint StarId;
        public int Zone;
        public int? Uses;
        public FateStatus Status;
    }

    internal sealed class FateCache
    {
        private EffectBreakdownFateV1 _query;
        private FateStatus _status;
        private float _nextQuery;
        private float _expires;

        // An Identity replacement consumes an entry in the star's pool as well
        // as a charge. The same item can have a different outcome immediately.
        private bool Matches(uint itemId, uint starId, int zone, int? uses) =>
            _query != null && _query.ItemId == itemId && _query.StarId == starId &&
            _query.Zone == zone && _query.Uses == uses;

        internal FateStatus Query(uint itemId, uint starId, int zone, int? uses, float now,
            out EffectBreakdownFateV1 request)
        {
            if (!Matches(itemId, starId, zone, uses))
            {
                _query = new EffectBreakdownFateV1 { ItemId = itemId, StarId = starId, Zone = zone, Uses = uses };
                _expires = 0f;
                _nextQuery = now;
            }

            request = null;
            if (now >= _nextQuery)
            {
                request = _query;
                _nextQuery = now + 5f;
            }
            return now < _expires ? _status : FateStatus.Unknown;
        }

        internal void Receive(EffectBreakdownFateV1 reply, float now)
        {
            if (!Matches(reply.ItemId, reply.StarId, reply.Zone, reply.Uses) ||
                reply.Status is not (FateStatus.Replace or FateStatus.AlreadyReplaced or
                    FateStatus.NoAlternative or FateStatus.Unknown))
                return;

            _status = reply.Status;
            _expires = now + 6f;
        }
    }
}
