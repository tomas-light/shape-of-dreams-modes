using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Mirror;
using Steamworks;
using UnityEngine;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class SteamTicketAuthentication
    {
        private const float TicketTimeout = 12f;
        private static readonly Dictionary<CSteamID, Guest> Guests = new();
        private static Callback<ValidateAuthTicketResponse_t> _validationCallback;
        private static NetworkConnectionToClient _accepting;
        private static HAuthTicket _localTicket;
        private static Callback<GetAuthSessionTicketResponse_t> _ticketReadyCallback;

        [HarmonyPatch(typeof(DewNetworkAuthenticator), nameof(DewNetworkAuthenticator.OnClientAuthenticate))]
        [HarmonyPrefix]
        private static bool SendDirectCredentials(DewNetworkAuthenticator __instance)
        {
            if (SteamSessionSettings.Current is not { IsHost: false, Endpoint: not null } settings)
                return true;

            if (!settings.HostSteamId.IsValid() || settings.HostSteamId == DewSteam.steamId)
            {
                NetworkClient.Disconnect();
                return false;
            }

            CancelLocalTicket();
            var identity = default(SteamNetworkingIdentity);
            identity.SetSteamID(settings.HostSteamId);
            var buffer = new byte[DirectEndpoint.MaxTicketBytes];
            _localTicket = SteamUser.GetAuthSessionTicket(buffer, buffer.Length, out uint length, ref identity);
            if (_localTicket == HAuthTicket.Invalid || length == 0 || length > buffer.Length)
            {
                FailLocalTicket();
                return false;
            }

            _ticketReadyCallback = Callback<GetAuthSessionTicketResponse_t>.Create(result =>
            {
                if (result.m_hAuthTicket != _localTicket)
                    return;
                if (result.m_eResult != EResult.k_EResultOK)
                {
                    FailLocalTicket();
                    return;
                }

                _ticketReadyCallback.Dispose();
                _ticketReadyCallback = null;
                NetworkClient.Send(new DewAuthRequestMessage
                {
                    userId = DewSteam.steamId.ToString(),
                    profileGuid = settings.Endpoint.ProtectProfile(DewSave.profileMain.guid, buffer, (int)length),
                    profileName = DewSave.profileMain.name
                });
            });
            __instance.StartCoroutine(WaitForLocalTicket(_localTicket));
            return false;
        }

        private static IEnumerator WaitForLocalTicket(HAuthTicket ticket)
        {
            yield return new WaitForSecondsRealtime(TicketTimeout);
            if (_localTicket == ticket && _ticketReadyCallback != null)
                FailLocalTicket();
        }

        private static void FailLocalTicket()
        {
            Debug.LogWarning("[Direct Co-op] Could not get a Steam session ticket");
            CancelLocalTicket();
            NetworkClient.Disconnect();
        }

        [HarmonyPatch(typeof(NetworkClient), nameof(NetworkClient.Shutdown))]
        [HarmonyPrefix]
        private static void OnClientShutdown() => CancelLocalTicket();

        [HarmonyPatch(typeof(DewNetworkAuthenticator), nameof(DewNetworkAuthenticator.OnStopClient))]
        [HarmonyPrefix]
        private static void OnStopClient() => CancelLocalTicket();

        private static void CancelLocalTicket()
        {
            _ticketReadyCallback?.Dispose();
            _ticketReadyCallback = null;
            if (_localTicket != HAuthTicket.Invalid && DewSteam.isInitialized)
                SteamUser.CancelAuthTicket(_localTicket);
            _localTicket = HAuthTicket.Invalid;
        }

        [HarmonyPatch(typeof(DewNetworkAuthenticator), nameof(DewNetworkAuthenticator.OnAuthRequestMessage))]
        [HarmonyPrefix]
        private static bool VerifySteamIdentity(DewNetworkAuthenticator __instance, NetworkConnectionToClient conn,
            DewAuthRequestMessage msg)
        {
            if (SteamSessionSettings.Current is not { IsHost: true, Endpoint: not null } settings ||
                conn is LocalConnectionToClient || ReferenceEquals(conn, _accepting))
                return true;

            if (settings.Cancelled)
            {
                Reject(conn, "the lobby is closing");
                return false;
            }

            if (conn.isAuthenticated || Guests.Values.Any(guest => guest.Connection == conn))
                return false;

            if (!settings.Endpoint.TryReadCredentials(msg.profileGuid, out string profile, out byte[] ticket) ||
                !ulong.TryParse(msg.userId, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ||
                Guests.ContainsKey(new CSteamID(id)) || !IsLobbyGuest(new CSteamID(id)))
            {
                Reject(conn, "missing lobby credentials");
                return false;
            }

            var steamId = new CSteamID(id);
            _validationCallback ??= Callback<ValidateAuthTicketResponse_t>.Create(OnTicketValidated);
            EBeginAuthSessionResult result = SteamUser.BeginAuthSession(ticket, ticket.Length, steamId);
            if (result != EBeginAuthSessionResult.k_EBeginAuthSessionResultOK)
            {
                Reject(conn, result.ToString());
                return false;
            }

            msg.profileGuid = profile;
            var guest = new Guest(conn, __instance, msg);
            Guests.Add(steamId, guest);
            __instance.StartCoroutine(WaitForValidation(steamId, guest));
            return false;
        }

        private static void OnTicketValidated(ValidateAuthTicketResponse_t response)
        {
            CSteamID steamId = response.m_SteamID;
            if (!Guests.TryGetValue(steamId, out var guest))
                return;

            if (SteamSessionSettings.Current?.Cancelled != false ||
                response.m_eAuthSessionResponse != EAuthSessionResponse.k_EAuthSessionResponseOK || !IsLobbyGuest(steamId))
            {
                EndGuestSession(steamId);
                Reject(guest.Connection, response.m_eAuthSessionResponse.ToString());
                return;
            }

            if (guest.Validated)
                return;

            guest.Validated = true;
            _accepting = guest.Connection;
            try
            {
                guest.Authenticator.OnAuthRequestMessage(guest.Connection, guest.Message);
            }
            finally
            {
                _accepting = null;
            }
        }

        private static IEnumerator WaitForValidation(CSteamID steamId, Guest guest)
        {
            yield return new WaitForSecondsRealtime(TicketTimeout);
            if (!guest.Validated && Guests.TryGetValue(steamId, out var current) && current == guest)
            {
                EndGuestSession(steamId);
                Reject(guest.Connection, "Steam validation timed out");
            }
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.OnServerDisconnect))]
        [HarmonyPrefix]
        private static void OnGuestDisconnected(NetworkConnectionToClient conn)
        {
            foreach (var entry in Guests)
            {
                if (entry.Value.Connection != conn)
                    continue;

                EndGuestSession(entry.Key);
                return;
            }
        }

        [HarmonyPatch(typeof(NetworkServer), nameof(NetworkServer.Shutdown))]
        [HarmonyPrefix]
        private static void EndGuestSessions()
        {
            foreach (var steamId in Guests.Keys.ToArray())
                EndGuestSession(steamId);

            _validationCallback?.Dispose();
            _validationCallback = null;
        }

        private static void EndGuestSession(CSteamID steamId)
        {
            if (Guests.Remove(steamId) && DewSteam.isInitialized)
                SteamUser.EndAuthSession(steamId);
        }

        private static bool IsLobbyGuest(CSteamID steamId)
        {
            if (!DewSteam.isInitialized || !steamId.IsValid() || steamId == DewSteam.steamId ||
                ManagerBase<LobbyManager>.softInstance?.service is not LobbyServiceSteam
                { currentLobby: LobbyInstanceSteam { isLobbyLeader: true } lobby })
                return false;

            CSteamID id = lobby.GetCSteamId();
            int members = SteamMatchmaking.GetNumLobbyMembers(id);
            for (int index = 0; index < members; index++)
            {
                if (SteamMatchmaking.GetLobbyMemberByIndex(id, index) == steamId)
                    return true;
            }
            return false;
        }

        private static void Reject(NetworkConnectionToClient connection, string reason)
        {
            Debug.LogWarning("[Direct Co-op] Rejected TCP authentication: " + reason);
            connection.Disconnect();
        }

        private sealed class Guest
        {
            public Guest(NetworkConnectionToClient connection, DewNetworkAuthenticator authenticator, DewAuthRequestMessage message)
            {
                Connection = connection;
                Authenticator = authenticator;
                Message = message;
            }

            public NetworkConnectionToClient Connection { get; }
            public DewNetworkAuthenticator Authenticator { get; }
            public DewAuthRequestMessage Message { get; }
            public bool Validated { get; set; }
        }
    }
}
