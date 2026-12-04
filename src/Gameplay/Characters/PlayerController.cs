using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Peacekeeper.Core.Controls;
using Peacekeeper.Core.Debug;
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
    // Every button goes through ActionButton: one event-driven press per physical press, with
    // hysteresis on analog triggers (no double shots, no chatter, no missed taps between ticks).
    private readonly ActionButton _fire = new(InputActions.Fire, 0.35f, 0.15f);
    private readonly ActionButton _aim = new(InputActions.Aim, 0.35f, 0.15f);
    private readonly ActionButton _reload = new(InputActions.Reload);
    private readonly ActionButton _holster = new(InputActions.WeaponHolster);
    private readonly ActionButton _next = new(InputActions.WeaponNext);
    private readonly ActionButton _prev = new(InputActions.WeaponPrev);
    private readonly ActionButton _slot1 = new(InputActions.WeaponSlot1);
    private readonly ActionButton _slot2 = new(InputActions.WeaponSlot2);
    private readonly ActionButton _cover = new(InputActions.Cover);
    private ActionButton[] Buttons => _buttons ??= [_fire, _aim, _reload, _holster, _next, _prev, _slot1, _slot2, _cover];
    private ActionButton[]? _buttons;

    /// <summary>Live trigger readout for the debug overlay.</summary>
    private string TriggerDebugLine() => $"Triggers  R2 {_fire.Value:0.00}{(_fire.Held ? " ●" : "")}  L2 {_aim.Value:0.00}{(_aim.Held ? " ●" : "")}";
    private readonly Godot.Collections.Array<Rid> _aimExclude = new();

    /// <summary>Nodes in this group become teleport targets for the "tp" command.</summary>
    public const string TeleportGroup = "dev_teleport";

    public override void _Ready()
    {
        // Gather intent before bodies run their physics step.
        ProcessPhysicsPriority = -100;
        RegisterDevCommands();
        DebugOverlay.Providers.Add(TriggerDebugLine);
        if (Pawn is not null)
            _aimExclude.Add(Pawn.GetRid());
        if (Weapons is not null)
            Weapons.ShotFired += OnShotFired;
    }

    public override void _Input(InputEvent @event)
    {
        // _Input (not _UnhandledInput) so held state stays correct even while the console/menu
        // eats events; presses are only recorded while gameplay input is allowed.
        bool allowPress = !InputGate.GameplayBlocked && !GetTree().Paused;
        foreach (var b in Buttons)
            b.Feed(@event, allowPress);
    }

    public override void _Notification(int what)
    {
        // Releases that happen while the window is unfocused never arrive.
        if (what == NotificationApplicationFocusOut)
            foreach (var b in Buttons)
                b.Reset();
    }

    public override void _Process(double delta)
    {
        // Gun hand follows the camera shoulder so the weapon is never hidden behind the body.
        if (Weapons?.Visual is { } visual && Camera is not null)
            visual.SetLeftHanded(Camera.ShoulderSide < 0f);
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
        DebugOverlay.Providers.Remove(TriggerDebugLine);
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
        bool aim = armed && _aim.Held;
        bool fireHeld = armed && _fire.Held;
        bool firePressed = _fire.ConsumePressed() && armed;
        bool reload = _reload.ConsumePressed();
        bool coverPressed = _cover.ConsumePressed();
        if (coverPressed)
            _sprintLatched = false;
        bool holster = _holster.ConsumePressed();
        int cycle = _next.ConsumePressed() ? 1 : 0;
        if (_prev.ConsumePressed()) cycle -= 1;
        int slot = _slot1.ConsumePressed() ? 0 : _slot2.ConsumePressed() ? 1 : -1;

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
            Reload = reload,
            CycleWeapon = cycle,
            SelectSlot = slot,
            Holster = holster,
            CoverPressed = coverPressed,
            ViewForward = Camera is not null ? -Camera.YawBasis.Z : Pawn.Facing,
        };
    }

    private void ClearEdges()
    {
        foreach (var b in Buttons)
            b.ClearPressed();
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

        // Analog trigger feel (R2 fire / L2 aim): press point and the point it must drop below to re-arm.
        DevConsole.Variable("input.trigger_press", "How far R2/L2 must be pulled to fire/aim (0-1).", "Input", DevVarKind.Float,
            () => _fire.PressThreshold, v => { _fire.PressThreshold = _aim.PressThreshold = v.AsSingle(); }, 0.05f, 1f, 0.05f, owner: this);
        DevConsole.Variable("input.trigger_release", "How far R2/L2 must come back before the next press counts (0-1).", "Input", DevVarKind.Float,
            () => _fire.ReleaseThreshold, v => { _fire.ReleaseThreshold = _aim.ReleaseThreshold = v.AsSingle(); }, 0f, 0.95f, 0.05f, owner: this);
        DevConsole.Command("input.triggers", "Print live trigger values and states.", "Input", _ =>
            DevConsole.Log($"R2 fire {_fire.Value:0.00} {(_fire.Held ? "DOWN" : "up")} (press {_fire.PressThreshold:0.00} / release {_fire.ReleaseThreshold:0.00})   " +
                             $"L2 aim {_aim.Value:0.00} {(_aim.Held ? "DOWN" : "up")}"), owner: this);

        if (Pawn is not null)
            DevResourceExposer.Expose("player", cat, Pawn.Settings, owner: this);
    }

    private IReadOnlyList<string> TeleportNames() =>
        GetTree().GetNodesInGroup(TeleportGroup).Select(n => n.Name.ToString().ToLowerInvariant()).ToList();

    private void TeleportTo(Vector3 position, float yaw)
    {
        if (Pawn is null) return;
        Pawn.Cover?.Exit();
        Pawn.GlobalPosition = position;
        Pawn.Velocity = Vector3.Zero;
        Pawn.Rotation = new Vector3(0f, yaw, 0f);
        Pawn.ResetPhysicsInterpolation();
        Camera?.SnapBehindTarget();
    }
}
