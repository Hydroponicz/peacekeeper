using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Peacekeeper.Core.Controls;

namespace Peacekeeper.Core.DevTools;

/// <summary>Engine-level commands that exist in every scene.</summary>
public static class DevCoreCommands
{
    private const string Console = "Console";
    private const string Time = "Time";
    private const string Render = "Render";
    private const string InputCat = "Input";
    private const string System = "System";

    public static void Register()
    {
        // ---- Console
        DevConsole.Command("help", "List every command and variable (optionally filtered: help player).", Console, args =>
        {
            string filter = args.Length > 0 ? args[0] : string.Empty;
            foreach (var group in DevConsole.AllEntries
                         .Where(e => e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                         .GroupBy(e => e.Category).OrderBy(g => g.Key))
            {
                DevConsole.Warn($"[{group.Key}]");
                foreach (var e in group.OrderBy(e => e.Name))
                    DevConsole.Log($"  {e.Name}{(e is DevVariable ? " = " + e.DisplayValue : string.Empty)}  -  {e.Description}");
            }
        });
        DevConsole.Command("clear", "Clear the console output.", Console, _ => DevConsole.Instance?.ClearOutput());
        DevConsole.Variable("console.pause_game", "Pause the game while the console is open.", Console, DevVarKind.Bool,
            () => DevConsole.Instance?.PauseGameWhileOpen ?? false,
            v => { if (DevConsole.Instance is { } c) c.PauseGameWhileOpen = v.AsBool(); });

        // ---- Time
        DevConsole.Variable("time.scale", "Game speed. 1 = normal, 0.25 = slow motion, 0 = frozen.", Time, DevVarKind.Float,
            () => (float)Engine.TimeScale, v => Engine.TimeScale = v.AsSingle(), 0f, 4f, 0.05f);
        DevConsole.Command("time.reset", "Set game speed back to 1.", Time, _ =>
        {
            Engine.TimeScale = 1.0;
            DevConsole.Log("time.scale = 1");
        });

        // ---- Render
        DevConsole.Variable("render.fps_limit", "Frame rate cap (0 = unlimited).", Render, DevVarKind.Int,
            () => Engine.MaxFps, v => Engine.MaxFps = v.AsInt32(), 0, 360, 10);
        DevConsole.Variable("render.vsync", "Vertical sync.", Render, DevVarKind.Bool,
            () => DisplayServer.WindowGetVsyncMode() != DisplayServer.VSyncMode.Disabled,
            v => DisplayServer.WindowSetVsyncMode(v.AsBool() ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled));
        DevConsole.Variable("render.fullscreen", "Borderless fullscreen.", Render, DevVarKind.Bool,
            () => DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen,
            v => DisplayServer.WindowSetMode(v.AsBool() ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Maximized));

        // ---- Input
        DevConsole.Command("input.devices", "List connected controllers.", InputCat, _ =>
        {
            var pads = Input.GetConnectedJoypads();
            if (pads.Count == 0)
                DevConsole.Log("No controllers connected.");
            foreach (int id in pads)
                DevConsole.Log($"#{id}: '{Input.GetJoyName(id)}' ({InputDeviceTracker.ClassifyGamepad(Input.GetJoyName(id))}) guid {Input.GetJoyGuid(id)}");
            var t = InputDeviceTracker.Instance;
            if (t is not null)
                DevConsole.Log($"Active: {t.ActiveDevice}{(t.IsUsingGamepad ? $" #{t.ActiveGamepadId}" : string.Empty)}");
        });
        DevConsole.Command("input.rumble", "Test controller vibration: light | heavy | both, or 'input.rumble <weak 0-1> <strong 0-1> <seconds>'.",
            InputCat, RumbleTest, () => RumblePresets);

        ControllerFeedback.RegisterDevCommands();

        // ---- System
        DevConsole.Command("sys.info", "Engine, renderer and hardware info.", System, _ =>
        {
            var v = Engine.GetVersionInfo();
            DevConsole.Log($"Godot {v["string"]}  |  {OS.GetName()} {OS.GetVersion()}");
            DevConsole.Log($"GPU: {RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterApiVersion()})");
            DevConsole.Log($"CPU: {OS.GetProcessorName()} x{OS.GetProcessorCount()}  |  Physics: {ProjectSettings.GetSetting("physics/3d/physics_engine")}");
        });
        DevConsole.Command("quit", "Quit to desktop.", System, _ => (Engine.GetMainLoop() as SceneTree)?.Quit());
    }

    private static readonly IReadOnlyList<string> RumblePresets = new[] { "light", "heavy", "both" };

    private static void RumbleTest(string[] args)
    {
        var tracker = InputDeviceTracker.Instance;
        int pad = tracker is { IsUsingGamepad: true } ? tracker.ActiveGamepadId : Input.GetConnectedJoypads().FirstOrDefault(-1);
        if (pad < 0)
        {
            DevConsole.Error("No controller connected.");
            return;
        }

        float weak = 0f, strong = 0f, seconds = 0.4f;
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "both";
        switch (mode)
        {
            case "light": weak = 1f; break;
            case "heavy": strong = 1f; break;
            case "both": weak = 1f; strong = 1f; break;
            default:
                if (!float.TryParse(args[0], global::System.Globalization.CultureInfo.InvariantCulture, out weak)
                    || args.Length < 2 || !float.TryParse(args[1], global::System.Globalization.CultureInfo.InvariantCulture, out strong))
                {
                    DevConsole.Error("Usage: input.rumble light|heavy|both  or  input.rumble <weak> <strong> [seconds]");
                    return;
                }
                if (args.Length > 2)
                    float.TryParse(args[2], global::System.Globalization.CultureInfo.InvariantCulture, out seconds);
                break;
        }
        Input.StartJoyVibration(pad, Mathf.Clamp(weak, 0f, 1f), Mathf.Clamp(strong, 0f, 1f), seconds);
        DevConsole.Log($"Rumble on #{pad}: weak {weak:0.##}, strong {strong:0.##}, {seconds:0.##}s");
    }
}
