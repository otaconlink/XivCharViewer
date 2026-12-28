using Godot;

namespace XivViewer.Godot.UI;

public enum UiInputMode
{
    KeyboardMouse,
    Gamepad
}

/// <summary>
/// Tracks whether the user is currently interacting with Keyboard/Mouse/Touch or an Xbox Gamepad,
/// automatically switching UI prompts and Xbox Series button glyphs on live input.
/// Also configures Godot's built-in ui_* actions so D-Pad drives UI navigation while Analog Sticks
/// stay exclusively dedicated to 3D camera &amp; character movement.
/// </summary>
public static class InputModeManager
{
    public static UiInputMode CurrentMode { get; private set; } = UiInputMode.KeyboardMouse;
    public static bool IsGamepad => CurrentMode == UiInputMode.Gamepad;

    public static event Action<UiInputMode>? ModeChanged;

    private static bool _actionsConfigured;

    public static void SetMode(UiInputMode mode)
    {
        if (CurrentMode == mode)
            return;

        CurrentMode = mode;
        ModeChanged?.Invoke(mode);
    }

    /// <summary>
    /// Inspects raw incoming input events to switch immediately between Keyboard/Mouse and Gamepad modes.
    /// </summary>
    public static void ProcessInputEvent(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventJoypadButton { Pressed: true }:
                SetMode(UiInputMode.Gamepad);
                break;

            case InputEventJoypadMotion jm when Mathf.Abs(jm.AxisValue) > 0.35f:
                SetMode(UiInputMode.Gamepad);
                break;

            case InputEventKey { Pressed: true, Echo: false }:
                SetMode(UiInputMode.KeyboardMouse);
                break;

            case InputEventMouseButton mb when mb.Pressed && mb.Device != -1:
                SetMode(UiInputMode.KeyboardMouse);
                break;

            case InputEventMouseMotion mm when mm.Device != -1 && mm.Relative.LengthSquared() > 25f:
                SetMode(UiInputMode.KeyboardMouse);
                break;

            case InputEventScreenTouch { Pressed: true }:
                SetMode(UiInputMode.KeyboardMouse);
                break;
        }
    }

    /// <summary>
    /// Reconfigures Godot's built-in UI navigation actions so:
    /// - Analog sticks (InputEventJoypadMotion) are REMOVED from ui_up/down/left/right
    ///   (keeping Left Stick &amp; Right Stick 100% free for 3D camera &amp; character framing!).
    /// - D-Pad drives ui_up/down/left/right.
    /// - Xbox A drives ui_accept and Xbox B drives ui_cancel.
    /// </summary>
    public static void ConfigureDpadOnlyUiActions()
    {
        if (_actionsConfigured)
            return;
        _actionsConfigured = true;

        string[] directionalActions =
        [
            "ui_up", "ui_down", "ui_left", "ui_right",
            "ui_focus_next", "ui_focus_prev",
            "ui_page_up", "ui_page_down"
        ];

        foreach (string action in directionalActions)
        {
            if (!InputMap.HasAction(action))
                continue;

            var events = InputMap.ActionGetEvents(action);
            foreach (var ev in events)
            {
                if (ev is InputEventJoypadMotion)
                    InputMap.ActionEraseEvent(action, ev);
            }
        }

        EnsureJoyButtonBinding("ui_up", JoyButton.DpadUp);
        EnsureJoyButtonBinding("ui_down", JoyButton.DpadDown);
        EnsureJoyButtonBinding("ui_left", JoyButton.DpadLeft);
        EnsureJoyButtonBinding("ui_right", JoyButton.DpadRight);
        EnsureJoyButtonBinding("ui_accept", JoyButton.A);
        EnsureJoyButtonBinding("ui_cancel", JoyButton.B);
    }

    private static void EnsureJoyButtonBinding(string action, JoyButton button)
    {
        if (!InputMap.HasAction(action))
            return;

        foreach (var ev in InputMap.ActionGetEvents(action))
        {
            if (ev is InputEventJoypadButton jb && jb.ButtonIndex == button)
                return;
        }

        InputMap.ActionAddEvent(action, new InputEventJoypadButton
        {
            ButtonIndex = button,
            Device = -1 // All connected controllers
        });
    }
}
