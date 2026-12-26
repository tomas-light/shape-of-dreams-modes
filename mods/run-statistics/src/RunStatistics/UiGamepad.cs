using System;

namespace RunStatistics
{
    // Enter a launcher through existing game UI navigation. Registering a new
    // button on a pinned HUD must never move focus away from character control.
    internal sealed class UiEntryFocus : UI_GamepadFocusable
    {
        public override bool CanBeFocused()
        {
            var global = GlobalUIManager.softInstance;
            return global != null && global.focused != null && CanReturn();
        }

        internal bool CanReturn() => isActiveAndEnabled && base.CanBeFocused();
    }

    // The canvas persists across tab/page rebuilds. Let the game's own Back
    // handler close the window, and use its normal D-pad / stick repeat timing.
    internal sealed class UiWindowFocus : UI_GamepadFocusable, IGamepadFocusableOverrideInput
    {
        internal UiWindow Window;
        internal Func<bool> CanDisplay;

        public override bool CanBeFocused() =>
            isActiveAndEnabled && Window != null && CanDisplay() && base.CanBeFocused();

        public bool OnGamepadDpadLeft() => Navigate(-1, false);
        public bool OnGamepadDpadRight() => Navigate(1, false);
        public bool OnGamepadDpadUp() => Navigate(-1, true);
        public bool OnGamepadDpadDown() => Navigate(1, true);

        private bool Navigate(int direction, bool page)
        {
            if (!CanBeFocused())
                return false;
            if (page)
                Window.Page(direction);
            else
                Window.Switch(direction);
            return true;
        }
    }
}
