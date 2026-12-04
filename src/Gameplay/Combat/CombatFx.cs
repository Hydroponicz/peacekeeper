using System.Collections.Generic;
using Godot;
using Peacekeeper.Core.DevTools;

namespace Peacekeeper.Gameplay.Combat;

/// <summary>
/// Pooled combat effects: bullet holes, sparks, tracers, 3D sounds, damage numbers, debug rays.
/// Everything is pre-allocated and reused round-robin, so firing never allocates nodes.
/// One per world; access via <see cref="Instance"/>.
/// </summary>
public partial class CombatFx : Node3D
{
    public static CombatFx? Instance { get; private set; }

    [Export(PropertyHint.Range, "8,512,1")] public int DecalCount { get; set; } = 96;
    [Export(PropertyHint.Range, "2,64,1")] public int SparkCount { get; set; } = 12;
    [Export(PropertyHint.Range, "2,64,1")] public int TracerCount { get; set; } = 16;
    [Export(PropertyHint.Range, "2,64,1")] public int AudioVoices { get; set; } = 16;

    public bool TracersEnabled { get; set; } = true;
    public bool DamageNumbers { get; set; }
    public bool DebugRays { get; set; }

    private readonly List<Decal> _decals = new();
    private readonly List<GpuParticles3D> _sparks = new();
    private readonly List<(MeshInstance3D mesh, float life)> _tracers = new();
    private readonly List<AudioStreamPlayer3D> _voices = new();
    private readonly List<(Label3D label, float life)> _numbers = new();
    private int _nextDecal, _nextSpark, _nextTracer, _nextVoice, _nextNumber;

    private ImmediateMesh _rayMesh = null!;
    private readonly List<(Vector3 a, Vector3 b, Color c, float life)> _rays = new();

    private AudioStreamWav _impactSound = null!;

    public override void _EnterTree() => Instance = this;

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        DevConsole.UnregisterOwner(this);
    }

    public override void _Ready()
    {
        _impactSound = ProceduralAudio.Impact(7);
        BuildDecals();
        BuildSparks();
        BuildTracers();
        for (int i = 0; i < AudioVoices; i++)
        {
            var p = new AudioStreamPlayer3D { UnitSize = 8f, MaxDistance = 250f, Bus = "Master" };
            AddChild(p);
            _voices.Add(p);
        }
        for (int i = 0; i < 16; i++)
        {
            var l = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 48, OutlineSize = 12, PixelSize = 0.004f, NoDepthTest = true, Visible = false,
            };
            AddChild(l);
            _numbers.Add((l, 0f));
        }
        _rayMesh = new ImmediateMesh();
        AddChild(new MeshInstance3D
        {
            Mesh = _rayMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true, NoDepthTest = true,
            },
        });

        const string cat = "Weapons";
        DevConsole.Variable("weapon.tracers", "Show bullet tracers.", cat, DevVarKind.Bool,
            () => TracersEnabled, v => TracersEnabled = v.AsBool(), owner: this);
        DevConsole.Variable("weapon.damage_numbers", "Floating damage numbers on hits.", cat, DevVarKind.Bool,
            () => DamageNumbers, v => DamageNumbers = v.AsBool(), owner: this);
        DevConsole.Variable("weapon.debug_rays", "Draw every shot's path (green = hit, red = miss) for 3 s.", cat, DevVarKind.Bool,
            () => DebugRays, v => DebugRays = v.AsBool(), owner: this);
        DevConsole.Command("weapon.clear_decals", "Remove all bullet holes.", cat, _ =>
        {
            foreach (var d in _decals) d.Visible = false;
        }, owner: this);
    }

    // ------------------------------------------------------------------ API

    public void BulletImpact(Vector3 point, Vector3 normal, bool decal)
    {
        if (decal)
            PlaceDecal(point, normal);
        var s = _sparks[_nextSpark];
        _nextSpark = (_nextSpark + 1) % _sparks.Count;
        s.GlobalTransform = new Transform3D(BasisFromUp(normal), point + normal * 0.01f);
        s.Restart();
        s.Emitting = true;
        PlaySound(_impactSound, point, -6f, 0.15f);
    }

    public void Tracer(Vector3 from, Vector3 to)
    {
        if (!TracersEnabled)
            return;
        float len = from.DistanceTo(to);
        if (len < 1.5f)
            return;
        var (mesh, _) = _tracers[_nextTracer];
        _tracers[_nextTracer] = (mesh, 0.045f);
        _nextTracer = (_nextTracer + 1) % _tracers.Count;
        // Start a little ahead of the muzzle so it doesn't overlap the flash.
        from = from.MoveToward(to, 0.6f);
        len = from.DistanceTo(to);
        mesh.GlobalTransform = new Transform3D(Basis.LookingAt((to - from).Normalized(), Vector3.Up).Scaled(new Vector3(1f, 1f, len)),
            (from + to) * 0.5f);
        mesh.Visible = true;
    }

    public void PlaySound(AudioStream stream, Vector3 at, float volumeDb = 0f, float pitchJitter = 0.05f)
    {
        var p = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _voices.Count;
        p.Stream = stream;
        p.GlobalPosition = at;
        p.VolumeDb = volumeDb;
        p.PitchScale = 1f + (float)GD.RandRange(-pitchJitter, pitchJitter);
        p.Play();
    }

    public void ShowDamage(Vector3 at, float amount, bool critical)
    {
        if (!DamageNumbers)
            return;
        var (label, _) = _numbers[_nextNumber];
        _numbers[_nextNumber] = (label, 0.9f);
        _nextNumber = (_nextNumber + 1) % _numbers.Count;
        label.Text = critical ? $"{amount:0} HEAD" : $"{amount:0}";
        label.Modulate = critical ? new Color(1f, 0.35f, 0.3f) : Colors.White;
        label.GlobalPosition = at + Vector3.Up * 0.15f;
        label.Visible = true;
    }

    public void DebugRay(Vector3 a, Vector3 b, bool hit)
    {
        if (DebugRays)
            _rays.Add((a, b, hit ? new Color(0.3f, 1f, 0.3f) : new Color(1f, 0.3f, 0.3f), 3f));
    }

    // ------------------------------------------------------------------ update

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        for (int i = 0; i < _tracers.Count; i++)
        {
            var (mesh, life) = _tracers[i];
            if (life <= 0f) continue;
            life -= dt;
            _tracers[i] = (mesh, life);
            if (life <= 0f) mesh.Visible = false;
        }
        for (int i = 0; i < _numbers.Count; i++)
        {
            var (label, life) = _numbers[i];
            if (life <= 0f) continue;
            life -= dt;
            _numbers[i] = (label, life);
            label.GlobalPosition += Vector3.Up * 0.8f * dt;
            label.Modulate = label.Modulate with { A = Mathf.Clamp(life / 0.4f, 0f, 1f) };
            if (life <= 0f) label.Visible = false;
        }

        _rayMesh.ClearSurfaces();
        for (int i = _rays.Count - 1; i >= 0; i--)
        {
            var r = _rays[i];
            r.life -= dt;
            if (r.life <= 0f) _rays.RemoveAt(i);
            else _rays[i] = r;
        }
        if (_rays.Count == 0)
            return;
        _rayMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        foreach (var r in _rays)
        {
            _rayMesh.SurfaceSetColor(r.c);
            _rayMesh.SurfaceAddVertex(r.a);
            _rayMesh.SurfaceSetColor(r.c);
            _rayMesh.SurfaceAddVertex(r.b);
        }
        _rayMesh.SurfaceEnd();
    }

    // ------------------------------------------------------------------ construction

    private void PlaceDecal(Vector3 point, Vector3 normal)
    {
        var d = _decals[_nextDecal];
        _nextDecal = (_nextDecal + 1) % _decals.Count;
        Basis b = BasisFromUp(normal).Rotated(normal, (float)GD.RandRange(0, Mathf.Tau));
        d.GlobalTransform = new Transform3D(b, point);
        d.Visible = true;
    }

    private static Basis BasisFromUp(Vector3 up)
    {
        up = up.Normalized();
        Vector3 helper = Mathf.Abs(up.Dot(Vector3.Forward)) > 0.95f ? Vector3.Right : Vector3.Forward;
        Vector3 x = helper.Cross(up).Normalized();
        Vector3 z = x.Cross(up).Normalized();
        return new Basis(x, up, z);
    }

    private void BuildDecals()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.03f, 0.03f, 0.03f, 1f));
        gradient.SetColor(1, new Color(0f, 0f, 0f, 0f));
        gradient.AddPoint(0.35f, new Color(0.06f, 0.05f, 0.05f, 0.95f));
        gradient.AddPoint(0.6f, new Color(0.15f, 0.14f, 0.13f, 0.35f));
        var tex = new GradientTexture2D
        {
            Gradient = gradient, Width = 64, Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f),
        };
        for (int i = 0; i < DecalCount; i++)
        {
            var d = new Decal { TextureAlbedo = tex, Size = new Vector3(0.09f, 0.08f, 0.09f), Visible = false, CullMask = 1 };
            AddChild(d);
            _decals.Add(d);
        }
    }

    private void BuildSparks()
    {
        var mat = new ParticleProcessMaterial
        {
            Direction = Vector3.Up, Spread = 40f,
            InitialVelocityMin = 2.5f, InitialVelocityMax = 6f,
            Gravity = new Vector3(0, -12f, 0),
            ScaleMin = 0.5f, ScaleMax = 1.2f,
        };
        var drawMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.8f, 0.4f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
        };
        var quad = new QuadMesh { Size = new Vector2(0.025f, 0.025f), Material = drawMat };
        for (int i = 0; i < SparkCount; i++)
        {
            var p = new GpuParticles3D
            {
                Amount = 10, Lifetime = 0.35f, OneShot = true, Explosiveness = 0.95f, Emitting = false,
                ProcessMaterial = mat, DrawPass1 = quad, LocalCoords = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityAabb = new Aabb(new Vector3(-2, -2, -2), new Vector3(4, 4, 4)),
            };
            AddChild(p);
            _sparks.Add(p);
        }
    }

    private void BuildTracers()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.85f, 0.5f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        var mesh = new BoxMesh { Size = new Vector3(0.012f, 0.012f, 1f), Material = mat };
        for (int i = 0; i < TracerCount; i++)
        {
            var m = new MeshInstance3D { Mesh = mesh, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(m);
            _tracers.Add((m, 0f));
        }
    }
}
