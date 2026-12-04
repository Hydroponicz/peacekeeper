using Godot;
using Peacekeeper.Gameplay.Cover;

namespace Peacekeeper.Gameplay.Characters;

public enum Gait
{
    Idle,
    Walk,
    Run,
    Sprint,
    Airborne,
}

/// <summary>
/// The physical body of a human character. Moves according to <see cref="Intent"/>, which is
/// written by whatever controls it (player, AI, network). Knows nothing about input devices.
/// Exposes gait/speed for animation, camera and HUD.
/// </summary>
[GlobalClass]
public partial class CharacterMotor : CharacterBody3D
{
    [Export] public MovementSettings Settings { get; set; } = new();

    /// <summary>Visual root (mesh/skeleton). Offset briefly after step-ups so stairs look smooth.</summary>
    [Export] public Node3D? Visual { get; set; }

    /// <summary>Optional cover ability; while in cover it owns horizontal movement and facing.</summary>
    [Export] public CoverHandler? Cover { get; set; }

    public float BodyRadius => _bodyRadius;

    /// <summary>Set by a controller before this body's physics step.</summary>
    public CharacterIntent Intent { get; set; }

    public Gait CurrentGait { get; private set; } = Gait.Idle;
    /// <summary>True while deliberately aiming (camera framing, animation, accuracy).</summary>
    public bool IsAiming { get; private set; }
    public float HorizontalSpeed { get; private set; }

    /// <summary>
    /// How far the visuals currently lag below the physics body after a step-up (metres).
    /// Cameras subtract this so they glide up stairs too.
    /// </summary>
    public float StepSmoothingOffset { get; private set; }

    /// <summary>Direction the body faces (world space, flat).</summary>
    public Vector3 Facing => -GlobalBasis.Z;

    private float _gravity;
    private readonly KinematicCollision3D _stepHit = new();
    private float _bodyRadius = 0.35f;
    private float _timeSinceGrounded;

    /// <summary>Brief grace after leaving the floor (step-ups, bumps) still counts as grounded.</summary>
    private const float GroundGraceTime = 0.12f;

    public override void _Ready()
    {
        _gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity", 9.8);
        foreach (Node child in GetChildren())
        {
            if (child is CollisionShape3D { Shape: CylinderShape3D cylinder })
                _bodyRadius = cylinder.Radius;
            else if (child is CollisionShape3D { Shape: CapsuleShape3D capsule })
                _bodyRadius = capsule.Radius;
        }
        ApplySettings();
    }

    /// <summary>Re-reads settings that map onto CharacterBody3D properties.</summary>
    public void ApplySettings()
    {
        FloorMaxAngle = Mathf.DegToRad(Settings.MaxSlopeDegrees);
        FloorSnapLength = Settings.FloorSnapLength;
        FloorStopOnSlope = true;
        FloorConstantSpeed = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        var s = Settings;
        var intent = Intent;
        ApplySettings(); // cheap; lets Inspector tweaks apply live during playtests

        Vector3 move = new(intent.Move.X, 0f, intent.Move.Z);
        float stick = Mathf.Min(move.Length(), 1f);
        Vector3 moveDir = stick > 0.001f ? move / move.Length() : Vector3.Zero;

        if (IsOnFloor())
            _timeSinceGrounded = 0f;
        else
            _timeSinceGrounded += dt;
        bool grounded = _timeSinceGrounded <= GroundGraceTime && Velocity.Y <= 0.5f;

        Cover?.Tick(intent, dt);

        // --- Pick gait and target speed ---
        Gait gait;
        float targetSpeed;
        if (stick < 0.001f)
        {
            gait = Gait.Idle;
            targetSpeed = 0f;
        }
        else if (intent.Sprint && !intent.Aim)
        {
            gait = Gait.Sprint;
            targetSpeed = s.SprintSpeed;
        }
        else if (intent.Walk)
        {
            gait = Gait.Walk;
            targetSpeed = s.WalkSpeed;
        }
        else if (stick <= s.WalkStickThreshold)
        {
            gait = Gait.Walk;
            targetSpeed = s.WalkSpeed * Mathf.Max(stick / s.WalkStickThreshold, 0.35f);
        }
        else
        {
            gait = Gait.Run;
            float t = (stick - s.WalkStickThreshold) / (1f - s.WalkStickThreshold);
            targetSpeed = Mathf.Lerp(s.WalkSpeed, s.RunSpeed, Mathf.Clamp(t * 1.6f, 0f, 1f));
        }

        IsAiming = intent.Aim;
        if (intent.Aim)
            targetSpeed = Mathf.Min(targetSpeed, s.AimMoveSpeed);

        // --- Horizontal velocity ---
        Vector3 velocity = Velocity;
        Vector3 horizontal = new(velocity.X, 0f, velocity.Z);
        Vector3 desired = moveDir * targetSpeed;

        horizontal = grounded
            ? SteerGrounded(horizontal, moveDir, targetSpeed, gait, dt)
            : horizontal.MoveToward(desired, s.Acceleration * s.AirControl * dt);

        float? forcedYaw = null;
        if (Cover is { InCover: true })
        {
            horizontal = Cover.ComputeVelocity(intent, dt, out forcedYaw);
            gait = horizontal.Length() > 0.1f ? Gait.Walk : Gait.Idle;
        }

        // --- Vertical ---
        float vertical = velocity.Y;
        if (!IsOnFloor())
            vertical -= _gravity * s.GravityScale * dt;

        Velocity = new Vector3(horizontal.X, vertical, horizontal.Z);
        if (grounded)
            TryStepUp(horizontal * dt);
        MoveAndSlide();

        // --- Facing: cover, then aim direction while aiming/firing, else movement direction ---
        if (forcedYaw is float coverYaw)
        {
            float turnRate = Mathf.DegToRad(s.TurnSpeed);
            float yaw = Rotation.Y;
            float diff = Mathf.Wrap(coverYaw - yaw, -Mathf.Pi, Mathf.Pi);
            Rotation = new Vector3(0f, yaw + Mathf.Clamp(diff, -turnRate * dt, turnRate * dt), 0f);
        }
        else if (intent.FaceAim)
        {
            float turnRate = Mathf.DegToRad(s.AimTurnSpeed);
            float yaw = Rotation.Y;
            float diff = Mathf.Wrap(intent.AimYaw - yaw, -Mathf.Pi, Mathf.Pi);
            float step = Mathf.Clamp(diff, -turnRate * dt, turnRate * dt);
            Rotation = new Vector3(0f, yaw + step, 0f);
        }
        else if (stick > 0.001f && grounded)
        {
            float turnRate = Mathf.DegToRad(gait == Gait.Sprint ? s.SprintTurnSpeed : s.TurnSpeed);
            float targetYaw = Mathf.Atan2(-moveDir.X, -moveDir.Z);
            float yaw = Rotation.Y;
            float diff = Mathf.Wrap(targetYaw - yaw, -Mathf.Pi, Mathf.Pi);
            float step = Mathf.Clamp(diff, -turnRate * dt, turnRate * dt);
            Rotation = new Vector3(0f, yaw + step, 0f);
        }

        Vector3 finalVel = Velocity;
        HorizontalSpeed = new Vector2(finalVel.X, finalVel.Z).Length();
        CurrentGait = IsOnFloor() ? gait : Gait.Airborne;
    }

    /// <summary>
    /// Ground movement split into direction and speed so changing direction is crisp:
    /// the velocity swings toward the stick direction at <see cref="MovementSettings.DirectionChangeSpeed"/>
    /// while speed ramps separately. Sharp reversals pivot (brake, then go) instead of sliding.
    /// </summary>
    private Vector3 SteerGrounded(Vector3 horizontal, Vector3 moveDir, float targetSpeed, Gait gait, float dt)
    {
        var s = Settings;
        float speed = horizontal.Length();

        if (targetSpeed < 0.01f)
            return horizontal.MoveToward(Vector3.Zero, s.Deceleration * dt);

        Vector3 dir = speed > 0.05f ? horizontal / speed : moveDir;
        float angle = dir.AngleTo(moveDir);

        if (angle > Mathf.DegToRad(s.PivotAngle))
        {
            // Pivot: brake hard toward zero, then start in the new direction.
            speed = Mathf.MoveToward(speed, 0f, s.Deceleration * dt);
            if (speed > 0.05f)
                return dir * speed;
            dir = moveDir;
        }
        else if (angle > 0.0001f)
        {
            float maxTurn = Mathf.DegToRad(s.DirectionChangeSpeed) * dt;
            dir = angle <= maxTurn ? moveDir : dir.Slerp(moveDir, maxTurn / angle).Normalized();
        }

        float accel = gait == Gait.Sprint ? s.SprintAcceleration : s.Acceleration;
        float rate = speed < targetSpeed ? accel : s.Deceleration;
        speed = Mathf.MoveToward(speed, targetSpeed, rate * dt);
        return dir * speed;
    }

    /// <summary>
    /// If a short ledge blocks this tick's motion, lift the body onto it.
    /// Probe: blocked forward → room above → clear forward when raised → walkable floor below.
    /// </summary>
    private void TryStepUp(Vector3 motion)
    {
        float maxStep = Settings.MaxStepHeight;
        if (maxStep <= 0f || motion.LengthSquared() < 1e-6f)
            return;

        // Look a little further ahead than one tick so slow walking still detects curbs.
        Vector3 probe = motion.Normalized() * Mathf.Max(motion.Length(), 0.05f);
        Transform3D from = GlobalTransform;

        // Several contacts: the floor we stand on is usually reported too.
        if (!TestMove(from, probe, _stepHit, maxCollisions: 4))
            return;
        // Walkable slopes are handled by MoveAndSlide; only steep faces are steps.
        float walkableY = Mathf.Cos(FloorMaxAngle);
        bool hitSteepFace = false;
        for (int i = 0; i < _stepHit.GetCollisionCount(); i++)
        {
            if (_stepHit.GetNormal(i).Y < walkableY)
            {
                hitSteepFace = true;
                break;
            }
        }
        if (!hitSteepFace)
            return;

        Vector3 up = Vector3.Up * maxStep;
        if (TestMove(from, up))
            return; // no headroom

        // Reach far enough that the capsule's centre ends up over the ledge, so it lands flat on top.
        Vector3 reach = probe.Normalized() * (_bodyRadius + 0.06f);
        Transform3D raised = from.Translated(up);
        if (TestMove(raised, reach))
            return; // still blocked when raised: it's a wall, not a step

        Transform3D ahead = raised.Translated(reach);
        if (!TestMove(ahead, -up, _stepHit))
            return; // nothing to stand on (gap or drop)
        if (_stepHit.GetNormal().Y < walkableY && !IsWalkableTopAt(_stepHit.GetPosition(), reach, walkableY))
            return;

        float rise = up.Y + _stepHit.GetTravel().Y;
        if (rise <= 0.01f)
            return;

        GlobalPosition += Vector3.Up * rise;
        StepSmoothingOffset = Mathf.Min(StepSmoothingOffset + rise, Settings.MaxStepHeight * 2f);
    }

    public override void _Process(double delta)
    {
        if (StepSmoothingOffset <= 0f)
            return;
        // Exponential glide: ~90% of the step is caught up in StepSmoothingTime.
        float k = Settings.StepSmoothingTime > 0f ? 2.3f / Settings.StepSmoothingTime : 1000f;
        StepSmoothingOffset *= Mathf.Exp(-k * (float)delta);
        if (StepSmoothingOffset < 0.002f)
            StepSmoothingOffset = 0f;
        if (Visual is not null)
            Visual.Position = new Vector3(0f, -StepSmoothingOffset, 0f);
    }

    private bool IsWalkableTopAt(Vector3 contact, Vector3 forward, float walkableY)
    {
        Vector3 nudge = forward.Normalized() * 0.03f;
        Vector3 from = contact + nudge + Vector3.Up * 0.05f;
        var query = PhysicsRayQueryParameters3D.Create(from, from + Vector3.Down * 0.15f, CollisionMask, [GetRid()]);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count > 0 && hit["normal"].AsVector3().Y >= walkableY;
    }
}
