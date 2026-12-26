using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using static RunStatistics.Ui;

namespace RunStatistics
{
    internal sealed class UiController
    {
        private readonly MonoBehaviour _owner;
        private readonly InGameUIManager _game;
        private readonly GlobalUIManager _global;
        private readonly InputManager _input;
        private readonly DewInputTrigger _menu, _escape, _left, _right;
        private BackHandler _back;
        private UI_InGame_HeroDetailWindow _stats;
        private Hero _hero;
        private RectTransform _launcher;
        private UiResults _results;
        private UiWindow _window;
        private RectTransform _overlay;
        private UiWindowFocus _windowFocus;
        private UiEntryFocus _entryFocus;
        private bool _inputBlocked;
        private float _nextUpdate;
        private string _language;

        internal UiController(MonoBehaviour owner, InGameUIManager game, GlobalUIManager global, InputManager input)
        {
            _owner = owner;
            _game = game;
            _global = global;
            _input = input;
            _menu = Trigger(() => DewSave.profileMain.controls.menu);
            _escape = KeyTrigger(Key.Escape);
            _left = KeyTrigger(Key.LeftArrow);
            _right = KeyTrigger(Key.RightArrow);
        }

        internal bool Matches(InGameUIManager game, GlobalUIManager global, InputManager input) =>
            ReferenceEquals(game, _game) && ReferenceEquals(global, _global) && ReferenceEquals(input, _input);

        private DewInputTrigger KeyTrigger(Key key)
        {
            var binding = DewBinding.KeyboardOnly(key);
            return Trigger(() => binding);
        }

        private DewInputTrigger Trigger(Func<DewBinding> binding) => new DewInputTrigger
        {
            owner = _owner,
            binding = binding,
            isValidCheck = () => _window != null && CanDisplay(),
            priority = -100
        };

        private bool CanDisplay()
        {
            if (_window != null && (_overlay == null || !_overlay.gameObject.activeInHierarchy))
                return false;
            if (_game == null || _global == null || _global.isTutorialHighlighting ||
                _global.currentMenuView is UnityEngine.Object menu && menu != null && _global.currentMenuView.IsShowing())
                return false;
            var messages = MessageManager.softInstance;
            if (messages != null && messages.isShowingMessage)
                return false;

            if (_results != null)
                return _results.View != null && _results.View.isShowing;

            return _hero != null && _stats != null && _game.IsState("Playing") && !_game.isDoingEnding &&
                !_game.isScoreboardDisplayed && _game.isWorldDisplayed == WorldDisplayStatus.None;
        }

        internal void Refresh()
        {
            UI_InGame_ResultView view = null;
            foreach (var shown in View.shownInstances)
                if (shown is UI_InGame_ResultView result && result != null && result.isShowing)
                {
                    view = result;
                    break;
                }

            var stats = view == null ? UI_InGame_HeroDetailWindow.softInstance : null;
            var local = DewPlayer.local;
            var hero = stats != null && local != null ? local.hero : null;
            if (!ReferenceEquals(_results?.View, view) || !ReferenceEquals(_stats, stats) ||
                !ReferenceEquals(_hero, hero) || Language != _language)
            {
                ClearViews();
                _language = Language;
                _stats = stats;
                _hero = hero;
                if (view != null)
                {
                    _results = new UiResults(view, Open);
                    _results.Attach();
                }
            }

            if (_results != null)
                _results.Refresh();
            else
                UpdateLauncher();

            if (_window == null)
                return;

            // The panel has an independent lifetime. Releasing edit/hero detail
            // hides only the launcher, and does not close the comparison.
            if (_overlay == null || !CanDisplay() || _escape.down || _menu.down)
            {
                Close();
                return;
            }
            if (_left.down || _right.down)
                _window.Switch(_left.down ? -1 : 1);
            if (Time.unscaledTime >= _nextUpdate)
            {
                _nextUpdate = Time.unscaledTime + .33f;
                _window.Refresh(StatsReader.Capture());
            }
        }

        private void UpdateLauncher()
        {
            bool visible = _stats != null && _stats.isShown && CanDisplay();
            if (visible)
            {
                if (_launcher == null)
                    _launcher = Launcher(_stats.transform, () => Open(StatsTab.Overview));
                var stars = _stats.transform.Find("Constellations");
                bool below = stars != null && stars.gameObject.activeSelf;
                _launcher.anchoredPosition = new Vector2(8, below ? -56 : 0);
            }
            if (_launcher != null && _launcher.gameObject.activeSelf != visible)
                _launcher.gameObject.SetActive(visible);
        }

        private void Open(StatsTab tab)
        {
            if (_window != null || !CanDisplay() ||
                _results == null && (!_stats.isShown || _game.disablePlayingInput))
                return;

            try
            {
                _overlay = Create("RunStatisticsWindow", null);
                SceneManager.MoveGameObjectToScene(_overlay.gameObject, _game.gameObject.scene);
                _window = new UiWindow(_overlay, _results != null, tab, () => Close());
                _window.Focus(_results?.SelectedGuid, StatsReader.Capture());
                _entryFocus = _global.focused as UiEntryFocus;
                _windowFocus = _overlay.gameObject.AddComponent<UiWindowFocus>();
                _windowFocus.display = SelectionDisplayType.Dont;
                _windowFocus.CanDisplay = CanDisplay;
                _windowFocus.Window = _window;
                if (DewInput.currentMode == InputMode.Gamepad)
                    _global.SetFocus(_windowFocus);
                _nextUpdate = Time.unscaledTime + .33f;
                _back = _global.AddBackHandler(_owner, 3000, () => CanDisplay() && Close());
                if (_results == null)
                {
                    _game.DisablePlayingInput();
                    _inputBlocked = true;
                }
            }
            catch (Exception ex)
            {
                Close();
                Debug.LogException(ex);
            }
        }

        private bool Close(bool restoreFocus = true)
        {
            bool open = _window != null;
            bool returnToEntry = restoreFocus && _entryFocus != null && _windowFocus != null &&
                _global != null && ReferenceEquals(_global.focused, _windowFocus) && CanDisplay();
            _window = null;
            if (_inputBlocked && _game != null)
                _game.EnablePlayingInput();
            _inputBlocked = false;
            if (_back != null && _global != null)
                _global.RemoveBackHandler(_back);
            _back = null;
            Remove(_overlay);
            _overlay = null;
            _windowFocus = null;
            if (returnToEntry && _global != null && _global.focused == null && _entryFocus != null && _entryFocus.CanReturn())
                _global.SetFocus(_entryFocus);
            _entryFocus = null;
            return open;
        }

        private void ClearViews()
        {
            Close(false);
            _results?.Detach();
            _results = null;
            Remove(_launcher);
            _launcher = null;
        }

        internal void Detach()
        {
            ClearViews();
            if (_input != null)
                _input.RemoveTriggersByOwner(_owner);
            ReleaseAtlas();
        }
    }
}
