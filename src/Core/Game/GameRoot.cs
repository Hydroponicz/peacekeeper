using Godot;
using Peacekeeper.Core.Controls;

namespace Peacekeeper.Core.Game;

/// <summary>
/// Root of a play session: owns pausing and mouse capture.
/// Pause menu is fully navigable with gamepad (D-pad / Cross) or mouse.
/// </summary>
public partial class GameRoot : Node
{
    [Export] public Control? PauseMenu { get; set; }
    [Export] public Button? ResumeButton { get; set; }
    [Export] public Button? QuitButton { get; set; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        if (ResumeButton is not null) ResumeButton.Pressed += () => SetPaused(false);
        if (QuitButton is not null) QuitButton.Pressed += () => GetTree().Quit();
        SetPaused(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.Pause))
        {
            SetPaused(!GetTree().Paused);
            GetViewport().SetInputAsHandled();
            return;
        }

        // Clicking back into the window recaptures the mouse.
        if (!GetTree().Paused && @event is InputEventMouseButton { Pressed: true }
            && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _Notification(int what)
    {
        // Losing window focus pauses (alt-tab safety).
        if (what == NotificationApplicationFocusOut && !GetTree().Paused)
            SetPaused(true);
    }

    private void SetPaused(bool paused)
    {
        GetTree().Paused = paused;
        Input.MouseMode = paused ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        if (PauseMenu is not null)
            PauseMenu.Visible = paused;
        if (paused)
            ResumeButton?.GrabFocus();
    }
}
