using System;
using System.Collections.Generic;
using Godot;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Characters;
using Peacekeeper.Gameplay.Combat;

namespace Peacekeeper.Gameplay.Weapons;

public sealed class WeaponState
{
    public WeaponState(WeaponDefinition def)
    {
        Definition = def;
        Magazine = def.MagazineSize;
        Reserve = def.StartingReserve;
    }

    public WeaponDefinition Definition { get; }
    public int Magazine { get; set; }
    public int Reserve { get; set; }
}

public enum WeaponPhase
{
    Holstered,
    Ready,
    Reloading,
    Switching,
}

/// <summary>Raised for every shot (camera recoil, rumble, HUD, AI hearing later).</summary>
public readonly record struct ShotEvent(WeaponDefinition Weapon, Vector3 Origin, Vector3 End, bool Hit);

/// <summary>
/// A character's guns: carries the loadout, fires (hitscan), reloads and switches,
/// all driven by <see cref="CharacterMotor.Intent"/>, so the player, AI officers or suspects
/// can all use it. Knows nothing about cameras or input devices.
/// </summary>
[GlobalClass]
public partial class WeaponHandler : Node
{
    [Export] public CharacterMotor? Character { get; set; }
    [Export] public WeaponVisual? Visual { get; set; }
    [Export] public Godot.Collections.Array<WeaponDefinition> Loadout { get; set; } = new();
    /// <summary>World, Vehicles, Props, Hitboxes.</summary>
    [Export(PropertyHint.Layers3DPhysics)] public uint HitMask { get; set; } = 1 | 4 | 8 | 16;
    [Export] public bool StartDrawn { get; set; } = true;
    /// <summary>Register dev-console commands (true for the player).</summary>
    [Export] public bool RegisterDevCommands { get; set; }

    public event Action<ShotEvent>? ShotFired;
    public event Action<HitResult, HitZone>? HitConfirmed;
    public event Action? DryFired;

    public IReadOnlyList<WeaponState> Weapons => _weapons;
    public WeaponState? Current => _current >= 0 ? _weapons[_current] : null;
    public WeaponPhase Phase { get; private set; } = WeaponPhase.Holstered;
    /// <summary>0..1 progress of the current reload or switch.</summary>
    public float PhaseProgress => _phaseDuration > 0f ? 1f - _phaseTimer / _phaseDuration : 1f;
    /// <summary>Cone half-angle (degrees) the next shot can deviate by. Drives the reticle.</summary>
    public float CurrentSpread { get; private set; }
    public bool InfiniteAmmo { get; set; }

    private readonly List<WeaponState> _weapons = new();
    private readonly Dictionary<WeaponDefinition, AudioStream> _sounds = new();
    private AudioStream _dryClick = null!;
    private AudioStream _reloadSound = null!;
    private int _current = -1;
    private int _pendingSlot = -1;
    private int _lastDrawnSlot; // what the holster button re-draws
    private float _phaseTimer;
    private float _phaseDuration;
    private float _cooldown;
    private float _bloom;
    private float _fireBuffer;
    private readonly RandomNumberGenerator _rng = new();
    private readonly Godot.Collections.Array<Rid> _exclude = new();

    public override void _Ready()
    {
        _dryClick = ProceduralAudio.Click(91, 2200f, 0.05f);
        _reloadSound = ProceduralAudio.Reload(55);
        foreach (var def in Loadout)
        {
            _weapons.Add(new WeaponState(def));
            _sounds[def] = def.FireSound ?? ProceduralAudio.Gunshot(def.SoundSeed, def.SoundDecay, def.SoundThumpHz, def.SoundBrightness);
        }
        if (Character is not null)
            _exclude.Add(Character.GetRid());

        if (StartDrawn && _weapons.Count > 0)
        {
            _current = 0;
            Phase = WeaponPhase.Ready;
            Visual?.Equip(_weapons[0].Definition, instant: true);
        }

        if (RegisterDevCommands)
            RegisterCommands();
    }

    public override void _ExitTree() => DevConsole.UnregisterOwner(this);

    public override void _PhysicsProcess(double delta)
    {
        if (Character is null)
            return;
        float dt = (float)delta;
        var intent = Character.Intent;

        _cooldown = Mathf.Max(0f, _cooldown - dt);
        _fireBuffer = Mathf.Max(0f, _fireBuffer - dt);
        if (intent.FirePressed)
            // A press while the gun is still cycling (or while leaning/popping out of cover) fires as soon as it's ready.
            _fireBuffer = _cooldown + 0.12f + (Character.Cover?.InCover == true ? 0.35f : 0f);

        HandleSelection(intent);
        UpdatePhase(dt);

        var state = Current;
        if (state is not null && Phase == WeaponPhase.Ready)
        {
            if (intent.Reload)
                TryStartReload();
            else
                HandleFire(state, intent);
        }

        UpdateSpread(dt, intent);
        Visual?.SetAiming(intent.Aim, intent.FaceAim, intent.AimTarget);
    }

    // ------------------------------------------------------------------ selection

    private void HandleSelection(in CharacterIntent intent)
    {
        if (_weapons.Count == 0)
            return;

        int want = -2; // -2 = no request
        if (intent.Holster)
            want = Phase == WeaponPhase.Holstered ? _lastDrawnSlot : -1;
        else if (intent.SelectSlot >= 0 && intent.SelectSlot < _weapons.Count)
            want = intent.SelectSlot;
        else if (intent.CycleWeapon != 0)
            want = Mathf.PosMod((_current < 0 ? 0 : _current) + (_current < 0 ? 0 : intent.CycleWeapon), _weapons.Count);

        if (want == -2 || (want == _current && Phase != WeaponPhase.Holstered))
            return;
        BeginSwitch(want);
    }

    /// <summary>-1 holsters.</summary>
    public void BeginSwitch(int slot)
    {
        _pendingSlot = slot;
        Phase = WeaponPhase.Switching;
        float equip = slot >= 0 ? _weapons[slot].Definition.EquipTime : (Current?.Definition.EquipTime ?? 0.3f);
        _phaseDuration = _phaseTimer = equip;
        Visual?.BeginSwitch(slot >= 0 ? _weapons[slot].Definition : null, equip);
    }

    private void UpdatePhase(float dt)
    {
        if (Phase is not (WeaponPhase.Switching or WeaponPhase.Reloading))
            return;
        _phaseTimer -= dt;
        if (_phaseTimer > 0f)
            return;

        if (Phase == WeaponPhase.Switching)
        {
            _current = _pendingSlot;
            Phase = _current >= 0 ? WeaponPhase.Ready : WeaponPhase.Holstered;
            if (_current >= 0)
                _lastDrawnSlot = _current;
        }
        else
        {
            var s = Current!;
            int need = s.Definition.MagazineSize - s.Magazine;
            int take = InfiniteAmmo ? need : Math.Min(need, s.Reserve);
            s.Magazine += take;
            if (!InfiniteAmmo)
                s.Reserve -= take;
            Phase = WeaponPhase.Ready;
        }
    }

    private void TryStartReload()
    {
        var s = Current;
        if (s is null || s.Magazine >= s.Definition.MagazineSize || (s.Reserve <= 0 && !InfiniteAmmo))
            return;
        Phase = WeaponPhase.Reloading;
        _phaseDuration = _phaseTimer = s.Definition.ReloadTime;
        Visual?.BeginReload(s.Definition.ReloadTime);
        CombatFx.Instance?.PlaySound(_reloadSound, Character!.GlobalPosition + Vector3.Up * 1.2f, -8f, 0.03f);
    }

    // ------------------------------------------------------------------ firing

    private void HandleFire(WeaponState s, in CharacterIntent intent)
    {
        if (Character!.Cover?.BlocksFire == true)
            return; // still behind the wall: the shot waits (buffered) until we're out

        bool wantsShot = s.Definition.Mode == FireMode.FullAuto ? (intent.FireHeld || _fireBuffer > 0f) : _fireBuffer > 0f;
        if (!wantsShot || _cooldown > 0f)
            return;

        _fireBuffer = 0f;
        if (s.Magazine <= 0)
        {
            _cooldown = 0.25f;
            CombatFx.Instance?.PlaySound(_dryClick, Character!.GlobalPosition + Vector3.Up * 1.3f, -6f, 0.02f);
            DryFired?.Invoke();
            TryStartReload(); // auto-reload on empty
            return;
        }

        s.Magazine--;
        if (InfiniteAmmo && s.Magazine == 0)
            s.Magazine = s.Definition.MagazineSize;
        _cooldown = s.Definition.SecondsPerShot;
        FireShot(s.Definition, intent.AimTarget);
        _bloom = Mathf.Min(_bloom + s.Definition.BloomPerShot, s.Definition.MaxBloom);
    }

    /// <summary>Point shots come from: centre of the chest at shoulder height (never inside walls).</summary>
    public Vector3 FireOrigin => Character!.GlobalPosition + Vector3.Up * (Character.Cover?.FireHeight(ChestHeight) ?? ChestHeight);
    private const float ChestHeight = 1.45f;

    private void FireShot(WeaponDefinition def, Vector3 aimTarget)
    {
        Vector3 origin = FireOrigin;
        Vector3 aimDir = (aimTarget - origin).Normalized();
        if (!aimDir.IsFinite() || aimDir.LengthSquared() < 0.5f)
            aimDir = Character!.Facing;
        Vector3 dir = RandomInCone(aimDir, Mathf.DegToRad(CurrentSpread));

        var query = PhysicsRayQueryParameters3D.Create(origin, origin + dir * def.Range, HitMask, _exclude);
        var hit = Character!.GetWorld3D().DirectSpaceState.IntersectRay(query);

        Vector3 end = origin + dir * def.Range;
        bool didHit = hit.Count > 0;
        if (didHit)
        {
            end = hit["position"].AsVector3();
            Vector3 normal = hit["normal"].AsVector3();
            var collider = hit["collider"].AsGodotObject();
            int shape = hit["shape"].AsInt32();
            ApplyHit(def, end, normal, dir, collider, shape);
        }

        Vector3 muzzle = Visual?.MuzzlePosition ?? origin;
        CombatFx.Instance?.Tracer(muzzle, end);
        CombatFx.Instance?.DebugRay(origin, end, didHit);
        if (_sounds.TryGetValue(def, out var sound))
            CombatFx.Instance?.PlaySound(sound, muzzle, def.FireVolumeDb, 0.04f);
        Visual?.OnFired();
        ShotFired?.Invoke(new ShotEvent(def, origin, end, didHit));
    }

    private void ApplyHit(WeaponDefinition def, Vector3 point, Vector3 normal, Vector3 dir, GodotObject collider, int shape)
    {
        var zone = HitReceivers.ZoneFromShape(collider, shape);
        float damage = def.Damage * (zone == HitZone.Head ? def.HeadshotMultiplier : 1f);
        var info = new HitInfo(point, normal, dir, damage, def.Impulse, zone, Character, collider, shape);

        var receiver = HitReceivers.Find(collider);
        bool decal = receiver?.AcceptsDecals ?? collider is StaticBody3D or CsgShape3D;
        if (receiver is not null)
        {
            var result = receiver.ReceiveHit(info);
            if (result.Counted)
            {
                HitConfirmed?.Invoke(result, zone);
                CombatFx.Instance?.ShowDamage(point, damage, result.Critical);
            }
        }
        else if (collider is RigidBody3D body)
        {
            body.ApplyImpulse(dir * def.Impulse, point - body.GlobalPosition);
        }

        CombatFx.Instance?.BulletImpact(point, normal, decal);
    }

    private Vector3 RandomInCone(Vector3 dir, float halfAngle)
    {
        if (halfAngle <= 0f)
            return dir;
        // Uniform over the cone's cross-section disc.
        float r = Mathf.Tan(halfAngle) * Mathf.Sqrt(_rng.Randf());
        float a = _rng.Randf() * Mathf.Tau;
        Vector3 up = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up;
        Vector3 x = dir.Cross(up).Normalized();
        Vector3 y = x.Cross(dir).Normalized();
        return (dir + x * (r * Mathf.Cos(a)) + y * (r * Mathf.Sin(a))).Normalized();
    }

    private void UpdateSpread(float dt, in CharacterIntent intent)
    {
        var s = Current;
        if (s is null)
        {
            CurrentSpread = 0f;
            return;
        }
        var d = s.Definition;
        if (_cooldown <= 0f || d.Mode == FireMode.SemiAuto && !intent.FireHeld)
            _bloom = Mathf.Max(0f, _bloom - d.BloomRecovery * dt);

        float baseSpread = intent.Aim ? d.AimSpread : d.HipSpread;
        float runSpeed = Character!.Settings.RunSpeed;
        float moving = runSpeed > 0f ? Mathf.Clamp(Character.HorizontalSpeed / runSpeed, 0f, 1.5f) : 0f;
        float airborne = Character.IsOnFloor() ? 0f : d.HipSpread;
        CurrentSpread = baseSpread + _bloom + d.MovingSpread * moving + airborne;
    }

    // ------------------------------------------------------------------ dev console

    private void RegisterCommands()
    {
        const string cat = "Weapons";
        DevConsole.Variable("weapon.infinite_ammo", "Never run out (magazine refills itself).", cat, DevVarKind.Bool,
            () => InfiniteAmmo, v => InfiniteAmmo = v.AsBool(), owner: this);
        DevConsole.Command("weapon.refill", "Refill magazine and reserve of every weapon.", cat, _ =>
        {
            foreach (var w in _weapons)
            {
                w.Magazine = w.Definition.MagazineSize;
                w.Reserve = w.Definition.StartingReserve;
            }
            DevConsole.Log("Ammo refilled.");
        }, owner: this);
        DevConsole.Command("weapon.select", "Equip a weapon by name, or 'none' to holster.", cat, args =>
        {
            string id = args.Length > 0 ? args[0] : "none";
            if (id == "none") { BeginSwitch(-1); return; }
            int i = _weapons.FindIndex(w => w.Definition.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (i < 0) DevConsole.Error($"No weapon '{id}'.");
            else BeginSwitch(i);
        }, () => WeaponIds(), owner: this);
        DevConsole.Command("weapon.status", "Print weapon, ammo, spread and state.", cat, _ =>
        {
            var c = Current;
            DevConsole.Log(c is null
                ? $"Holstered ({Phase})"
                : $"{c.Definition.DisplayName}: {c.Magazine}/{c.Definition.MagazineSize} +{c.Reserve}  spread {CurrentSpread:0.00}°  {Phase}");
        }, owner: this);

        foreach (var def in Loadout)
            DevResourceExposer.Expose(def.Id, "Weapon: " + def.DisplayName, def, owner: this);
    }

    private IReadOnlyList<string> WeaponIds()
    {
        var ids = new List<string>();
        foreach (var w in _weapons) ids.Add(w.Definition.Id);
        ids.Add("none");
        return ids;
    }
}
