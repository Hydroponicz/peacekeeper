using Godot;
using Peacekeeper.Core.DevTools;

namespace Peacekeeper.Core.Controls;

/// <summary>
/// The single place gameplay asks for controller feedback. Today: rumble on the active pad.
/// Later: DualSense adaptive triggers and haptics plug in here, so weapons/vehicles
/// don't change when that lands.
/// </summary>
public static class ControllerFeedback
{
    public static bool RumbleEnabled { get; set; } = true;
    public static float RumbleScale { get; set; } = 1f;

    public static void Rumble(float weak, float strong, float seconds)
    {
        var tracker = InputDeviceTracker.Instance;
        if (!RumbleEnabled || tracker is null || !tracker.IsUsingGamepad || tracker.ActiveGamepadId < 0)
            return;
        Input.StartJoyVibration(tracker.ActiveGamepadId,
            Mathf.Clamp(weak * RumbleScale, 0f, 1f), Mathf.Clamp(strong * RumbleScale, 0f, 1f), seconds);
    }

    public static void RegisterDevCommands()
    {
        DevConsole.Variable("input.rumble_enabled", "Controller vibration on/off.", "Input", DevVarKind.Bool,
            () => RumbleEnabled, v => RumbleEnabled = v.AsBool());
        DevConsole.Variable("input.rumble_scale", "Controller vibration strength.", "Input", DevVarKind.Float,
            () => RumbleScale, v => RumbleScale = v.AsSingle(), 0f, 2f, 0.05f);
    }
}
