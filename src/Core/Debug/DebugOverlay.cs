using System.Text;
using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Characters;

namespace Peacekeeper.Core.Debug;

/// <summary>
/// Playtest readout: performance, movement state and active input device.
/// Tap F1 or Create/Back/View to toggle; hold it to open the dev console.
/// </summary>
public partial class DebugOverlay : CanvasLayer
{
    /// <summary>Extra lines any system can add (register in _Ready, remove in _ExitTree).</summary>
    public static readonly System.Collections.Generic.List<System.Func<string>> Providers = new();

    [Export] public CharacterMotor? Watch { get; set; }
    [Export] public Label? Text { get; set; }
    [Export(PropertyHint.Range, "1,60,1")] public float RefreshHz { get; set; } = 10f;

    private readonly StringBuilder _sb = new(512);
    private float _timer;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        DevConsole.DebugTapped += ToggleVisible;
        DevConsole.Variable("debug.overlay", "Show the performance / movement panel (tap Create or F1).", "Debug",
            DevVarKind.Bool, () => Visible, v => Visible = v.AsBool(), owner: this);
    }

    public override void _ExitTree()
    {
        DevConsole.DebugTapped -= ToggleVisible;
        DevConsole.UnregisterOwner(this);
    }

    private void ToggleVisible() => Visible = !Visible;

    public override void _Process(double delta)
    {
        if (!Visible || Text is null)
            return;

        _timer -= (float)delta;
        if (_timer > 0f)
            return;
        _timer = 1f / RefreshHz;

        _sb.Clear();
        double fps = Engine.GetFramesPerSecond();
        _sb.Append("FPS ").Append(fps.ToString("0"))
           .Append("  (").Append((1000.0 / Mathf.Max(fps, 1.0)).ToString("0.0")).Append(" ms)\n");
        _sb.Append("Draw calls ")
           .Append(Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame).ToString("0")).Append('\n');

        if (Watch is not null)
        {
            float speed = Watch.HorizontalSpeed;
            _sb.Append("Gait ").Append(Watch.CurrentGait).Append('\n');
            _sb.Append("Speed ").Append(speed.ToString("0.00")).Append(" m/s  (")
               .Append((speed * 3.6f).ToString("0.0")).Append(" km/h, ")
               .Append((speed * 2.23694f).ToString("0.0")).Append(" mph)\n");
        }

        var tracker = InputDeviceTracker.Instance;
        if (tracker is not null)
        {
            _sb.Append("Input ").Append(tracker.ActiveDevice);
            if (tracker.IsUsingGamepad)
                _sb.Append(" — ").Append(tracker.ActiveGamepadFamily)
                   .Append(" '").Append(tracker.ActiveGamepadName).Append('\'');
            _sb.Append('\n');
        }

        foreach (var line in Providers)
            _sb.Append(line()).Append('\n');

        _sb.Append("\nTap F1/Create: this panel   Hold: dev console   Esc/Options: pause");
        Text.Text = _sb.ToString();
    }
}
