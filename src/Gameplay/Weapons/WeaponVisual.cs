using System.Collections.Generic;
using Godot;

namespace Peacekeeper.Gameplay.Weapons;

/// <summary>
/// Placeholder weapon presentation until real animations arrive: builds simple gun models,
/// blocky arms, muzzle flash, and animates poses procedurally (lowered, aimed, hip-fire,
/// recoil kick, reload dip, holster/draw). Lives under the character's Visual node.
/// Purely cosmetic: shooting logic never depends on it.
/// </summary>
[GlobalClass]
public partial class WeaponVisual : Node3D
{
    private enum Pose { Hidden, Lowered, HipAim, Aimed }

    [Export] public Color ArmColor { get; set; } = new(0.1f, 0.16f, 0.36f);
    [Export(PropertyHint.Range, "1,40,0.5")] public float PoseSharpness { get; set; } = 18f;
    /// <summary>Seconds the gun stays up after a hip-fire shot.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float HipAimHold { get; set; } = 0.8f;

    public Vector3 MuzzlePosition => _muzzle?.GlobalPosition ?? GlobalPosition;

    private static readonly Vector3 RightShoulder = new(0.2f, 1.42f, -0.02f);
    private static readonly Vector3 LeftShoulder = new(-0.2f, 1.42f, -0.02f);

    private readonly Dictionary<WeaponDefinition, Node3D> _models = new();
    private WeaponDefinition? _def;
    private Node3D? _model;
    private Node3D? _muzzle;
    private Node3D? _support;
    private Node3D _flash = null!;
    private float _flashTime;
    private MeshInstance3D _armR = null!, _armL = null!;

    private bool _aiming;
    private float _hipAimTimer;
    private Vector3 _aimTarget;
    private float _kick;
    private float _reloadT = -1f, _reloadDuration;
    private float _switchT = -1f, _switchDuration;
    private WeaponDefinition? _switchTo;
    private bool _holstered = true;

    private Transform3D _current; // grip transform in this node's space

    public override void _Ready()
    {
        var armMat = new StandardMaterial3D { AlbedoColor = ArmColor, Roughness = 0.7f };
        var armMesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 1f), Material = armMat };
        _armR = new MeshInstance3D { Mesh = armMesh, Visible = false };
        _armL = new MeshInstance3D { Mesh = armMesh, Visible = false };
        AddChild(_armR);
        AddChild(_armL);

        _flash = new Node3D { Visible = false };
        _flash.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.75f, 0.4f), LightEnergy = 3f, OmniRange = 4f, ShadowEnabled = false });
        var flashMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.8f, 0.45f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        };
        _flash.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.2f, 0.2f), Material = flashMat }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(_flash);
        _current = HipTransform();
    }

    // ------------------------------------------------------------------ API (from WeaponHandler)

    public void Equip(WeaponDefinition? def, bool instant = false)
    {
        if (_model is not null)
            _model.Visible = false;
        _def = def;
        _holstered = def is null;
        if (def is null)
        {
            _model = _muzzle = _support = null;
            return;
        }
        if (!_models.TryGetValue(def, out var model))
        {
            model = BuildModel(def.Model);
            AddChild(model);
            _models[def] = model;
        }
        _model = model;
        _model.Visible = true;
        _muzzle = _model.GetNode<Node3D>("Muzzle");
        _support = _model.GetNodeOrNull<Node3D>("Support");
        if (instant)
            _current = TargetTransform();
    }

    public void BeginSwitch(WeaponDefinition? to, float duration)
    {
        _switchTo = to;
        _switchDuration = Mathf.Max(0.05f, duration);
        _switchT = 0f;
        _reloadT = -1f;
    }

    public void BeginReload(float duration)
    {
        _reloadDuration = Mathf.Max(0.05f, duration);
        _reloadT = 0f;
    }

    public void SetAiming(bool aiming, bool faceAim, Vector3 target)
    {
        _aiming = aiming;
        _aimTarget = target;
        if (faceAim && !aiming)
            _hipAimTimer = Mathf.Max(_hipAimTimer, 0.05f);
    }

    /// <summary>Hold the gun in the left hand (mirrors the whole placeholder rig), e.g. on the left camera shoulder.</summary>
    public void SetLeftHanded(bool left)
    {
        float x = left ? -1f : 1f;
        if (!Mathf.IsEqualApprox(Scale.X, x))
            Scale = new Vector3(x, 1f, 1f);
    }

    public void OnFired()
    {
        _kick = Mathf.Min(_kick + (_def?.VisualKick ?? 1f), 2.5f);
        _hipAimTimer = HipAimHold;
        _flashTime = 0.04f;
    }

    // ------------------------------------------------------------------ animation

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _hipAimTimer = Mathf.Max(0f, _hipAimTimer - dt);
        _kick *= Mathf.Exp(-16f * dt);

        // Switching: first half lowers the old gun, swap at midpoint, second half raises the new one.
        if (_switchT >= 0f)
        {
            float prev = _switchT;
            _switchT += dt / _switchDuration;
            if (prev < 0.5f && _switchT >= 0.5f)
                Equip(_switchTo);
            if (_switchT >= 1f)
                _switchT = -1f;
        }
        if (_reloadT >= 0f)
        {
            _reloadT += dt / _reloadDuration;
            if (_reloadT >= 1f) _reloadT = -1f;
        }

        Transform3D target = TargetTransform();
        float t = 1f - Mathf.Exp(-PoseSharpness * dt);
        _current = new Transform3D(
            new Basis(_current.Basis.GetRotationQuaternion().Slerp(target.Basis.GetRotationQuaternion(), t)),
            _current.Origin.Lerp(target.Origin, t));

        Transform3D shown = ApplyOverlays(_current);
        if (_model is not null)
        {
            _model.Transform = shown;
            _model.Visible = !_holstered || _switchT >= 0f;
        }
        UpdateArms();

        _flashTime -= dt;
        _flash.Visible = _flashTime > 0f && _muzzle is not null;
        if (_flash.Visible)
            _flash.GlobalPosition = _muzzle!.GlobalPosition;
    }

    private Pose CurrentPose()
    {
        if (_holstered && _switchT < 0f) return Pose.Hidden;
        if (_switchT >= 0f) return Pose.Lowered;
        if (_reloadT >= 0f) return Pose.Lowered;
        if (_aiming) return Pose.Aimed;
        if (_hipAimTimer > 0f) return Pose.HipAim;
        return Pose.Lowered;
    }

    private bool IsLong => _def?.Model == PlaceholderModel.Carbine;

    private Transform3D TargetTransform()
    {
        switch (CurrentPose())
        {
            case Pose.Hidden:
                return HipTransform();
            case Pose.Aimed:
                return PointedAt(IsLong ? new Vector3(0.2f, 1.43f, -0.2f) : new Vector3(0.16f, 1.43f, -0.48f));
            case Pose.HipAim:
                return PointedAt(IsLong ? new Vector3(0.2f, 1.25f, -0.3f) : new Vector3(0.18f, 1.28f, -0.42f));
            default:
                return IsLong
                    ? new Transform3D(Basis.FromEuler(new Vector3(Mathf.DegToRad(-35f), Mathf.DegToRad(25f), 0f)), new Vector3(0.14f, 1.12f, -0.22f))
                    : new Transform3D(Basis.FromEuler(new Vector3(Mathf.DegToRad(-55f), Mathf.DegToRad(10f), 0f)), new Vector3(0.16f, 1.05f, -0.3f));
        }
    }

    private Transform3D HipTransform() =>
        new(Basis.FromEuler(new Vector3(Mathf.DegToRad(-85f), 0f, 0f)), new Vector3(0.26f, 0.95f, 0.02f));

    /// <summary>Grip at <paramref name="localPos"/> with the barrel pointing at the aim target.</summary>
    private Transform3D PointedAt(Vector3 localPos)
    {
        Transform3D inv = GlobalTransform.AffineInverse();
        Vector3 localTarget = inv * _aimTarget;
        Vector3 dir = localTarget - localPos;
        if (dir.LengthSquared() < 0.01f || !dir.IsFinite())
            dir = Vector3.Forward;
        return new Transform3D(Basis.LookingAt(dir.Normalized(), Vector3.Up), localPos);
    }

    private Transform3D ApplyOverlays(Transform3D t)
    {
        // Switch: dip toward the hip around the midpoint.
        if (_switchT >= 0f)
        {
            float s = Mathf.Sin(Mathf.Clamp(_switchT, 0f, 1f) * Mathf.Pi);
            t = t.InterpolateWith(HipTransform(), s * 0.9f);
        }
        // Reload: tilt, roll and lower, peaking mid-reload.
        if (_reloadT >= 0f)
        {
            float s = Mathf.Sin(Mathf.Clamp(_reloadT, 0f, 1f) * Mathf.Pi);
            t.Origin += new Vector3(-0.05f, -0.16f, 0.05f) * s;
            t.Basis = t.Basis * Basis.FromEuler(new Vector3(Mathf.DegToRad(-20f) * s, 0f, Mathf.DegToRad(35f) * s));
        }
        // Recoil: kick back and muzzle up.
        if (_kick > 0.001f)
        {
            float k = _kick * (IsLong ? 0.6f : 1f);
            t.Origin += t.Basis.Z * 0.05f * k;
            t.Basis = t.Basis * new Basis(Vector3.Right, Mathf.DegToRad(9f) * k);
        }
        return t;
    }

    private void UpdateArms()
    {
        bool show = _model is not null && _model.Visible;
        _armR.Visible = _armL.Visible = show;
        if (!show)
            return;
        Vector3 grip = _model!.Position;
        Vector3 support = _support is not null ? _model.Transform * _support.Position : grip + _model.Basis.X * -0.03f;
        PlaceArm(_armR, RightShoulder, grip);
        PlaceArm(_armL, LeftShoulder, support);
    }

    private static void PlaceArm(MeshInstance3D arm, Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float len = d.Length();
        if (len < 0.01f) { arm.Visible = false; return; }
        arm.Transform = new Transform3D(Basis.LookingAt(d / len, Vector3.Up).Scaled(new Vector3(1f, 1f, len)), (from + to) * 0.5f);
    }

    // ------------------------------------------------------------------ placeholder models

    private static Node3D BuildModel(PlaceholderModel kind)
    {
        var root = new Node3D { Name = kind.ToString() };
        var metal = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Metallic = 0.6f, Roughness = 0.45f };
        var polymer = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.19f), Roughness = 0.8f };

        void Part(Vector3 size, Vector3 pos, Material mat, float pitchDeg = 0f)
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size, Material = mat },
                Position = pos,
                Rotation = new Vector3(Mathf.DegToRad(pitchDeg), 0f, 0f),
            });
        }

        Vector3 muzzle, support;
        if (kind == PlaceholderModel.Pistol)
        {
            Part(new Vector3(0.034f, 0.038f, 0.19f), new Vector3(0f, 0.045f, -0.065f), metal);   // slide
            Part(new Vector3(0.03f, 0.115f, 0.05f), new Vector3(0f, -0.02f, 0f), polymer, -15f); // grip
            Part(new Vector3(0.03f, 0.02f, 0.12f), new Vector3(0f, 0.018f, -0.06f), polymer);    // frame
            muzzle = new Vector3(0f, 0.045f, -0.17f);
            support = new Vector3(-0.03f, -0.02f, 0.0f);
        }
        else
        {
            Part(new Vector3(0.05f, 0.07f, 0.36f), new Vector3(0f, 0.03f, -0.12f), metal);      // receiver
            Part(new Vector3(0.055f, 0.06f, 0.22f), new Vector3(0f, 0.035f, -0.38f), polymer);   // handguard
            Part(new Vector3(0.022f, 0.022f, 0.16f), new Vector3(0f, 0.04f, -0.56f), metal);     // barrel
            Part(new Vector3(0.045f, 0.09f, 0.26f), new Vector3(0f, 0.0f, 0.2f), polymer);       // stock
            Part(new Vector3(0.03f, 0.13f, 0.06f), new Vector3(0f, -0.06f, -0.13f), metal, 10f); // magazine
            Part(new Vector3(0.03f, 0.09f, 0.04f), new Vector3(0f, -0.04f, 0.02f), polymer, -15f); // grip
            Part(new Vector3(0.03f, 0.045f, 0.09f), new Vector3(0f, 0.09f, -0.08f), metal);      // optic
            muzzle = new Vector3(0f, 0.04f, -0.65f);
            support = new Vector3(0f, -0.01f, -0.36f);
        }
        root.AddChild(new Node3D { Name = "Muzzle", Position = muzzle });
        root.AddChild(new Node3D { Name = "Support", Position = support });
        return root;
    }
}
