using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Characters;
using Peacekeeper.Gameplay.Combat;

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
    /// <summary>Optional controller aim assist (slowdown + snap). Only acts for gamepad input.</summary>
    [Export] public AimAssist? Assist { get; set; }

    /// <summary>Flat rotation of the camera; use for camera-relative movement.</summary>
    public Basis YawBasis => new(Vector3.Up, _yaw);
    public Camera3D Camera => _camera;
    public float Yaw => _yaw;
    /// <summary>Current (collision-adjusted) distance from the shoulder point.</summary>
    public float CurrentDistance => _collisionDistance;
    /// <summary>0 = normal framing, 1 = fully aimed framing.</summary>
    public float AimBlend => _aimBlend;
    /// <summary>+1 right shoulder, -1 left (blends through 0 while swapping).</summary>
    public float ShoulderSide => _shoulderSide;

    public bool TargetIsAiming => Target is CharacterMotor { IsAiming: true };

    /// <summary>
    /// Ray through the screen centre, starting level with the character (so geometry between
    /// the camera and the character is never "hit").
    /// </summary>
    public (Vector3 origin, Vector3 direction) GetAimRay()
    {
        Vector3 dir = -_camera.GlobalBasis.Z;
        Vector3 camPos = _camera.GlobalPosition;
        float along = Mathf.Max(0f, (GlobalPosition - camPos).Dot(dir));
        return (camPos + dir * along, dir);
    }

    /// <summary>
    /// Kick the view. <paramref name="permanentFraction"/> of it stays (the player pulls down to
    /// compensate); the rest springs back with <paramref name="recoverySharpness"/>.
    /// </summary>
    public void AddRecoil(float pitchDegrees, float yawDegrees, float permanentFraction, float recoverySharpness)
    {
        float scale = Settings.RecoilScale;
        var kick = new Vector2(Mathf.DegToRad(pitchDegrees), Mathf.DegToRad(yawDegrees)) * scale;
        _pitch += kick.X * permanentFraction;
        _yaw -= kick.Y * permanentFraction;
        _recoil += kick * (1f - permanentFraction);
        _recoilSharpness = recoverySharpness;
        _recoilHold = 0.05f;
    }

    /// <summary>Add camera shake trauma (0..1). Shake strength grows with trauma squared.</summary>
    public void AddShake(float amount) => _trauma = Mathf.Min(1f, _trauma + amount * Settings.ShakeScale);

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
    private float _aimBlend;
    private float _shoulder;
    private float _shoulderSide = 1f; // +1 right shoulder, -1 left
    private float _pivotHeight;
    private Vector2 _recoil;          // (pitch, yaw) radians, springs back
    private float _recoilSharpness = 10f;
    private float _recoilHold;
    private float _trauma;
    private float _time;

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
        _shoulder = Settings.ShoulderOffset;
        _pivotHeight = Settings.PivotHeight;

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

        _time += dt;
        _aimBlend = Mathf.Lerp(_aimBlend, TargetIsAiming ? 1f : 0f, 1f - Mathf.Exp(-s.AimBlendSharpness * dt));
        UpdateRecoilAndShake(dt);
        UpdateLook(dt, s);
        UpdateFollow(dt, s);
        UpdateZoom(dt, s);
        UpdateCamera(dt, s);
    }

    private void UpdateLook(float dt, CameraSettings s)
    {
        float invX = s.InvertX ? -1f : 1f;
        float invY = s.InvertY ? -1f : 1f;

        float aimScale = Mathf.Lerp(1f, s.AimLookSpeedScale, _aimBlend);

        // Mouse
        float mouseRad = Mathf.DegToRad(s.MouseSensitivity) * aimScale;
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
                float assist = Assist?.GetLookScale(this) ?? 1f;
                stick *= Mathf.Pow(Mathf.Min(mag, 1f), s.StickCurve) / mag * aimScale * assist;
                _yaw -= stick.X * Mathf.DegToRad(s.StickYawSpeed) * dt * invX;
                _pitch -= stick.Y * Mathf.DegToRad(s.StickPitchSpeed) * dt * invY;
            }

            if (Assist is not null)
            {
                Vector2 snap = Assist.GetSnapDelta(this, dt);
                _yaw += snap.X;
                _pitch += snap.Y;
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
        _pivotHeight = Mathf.Lerp(s.PivotHeight, s.AimPivotHeight, _aimBlend);
        if (Target is CharacterMotor { Cover: { } cover })
            _pivotHeight -= s.CrouchPivotDrop * cover.CrouchAmount;
        Vector3 anchor = Target.GetGlobalTransformInterpolated().Origin + Vector3.Up * (_pivotHeight - stepLag);
        float t = 1f - Mathf.Exp(-s.FollowSharpness * dt);
        GlobalPosition = GlobalPosition.Lerp(anchor, t);
    }

    private void UpdateZoom(float dt, CameraSettings s)
    {
        bool sprinting = Target is CharacterMotor { CurrentGait: Gait.Sprint };
        float t = 1f - Mathf.Exp(-s.ZoomSharpness * dt);
        float baseDistance = Mathf.Lerp(_distance, sprinting ? s.SprintDistance : s.Distance, t);
        float baseFov = Mathf.Lerp(_fov, sprinting ? s.SprintFov : s.Fov, t);
        _distance = baseDistance;
        _fov = baseFov;
        // Shoulder side: right by default; in cover, the side the character faces along the wall / leans.
        float wantSide = _shoulderSide >= 0f ? 1f : -1f;
        if (!s.CoverShoulderSwap)
            wantSide = 1f;
        else if (Target is CharacterMotor { Cover.ShoulderHint: Vector3 hint })
        {
            float d = hint.Dot(YawBasis.X);
            if (Mathf.Abs(d) > 0.25f)
                wantSide = Mathf.Sign(d);
        }
        else
            wantSide = 1f;
        _shoulderSide = Mathf.Lerp(_shoulderSide, wantSide, 1f - Mathf.Exp(-s.ShoulderSwapSharpness * dt));
        _shoulder = Mathf.Lerp(s.ShoulderOffset, s.AimShoulderOffset, _aimBlend) * _shoulderSide;
        _camera.Fov = Mathf.Lerp(baseFov, s.AimFov, _aimBlend);
    }

    private void UpdateCamera(float dt, CameraSettings s)
    {
        float viewYaw = _yaw - _recoil.Y;
        float viewPitch = Mathf.Clamp(_pitch + _recoil.X, Mathf.DegToRad(-89f), Mathf.DegToRad(89f));
        float shake = _trauma * _trauma * Mathf.DegToRad(1.6f);
        if (shake > 0f)
        {
            viewYaw += shake * Mathf.Sin(_time * 37f) * 0.6f;
            viewPitch += shake * Mathf.Sin(_time * 53f + 1.3f);
        }
        Basis yawBasis = new(Vector3.Up, viewYaw);
        Basis rotation = yawBasis * new Basis(Vector3.Right, viewPitch);
        if (shake > 0f)
            rotation = rotation * new Basis(Vector3.Forward, shake * 0.5f * Mathf.Sin(_time * 29f));
        Vector3 pivot = GlobalPosition;
        _probe.Radius = s.CollisionRadius;
        _query.CollisionMask = CollisionMask;

        // 1. Pivot → shoulder (keeps the offset from poking through side walls).
        Vector3 shoulderOffset = yawBasis.X * _shoulder;
        Vector3 shoulder = pivot + shoulderOffset * SweepFraction(pivot, shoulderOffset);

        // 2. Shoulder → camera.
        float wanted = Mathf.Lerp(_distance, s.AimDistance, _aimBlend);
        Vector3 back = rotation.Z * wanted;
        float allowed = wanted * SweepFraction(shoulder, back);

        // 3. Snap in, ease out.
        if (allowed < _collisionDistance || dt <= 0f)
            _collisionDistance = allowed;
        else
            _collisionDistance = Mathf.Lerp(_collisionDistance, allowed, 1f - Mathf.Exp(-s.CollisionReturnSharpness * dt));

        _camera.GlobalTransform = new Transform3D(rotation, shoulder + rotation.Z * _collisionDistance);
    }

    private void UpdateRecoilAndShake(float dt)
    {
        if (_recoilHold > 0f)
            _recoilHold -= dt;
        else
            _recoil *= Mathf.Exp(-_recoilSharpness * dt);
        _trauma = Mathf.Max(0f, _trauma - 2.5f * dt);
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
