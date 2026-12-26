using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RunStatistics.QaRoom
{
    [HarmonyPatch(typeof(Room), nameof(Room.StartRoom))]
    public sealed partial class TestRoomMod : ModBehaviour
    {
        private static TestRoomMod _mod;
        private Room _room;
        private bool _requested;
        private bool _waitingForRoom;
        private bool _manualReady;
        private bool _monitorProfile;
        private bool _combatFailed;
        private bool _captureFailed;
        private bool _layoutFailed;
        private readonly Dictionary<string, string> _captures = new Dictionary<string, string>();
        private string _output;

        internal static void Log(string text) => Debug.Log($"[Run Statistics QA] {text} (t={Time.realtimeSinceStartup:F2}s)");

        private void Awake()
        {
            _mod = this;
            instance.isAlteringGameplay = true;
            harmony.PatchAll(typeof(TestRoomMod).Assembly);
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-runStatisticsQA");
            _requested = index >= 0;
            if (!_requested)
                return;
            if (index + 1 >= args.Length || !Path.IsPathFullyQualified(args[index + 1]))
            {
                Log("FAIL: an absolute output directory is required.");
                return;
            }
            _output = args[index + 1];
            Application.runInBackground = true;
            StartCoroutine(Run(Automate()));
        }

        private void OnDestroy()
        {
            _mod = null;
            harmony.UnpatchAll(harmony.Id);
        }

        private static bool SoloSession => NetworkServer.active && NetworkServer.dontListen && DewPlayer.local != null;
        private static bool Solo => SoloSession &&
            DewPlayer.gamePlayers.Count == 1 && DewPlayer.gamePlayers[0] == DewPlayer.local;

        private static bool TestProfile => DewSave.profileMain?.name == "Chaos Slots QA" &&
            !DewSave.profileMain.isCloudSynced;
        private static bool OfflineProfile => !DewSteam.isInitialized && TestProfile;

        [HarmonyPostfix]
        private static void Postfix(Room __instance)
        {
            if (_mod == null || _mod._room == __instance || (_mod._requested && !_mod._waitingForRoom) ||
                !Solo || !TestProfile || GameManager.softInstance is not PlayGameManager || __instance.isRevisit ||
                !__instance.gameObject.scene.name.StartsWith("Room_Forest_Start_", StringComparison.Ordinal))
                return;

            var zone = ZoneManager.softInstance;
            var settings = zone == null ? null : zone.lastLoadNodeSettings;
            if (settings == null || settings.isLoadingFromSave || settings.from != -1 ||
                zone.currentZoneIndex != 0 || zone.currentRoom != __instance)
                return;

            _mod._room = __instance;
            Log($"Fresh solo start: {__instance.gameObject.scene.name}");
            if (!_mod._requested)
            {
                _mod._manualReady = true;
                Log("Press F8 in the starting room to test shields.");
            }
        }

        private void Update()
        {
            if (!_manualReady)
                return;
            if (!TestProfile || _room == null || _room.isRevisit || !Solo || ZoneManager.softInstance == null ||
                ZoneManager.softInstance.currentRoom != _room)
            {
                _manualReady = false;
                return;
            }
            if (DewPlayer.local.hero == null || !Input.GetKeyDown(KeyCode.F8))
                return;
            _manualReady = false;
            StartCoroutine(Run(CheckRoom(_room)));
        }

        // Advance nested steps here so exceptions and timeouts share the same cleanup path.
        private IEnumerator Run(IEnumerator sequence)
        {
            var steps = new Stack<IEnumerator>();
            steps.Push(sequence);
            float deadline = Time.realtimeSinceStartup + (_requested ? 125 : 30);
            while (steps.Count > 0)
            {
                try
                {
                    if (_monitorProfile && !OfflineProfile)
                        throw new InvalidOperationException("Lost offline profile.");
                    if (Time.realtimeSinceStartup >= deadline)
                        throw new TimeoutException("Test did not complete in time.");
                    var step = steps.Peek();
                    if (!step.MoveNext())
                    {
                        (steps.Pop() as IDisposable)?.Dispose();
                        continue;
                    }
                    if (step.Current is IEnumerator child)
                    {
                        steps.Push(child);
                        continue;
                    }
                }
                catch (Exception error)
                {
                    _waitingForRoom = false;
                    Log("FAIL: " + error);
                    while (steps.Count > 0)
                        (steps.Pop() as IDisposable)?.Dispose();
                    if (_requested && OfflineProfile && (!NetworkServer.active ? !NetworkClient.active : NetworkServer.dontListen))
                        Application.Quit(1);
                    yield break;
                }
                yield return steps.Peek().Current as WaitForEndOfFrame;
            }
        }

        private IEnumerator DiagnoseCombat()
        {
            using var steps = CheckRoom(_room);
            while (true)
            {
                try
                {
                    if (!steps.MoveNext())
                        yield break;
                }
                catch (Exception error)
                {
                    _combatFailed = true;
                    Log("Combat check failed, continuing UI diagnostics: " + error);
                    yield break;
                }
                yield return steps.Current;
            }
        }

        private IEnumerator<object> CheckRoom(Room room)
        {
            if (_requested)
            {
                Log("Waiting for room initialization.");
                yield return new WaitForSecondsRealtime(3);
            }
            RequireRoom(room);
            var hero = DewPlayer.local.hero;
            Log($"Hero={hero.GetType().Name}, HP={hero.currentHealth}, shield={hero.Status.currentShield}, timeScale={Time.timeScale}.");
            var check = new ShieldCheck();
            Log("Spawning Leaf Hound.");
            var summon = hero.SpawnSummon<Sum_Q_SylvanCall_LeafHound>(hero.position, hero.transform.rotation);
            try
            {
                if (summon == null || summon.owner != hero.owner)
                    throw new InvalidOperationException("Missing allied summon.");
                yield return null;
                RequireRoom(room);
                var selfEffect = check.Grant(hero, hero, 100);
                var petEffect = check.Grant(hero, summon, 80);
                // OnCreate runs on the client. EntityStatus may update its combined total on a later tick.
                float readyBy = Time.realtimeSinceStartup + 2;
                do
                {
                    yield return null;
                    RequireRoom(room);
                    if (Time.realtimeSinceStartup > readyBy)
                        throw new TimeoutException($"Shield startup: self={selfEffect.shield?.amount}/{hero.Status.currentShield}, summon={petEffect.shield?.amount}/{summon.Status.currentShield}, timeScale={Time.timeScale}.");
                } while (selfEffect.shield?.isAlive != true || petEffect.shield?.isAlive != true ||
                    hero.Status.currentShield <= 0 || summon.Status.currentShield <= 0);
                check.VerifyGrants(selfEffect.shield, petEffect.shield);
                var self = check.Hit(hero, hero, selfEffect.shield, 40);
                var pet = check.Hit(hero, summon, petEffect.shield, 25);
                Log("Waiting for residual shields to expire.");
                float deadline = Time.realtimeSinceStartup + 10;
                while (self.isAlive || pet.isAlive)
                {
                    RequireRoom(room);
                    if (Time.realtimeSinceStartup > deadline)
                        throw new TimeoutException($"Shield expiry: self={self.isAlive}, summon={pet.isAlive}, timeScale={Time.timeScale}.");
                    yield return null;
                }
                RequireRoom(room);
                check.Verify("expiry");
            }
            finally
            {
                if (summon != null && NetworkServer.active)
                    summon.DestroyIfActive();
            }
            if (!_requested)
                Log("PASS");
            else
                _finalCheck = check;
        }

        private ShieldCheck _finalCheck;

        private static void RequireRoom(Room room)
        {
            if (!TestProfile)
                throw new InvalidOperationException("Expected a local Chaos Slots QA profile.");
            if (!Solo || room == null || ZoneManager.softInstance == null ||
                ZoneManager.softInstance.currentRoom != room || DewPlayer.local.hero == null)
                throw new InvalidOperationException("Left the solo starting room.");
        }

        private static bool TitleReady()
        {
            var title = ManagerBase<TitleManager>.softInstance;
            return title != null && (bool)AccessTools.Field(typeof(TitleManager), "_isStartRoutineOver").GetValue(title)
                && ManagerBase<UIManager>.softInstance != null && ManagerBase<UIManager>.instance.IsState("Title");
        }

        private static void RequireFreshProfile()
        {
            if (!OfflineProfile || DewSave.profileContinue == null || DewSave.profileContinue.continueData != null)
                throw new InvalidOperationException("A fresh local Chaos Slots QA profile without Steam is required.");
        }

        private IEnumerator Automate()
        {
            yield return Wait("title", TitleReady, 40);
            RequireFreshProfile();
            _monitorProfile = true;
            Directory.CreateDirectory(_output);
            Log("Entering solo lobby.");
            ManagerBase<TitleManager>.instance.EnterSingleplayerShapeOfDreams();
            yield return Wait("solo-lobby", () => ManagerBase<PlayLobbyManager>.softInstance != null && SoloSession &&
                GameSettingsManager.softInstance != null && GameSettingsManager.softInstance.state == GameState.InLobby &&
                ManagerBase<PlayLobbyManager>.instance.isEveryoneReady, 25);
            yield return new WaitForSecondsRealtime(2);
            RequireFreshProfile();
            if (!SoloSession || !ManagerBase<PlayLobbyManager>.instance.isEveryoneReady)
                throw new InvalidOperationException("Solo lobby lost readiness.");
            Log("Starting game.");
            _waitingForRoom = true;
            ManagerBase<PlayLobbyManager>.instance.StartGame();
            yield return Wait("room", () => _room != null, 35);
            _waitingForRoom = false;
            yield return DiagnoseCombat();
            RequireRoom(_room);
            string heroType = DewPlayer.local.hero.GetType().Name;
            var rpc = _combatFailed ? null : new SnapshotCheck(_finalCheck);
            if (rpc != null)
            {
                yield return rpc.Check(SnapshotCase.Live);
                yield return rpc.Check(SnapshotCase.DistinctCounters);
            }
            else
                yield return Snapshot("combat-error");
            Log("Opening hero details.");
            yield return Wait("hero-details", () => ManagerBase<UI_InGame_HeroDetailWindow>.softInstance != null);
            var toggle = ManagerBase<UI_InGame_HeroDetailWindow>.instance.alwaysShowToggle;
            bool previous = toggle.isChecked;
            try
            {
                toggle.isChecked = true;
                yield return Wait("launcher", () => GameObject.Find("RunStatisticsLauncher") != null);
                yield return Snapshot("launcher");
                CheckLauncher(false);
                yield return OpenTab("Launcher", "Overview", () => ClickAtCenter("RunStatisticsLauncher"));
                yield return Snapshot("overview");
                CheckLauncher(true);
                CheckPortraits("overview", heroType);
                yield return OpenTab("Shields", "Shields");
                yield return Snapshot("shields");
                yield return OpenTab("Loot", "Loot");
                yield return Snapshot("loot");
                yield return OpenTab("Overview", "Overview");
                var focus = GameObject.Find("RunStatisticsWindow").GetComponent<IGamepadFocusableOverrideInput>();
                yield return OpenTab("DpadRight", "Shields", () => focus.OnGamepadDpadRight());
                yield return OpenTab("DpadLeft", "Overview", () => focus.OnGamepadDpadLeft());
                Click("Close");
            }
            finally
            {
                if (toggle != null)
                    toggle.isChecked = previous;
            }

            RequireRoom(_room);
            var location = FindGemSlot(DewPlayer.local.hero);
            yield return PrepareEssence(location);
            RequireRoom(_room);
            Log("Ending run.");
            GameManager.softInstance.WrapUpAndShowResult(DewGameResult.ResultType.GameOver);
            yield return Wait("results", () => GameObject.Find("RunStatisticsResultLauncher") != null &&
                GameObject.Find("RunStatisticsSummary") != null, 20);
            yield return new WaitForSecondsRealtime(2);
            if (rpc != null)
            {
                try { _finalCheck.Verify("result", final: true); }
                catch (Exception error)
                {
                    _combatFailed = true;
                    Log("Final counters failed: " + error);
                }
                yield return rpc.Check(SnapshotCase.Final);
            }
            yield return CheckSummaryHover();
            CheckResultButtons();
            yield return CheckEssenceResult(location);
            yield return OpenResultOverview();
            yield return Snapshot("final");
            CheckPortraits("final", heroType);
            yield return OpenTab("Shields", "Shields");
            yield return Snapshot("final-shields");
            yield return OpenTab("Loot", "Loot");
            yield return Snapshot("final-loot");
            yield return OpenTab("Overview", "Overview");
            yield return OpenTab("Shields", "Shields");
            Click("Close");
            yield return Wait("close-table", () => GameObject.Find("RunStatisticsPanel") == null);
            yield return CheckSummaryClick(true);
            yield return CheckSummaryClick(false);
            yield return FourColumns();
            Log("Returning to title.");
            DewNetworkManager.instance.EndSession();
            _monitorProfile = false;
            yield return Wait("return-title", TitleReady, 25);
            RequireFreshProfile();
            if (_combatFailed)
                throw new InvalidOperationException("Combat check failed. See diagnostics and screenshots.");
            if (rpc.Failed)
                throw new InvalidOperationException("Snapshot transport failed. See RPC diagnostics and screenshots.");
            if (_captureFailed)
                throw new InvalidOperationException("Failed to save one or more screenshots.");
            if (_layoutFailed)
                throw new InvalidOperationException("UI validation failed. See button bounds and portrait diagnostics.");
            Log("PASS");
            ManagerBase<TitleManager>.instance.ExitToDesktop();
        }

        private IEnumerator Wait(string stage, Func<bool> ready, float timeout = 13)
        {
            Log($"Waiting for {stage}, timeout={timeout}s.");
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            while (!ready())
            {
                float elapsed = Time.realtimeSinceStartup - start;
                if (!captured && elapsed >= 10 && OfflineProfile && Directory.Exists(_output))
                {
                    captured = true;
                    Log($"Still waiting for {stage}, timeScale={Time.timeScale}, solo={SoloSession}. Capturing screen.");
                    yield return CaptureFrame("waiting-" + stage);
                }
                if (elapsed >= timeout)
                    throw new TimeoutException($"Timed out waiting for {stage} after {elapsed:F1}s.");
                yield return null;
            }
            Log($"Ready: {stage}.");
        }

        private IEnumerator FourColumns()
        {
            Log("Rendering four synthetic QA rows in a separate UI window.");
            string[] types = { "Hero_Lacerta", "Hero_Mist", "Hero_Aurena", "Hero_Vesper" };
            var root = new GameObject("RunStatisticsQaPreview", typeof(RectTransform));
            try
            {
                try
                {
                    var assembly = AccessTools.TypeByName("RunStatistics.RunStatisticsMod").Assembly;
                    var player = assembly.GetType("RunStatistics.PlayerStats", true);
                    var rows = Array.CreateInstance(player, types.Length);
                    var shields = player.GetField("Shields");
                    int[] grants = { 120, 1350, 28400, 365000 };
                    for (int i = 0; i < types.Length; i++)
                    {
                        object row = Activator.CreateInstance(player);
                        player.GetField("Guid").SetValue(row, "test-" + i);
                        player.GetField("Name").SetValue(row, "QA " + (i + 1));
                        player.GetField("Hero").SetValue(row, types[i]);
                        player.GetField("Level").SetValue(row, 8 + i);
                        player.GetField("Damage").SetValue(row, (i + 1) * 1200f);
                        player.GetField("Received").SetValue(row, (4 - i) * 130f);
                        player.GetField("Kills").SetValue(row, (i + 1) * 11);
                        player.GetField("HealOthers").SetValue(row, (4 - i) * 52f);
                        player.GetField("CombatTime").SetValue(row, 120);
                        var totals = Activator.CreateInstance(shields.FieldType);
                        void SetShield(string recipient, double granted, double fraction)
                        {
                            double spent = Math.Round(granted * fraction);
                            shields.FieldType.GetField(recipient + "Granted").SetValue(totals, granted);
                            shields.FieldType.GetField(recipient + "Spent").SetValue(totals, spent);
                            shields.FieldType.GetField(recipient + "Blocked").SetValue(totals, spent);
                        }
                        SetShield("Self", grants[i], 0.90 - 0.20 * i);
                        SetShield("Allies", grants[3 - i], 0.35 + 0.15 * i);
                        SetShield("Summons", grants[(i + 1) % 4], 0.55 + 0.10 * i);
                        shields.SetValue(row, totals);
                        player.GetField("HasShields").SetValue(row, true);
                        var source = player.GetField("Source");
                        source.SetValue(row, Enum.Parse(source.FieldType, "Final"));
                        rows.SetValue(row, i);
                    }
                    var windowType = assembly.GetType("RunStatistics.UiWindow", true);
                    var tab = assembly.GetType("RunStatistics.StatsTab", true);
                    var create = AccessTools.Constructor(windowType, new[] { typeof(RectTransform), typeof(bool), tab, typeof(Action) });
                    var window = create.Invoke(new object[] { root.transform, true, Enum.Parse(tab, "Overview"), new Action(() => { }) });
                    AccessTools.Method(windowType, "Refresh").Invoke(window, new object[] { rows, true });
                }
                catch (Exception error)
                {
                    _layoutFailed = true;
                    Log("Four-column preview failed: " + error);
                    yield break;
                }
                yield return Snapshot("overview-qa-4");
                CheckPortraits("overview-qa-4", types);
            }
            finally
            {
                Destroy(root);
            }
        }

        private void CheckPortraits(string stage, params string[] types)
        {
            UI_HeroIcon reference = null;
            var random = UnityEngine.Random.state;
            try
            {
                foreach (var view in View.instances)
                    if (view is UI_InGame_ScoreboardView board && board != null && board.itemPrefab != null && board.itemPrefab.icon != null)
                    {
                        reference = Instantiate(board.itemPrefab.icon);
                        break;
                    }
                if (reference == null)
                    reference = Instantiate(FindAnyObjectByType<UI_InGame_Result_PlayerName>().heroIcon);
                reference.gameObject.SetActive(false);
                var panel = GameObject.Find("RunStatisticsPanel");
                int count = 0;
                foreach (var element in panel.GetComponentsInChildren<RectTransform>())
                {
                    if (element.name != "Hero")
                        continue;
                    string heroType = types[count++];
                    reference.Setup(heroType);
                    var expected = reference.icon;
                    var native = element.GetComponent<UI_HeroIcon>();
                    var image = native != null ? native.icon : element.GetComponent<Image>();
                    if (image == null || !image.isActiveAndEnabled)
                        throw new InvalidOperationException("Missing active hero image.");
                    var bounds = ScreenBounds(image.rectTransform);
                    var rect = image.rectTransform.rect;
                    float scaleRatio = bounds.width * rect.height / (bounds.height * rect.width);
                    Log($"{stage}: {heroType}, native={native != null}, sprite={image.overrideSprite?.name}, expected={expected.overrideSprite?.name}, tint={image.color}, expected tint={expected.color}, preserveAspect={image.preserveAspect}, scale ratio={scaleRatio}.");
                    if (expected.overrideSprite == null || image.overrideSprite != expected.overrideSprite || image.color != expected.color ||
                        !image.preserveAspect || !(Mathf.Abs(scaleRatio - 1) < 0.01f))
                        throw new InvalidOperationException("Expected an unmodified game portrait with preserved aspect.");
                }
                if (count != types.Length)
                    throw new InvalidOperationException($"Expected {types.Length} portraits, got {count}.");
            }
            catch (Exception error)
            {
                _layoutFailed = true;
                Log($"{stage} portrait check failed: {error}");
            }
            finally
            {
                UnityEngine.Random.state = random;
                if (reference != null)
                    Destroy(reference.gameObject);
            }
        }
        private static Rect ScreenBounds(RectTransform button)
        {
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            button.GetWorldCorners(corners);
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            foreach (var corner in corners)
            {
                var point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            Log($"{button.name}: screen bounds {min} – {max}.");
            if (!(min.x < max.x && min.y < max.y) || min.x < -0.5f || min.y < -0.5f ||
                max.x > Screen.width + 0.5f || max.y > Screen.height + 0.5f)
                throw new InvalidOperationException($"Invalid screen bounds for {button.name}.");
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private IEnumerator OpenTab(string button, string expected, Func<bool> navigate = null)
        {
            Exception failure = null;
            try
            {
                if (navigate == null)
                    Click(button);
                else if (!navigate())
                    throw new InvalidOperationException($"Window rejected {button}.");
            }
            catch (Exception error) { failure = error; }
            yield return null;
            if (failure == null)
            {
                try
                {
                    var mod = FindAnyObjectByType(AccessTools.TypeByName("RunStatistics.RunStatisticsMod"));
                    var tab = Traverse.Create(mod).Field("_ui").Field("_window").Field("_tab").GetValue();
                    if (GameObject.Find("RunStatisticsPanel") == null || tab?.ToString() != expected)
                        throw new InvalidOperationException($"{button}: expected {expected}, got {tab ?? "no tab"}.");
                    if (expected == "Overview")
                        foreach (var child in GameObject.Find("RunStatisticsWindow").GetComponentsInChildren<Transform>(true))
                            if (child.name == "RunStatisticsDetails")
                                throw new InvalidOperationException("Unexpected recipient shortcut in Overview.");
                    Log($"{button} opened {expected}.");
                }
                catch (Exception error) { failure = error; }
            }
            if (failure != null)
            {
                Log("Tab transition failed: " + failure);
                yield return CaptureFrame("tab-error-" + button);
                throw new InvalidOperationException($"Failed to open {expected} via {button}.", failure);
            }
        }

        private static void Click(string name)
        {
            Log("Click " + name);
            var button = GameObject.Find("RunStatistics" + name)?.GetComponent<Button>();
            if (button == null || !button.IsInteractable())
                throw new InvalidOperationException("Button unavailable: " + name);
            button.onClick.Invoke();
        }

        private IEnumerator Snapshot(string name)
        {
            yield return new WaitForSecondsRealtime(0.8f);
            yield return CaptureFrame(name);
        }

        private IEnumerator CaptureFrame(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_output, name + ".png");
            var previous = RenderTexture.active;
            RenderTexture target = null;
            Texture2D frame = null;
            try
            {
                int width = Screen.width, height = Screen.height;
                target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(target);
                RenderTexture.active = target;
                frame = new Texture2D(width, height, TextureFormat.RGB24, false);
                frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                byte[] rgb = frame.GetRawTextureData();
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    int stride = width * 3;
                    var row = new byte[stride];
                    for (int y = 0; y < height / 2; y++)
                    {
                        int top = y * stride, bottom = (height - 1 - y) * stride;
                        Buffer.BlockCopy(rgb, top, row, 0, stride);
                        Buffer.BlockCopy(rgb, bottom, rgb, top, stride);
                        Buffer.BlockCopy(row, 0, rgb, bottom, stride);
                    }
                    frame.LoadRawTextureData(rgb);
                }
                frame.Apply();
                byte[] data = frame.EncodeToPNG();
                if (data == null || data.Length == 0)
                    throw new InvalidOperationException("Empty PNG.");
                File.WriteAllBytes(path, data);
                if (IsBlank(rgb))
                    throw new InvalidOperationException($"Blank frame saved to {path}.");
                if (!name.StartsWith("waiting-", StringComparison.Ordinal))
                {
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    string hash = Convert.ToBase64String(sha.ComputeHash(rgb));
                    if (_captures.TryGetValue(hash, out var duplicate))
                        throw new InvalidOperationException($"{name} is identical to {duplicate}.");
                    _captures.Add(hash, name);
                }
                Log($"Saved {width}x{height} to {path}.");
            }
            catch (Exception error)
            {
                if (!name.StartsWith("waiting-", StringComparison.Ordinal))
                    _captureFailed = true;
                Log($"Capture failed for {name}: {error}");
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null)
                    RenderTexture.ReleaseTemporary(target);
                if (frame != null)
                    Destroy(frame);
            }
        }

        private static bool IsBlank(byte[] rgb)
        {
            for (int i = 3; i < rgb.Length; i++)
                if (rgb[i] != rgb[i % 3])
                    return false;
            return true;
        }
    }
}
