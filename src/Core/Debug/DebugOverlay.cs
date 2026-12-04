using System.Text;
using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Gameplay.Characters;

namespace Peacekeeper.Core.Debug;

/// <summary>
/// Playtest readout: performance, movement state and active input device.
/// Toggle with F1 or the Create/Back/View button.
/// </summary>
public partial class DebugOverlay : CanvasLayer
{
    [Export] public CharacterMotor? Watch { get; set; }
    [Export] public Label? Text { get; set; }
    [Export(PropertyHint.Range, "1,60,1")] public float RefreshHz { get; set; } = 10f;

    private readonly StringBuilder _sb = new(512);
    private float _timer;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.DebugToggle))
            Visible = !Visible;
    }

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

        _sb.Append("\nF1 / Create: toggle this panel   Esc / Options: pause");
        Text.Text = _sb.ToString();
    }
}
