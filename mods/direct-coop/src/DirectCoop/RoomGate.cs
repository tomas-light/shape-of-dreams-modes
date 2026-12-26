using System;
using System.Collections.Generic;
using System.Linq;

namespace DirectCoop
{
    internal enum LoadStage { Loading, SceneReady, Decorating, Decorated, Revealing, Ready }

    internal sealed class RoomGate
    {
        internal sealed class Member
        {
            internal int Id;
            internal string Name;
            internal LoadStage Stage;
            internal float Since;
        }

        internal readonly Dictionary<int, Member> Members = new Dictionary<int, Member>();
        internal readonly int Generation;
        internal readonly string Scene;
        internal readonly bool NeedsReveal;
        internal readonly float Started;

        internal RoomGate(int generation, string scene, bool needsReveal, float now)
        {
            Generation = generation;
            Scene = scene;
            NeedsReveal = needsReveal;
            Started = now;
        }

        internal bool Complete => Members.Values.All(m => m.Stage == LoadStage.Ready);

        internal static bool IsWaitingForPlayer(LoadStage stage) =>
            stage == LoadStage.Loading || stage == LoadStage.Decorating || stage == LoadStage.Revealing;

        internal void Add(int id, string name)
        {
            Members[id] = new Member { Id = id, Name = name, Since = Started };
        }

        internal bool Advance(int id, int generation, LoadStage next, float now)
        {
            if (generation != Generation || !Members.TryGetValue(id, out var member)) return false;
            bool allowed = (member.Stage, next) switch
            {
                (LoadStage.Loading, LoadStage.SceneReady) => true,
                (LoadStage.SceneReady, LoadStage.Decorating) => NeedsReveal,
                (LoadStage.Decorating, LoadStage.Decorated) => NeedsReveal,
                (LoadStage.Decorated, LoadStage.Revealing) => NeedsReveal,
                (LoadStage.SceneReady, LoadStage.Revealing) => NeedsReveal,
                (LoadStage.Revealing, LoadStage.Ready) => NeedsReveal,
                (LoadStage.SceneReady, LoadStage.Ready) => !NeedsReveal,
                _ => false
            };
            if (!allowed) return false;
            member.Stage = next;
            member.Since = now;
            return true;
        }
    }
}
