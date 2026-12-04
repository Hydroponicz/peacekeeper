using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Cameras;

namespace Peacekeeper.Gameplay.Combat;

/// <summary>
/// Gamepad aim assist for the local player's camera: look slowdown over targets and a short
/// eased snap when aiming starts. Disabled automatically for mouse input.
/// </summary>
[GlobalClass]
public partial class AimAssist : Node
{
    [Export] public AimAssistSettings Settings { get; set; } = new();
    /// <summary>World layers that block line of sight to a target.</summary>
    [Export(PropertyHint.Layers3DPhysics)] public uint OcclusionMask { get; set; } = 1 | 4;

    private bool _wasAiming;
    private float _snapTimeLeft;
    private Vector2 _snapRemaining; // yaw, pitch radians still to apply
    private float _snapTotal;

    public override void _Ready()
    {
        DevResourceExposer.Expose("aim_assist", "Aim Assist", Settings, owner: this);
    }

    public override void _ExitTree() => DevConsole.UnregisterOwner(this);

    private bool Active => Settings.Enabled && (InputDeviceTracker.Instance?.IsUsingGamepad ?? false);

    /// <summary>Multiplier for stick look speed this frame.</summary>
    public float GetLookScale(CameraRig rig)
    {
        if (!Active || !Settings.SlowdownEnabled)
            return 1f;
        if (!rig.TargetIsAiming && !Settings.SlowdownWhenHipFiring)
            return 1f;

        var (origin, dir) = rig.GetAimRay();
        float best = float.MaxValue;
        foreach (var t in AimTargets.All)
        {
            Vector3 to = t.GlobalPosition - origin;
            float along = to.Dot(dir);
            if (along <= 0f || along > Settings.MaxRange)
                continue;
            float miss = (to - dir * along).Length(); // perpendicular distance from crosshair ray
            if (miss < best)
                best = miss;
        }
        if (best > Settings.SlowdownRadius)
            return 1f;
        // Strongest at the centre, fading to none at the edge.
        float f = 1f - best / Settings.SlowdownRadius;
        return 1f - Settings.SlowdownStrength * f;
    }

    /// <summary>Yaw/pitch (radians) to add this frame for the aim-start snap.</summary>
    public Vector2 GetSnapDelta(CameraRig rig, float dt)
    {
        bool aiming = rig.TargetIsAiming;
        if (aiming && !_wasAiming)
            BeginSnap(rig);
        _wasAiming = aiming;

        if (_snapTimeLeft <= 0f || !aiming)
        {
            _snapTimeLeft = 0f;
            return Vector2.Zero;
        }

        // Ease-out: apply a share of what's left each frame.
        float k = Mathf.Min(1f, dt / _snapTimeLeft * 2f);
        _snapTimeLeft -= dt;
        Vector2 step = _snapTimeLeft <= 0f ? _snapRemaining : _snapRemaining * k;
        _snapRemaining -= step;
        return step;
    }

    private void BeginSnap(CameraRig rig)
    {
        _snapTimeLeft = 0f;
        if (!Active || !Settings.SnapEnabled)
            return;

        var (origin, dir) = rig.GetAimRay();
        float bestAngle = Mathf.DegToRad(Settings.SnapAngle);
        Node3D? best = null;
        foreach (var t in AimTargets.All)
        {
            Vector3 to = t.GlobalPosition - origin;
            float dist = to.Length();
            if (dist > Settings.MaxRange || dist < 0.5f)
                continue;
            float angle = dir.AngleTo(to / dist);
            if (angle < bestAngle && HasLineOfSight(origin, t.GlobalPosition))
            {
                bestAngle = angle;
                best = t;
            }
        }
        if (best is null)
            return;

        // Desired yaw/pitch toward the target, relative to the current view.
        Vector3 d = (best.GlobalPosition - origin).Normalized();
        float targetYaw = Mathf.Atan2(-d.X, -d.Z);
        float targetPitch = Mathf.Asin(Mathf.Clamp(d.Y, -1f, 1f));
        float curYaw = Mathf.Atan2(-dir.X, -dir.Z);
        float curPitch = Mathf.Asin(Mathf.Clamp(dir.Y, -1f, 1f));
        _snapRemaining = new Vector2(Mathf.Wrap(targetYaw - curYaw, -Mathf.Pi, Mathf.Pi), targetPitch - curPitch)
                         * Settings.SnapStrength;
        _snapTimeLeft = Settings.SnapTime;
    }

    private bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        var q = PhysicsRayQueryParameters3D.Create(from, to, OcclusionMask);
        return GetViewport().World3D.DirectSpaceState.IntersectRay(q).Count == 0;
    }
}
