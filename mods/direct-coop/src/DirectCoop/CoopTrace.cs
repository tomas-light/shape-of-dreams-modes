using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirror;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class CoopTrace
    {
        private static readonly Stopwatch Clock = new Stopwatch();
        private static readonly Dictionary<HSteamNetConnection, string> Peers = new Dictionary<HSteamNetConnection, string>();
        private static StreamWriter _file;
        private static bool _active;
        private static Callback<SteamNetConnectionStatusChangedCallback_t> _changes;
        private static float _nextSample;
        private static bool _watchFade;
        private static long _lastFrame;
        private static bool _transition;
        private static bool _showNetwork;
        private static readonly Dictionary<HSteamNetConnection, string> Routes = new Dictionary<HSteamNetConnection, string>();
        private static float _nextRtt;
        private static long _windowStart;
        private static int _frames, _over50, _over100, _gcStart;
        private static long _maxFrame;

        internal static void Open()
        {
            Clock.Restart();
            _active = true;
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "DirectCoop", "Logs");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, $"DirectCoop-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.log");
                _file = new StreamWriter(path) { AutoFlush = true };
                UnityEngine.Debug.Log("[Direct Co-op] Log: " + path);
            }
            catch (Exception e) { UsePlayerLog(e); }
            _windowStart = _lastFrame = 0;
            Event("open", $"mod=0.2.5 protocol={SteamSessionSettings.Protocol} game={Application.version} unity={Application.unityVersion} initialScene={SceneManager.GetActiveScene().name}");
            Application.logMessageReceived += GameLog;
        }

        internal static void Listen() => _changes = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnSocket);

        private static void GameLog(string text, string stack, LogType type)
        {
            if (_file == null || text.StartsWith("[Direct Co-op]")) return;
            if (type == LogType.Error || type == LogType.Exception || text.StartsWith("[Transport]") ||
                text.StartsWith("TravelToNode:") || text.Contains("Clients ready check timed out"))
                Event("game-" + type, text + (type == LogType.Exception ? " " + stack : ""));
        }

        internal static void Event(string name, string detail = "")
        {
            if (!_active) return;
            string role = NetworkServer.active ? "host" : NetworkClient.active ? "guest" : "menu";
            string line = $"{DateTime.UtcNow:O} +{Clock.ElapsedMilliseconds}ms {role} {name} {detail.Replace('\n',' ').Replace('\r',' ')}";
            if (_file != null)
            {
                try { _file.WriteLine(line); return; }
                catch (IOException e) { UsePlayerLog(e); }
                catch (UnauthorizedAccessException e) { UsePlayerLog(e); }
            }
            UnityEngine.Debug.Log("[Direct Co-op] " + line);
        }

        private static void UsePlayerLog(Exception cause)
        {
            var failed = _file;
            _file = null;
            try
            {
                failed?.Dispose();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            UnityEngine.Debug.LogWarning("[Direct Co-op] Writing diagnostics to Player.log. " + cause.Message);
        }

        internal static void Close()
        {
            Event("close");
            _active = false;
            Application.logMessageReceived -= GameLog;
            _changes?.Dispose();
            try { _file?.Dispose(); }
            catch (IOException e) { UsePlayerLog(e); }
            catch (UnauthorizedAccessException e) { UsePlayerLog(e); }
            _file = null;
            Peers.Clear();
            Routes.Clear();
            _watchFade = false;
        }

        private static void OnSocket(SteamNetConnectionStatusChangedCallback_t change)
        {
            var state = change.m_info.m_eState;
            string peer = change.m_info.m_identityRemote.GetSteamID().ToString();
            Event("steam-state", $"peer={peer} state={state} reason={change.m_info.m_eEndReason}");
            if (state == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected)
            {
                Peers[change.m_hConn] = peer;
                _nextSample = 0;
            }
            else
            {
                Peers.Remove(change.m_hConn);
                Routes.Remove(change.m_hConn);
            }
        }

        internal static void Tick()
        {
            long now = Clock.ElapsedMilliseconds;
            SampleFrames(now);
            if (_transition && _lastFrame > 0 && now - _lastFrame >= 250)
                Event("main-thread-gap", $"ms={now - _lastFrame} scene={SceneManager.GetActiveScene().name}");
            _lastFrame = now;
            if (Input.GetKeyDown(KeyCode.F8)) _showNetwork = !_showNetwork;
            if (Input.GetKeyDown(KeyCode.F9))
                Event("user-marker", $"scene={SceneManager.GetActiveScene().name} ready={NetworkClient.ready} visible={RoomSync.ScreenClear()}");
            if (NetworkClient.isConnected && !NetworkServer.active && Time.unscaledTime >= _nextRtt)
            {
                _nextRtt = Time.unscaledTime + 5;
                Event("game-rtt", FormattableString.Invariant($"rttMs={NetworkTime.rtt * 1000:F0} transport={Transport.active?.GetType().Name}"));
            }
            if (_watchFade && RoomSync.ScreenClear())
            {
                _watchFade = false;
                _transition = false;
                Event("screen-visible", SceneManager.GetActiveScene().name);
            }
            if (Time.unscaledTime < _nextSample || Peers.Count == 0) return;
            _nextSample = Time.unscaledTime + 5f;
            foreach (var peer in Peers)
            {
                if (!SteamNetworkingSockets.GetConnectionInfo(peer.Key, out var info)) continue;
                var status = new SteamNetConnectionRealTimeStatus_t();
                var lane = new SteamNetConnectionRealTimeLaneStatus_t();
                if (SteamNetworkingSockets.GetConnectionRealTimeStatus(peer.Key, ref status, 0, ref lane) != EResult.k_EResultOK) continue;
                string route = (info.m_nFlags & 16) == 0 ? "direct" : "relay";
                Routes[peer.Key] = $"{peer.Value}   {route}   {status.m_nPing} ms";
                Event("link", FormattableString.Invariant($"peer={peer.Value} route={route} pingMs={status.m_nPing} quality={status.m_flConnectionQualityLocal:F3} pendingReliableBytes={status.m_cbPendingReliable} unackedBytes={status.m_cbSentUnackedReliable}"));
            }
        }

        private static void SampleFrames(long now)
        {
            if (!NetworkClient.active && !NetworkServer.active)
            {
                _windowStart = 0;
                return;
            }
            if (_windowStart != 0)
            {
                long elapsed = now - _lastFrame;
                _frames++;
                if (elapsed >= 50) _over50++;
                if (elapsed >= 100) _over100++;
                _maxFrame = Math.Max(_maxFrame, elapsed);
                long duration = now - _windowStart;
                if (duration < 5000) return;
                Event("frame-window", $"scene={SceneManager.GetActiveScene().name} spanMs={duration} frames={_frames} maxMs={_maxFrame} atLeast50ms={_over50} atLeast100ms={_over100} gc0={GC.CollectionCount(0) - _gcStart}");
            }
            _windowStart = now;
            _frames = _over50 = _over100 = 0;
            _maxFrame = 0;
            _gcStart = GC.CollectionCount(0);
        }

        internal static void Draw()
        {
            if (!_showNetwork) return;
            float width = Mathf.Min(355, Screen.width - 24);
            GUILayout.BeginArea(new Rect(Screen.width - width - 12, 18, width, 135));
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Transport.active?.GetType().Name ?? "Steam");
            foreach (string route in Routes.Values) GUILayout.Label(route);
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(DewNetworkManager), "HandleRoomChangedMessage")]
        private static void SceneRequest(DewNetworkManager.ChangeSceneMessage msg)
        {
            _transition = true;
            Event("scene-request", msg.name);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(DewNetworkManager), "HandleSetLoadingStatusMessage")]
        private static void LoadingMessage(object __0)
        {
            var fields = Traverse.Create(__0);
            bool loading = fields.Field("isLoading").GetValue<bool>();
            _transition = true;
            _watchFade = !loading;
            Event("loading-message", $"loading={loading} white={fields.Field("isWhite").GetValue<bool>()}");
        }

        [HarmonyPrefix, HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.SetLoadingStatus))]
        private static void SendLoading(bool isLoading) => Event("send-loading", $"loading={isLoading} white=false");

        [HarmonyPrefix, HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.SetWhiteLoadingStatus))]
        private static void SendWhiteLoading(bool isLoading) => Event("send-loading", $"loading={isLoading} white=true");

        [HarmonyPrefix, HarmonyPatch(typeof(NetworkClient), nameof(NetworkClient.Ready))]
        private static void Ready() => Event("mirror-ready", SceneManager.GetActiveScene().name);

        [HarmonyPostfix, HarmonyPatch(typeof(TransitionManager), nameof(TransitionManager.FadeIn))]
        private static void Reveal() { Event("reveal-start"); _watchFade = true; }

        [HarmonyPostfix, HarmonyPatch(typeof(Room), nameof(Room.StartRoom))]
        private static void StartRoom(bool __runOriginal)
        {
            if (__runOriginal) Event("room-start", SceneManager.GetActiveScene().name);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkingSockets), nameof(SteamNetworkingSockets.ConnectP2P))]
        private static void ConfigureClient(ref int nOptions, ref SteamNetworkingConfigValue_t[] pOptions) =>
            Configure(ref nOptions, ref pOptions);

        [HarmonyPrefix, HarmonyPatch(typeof(SteamNetworkingSockets), nameof(SteamNetworkingSockets.CreateListenSocketP2P))]
        private static void ConfigureHost(ref int nOptions, ref SteamNetworkingConfigValue_t[] pOptions) =>
            Configure(ref nOptions, ref pOptions);

        private static void Configure(ref int count, ref SteamNetworkingConfigValue_t[] options)
        {
            if (SteamSessionSettings.Current == null) return;
            var values = (options ?? Array.Empty<SteamNetworkingConfigValue_t>()).Take(count).ToList();
            var key = ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable;
            values.RemoveAll(v => v.m_eValue == key);
            values.Add(new SteamNetworkingConfigValue_t
            {
                m_eValue = key, m_eDataType = ESteamNetworkingConfigDataType.k_ESteamNetworkingConfig_Int32,
                m_val = new SteamNetworkingConfigValue_t.OptionValue { m_int32 = 6 } // private and public direct candidates
            });
            options = values.ToArray();
            count = options.Length;
            Event("socket-options", "ICE=private,public SDR=available");
        }
    }
}
