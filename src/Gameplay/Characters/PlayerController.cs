using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Cameras;
using Peacekeeper.Gameplay.Weapons;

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
    [Export] public WeaponHandler? Weapons { get; set; }

    [ExportGroup("Aiming")]
    /// <summary>What the crosshair ray can land on (World, Vehicles, Props, Hitboxes).</summary>
    [Export(PropertyHint.Layers3DPhysics)] public uint AimMask { get; set; } = 1 | 4 | 8 | 16;
    [Export(PropertyHint.Range, "10,2000,10")] public float AimRange { get; set; } = 1000f;
    /// <summary>Seconds the body keeps facing the crosshair after a hip-fire shot.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float HipFireFacingTime { get; set; } = 0.8f;

    [ExportGroup("Sprint")]
    [Export] public SprintMode GamepadSprintMode { get; set; } = SprintMode.Toggle;
    [Export] public SprintMode KeyboardSprintMode { get; set; } = SprintMode.Hold;

    [ExportGroup("Stick")]
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float MoveDeadzone { get; set; } = 0.12f;

    private bool _sprintLatched;
    private float _faceAimTimer;
    // Edge-triggered inputs latched from events so quick taps between physics ticks are never lost.
    private bool _firePressed, _reloadPressed, _holsterPressed;
    private int _cycle;
    private int _slot = -1;
    private readonly Godot.Collections.Array<Rid> _aimExclude = new();

    /// <summary>Nodes in this group become teleport targets for the "tp" command.</summary>
    public const string TeleportGroup = "dev_teleport";

    public override void _Ready()
    {
        // Gather intent before bodies run their physics step.
        ProcessPhysicsPriority = -100;
        RegisterDevCommands();
        if (Pawn is not null)
            _aimExclude.Add(Pawn.GetRid());
        if (Weapons is not null)
            Weapons.ShotFired += OnShotFired;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (InputGate.GameplayBlocked || GetTree().Paused)
            return;
        if (@event.IsActionPressed(InputActions.Fire)) _firePressed = true;
        if (@event.IsActionPressed(InputActions.Reload)) _reloadPressed = true;
        if (@event.IsActionPressed(InputActions.WeaponHolster)) _holsterPressed = true;
        if (@event.IsActionPressed(InputActions.WeaponNext)) _cycle = 1;
        if (@event.IsActionPressed(InputActions.WeaponPrev)) _cycle = -1;
        if (@event.IsActionPressed(InputActions.WeaponSlot1)) _slot = 0;
        if (@event.IsActionPressed(InputActions.WeaponSlot2)) _slot = 1;
    }

    private void OnShotFired(ShotEvent shot)
    {
        var w = shot.Weapon;
        if (Camera is not null)
        {
            float pitch = w.RecoilPitch + (float)GD.RandRange(-w.RecoilPitchRandom, w.RecoilPitchRandom);
            float yaw = (float)GD.RandRange(-w.RecoilYawRandom, w.RecoilYawRandom);
            Camera.AddRecoil(pitch, yaw, w.RecoilPermanent, w.RecoilRecovery);
            Camera.AddShake(w.ShakePerShot);
        }
        ControllerFeedback.Rumble(w.RumbleWeak, w.RumbleStrong, w.RumbleDuration);
    }

    public override void _ExitTree()
    {
        DevConsole.UnregisterOwner(this);
        if (Weapons is not null)
            Weapons.ShotFired -= OnShotFired;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Pawn is null)
            return;

        if (InputGate.GameplayBlocked)
        {
            Pawn.Intent = default;
            _sprintLatched = false;
            ClearEdges();
            return;
        }

        Vector2 stick = Input.GetVector(
            InputActions.MoveLeft, InputActions.MoveRight,
            InputActions.MoveForward, InputActions.MoveBack,
            MoveDeadzone);

        bool gamepad = InputDeviceTracker.Instance?.IsUsingGamepad ?? false;
        bool armed = Weapons?.Current is not null;
        bool aim = armed && Input.IsActionPressed(InputActions.Aim);
        bool fireHeld = armed && Input.IsActionPressed(InputActions.Fire);
        // Edges: event-latched (never miss a quick tap) OR polled (covers programmatic/other input paths).
        bool firePressed = armed && (_firePressed || Input.IsActionJustPressed(InputActions.Fire));
        _reloadPressed |= Input.IsActionJustPressed(InputActions.Reload);
        _holsterPressed |= Input.IsActionJustPressed(InputActions.WeaponHolster);
        if (_cycle == 0)
            _cycle = Input.IsActionJustPressed(InputActions.WeaponNext) ? 1 : Input.IsActionJustPressed(InputActions.WeaponPrev) ? -1 : 0;

        // Shooting or aiming always ends a sprint; the body turns to the crosshair.
        if (aim || fireHeld || firePressed)
            _sprintLatched = false;
        if (fireHeld || firePressed)
            _faceAimTimer = HipFireFacingTime;
        else
            _faceAimTimer = Mathf.Max(0f, _faceAimTimer - (float)delta);

        var mode = gamepad ? GamepadSprintMode : KeyboardSprintMode;
        bool sprint = !aim && !fireHeld && ResolveSprint(mode, stick.Length());

        Vector3 aimTarget = ComputeAimTarget();
        Vector3 toTarget = aimTarget - Pawn.GlobalPosition;
        float aimYaw = toTarget.LengthSquared() > 0.01f ? Mathf.Atan2(-toTarget.X, -toTarget.Z) : Pawn.Rotation.Y;

        Pawn.Intent = new CharacterIntent
        {
            Move = ToWorld(stick),
            Sprint = sprint,
            Walk = Input.IsActionPressed(InputActions.Walk),
            Aim = aim,
            FaceAim = aim || _faceAimTimer > 0f,
            AimYaw = aimYaw,
            AimTarget = aimTarget,
            FireHeld = fireHeld,
            FirePressed = firePressed,
            Reload = _reloadPressed,
            CycleWeapon = _cycle,
            SelectSlot = _slot,
            Holster = _holsterPressed,
        };
        ClearEdges();
    }

    private void ClearEdges()
    {
        _firePressed = _reloadPressed = _holsterPressed = false;
        _cycle = 0;
        _slot = -1;
    }

    /// <summary>The world point under the crosshair (or far along the ray if nothing is hit).</summary>
    private Vector3 ComputeAimTarget()
    {
        if (Camera is null || Pawn is null)
            return Pawn?.GlobalPosition + Pawn?.Facing * 50f ?? Vector3.Zero;
        var (origin, dir) = Camera.GetAimRay();
        var q = PhysicsRayQueryParameters3D.Create(origin, origin + dir * AimRange, AimMask, _aimExclude);
        var hit = Pawn.GetWorld3D().DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 ? hit["position"].AsVector3() : origin + dir * AimRange;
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

    // ------------------------------------------------------------------ dev console

    private void RegisterDevCommands()
    {
        const string cat = "Player";

        DevConsole.Command("tp", "Teleport to a test location, or 'tp x y z'.", cat, args =>
        {
            if (Pawn is null) return;
            if (args.Length >= 3
                && float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                && float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                TeleportTo(new Vector3(x, y, z), Pawn.Rotation.Y);
                return;
            }
            string target = args.Length > 0 ? args[0] : "spawn";
            var node = GetTree().GetNodesInGroup(TeleportGroup).OfType<Node3D>()
                .FirstOrDefault(n => n.Name.ToString().Equals(target, System.StringComparison.OrdinalIgnoreCase));
            if (node is null)
            {
                DevConsole.Error($"No teleport named '{target}'. Options: {string.Join(", ", TeleportNames())}");
                return;
            }
            TeleportTo(node.GlobalPosition, node.GlobalRotation.Y);
            DevConsole.Log($"Teleported to {node.Name}");
        }, TeleportNames, owner: this);

        DevConsole.Command("player.where", "Print the player's position, speed and gait.", cat, _ =>
        {
            if (Pawn is null) return;
            var p = Pawn.GlobalPosition;
            DevConsole.Log($"pos ({p.X:0.00}, {p.Y:0.00}, {p.Z:0.00})  yaw {Mathf.RadToDeg(Pawn.Rotation.Y):0}°  speed {Pawn.HorizontalSpeed:0.00} m/s  gait {Pawn.CurrentGait}");
        }, owner: this);

        DevConsole.Variable("player.gamepad_sprint_toggle", "Gamepad sprint: ON = tap L3 to toggle, OFF = hold L3.", cat, DevVarKind.Bool,
            () => GamepadSprintMode == SprintMode.Toggle,
            v => GamepadSprintMode = v.AsBool() ? SprintMode.Toggle : SprintMode.Hold, owner: this);

        DevConsole.Variable("player.move_deadzone", "Left stick deadzone for movement.", cat, DevVarKind.Float,
            () => MoveDeadzone, v => MoveDeadzone = v.AsSingle(), 0f, 0.5f, 0.01f, owner: this);

        if (Pawn is not null)
            DevResourceExposer.Expose("player", cat, Pawn.Settings, owner: this);
    }

    private IReadOnlyList<string> TeleportNames() =>
        GetTree().GetNodesInGroup(TeleportGroup).Select(n => n.Name.ToString().ToLowerInvariant()).ToList();

    private void TeleportTo(Vector3 position, float yaw)
    {
        if (Pawn is null) return;
        Pawn.GlobalPosition = position;
        Pawn.Velocity = Vector3.Zero;
        Pawn.Rotation = new Vector3(0f, yaw, 0f);
        Pawn.ResetPhysicsInterpolation();
        Camera?.SnapBehindTarget();
    }
}
