using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Characters;

namespace Peacekeeper.Gameplay.Cameras;

/// <summary>
/// Third-person orbit camera. Follows a target's *interpolated* transform (smooth at any
/// frame rate with physics interpolation on) and orbits with stick or mouse.
///
/// Collision (done here, after the pose is final, so there is no frame of lag):
///   1. sphere-cast head pivot → shoulder point (shoulder offset shrinks against side walls),
///   2. sphere-cast shoulder → desired camera position,
///   3. pull in instantly, ease back out smoothly.
///
/// Built so other modes (first person, vehicle, aim) can be added later: everything a
/// gameplay script needs from the camera is <see cref="YawBasis"/> and <see cref="Camera"/>.
/// </summary>
[GlobalClass]
public partial class CameraRig : Node3D
{
    [Export] public Node3D? Target { get; set; }
    [Export] public CameraSettings Settings { get; set; } = new();
    /// <summary>What the camera collides with (World, Vehicles, Props; not Characters).</summary>
    [Export(PropertyHint.Layers3DPhysics)] public uint CollisionMask { get; set; } = 1 | 4 | 8;

    /// <summary>Flat rotation of the camera; use for camera-relative movement.</summary>
    public Basis YawBasis => new(Vector3.Up, _yaw);
    public Camera3D Camera => _camera;
    public float Yaw => _yaw;
    /// <summary>Current (collision-adjusted) distance from the shoulder point.</summary>
    public float CurrentDistance => _collisionDistance;

    private Camera3D _camera = null!;
    private readonly SphereShape3D _probe = new();
    private readonly PhysicsShapeQueryParameters3D _query = new();
    private readonly Godot.Collections.Array<Rid> _exclude = new();

    private float _yaw;
    private float _pitch = Mathf.DegToRad(-12f);
    private Vector2 _pendingMouse;
    private float _distance;
    private float _collisionDistance;
    private float _fov;

    public override void _Ready()
    {
        TopLevel = true;
        // The rig smooths itself against the target's interpolated transform.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

        _camera = GetNode<Camera3D>("Camera3D");
        _camera.TopLevel = true;
        _camera.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;

        _query.Shape = _probe;
        _query.CollisionMask = CollisionMask;
        if (Target is CollisionObject3D body)
            _exclude.Add(body.GetRid());
        _query.Exclude = _exclude;

        _distance = Settings.Distance;
        _collisionDistance = _distance;
        _fov = Settings.Fov;

        SnapBehindTarget();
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
        _collisionDistance = 0f; // re-expand from the character to avoid starting inside a wall
        UpdateCamera(0f, Settings);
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
        UpdateCamera(dt, s);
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

        if (!InputGate.GameplayBlocked)
        {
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
        }

        _pitch = Mathf.Clamp(_pitch, Mathf.DegToRad(s.PitchMin), Mathf.DegToRad(s.PitchMax));
        _yaw = Mathf.Wrap(_yaw, -Mathf.Pi, Mathf.Pi);
    }

    private void UpdateFollow(float dt, CameraSettings s)
    {
        if (Target is null)
            return;

        float stepLag = Target is CharacterMotor m ? m.StepSmoothingOffset : 0f;
        Vector3 anchor = Target.GetGlobalTransformInterpolated().Origin + Vector3.Up * (s.PivotHeight - stepLag);
        float t = 1f - Mathf.Exp(-s.FollowSharpness * dt);
        GlobalPosition = GlobalPosition.Lerp(anchor, t);
    }

    private void UpdateZoom(float dt, CameraSettings s)
    {
        bool sprinting = Target is CharacterMotor { CurrentGait: Gait.Sprint };
        float t = 1f - Mathf.Exp(-s.ZoomSharpness * dt);
        _distance = Mathf.Lerp(_distance, sprinting ? s.SprintDistance : s.Distance, t);
        _fov = Mathf.Lerp(_fov, sprinting ? s.SprintFov : s.Fov, t);
        _camera.Fov = _fov;
    }

    private void UpdateCamera(float dt, CameraSettings s)
    {
        Basis yawBasis = YawBasis;
        Basis rotation = yawBasis * new Basis(Vector3.Right, _pitch);
        Vector3 pivot = GlobalPosition;
        _probe.Radius = s.CollisionRadius;
        _query.CollisionMask = CollisionMask;

        // 1. Pivot → shoulder (keeps the offset from poking through side walls).
        Vector3 shoulderOffset = yawBasis.X * s.ShoulderOffset;
        Vector3 shoulder = pivot + shoulderOffset * SweepFraction(pivot, shoulderOffset);

        // 2. Shoulder → camera.
        Vector3 back = rotation.Z * _distance;
        float allowed = _distance * SweepFraction(shoulder, back);

        // 3. Snap in, ease out.
        if (allowed < _collisionDistance || dt <= 0f)
            _collisionDistance = allowed;
        else
            _collisionDistance = Mathf.Lerp(_collisionDistance, allowed, 1f - Mathf.Exp(-s.CollisionReturnSharpness * dt));

        _camera.GlobalTransform = new Transform3D(rotation, shoulder + rotation.Z * _collisionDistance);
    }

    /// <summary>Fraction (0..1) of <paramref name="motion"/> a probe sphere can travel from <paramref name="from"/>.</summary>
    private float SweepFraction(Vector3 from, Vector3 motion)
    {
        if (motion.LengthSquared() < 1e-6f)
            return 1f;
        _query.Transform = new Transform3D(Basis.Identity, from);
        _query.Motion = motion;
        var result = GetWorld3D().DirectSpaceState.CastMotion(_query);
        return result.Length > 0 ? result[0] : 1f;
    }
}
