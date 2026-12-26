using System;
using UnityEngine;

namespace RunStatistics
{
    public sealed class RunStatisticsMod : ModBehaviour
    {
        private UiController _ui;

        private void Awake()
        {
            try
            {
                harmony.PatchAll(typeof(RunStatisticsMod).Assembly);
                CallOnNetworkedManager<ClientEventManager>(StatsReader.Listen);
                CallOnNetworkedManager<ActorManager>(StatsReader.ListenActors);
            }
            catch
            {
                harmony.UnpatchAll(harmony.Id);
                enabled = false;
                throw;
            }
        }

        private void Update()
        {
            Sync.Update();
            StatsReader.UpdateGuests();

            var game = InGameUIManager.softInstance;
            var global = GlobalUIManager.softInstance;
            var input = InputManager.softInstance;
            if (_ui != null && !_ui.Matches(game, global, input))
                DetachUi();
            if (game == null || global == null || input == null)
                return;

            try
            {
                _ui ??= new UiController(this, game, global, input);
                _ui.Refresh();
            }
            catch (Exception ex)
            {
                DetachUi();
                Debug.LogException(ex);
            }
        }

        private void OnDisable() => DetachUi();

        private void DetachUi()
        {
            _ui?.Detach();
            _ui = null;
        }

        private void OnDestroy()
        {
            DetachUi();
            harmony.UnpatchAll(harmony.Id);
            Sync.Clear();
            StatsReader.Reset();
            ShieldTracker.Reset();
        }
    }
}
