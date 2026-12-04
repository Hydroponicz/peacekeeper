using System;
using Godot;

namespace Peacekeeper.Core.Controls;

public enum InputDevice
{
    KeyboardMouse,
    Gamepad,
}

public enum GamepadFamily
{
    None,
    PlayStation,
    Xbox,
    Nintendo,
    Generic,
}

/// <summary>
/// Autoload. Tracks which device the player used last (for button prompts, mouse capture
/// and per-device behaviour) and which kind of gamepad it is.
/// Works with any controller Godot/SDL recognises.
/// </summary>
public partial class InputDeviceTracker : Node
{
    private const float StickActivationThreshold = 0.35f;
    private const float TriggerActivationThreshold = 0.35f;

    public static InputDeviceTracker? Instance { get; private set; }

    public InputDevice ActiveDevice { get; private set; } = InputDevice.KeyboardMouse;
    public GamepadFamily ActiveGamepadFamily { get; private set; } = GamepadFamily.None;
    public int ActiveGamepadId { get; private set; } = -1;
    public string ActiveGamepadName { get; private set; } = string.Empty;

    /// <summary>Raised when the active device or gamepad changes.</summary>
    public event Action? DeviceChanged;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public override void _Ready()
    {
        Input.JoyConnectionChanged += OnJoyConnectionChanged;

        // If a pad is already connected at startup, prefer it.
        var pads = Input.GetConnectedJoypads();
        foreach (int id in pads)
            GD.Print($"[Input] Gamepad connected at startup: #{id} '{Input.GetJoyName(id)}'");
        if (pads.Count > 0)
            SetActive(InputDevice.Gamepad, pads[0]);
    }

    public override void _Input(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventJoypadButton { Pressed: true } button:
                SetActive(InputDevice.Gamepad, button.Device);
                break;
            case InputEventJoypadMotion motion:
                float threshold = motion.Axis is JoyAxis.TriggerLeft or JoyAxis.TriggerRight
                    ? TriggerActivationThreshold
                    : StickActivationThreshold;
                if (Mathf.Abs(motion.AxisValue) > threshold)
                    SetActive(InputDevice.Gamepad, motion.Device);
                break;
            case InputEventKey { Pressed: true }:
            case InputEventMouseButton { Pressed: true }:
                SetActive(InputDevice.KeyboardMouse, -1);
                break;
            case InputEventMouseMotion mouse when mouse.Relative.LengthSquared() > 4f:
                SetActive(InputDevice.KeyboardMouse, -1);
                break;
        }
    }

    private void SetActive(InputDevice device, int padId)
    {
        if (device == ActiveDevice && (device != InputDevice.Gamepad || padId == ActiveGamepadId))
            return;

        ActiveDevice = device;
        if (device == InputDevice.Gamepad)
        {
            ActiveGamepadId = padId;
            ActiveGamepadName = Input.GetJoyName(padId);
            ActiveGamepadFamily = ClassifyGamepad(ActiveGamepadName);
        }

        DeviceChanged?.Invoke();
    }

    private void OnJoyConnectionChanged(long device, bool connected)
    {
        GD.Print($"[Input] Gamepad #{device} {(connected ? "connected" : "disconnected")}: '{Input.GetJoyName((int)device)}'");
        if (!connected && device == ActiveGamepadId)
        {
            ActiveGamepadId = -1;
            ActiveGamepadName = string.Empty;
            ActiveGamepadFamily = GamepadFamily.None;
            ActiveDevice = InputDevice.KeyboardMouse;
            DeviceChanged?.Invoke();
        }
    }

    public static GamepadFamily ClassifyGamepad(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("ps5") || n.Contains("ps4") || n.Contains("dualsense") || n.Contains("dualshock")
            || n.Contains("playstation") || n.Contains("sony") || n.Contains("ps3"))
            return GamepadFamily.PlayStation;
        if (n.Contains("xbox") || n.Contains("xinput") || n.Contains("microsoft"))
            return GamepadFamily.Xbox;
        if (n.Contains("nintendo") || n.Contains("switch") || n.Contains("joy-con") || n.Contains("pro controller"))
            return GamepadFamily.Nintendo;
        return GamepadFamily.Generic;
    }

    public bool IsUsingGamepad => ActiveDevice == InputDevice.Gamepad;
}
