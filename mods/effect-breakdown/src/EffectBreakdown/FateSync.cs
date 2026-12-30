using System.Runtime.CompilerServices;
using Mirror;
using UnityEngine;

namespace EffectBreakdown
{
    // The game synchronizes the star's charge count, but the per-item flag and
    // replacement pools only exist on the host. Ask only about visible items.
    internal static class FateSync
    {
        private static Actor _channel;
        private static ConditionalWeakTable<Actor, FateCache> _entries = new();

        internal static void Update()
        {
            var actors = NetworkServer.active || NetworkClient.isConnected ? ActorManager.softInstance : null;
            var channel = actors != null ? actors.serverActor : null;
            if (ReferenceEquals(channel, _channel))
                return;

            Clear();
            _channel = channel;
            if (channel == null)
                return;
            if (NetworkServer.active)
                channel.CustomRpc_RegisterServerMessageHandler<EffectBreakdownFateV1>(nameof(EffectBreakdownFateV1), Answer);
            else
                channel.CustomRpc_RegisterClientMessageHandler<EffectBreakdownFateV1>(Receive);
        }

        internal static void Clear()
        {
            if (_channel != null)
            {
                _channel.CustomRpc_UnregisterServerMessageHandler<EffectBreakdownFateV1>(Answer);
                _channel.CustomRpc_UnregisterClientMessageHandler<EffectBreakdownFateV1>(Receive);
            }
            _channel = null;
            _entries = new ConditionalWeakTable<Actor, FateCache>();
        }

        internal static FateStatus Query(Actor item, Se_Star_I_DismantleReroll star)
        {
            var zone = ZoneManager.softInstance;
            if (_channel == null || !NetworkClient.ready || NetworkServer.active || zone == null || star.netId == 0)
                return FateStatus.Unknown;

            var entry = _entries.GetValue(item, _ => new FateCache());
            var status = entry.Query(item.netId, star.netId, zone.currentZoneIndex, star.numberDisplay,
                Time.realtimeSinceStartup, out var request);
            if (request != null)
                _channel.CustomRpc_SendMessageToServer(request);
            return status;
        }

        private static void Answer(EffectBreakdownFateV1 request, DewPlayer sender)
        {
            if (!NetworkServer.active || sender == null || sender.connectionToClient == null ||
                !NetworkServer.spawned.TryGetValue(request.ItemId, out var identity) || identity == null ||
                !identity.TryGetComponent<Actor>(out var item) || !item.isActive || !(item is Gem || item is SkillTrigger))
                return;

            var star = DismantlePreview.FindStar(sender.hero);
            var zone = ZoneManager.softInstance;
            if (star == null || zone == null)
                return;
            _channel.CustomRpc_SendMessageToClient(sender, new EffectBreakdownFateV1
            {
                ItemId = item.netId,
                StarId = star.netId,
                Zone = zone.currentZoneIndex,
                Uses = star.numberDisplay,
                Status = DismantlePreview.Inspect(item, star)
            });
        }

        private static void Receive(EffectBreakdownFateV1 reply)
        {
            if (NetworkServer.active || !NetworkClient.spawned.TryGetValue(reply.ItemId, out var identity) ||
                identity == null || !identity.TryGetComponent<Actor>(out var item) ||
                !_entries.TryGetValue(item, out var entry))
                return;

            entry.Receive(reply, Time.realtimeSinceStartup);
        }
    }
}
