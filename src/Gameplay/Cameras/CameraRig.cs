using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Characters;

namespace Peacekeeper.Gameplay.Cameras;

/// <summary>
/// Third-person orbit camera. Follows a target's *interpolated* transform (smooth at any
/// frame rate with physics interpolation on), orbits with stick or mouse and uses a
/// SpringArm3D to stay out of walls.
///
/// Built so other modes (first person, vehicle, aim) can be added later: everything a
/// gameplay script needs from the camera is <see cref="YawBasis"/> and <see cref="Camera"/>.
/// Scene layout: CameraRig → Yaw → Pitch → SpringArm3D → Camera3D.
/// </summary>
[GlobalClass]
public partial class CameraRig : Node3D
{
    [Export] public Node3D? Target { get; set; }
    [Export] public CameraSettings Settings { get; set; } = new();

    /// <summary>Flat rotation of the camera; use for camera-relative movement.</summary>
    public Basis YawBasis => new(Vector3.Up, _yaw);
    public Camera3D Camera => _camera;

    private Node3D _yawNode = null!;
    private Node3D _pitchNode = null!;
    private SpringArm3D _arm = null!;
    private Camera3D _camera = null!;

    private float _yaw;
    private float _pitch = Mathf.DegToRad(-12f);
    private Vector2 _pendingMouse;
    private float _distance;
    private float _fov;

    public override void _Ready()
    {
        TopLevel = true;
        // The rig smooths itself against the target's interpolated transform.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

        _yawNode = GetNode<Node3D>("Yaw");
        _pitchNode = GetNode<Node3D>("Yaw/Pitch");
        _arm = GetNode<SpringArm3D>("Yaw/Pitch/SpringArm3D");
        _camera = GetNode<Camera3D>("Yaw/Pitch/SpringArm3D/Camera3D");

        _arm.Shape = new SphereShape3D { Radius = Settings.CollisionRadius };
        _distance = Settings.Distance;
        _fov = Settings.Fov;

        if (Target is not null)
        {
            _yaw = Target.GlobalRotation.Y;
            GlobalPosition = Target.GlobalPosition + Vector3.Up * Settings.PivotHeight;
        }

        ApplyRotation();
        _camera.MakeCurrent();

        DevResourceExposer.Expose("camera", "Camera", Settings, owner: this);
        DevConsole.Command("camera.snap", "Snap the camera behind the character.", "Camera", _ => SnapBehindTarget(), owner: this);
    }

    public override void _ExitTree() => DevConsole.UnregisterOwner(this);

    /// <summary>Instantly place the camera behind the target (after teleports, cutscenes...).</summary>
    public void SnapBehindTarget()
    {
        if (Target is null)
            return;
        _yaw = Target.GlobalRotation.Y;
        _pitch = Mathf.DegToRad(-12f);
        GlobalPosition = Target.GlobalPosition + Vector3.Up * Settings.PivotHeight;
        ApplyRotation();
        ResetPhysicsInterpolation();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (InputGate.GameplayBlocked)
            return;
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
            _pendingMouse += motion.ScreenRelative;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var s = Settings;

        UpdateLook(dt, s);
        UpdateFollow(dt, s);
        UpdateZoom(dt, s);
        ApplyRotation();
    }

    private void UpdateLook(float dt, CameraSettings s)
    {
        float invX = s.InvertX ? -1f : 1f;
        float invY = s.InvertY ? -1f : 1f;

        // Mouse
        float mouseRad = Mathf.DegToRad(s.MouseSensitivity);
        _yaw -= _pendingMouse.X * mouseRad * invX;
        _pitch -= _pendingMouse.Y * mouseRad * invY;
        _pendingMouse = Vector2.Zero;

        if (InputGate.GameplayBlocked)
        {
            _pitch = Mathf.Clamp(_pitch, Mathf.DegToRad(s.PitchMin), Mathf.DegToRad(s.PitchMax));
            return;
        }

        // Stick, with a response curve for fine aim near centre
        Vector2 stick = Input.GetVector(
            InputActions.LookLeft, InputActions.LookRight,
            InputActions.LookUp, InputActions.LookDown,
            s.StickDeadzone);
        float mag = stick.Length();
        if (mag > 0f)
        {
            stick *= Mathf.Pow(Mathf.Min(mag, 1f), s.StickCurve) / mag;
            _yaw -= stick.X * Mathf.DegToRad(s.StickYawSpeed) * dt * invX;
            _pitch -= stick.Y * Mathf.DegToRad(s.StickPitchSpeed) * dt * invY;
        }

        _pitch = Mathf.Clamp(_pitch, Mathf.DegToRad(s.PitchMin), Mathf.DegToRad(s.PitchMax));
        _yaw = Mathf.Wrap(_yaw, -Mathf.Pi, Mathf.Pi);
    }

    private void UpdateFollow(float dt, CameraSettings s)
    {
        if (Target is null)
            return;

        Vector3 anchor = Target.GetGlobalTransformInterpolated().Origin + Vector3.Up * s.PivotHeight;
        float t = 1f - Mathf.Exp(-s.FollowSharpness * dt);
        GlobalPosition = GlobalPosition.Lerp(anchor, t);
    }

    private void UpdateZoom(float dt, CameraSettings s)
    {
        bool sprinting = Target is CharacterMotor { CurrentGait: Gait.Sprint };
        float t = 1f - Mathf.Exp(-s.ZoomSharpness * dt);
        _distance = Mathf.Lerp(_distance, sprinting ? s.SprintDistance : s.Distance, t);
        _fov = Mathf.Lerp(_fov, sprinting ? s.SprintFov : s.Fov, t);

        if (_arm.Shape is SphereShape3D sphere && !Mathf.IsEqualApprox(sphere.Radius, s.CollisionRadius))
            sphere.Radius = s.CollisionRadius;
        _arm.SpringLength = _distance;
        _camera.Fov = _fov;
        _pitchNode.Position = new Vector3(s.ShoulderOffset, 0f, 0f);
    }

    private void ApplyRotation()
    {
        _yawNode.Rotation = new Vector3(0f, _yaw, 0f);
        _pitchNode.Rotation = new Vector3(_pitch, 0f, 0f);
    }
}
