using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Gameplay.Cameras;

namespace Peacekeeper.Gameplay.Characters;

public enum SprintMode
{
    Hold,
    Toggle,
}

/// <summary>
/// Turns the local player's input into a <see cref="CharacterIntent"/> for the possessed body.
/// Movement is relative to the camera's yaw. Separate from the body so the same body can
/// later be driven by AI or a co-op partner, and so the player can "possess" other things (vehicles).
/// </summary>
[GlobalClass]
public partial class PlayerController : Node
{
    [Export] public CharacterMotor? Pawn { get; set; }
    [Export] public CameraRig? Camera { get; set; }

    [ExportGroup("Sprint")]
    [Export] public SprintMode GamepadSprintMode { get; set; } = SprintMode.Toggle;
    [Export] public SprintMode KeyboardSprintMode { get; set; } = SprintMode.Hold;

    [ExportGroup("Stick")]
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float MoveDeadzone { get; set; } = 0.12f;

    private bool _sprintLatched;

    public override void _Ready()
    {
        // Gather intent before bodies run their physics step.
        ProcessPhysicsPriority = -100;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Pawn is null)
            return;

        Vector2 stick = Input.GetVector(
            InputActions.MoveLeft, InputActions.MoveRight,
            InputActions.MoveForward, InputActions.MoveBack,
            MoveDeadzone);

        bool gamepad = InputDeviceTracker.Instance?.IsUsingGamepad ?? false;
        var mode = gamepad ? GamepadSprintMode : KeyboardSprintMode;
        bool sprint = ResolveSprint(mode, stick.Length());

        Pawn.Intent = new CharacterIntent
        {
            Move = ToWorld(stick),
            Sprint = sprint,
            Walk = Input.IsActionPressed(InputActions.Walk),
        };
    }

    private bool ResolveSprint(SprintMode mode, float stickAmount)
    {
        if (mode == SprintMode.Hold)
        {
            _sprintLatched = false;
            return Input.IsActionPressed(InputActions.Sprint);
        }

        if (Input.IsActionJustPressed(InputActions.Sprint))
            _sprintLatched = !_sprintLatched;

        // Letting go of the stick (or nearly) ends a toggled sprint.
        float cancel = Pawn?.Settings.SprintCancelThreshold ?? 0.3f;
        if (stickAmount < cancel)
            _sprintLatched = false;

        return _sprintLatched;
    }

    private Vector3 ToWorld(Vector2 stick)
    {
        Basis yaw = Camera?.YawBasis ?? Basis.Identity;
        Vector3 forward = -yaw.Z;
        Vector3 right = yaw.X;
        forward.Y = 0f;
        right.Y = 0f;
        return right.Normalized() * stick.X + forward.Normalized() * -stick.Y;
    }
}
