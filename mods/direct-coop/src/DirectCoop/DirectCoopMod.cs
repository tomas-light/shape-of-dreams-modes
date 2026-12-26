using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using Mirror;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DirectCoop
{
    public sealed class DirectCoopMod : ModBehaviour
    {
        private const string PatchId = "com.pikac.directcoop.session";
        private const string LaunchInviteHandledKey = "com.pikac.directcoop.launch-invite-handled";

        private readonly List<Button> _buttons = new List<Button>();
        private UI_Title_CreateLobbyView _hostView;
        private Button.ButtonClickedEvent _stockCreateClick;
        private static readonly AccessTools.FieldRef<UI_Title_CreateLobbyView, DewNetworkStartSettings> LobbySettings =
            AccessTools.FieldRefAccess<UI_Title_CreateLobbyView, DewNetworkStartSettings>("_state");
        private Callback<GameLobbyJoinRequested_t> _steamInvite;
        private Harmony _patches;
        private static bool _starting;

        internal static DirectCoopMod Instance;
        private CSteamID _pendingInvite;
        private Callback<LobbyDataUpdate_t> _inviteData;
        private bool _receivedInviteData;
        private bool _inviteDataSucceeded;
        private int _inviteSequence;
        internal static bool PassingStockInvite;

        private void Awake()
        {
            if (Harmony.HasAnyPatches(PatchId))
                StartCoroutine(WaitForPreviousSession());
            else
                Activate();
        }

        private IEnumerator WaitForPreviousSession()
        {
            while (Harmony.HasAnyPatches(PatchId))
                yield return null;
            Activate();
        }

        private void Activate()
        {
            Instance = this;
            CoopTrace.Open();
            _patches = new Harmony(PatchId);
            try
            {
                _patches.PatchAll(typeof(DirectCoopMod).Assembly);
            }
            catch (Exception exception)
            {
                _patches.UnpatchAll(PatchId);
                _patches = null;
                Debug.LogException(exception);
                return;
            }

            SceneManager.sceneLoaded += OnSceneLoaded;
            StartCoroutine(AttachSteam());
            CoopTrace.Event("patches-active");
        }

        private IEnumerator AttachSteam()
        {
            while (!DewSteam.isInitialized) yield return null;
            CoopTrace.Listen();
            _inviteData = Callback<LobbyDataUpdate_t>.Create(data =>
            {
                if (_pendingInvite.m_SteamID == data.m_ulSteamIDLobby && data.m_ulSteamIDMember == data.m_ulSteamIDLobby)
                {
                    _receivedInviteData = true;
                    _inviteDataSucceeded = data.m_bSuccess != 0;
                }
            });
            if (!DewBuildProfile.current.useSteamLobbyAndRelay)
                _steamInvite = Callback<GameLobbyJoinRequested_t>.Create(OnSteamInvite);
            RecoverLaunchInvite();
            foreach (var view in FindObjectsByType<UI_Title_TitleView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AddButton(view);
            Debug.Log("[Direct Co-op] Ready");
        }

        private void OnDestroy()
        {
            if (_hostView != null)
                _hostView.Hide();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _steamInvite?.Dispose();
            _inviteData?.Dispose();
            CoopTrace.Close();
            RoomSync.Reset();
            Instance = null;
            foreach (var button in _buttons)
            {
                if (button != null)
                    Destroy(button.gameObject);
            }
            if (_patches != null)
                SteamSessionPatches.UnloadAfterSession(_patches, _starting);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CoopTrace.Event("scene-loaded", scene.name);
            _starting = false;
            if (scene.name != "Title")
                return;
            RoomSync.Reset();
            foreach (var view in FindObjectsByType<UI_Title_TitleView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AddButton(view);
        }

        private void AddButton(UI_Title_TitleView view)
        {
            if (view.coopObject == null || !DewSteam.isInitialized ||
                _buttons.Exists(button => button != null && button.transform.IsChildOf(view.coopObject.transform)))
                return;

            var candidates = view.coopObject.GetComponentsInChildren<Button>(true);
            Button template = Array.Find(candidates, button =>
                Array.Exists(button.GetComponentsInChildren<DewLocalizedText>(true), label =>
                    label.key != null && label.key.IndexOf("Create", StringComparison.OrdinalIgnoreCase) >= 0));
            template ??= Array.Find(candidates, button =>
                button.GetComponentInChildren<TextMeshProUGUI>(true) != null);
            if (template == null)
            {
                Debug.LogWarning("[Direct Co-op] No co-op button template");
                return;
            }

            // Keep the stock hierarchy and layout, but replace the serialized click and label.
            var button = Instantiate(template, template.transform.parent);
            button.gameObject.name = "DirectCoopButton";
            button.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(ShowHostOptions);
            foreach (var localizer in button.GetComponentsInChildren<DewLocalizedText>(true))
            {
                localizer.enabled = false;
                Destroy(localizer);
            }
            foreach (var tooltip in button.GetComponentsInChildren<UI_TitleDescTooltip>(true))
            {
                tooltip.enabled = false;
                Destroy(tooltip);
            }
            var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            text.text = Text("Создать P2P лобби", "Create P2P Lobby");
            button.gameObject.SetActive(true);
            _buttons.RemoveAll(existing => existing == null);
            _buttons.Add(button);
            Debug.Log("[Direct Co-op] Added the co-op menu button");
        }

        private void ShowHostOptions()
        {
            if (_starting || _hostView != null)
                return;

            var view = FindFirstObjectByType<UI_Title_CreateLobbyView>(FindObjectsInactive.Include);
            if (view == null)
            {
                ShowMessage(Text("Не удалось открыть настройки лобби.", "Could not open the lobby settings."));
                return;
            }
            if (view.isShowing)
                return;

            view.Show();
            view.lobbyTypeDropdown.value = DewLobbyType.InviteOnly;
            view.lobbyTypeDropdown.ClearOptions();
            view.lobbyTypeDropdown.AddOption(DewLocalization.GetUIValue("Lobby_Type_InviteOnly"), DewLobbyType.InviteOnly);
            _hostView = view;
            _stockCreateClick = view.createLobbyButton.onClick;
            view.createLobbyButton.onClick = new Button.ButtonClickedEvent();
            view.createLobbyButton.onClick.AddListener(CreateSelectedLobby);
            view.onHide.AddListener(RestoreCreateButton);
        }

        private void CreateSelectedLobby()
        {
            var view = _hostView;
            if (view == null || !view.createLobbyButton.interactable)
                return;

            var options = LobbySettings(view);
            if (StartSession(SteamSessionSettings.FromHostOptions(options)))
                view.Hide();
        }

        private void RestoreCreateButton()
        {
            _hostView.createLobbyButton.onClick = _stockCreateClick;
            _hostView.onHide.RemoveListener(RestoreCreateButton);
            _stockCreateClick = null;
            _hostView = null;
        }

        private static void OnSteamInvite(GameLobbyJoinRequested_t invite)
        {
            if (invite.m_steamIDLobby.IsValid() && invite.m_steamIDLobby.IsLobby())
                JoinSteamLobby(invite.m_steamIDLobby);
        }

        internal static void JoinSteamLobby(CSteamID lobby)
        {
            if (Instance != null && Instance._pendingInvite != lobby)
                Instance.StartCoroutine(Instance.ResolveInvite(lobby));
        }

        private IEnumerator ResolveInvite(CSteamID lobby)
        {
            int sequence = ++_inviteSequence;
            _pendingInvite = lobby;
            _receivedInviteData = false;
            _inviteDataSucceeded = false;
            CoopTrace.Event("invite", lobby.ToString());
            bool requested = SteamMatchmaking.RequestLobbyData(lobby);
            if (requested)
            {
                float deadline = Time.realtimeSinceStartup + 8f;
                while (!_receivedInviteData && sequence == _inviteSequence && Time.realtimeSinceStartup < deadline)
                    yield return null;
            }
            if (sequence != _inviteSequence) yield break;
            _pendingInvite = default;
            if (!_inviteDataSucceeded)
            {
                CoopTrace.Event("invite-data-failed", $"lobby={lobby} requested={requested} callback={_receivedInviteData}");
                ShowMessage(Text("Steam не загрузил данные лобби. Примите приглашение ещё раз.",
                    "Steam could not load the lobby details. Accept the invitation again."));
                yield break;
            }
            string protocol = SteamMatchmaking.GetLobbyData(lobby, SteamSessionSettings.Marker);
            CoopTrace.Event("invite-protocol", $"lobby={lobby} version={protocol} refreshed={_receivedInviteData}");
            if (protocol == SteamSessionSettings.Protocol)
                JoinModLobby(lobby);
            else if (!string.IsNullOrEmpty(protocol))
                ShowMessage(Text("Версии Direct Co-op различаются.", "Direct Co-op versions do not match."));
            else if (DewBuildProfile.current.useSteamLobbyAndRelay)
            {
                var service = ManagerBase<LobbyManager>.softInstance?.GetComponent<LobbyServiceSteam>();
                PassingStockInvite = true;
                try { if (service != null) AccessTools.Method(typeof(LobbyServiceSteam), "HandleExternalJoinRequest").Invoke(service, new object[] { lobby.ToString() }); }
                finally { PassingStockInvite = false; }
            }
            else
                ShowMessage(Text("Приглашение не содержит метку Direct Co-op. Проверьте версию у хоста и повторите приглашение.", "Direct Co-op lobby information unavailable. Check the host version and invite again."));
        }

        private static void JoinModLobby(CSteamID lobby)
        {
            if (DewSave.profileMainPath == null)
                return;

            string scene = SceneManager.GetActiveScene().name;
            if (scene != "Title" && scene != "Intro" && scene != "Collectables")
            {
                ManagerBase<MessageManager>.instance.ShowMessageLocalized("Message_Steam_CannotAcceptInvitationInsideGame");
                return;
            }

            if (_starting)
                return;

            StartSession(new SteamSessionSettings
            {
                networkMode = DewNetworkMode.MultiplayerJoinLobby,
                address = lobby.ToString()
            });
        }

        private void RecoverLaunchInvite()
        {
            if (AppDomain.CurrentDomain.GetData(LaunchInviteHandledKey) != null)
                return;

            var extractAddress = AccessTools.Method(typeof(LobbyServiceSteam), "ExtractLaunchAddress");
            SteamApps.GetLaunchCommandLine(out string steamCommandLine, 1024);
            var address = (string)extractAddress.Invoke(null, new object[] { steamCommandLine }) ??
                (string)extractAddress.Invoke(null, new object[] { string.Join(" ", Environment.GetCommandLineArgs()) });
            if (!TryParseSteamLobby(address, out var lobby))
                return;

            AppDomain.CurrentDomain.SetData(LaunchInviteHandledKey, true);
            StartCoroutine(ReplayWhenTitleIsReady(lobby));
        }

        private static IEnumerator ReplayWhenTitleIsReady(CSteamID lobby)
        {
            float deadline = Time.realtimeSinceStartup + 45f;
            string address = lobby.ToString();
            while (Time.realtimeSinceStartup < deadline)
            {
                // Steam may have already routed this through the stock launch handler while mods loaded.
                if (NetworkClient.isConnected || SteamSessionSettings.Current?.address == address)
                    yield break;

                var transition = ManagerBase<TransitionManager>.softInstance;
                if (!_starting && !DewMod.isLoadingMod && DewSave.profileMainPath != null &&
                    SceneManager.GetActiveScene().name == "Title" && !NetworkClient.active &&
                    !NetworkServer.active && transition?.state == TransitionManager.StateType.Normal)
                {
                    Debug.Log("[Direct Co-op] Handling the launch invitation after mods finished loading");
                    JoinSteamLobby(lobby);
                    yield break;
                }

                yield return null;
            }
        }

        internal static bool TryParseSteamLobby(string address, out CSteamID lobby)
        {
            lobby = default;
            if (!ulong.TryParse(address, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id))
                return false;

            lobby = new CSteamID(id);
            return lobby.IsValid() && lobby.IsLobby();
        }

        internal static bool StartSession(SteamSessionSettings settings)
        {
            var transition = ManagerBase<TransitionManager>.softInstance;
            if (_starting || transition == null || transition.state != TransitionManager.StateType.Normal ||
                NetworkClient.active || NetworkServer.active)
                return false;

            var manager = ManagerBase<LobbyManager>.softInstance;
            if (!DewSteam.isInitialized || manager == null || !manager.TryGetComponent<LobbyServiceSteam>(out _))
            {
                ShowMessage(Text("Лобби Steam недоступны.", "Steam lobbies are unavailable."));
                return false;
            }

            CoopTrace.Event("session-start", $"{settings.networkMode} settingsKey={settings.customGameSettingsSaveKey ?? "default"} gameMods=[{string.Join(",", settings.addedGameMods)}]");
            transition.PlayGame(settings);
            _starting = true;
            return true;
        }

        internal static string Text(string russian, string english) =>
            DewSave.profileMain?.language?.StartsWith("ru", StringComparison.OrdinalIgnoreCase) == true ? russian : english;

        private void Update()
        {
            if (_patches == null) return;
            RoomSync.Tick();
            CoopTrace.Tick();
        }

        private void OnGUI()
        {
            RoomSync.Draw();
            CoopTrace.Draw();
        }

        private static void ShowMessage(string message) =>
            ManagerBase<MessageManager>.softInstance?.ShowMessage(new DewMessageSettings
            {
                rawContent = message,
                defaultButton = DewMessageSettings.ButtonType.Ok
            });
    }

    internal sealed class SteamSessionSettings : DewNetworkStartSettings
    {
        public LobbyServiceProvider PreviousService;
        internal const string Protocol = "4";
        internal const string Marker = "directCoopProtocol";

        public bool Cancelled;

        internal static SteamSessionSettings FromHostOptions(DewNetworkStartSettings options) => new SteamSessionSettings
        {
            networkMode = options.networkMode,
            lobbyType = DewLobbyType.InviteOnly,
            lobbyName = options.lobbyName,
            addedGameMods = options.addedGameMods,
            customGameSettingsSaveKey = options.customGameSettingsSaveKey,
            maxPlayers = options.maxPlayers,
            continueData = options.continueData
        };

        public bool IsHost => networkMode == DewNetworkMode.MultiplayerHost ||
            networkMode == DewNetworkMode.MultiplayerHostRestart;

        public static SteamSessionSettings Current => DewNetworkManager.startSettings as SteamSessionSettings;
    }
}
