using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Mirror;
using Mirror.FizzySteam;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class SteamSessionPatches
    {
        private const string SaveKey = "com.tomas-light.directcoop";

        [HarmonyPostfix, HarmonyPatch(typeof(DewPersistence), nameof(DewPersistence.SerializeGameData))]
        private static void MarkSavedSession(DewPersistence.GameData __result)
        {
            if (SteamSessionSettings.Current is { IsHost: true } && __result.isMultiplayer)
                __result.managerPersistentData[SaveKey] = new Dictionary<string, string> { ["transport"] = "SteamSockets" };
        }

        [HarmonyPrefix, HarmonyPatch(typeof(TransitionManager), nameof(TransitionManager.PlayGame))]
        private static bool ContinueSavedSession(DewNetworkStartSettings settings)
        {
            if (settings is SteamSessionSettings || settings.networkMode != DewNetworkMode.MultiplayerHost ||
                settings.continueData?.managerPersistentData == null ||
                !settings.continueData.managerPersistentData.TryGetValue(SaveKey, out var data) || data == null ||
                !data.TryGetValue("transport", out string transport) || transport != "SteamSockets") return true;

            DirectCoopMod.StartSession(SteamSessionSettings.FromHostOptions(settings));
            return false;
        }
        [HarmonyPatch(typeof(EOSManager), nameof(EOSManager.EnsureCleanEOSForJoin))]
        [HarmonyPrefix]
        private static bool SkipEosForSteamLobby(ref UniTask __result)
        {
            if (SteamSessionSettings.Current == null ||
                ManagerBase<LobbyManager>.softInstance?.service is not LobbyServiceSteam)
                return true;

            __result = UniTask.CompletedTask;
            return false;
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.Start))]
        [HarmonyPrefix]
        private static void PrepareSession(DewNetworkManager __instance)
        {
            var settings = SteamSessionSettings.Current;
            if (settings == null || DewNetworkManager.softInstance != __instance ||
                NetworkServer.active || NetworkClient.active)
                return;

            var lobbyManager = ManagerBase<LobbyManager>.instance;
            var steam = lobbyManager.GetComponent<LobbyServiceSteam>();
            if (lobbyManager.service != steam)
            {
                settings.PreviousService = lobbyManager.service;
                lobbyManager.SwitchService(steam);
            }

            var fizzy = __instance.GetComponent<FizzySteamworks>();
            fizzy.UseNextGenSteamNetworking = true;
            __instance.transport = fizzy;
            Transport.active = fizzy;
            __instance.maxConnections = settings.maxPlayers;
            CoopTrace.Event("transport-selected", "FizzySteamworks/SteamSockets");
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.OnDestroy))]
        [HarmonyPostfix]
        private static void RestoreLobbyService(bool ____isThisManagerRestarting)
        {
            if (!____isThisManagerRestarting)
                RestoreLobbyService(SteamSessionSettings.Current);
        }

        private static void RestoreLobbyService(SteamSessionSettings settings)
        {
            var manager = ManagerBase<LobbyManager>.softInstance;
            if (settings?.PreviousService == null || manager == null || manager.service is not LobbyServiceSteam)
                return;

            manager.SwitchService(settings.PreviousService);
            settings.PreviousService = null;
        }

        internal static void UnloadAfterSession(Harmony patches, bool isStarting)
        {
            var settings = SteamSessionSettings.Current;
            if (settings == null || (!isStarting && SceneManager.GetActiveScene().name == "Title"))
            {
                RestoreLobbyService(settings);
                patches.UnpatchAll(patches.Id);
                return;
            }

            // A pending Steam call can resume startup. Unpatch only after the game tears down
            // the session so cancellation and authentication still cover that continuation.
            SceneManager.sceneLoaded += RestoreOnTitle;
            if (!settings.Cancelled)
            {
                settings.Cancelled = true;
                if (NetworkServer.active || NetworkClient.active)
                    DewNetworkManager.softInstance?.EndSession();
            }

            void RestoreOnTitle(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != "Title")
                    return;

                SceneManager.sceneLoaded -= RestoreOnTitle;
                RestoreLobbyService(settings);
                patches.UnpatchAll(patches.Id);
            }
        }

        [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.StartHost))]
        [HarmonyPrefix]
        private static void CancelHostStartup(NetworkManager __instance) => CancelStartup(__instance);

        [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.StartClient), new Type[0])]
        [HarmonyPrefix]
        private static void CancelGuestStartup(NetworkManager __instance) => CancelStartup(__instance);

        private static void CancelStartup(NetworkManager manager)
        {
            if (manager is DewNetworkManager && SteamSessionSettings.Current?.Cancelled == true)
                throw new OperationCanceledException("Direct Co-op was unloaded while starting the lobby.");
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), "HandleExternalJoinRequest")]
        [HarmonyPrefix]
        private static bool RouteSteamLobbyInvite(string address)
        {
            if (DirectCoopMod.PassingStockInvite || !DirectCoopMod.TryParseSteamLobby(address, out var lobby))
                return true;

            DirectCoopMod.JoinSteamLobby(lobby);
            return false;
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), nameof(LobbyServiceSteam.CreateLobby), MethodType.Async)]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> SelectLobbyVisibility(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(SteamMatchmaking), nameof(SteamMatchmaking.CreateLobby));
            var replacement = AccessTools.Method(typeof(SteamSessionPatches), nameof(CreateLobby));
            return new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(instruction => instruction.Calls(original)))
                .ThrowIfInvalid("Steam lobby creation call not found")
                .SetOperandAndAdvance(replacement)
                .InstructionEnumeration();
        }

        private static SteamAPICall_t CreateLobby(ELobbyType type, int maxMembers) =>
            SteamMatchmaking.CreateLobby(
                SteamSessionSettings.Current is { IsHost: true }
                    ? ELobbyType.k_ELobbyTypePrivate
                    : type,
                maxMembers);

        [HarmonyPatch(typeof(LobbyServiceProvider), nameof(LobbyServiceProvider.SetBasicAttributes))]
        [HarmonyPrefix]
        private static void MarkLobby(LobbyServiceProvider __instance)
        {
            if (SteamSessionSettings.Current is not { IsHost: true } ||
                __instance.currentLobby is not LobbyInstanceSteam lobby || !lobby.isLobbyLeader)
                return;

            CSteamID id = lobby.GetCSteamId();
            if (!SteamMatchmaking.SetLobbyData(id, SteamSessionSettings.Marker, SteamSessionSettings.Protocol))
                throw new DewException(DewExceptionType.UnknownLobby, "Could not mark the Direct Co-op Steam lobby.");
            CoopTrace.Event("lobby-created", $"lobby={id} capacity={SteamMatchmaking.GetLobbyMemberLimit(id)}");
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.OnStartHost))]
        [HarmonyPostfix]
        private static void RegisterHost()
        {
            if (SteamSessionSettings.Current is { IsHost: true })
                RoomSync.RegisterHost();
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.OnStartClient))]
        [HarmonyPostfix]
        private static void RegisterClient()
        {
            if (SteamSessionSettings.Current != null) RoomSync.RegisterClient();
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), nameof(LobbyServiceSteam.JoinGameOfCurrentLobby))]
        [HarmonyPrefix]
        private static void ResolveSteamHost(LobbyServiceSteam __instance)
        {
            if (SteamSessionSettings.Current == null || __instance.currentLobby is not LobbyInstanceSteam steam) return;
            var id = steam.GetCSteamId();
            if (SteamMatchmaking.GetLobbyData(id, SteamSessionSettings.Marker) != SteamSessionSettings.Protocol)
                throw new DewException(DewExceptionType.VersionMismatch, "Direct Co-op protocol mismatch");
            var owner = SteamMatchmaking.GetLobbyOwner(id);
            if (!owner.IsValid()) throw new DewException(DewExceptionType.UnknownLobby);
            steam.gameServerAddress = owner.ToString();
            CoopTrace.Event("join-host", $"lobby={id} host={owner}");
        }

        // Carry the protocol tag only on the wire. The game stores the original Steam ID.
        [HarmonyPatch(typeof(DewNetworkAuthenticator), nameof(DewNetworkAuthenticator.OnClientAuthenticate))]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> MarkGuestVersion(IEnumerable<CodeInstruction> instructions)
        {
            var send = AccessTools.Method(typeof(NetworkClient), nameof(NetworkClient.Send))
                .MakeGenericMethod(typeof(DewAuthRequestMessage));
            return new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(i => i.Calls(send)))
                .ThrowIfInvalid("Guest authentication send not found")
                .SetOperandAndAdvance(AccessTools.Method(typeof(SteamSessionPatches), nameof(SendAuth)))
                .InstructionEnumeration();
        }

        private static void SendAuth(DewAuthRequestMessage message, int channel)
        {
            if (SteamSessionSettings.Current != null) message.userId = SteamSessionSettings.Protocol + "/" + message.userId;
            NetworkClient.Send(message, channel);
        }

        [HarmonyPatch(typeof(DewNetworkAuthenticator), nameof(DewNetworkAuthenticator.OnAuthRequestMessage))]
        [HarmonyPrefix]
        private static bool CheckGuest(NetworkConnectionToClient conn, ref DewAuthRequestMessage msg)
        {
            if (SteamSessionSettings.Current == null) return true;
            string id = conn == NetworkServer.localConnection ? DewSteam.steamId.ToString() : conn.address;
            bool compatible = msg.userId == SteamSessionSettings.Protocol + "/" + id;
            if (compatible && !IsCurrentMember(id))
            {
                CoopTrace.Event("guest-rejected", $"peer={conn.connectionId} reason=outside-current-lobby");
                conn.Disconnect();
                return false;
            }
            msg.userId = compatible ? id : "";
            CoopTrace.Event("guest-protocol", $"peer={conn.connectionId} steam={id} accepted={compatible}");
            return true;
        }

        private static bool IsCurrentMember(string steamId)
        {
            if (!ulong.TryParse(steamId, out var peer) ||
                ManagerBase<LobbyManager>.softInstance?.service?.currentLobby is not LobbyInstanceSteam lobby)
                return false;
            var id = lobby.GetCSteamId();
            int count = SteamMatchmaking.GetNumLobbyMembers(id);
            for (int i = 0; i < count; i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(id, i).m_SteamID == peer) return true;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(DewNetworkAuthenticator), "ValidateAuth")]
        private static bool RejectIncompatible(DewAuthRequestMessage msg, ref DewExceptionType error, ref bool __result)
        {
            if (SteamSessionSettings.Current == null || !string.IsNullOrEmpty(msg.userId)) return true;
            error = DewExceptionType.VersionMismatch;
            __result = false;
            return false;
        }
    }
}
