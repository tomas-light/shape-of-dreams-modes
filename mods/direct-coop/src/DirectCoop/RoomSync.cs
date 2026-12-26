using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class RoomSync
    {
        private struct StatusMessage : NetworkMessage { public Status Value; }
        private struct ReadyMessage : NetworkMessage { public int Generation; public bool Decorations; }

        private sealed class Status
        {
            public int generation;
            public string scene;
            public int self;
            public uint decorator;
            public Row[] rows;
        }

        private sealed class Row
        {
            public int id;
            public string name;
            public int stage;
            public float seconds;
        }

        private static RoomGate _gate;
        private static int _generation;
        private static Status _view;
        private static float _receivedAt;
        private static int _acknowledged;
        private static int _decorationAck;
        private static uint _decorator;
        private static int? _confirmKick;
        private static bool _white;
        private static bool _needsExplicitReveal;
        private static int _blockedHits;
        private static float _nextWaitLog;

        internal static void RegisterHost()
        {
            Writer<ReadyMessage>.write = WriteReady;
            Reader<ReadyMessage>.read = r => new ReadyMessage { Generation = r.ReadInt(), Decorations = r.ReadBool() };
            Writer<StatusMessage>.write = WriteStatus;
            NetworkServer.RegisterHandler<ReadyMessage>((conn, m) =>
            {
                var next = m.Decorations ? LoadStage.Decorated : LoadStage.Ready;
                if (Advance(conn.connectionId, m.Generation, next)) Broadcast();
            });
        }

        internal static void RegisterClient()
        {
            _view = null;
            _acknowledged = 0;
            _decorationAck = 0;
            Writer<ReadyMessage>.write = WriteReady;
            Reader<StatusMessage>.read = ReadStatus;
            NetworkClient.RegisterHandler<StatusMessage>(m =>
            {
                var status = m.Value;
                _view = status.rows.Length == 0 ? null : status;
                _receivedAt = Time.unscaledTime;
                var members = status.rows.Select(row => $"{row.id}/{row.name}/{(LoadStage)row.stage}");
                CoopTrace.Event("roster", $"id={status.generation} self={status.self} scene={status.scene} members=[{string.Join(", ", members)}]");
            });
        }

        private static void WriteReady(NetworkWriter writer, ReadyMessage message)
        {
            writer.WriteInt(message.Generation);
            writer.WriteBool(message.Decorations);
        }

        private static void WriteStatus(NetworkWriter writer, StatusMessage message)
        {
            var status = message.Value;
            writer.WriteInt(status.generation);
            writer.WriteString(status.scene);
            writer.WriteInt(status.self);
            writer.WriteUInt(status.decorator);
            writer.WriteByte(checked((byte)status.rows.Length));
            foreach (var row in status.rows)
            {
                writer.WriteInt(row.id);
                writer.WriteString(row.name);
                writer.WriteByte((byte)row.stage);
                writer.WriteFloat(row.seconds);
            }
        }

        private static StatusMessage ReadStatus(NetworkReader reader)
        {
            var status = new Status { generation = reader.ReadInt(), scene = reader.ReadString(), self = reader.ReadInt(), decorator = reader.ReadUInt() };
            status.rows = new Row[reader.ReadByte()];
            for (int i = 0; i < status.rows.Length; i++)
                status.rows[i] = new Row { id = reader.ReadInt(), name = reader.ReadString(), stage = reader.ReadByte(), seconds = reader.ReadFloat() };
            return new StatusMessage { Value = status };
        }

        internal static void Reset()
        {
            _gate = null;
            _view = null;
            _acknowledged = 0;
            _confirmKick = null;
            _white = false;
            RoomActivation.Reset();
            LimboDecorations.Reset();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.LoadNode))]
        private static void NodeLoading(LoadNodeSettings s)
        {
            _white = s.isWhiteTransition;
            _needsExplicitReveal = s.isLoadingFromSave || s.dontStopLoading;
        }

        internal static bool PreparingRoom => _gate?.NeedsReveal == true && NetworkServer.active;

        [HarmonyPrefix, HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.LoadSceneAsync))]
        private static void Begin(string sceneName, List<DewPlayer> players, Action onBeforeSpawnObjects)
        {
            if (SteamSessionSettings.Current == null || !NetworkServer.active ||
                (onBeforeSpawnObjects == null && sceneName != "PlayGame")) return;
            _gate = new RoomGate(++_generation, sceneName, onBeforeSpawnObjects != null, Time.unscaledTime);
            _decorator = 0;
            foreach (var player in players ?? DewPlayer.allHumanPlayers)
            {
                if (player != null && player.connectionToClient != null)
                    _gate.Add(player.connectionToClient.connectionId, player.playerName);
            }
            _blockedHits = 0;
            _nextWaitLog = Time.unscaledTime + 5;
            _confirmKick = null;
            CoopTrace.Event("gate-open", $"id={_generation} scene={sceneName} participants={_gate.Members.Count}");
            Broadcast();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Dew), nameof(Dew.WaitForClientsReadyRoutine))]
        private static void ReplaceRoomWait(ref IEnumerator __result)
        {
            if (_gate is { NeedsReveal: false } && _gate.Scene == SceneManager.GetActiveScene().name && NetworkServer.active)
                __result = Wait(_gate);
        }

        internal static IEnumerator WaitForRoomClients(List<DewPlayer> players) =>
            PreparingRoom ? Wait(_gate) : Dew.WaitForClientsReadyRoutine(players);

        // Mirror's host client calls Ready before its own scene has finished loading.
        // Remote clients call it after loading; publish their progress even while the host is preparing.
        [HarmonyPostfix, HarmonyPatch(typeof(NetworkServer), nameof(NetworkServer.SetClientReady))]
        private static void RemoteSceneReady(NetworkConnectionToClient conn)
        {
            if (_gate != null && conn != NetworkServer.localConnection &&
                Advance(conn.connectionId, _gate.Generation, LoadStage.SceneReady))
                Broadcast();
        }

        private static IEnumerator Wait(RoomGate gate)
        {
            CoopTrace.Event("host-scene-prepared", $"id={gate.Generation}");
            while (NetworkServer.active && ReferenceEquals(gate, _gate))
            {
                bool changed = false;
                foreach (var row in gate.Members.Values.ToArray())
                {
                    if (!NetworkServer.connections.TryGetValue(row.Id, out var conn))
                    {
                        gate.Members.Remove(row.Id);
                        CoopTrace.Event("participant-left", $"id={gate.Generation} peer={row.Id}");
                        changed = true;
                        continue;
                    }
                    if (!conn.isReady) continue;
                    if (row.Stage == LoadStage.Loading)
                    {
                        changed |= Advance(row.Id, gate.Generation, LoadStage.SceneReady);
                        continue;
                    }
                    if (row.Stage != LoadStage.SceneReady) continue;
                    if (!gate.NeedsReveal)
                    {
                        changed |= Advance(row.Id, gate.Generation, LoadStage.Ready);
                        continue;
                    }
                }
                if (changed) Broadcast();
                if (gate.NeedsReveal && gate.Members.Values.All(row => row.Stage == LoadStage.SceneReady))
                {
                    // Resume the game's teleport, camera, fade and portal-effect cleanup.
                    yield break;
                }
                if (gate.Complete)
                {
                    Release(gate);
                    yield break;
                }
                yield return null;
            }
        }

        internal static object WaitBeforeReveal(float seconds)
        {
            var delay = new WaitForSeconds(seconds);
            if (!PreparingRoom) return delay;
            _decorator = LimboDecorations.SpawnForCurrentRoom();
            return _decorator == 0 ? delay : WaitForDecorations(_gate, delay);
        }

        private static IEnumerator WaitForDecorations(RoomGate gate, WaitForSeconds delay)
        {
            foreach (var row in gate.Members.Values)
                Advance(row.Id, gate.Generation, LoadStage.Decorating);
            Broadcast();
            yield return delay;
            while (NetworkServer.active && ReferenceEquals(gate, _gate))
            {
                RemoveDisconnected(gate);
                if (gate.Members.Values.All(row => row.Stage == LoadStage.Decorated)) yield break;
                yield return null;
            }
        }

        private static void RemoveDisconnected(RoomGate gate)
        {
            foreach (int id in gate.Members.Keys.Where(id => !NetworkServer.connections.ContainsKey(id)).ToArray())
            {
                gate.Members.Remove(id);
                CoopTrace.Event("participant-left", $"id={gate.Generation} peer={id}");
                Broadcast();
            }
        }

        internal static IEnumerator WaitAtSpawn()
        {
            var gate = _gate;
            if (gate == null) yield break;
            if (_needsExplicitReveal)
            {
                DewNetworkManager.instance.SetLoadingStatus(false, DewPlayer.gamePlayers);
                if (_white) DewNetworkManager.instance.SetWhiteLoadingStatus(false, DewPlayer.gamePlayers);
            }
            foreach (var row in gate.Members.Values)
                Advance(row.Id, gate.Generation, LoadStage.Revealing);
            CoopTrace.Event("heroes-placed", $"id={gate.Generation}");
            Broadcast();
            while (NetworkServer.active && ReferenceEquals(gate, _gate))
            {
                RemoveDisconnected(gate);
                if (gate.Complete)
                {
                    Release(gate);
                    RoomActivation.StartPreparedRoom();
                    yield break;
                }
                yield return null;
            }
        }

        private static void Release(RoomGate gate)
        {
            CoopTrace.Event("gate-release", $"id={gate.Generation} blockedHits={_blockedHits}");
            Broadcast(finished: true);
            _gate = null;
        }

        private static bool Advance(int id, int generation, LoadStage next)
        {
            if (_gate?.Advance(id, generation, next, Time.unscaledTime) != true) return false;
            CoopTrace.Event("stage", $"id={generation} peer={id} stage={next}");
            return true;
        }

        private static void Broadcast(bool finished = false)
        {
            var gate = _gate;
            var rows = finished ? Array.Empty<Row>() : gate.Members.Values.Select(m => new Row {
                id = m.Id, name = m.Name, stage = (int)m.Stage, seconds = Time.unscaledTime - m.Since
            }).ToArray();
            foreach (var conn in NetworkServer.connections.Values)
            {
                if (!conn.isAuthenticated) continue;
                var status = new Status { generation = gate.Generation, scene = gate.Scene, self = conn.connectionId, decorator = _decorator, rows = rows };
                conn.Send(new StatusMessage { Value = status });
            }
        }

        internal static bool ScreenClear()
        {
            var transition = ManagerBase<TransitionManager>.softInstance;
            return transition != null && transition.state == TransitionManager.StateType.Normal &&
                transition.screenFadeCg.alpha < 0.01f &&
                (transition.whiteFadeCg == null || transition.whiteFadeCg.alpha < 0.01f);
        }

        internal static void Tick()
        {
            if (!NetworkServer.active) _gate = null;
            if (!NetworkClient.active) { _view = null; return; }
            if (_view == null || _acknowledged == _view.generation || !NetworkClient.ready) return;
            var row = Array.Find(_view.rows, r => r.id == _view.self);
            if (row != null && row.stage == (int)LoadStage.Decorating && _decorationAck != _view.generation &&
                LimboDecorations.IsFinished(_view.decorator))
            {
                _decorationAck = _view.generation;
                NetworkClient.Send(new ReadyMessage { Generation = _decorationAck, Decorations = true });
            }
            if (row == null || row.stage != (int)LoadStage.Revealing) return;
            var player = DewPlayer.local;
            bool inRoom = SceneManager.GetActiveScene().name == _view.scene;
            bool uiReady = InGameUIManager.instance != null && InGameUIManager.instance.IsState("Playing");
            var hero = player != null ? player.hero : null;
            bool heroReady = hero != null && (hero.isKnockedOut || player.controllingEntity != null) &&
                !hero.Status.TryGetStatusEffect<Se_PortalTransition>(out _);
            if (!inRoom || !ScreenClear() || !uiReady || !heroReady)
            {
                if (Time.unscaledTime >= _nextWaitLog)
                {
                    _nextWaitLog = Time.unscaledTime + 5;
                    CoopTrace.Event("local-wait", $"id={_view.generation} scene={inRoom} clear={ScreenClear()} uiReady={uiReady} heroReady={heroReady}");
                }
                return;
            }
            _acknowledged = _view.generation;
            CoopTrace.Event("local-visible-ready", $"id={_acknowledged} room={_view.scene}");
            NetworkClient.Send(new ReadyMessage { Generation = _acknowledged });
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Actor), nameof(Actor.DealDamage))]
        private static bool ProtectTransition()
        {
            if (_gate == null || !NetworkServer.active) return true;
            if (++_blockedHits == 1) CoopTrace.Event("damage-blocked", $"id={_gate.Generation}");
            return false;
        }

        internal static void Draw()
        {
            if (_view == null || !NetworkClient.active) return;
            float width = Mathf.Min(410, Screen.width - 24);
            GUILayout.BeginArea(new Rect(12, 18, width, Mathf.Min(360, Screen.height - 30)));
            GUILayout.BeginVertical(GUI.skin.box);
            int ready = _view.rows.Count(r => r.stage == (int)LoadStage.Ready);
            GUILayout.Label($"{DirectCoopMod.Text("Готовы", "Ready")}  {ready} / {_view.rows.Length}");
            foreach (var row in _view.rows)
            {
                int seconds = (int)(row.seconds + Time.unscaledTime - _receivedAt);
                string stage = (LoadStage)row.stage switch
                {
                    LoadStage.Loading => DirectCoopMod.Text("загружает сцену", "loading scene"),
                    LoadStage.SceneReady => DirectCoopMod.Text("ждёт хоста", "waiting for host"),
                    LoadStage.Decorating => DirectCoopMod.Text("загружает оформление Лимба", "loading Limbo scenery"),
                    LoadStage.Decorated => DirectCoopMod.Text("оформление готово", "scenery ready"),
                    LoadStage.Revealing => DirectCoopMod.Text("открывает комнату", "revealing room"),
                    _ => DirectCoopMod.Text("готов", "ready")
                };
                GUILayout.Label($"{row.name}  ·  {stage}  ·  {seconds} s");
                if (_gate == null || row.id == _view.self || !RoomGate.IsWaitingForPlayer((LoadStage)row.stage) || seconds < 35) continue;
                if (_confirmKick == row.id)
                {
                    if (GUILayout.Button(DirectCoopMod.Text("Отключить игрока и продолжить", "Disconnect player and continue")))
                    {
                        if (NetworkServer.connections.TryGetValue(row.id, out var conn) && _gate.Members.TryGetValue(row.id, out var current) &&
                            RoomGate.IsWaitingForPlayer(current.Stage) && Time.unscaledTime - current.Since >= 35)
                        {
                            CoopTrace.Event("host-disconnect", $"id={_gate.Generation} peer={row.id}");
                            var player = conn.GetPlayer();
                            if (player != null && conn.isReady) player.Kick();
                            else conn.Disconnect();
                        }
                        _confirmKick = null;
                    }
                    if (GUILayout.Button(DirectCoopMod.Text("Ждать дальше", "Keep waiting"))) _confirmKick = null;
                }
                else if (GUILayout.Button(DirectCoopMod.Text("Продолжить без игрока…", "Continue without player…")))
                    _confirmKick = row.id;
            }
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }
    }
}
