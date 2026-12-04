using System.Collections.Generic;
using Godot;
using Peacekeeper.Core.DevTools;

namespace Peacekeeper.Gameplay.Combat;

/// <summary>
/// Shooting-range target. Either a static paper target (keeps bullet holes) or a popper that
/// falls backward when hit and pops back up. Can slide side to side. Head/Torso zones come
/// from the CollisionShape3D names. Registers its AimPoint for aim assist while standing.
/// </summary>
[GlobalClass]
public partial class ShootingTarget : Node3D, IHitReceiver
{
    private static readonly List<ShootingTarget> All = new();
    public static int TotalHits { get; private set; }
    public static int TotalHeadshots { get; private set; }
    public static int TotalDrops { get; private set; }

    [Export] public bool DropOnHit { get; set; } = true;
    [Export(PropertyHint.Range, "1,20,1")] public int HitsToDrop { get; set; } = 1;
    /// <summary>Seconds before a dropped target stands back up (0 = stays down until range.reset).</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float ResetDelay { get; set; } = 2.5f;
    /// <summary>Side-to-side travel in metres (0 = static).</summary>
    [Export(PropertyHint.Range, "0,10,0.1")] public float MoveAmplitude { get; set; }
    /// <summary>Seconds for one full left-right-left cycle.</summary>
    [Export(PropertyHint.Range, "0.5,20,0.1")] public float MovePeriod { get; set; } = 4f;

    private Node3D _pivot = null!;
    private Node3D _aimPoint = null!;
    private AnimatableBody3D _board = null!;
    private readonly List<StandardMaterial3D> _materials = new();
    private Vector3 _origin;
    private float _time;
    private int _hits;
    private bool _down;
    private float _downTimer;
    private float _flash;
    private float _fall; // 0 standing .. 1 flat

    public bool AcceptsDecals => !DropOnHit && MoveAmplitude <= 0f;

    public override void _Ready()
    {
        _pivot = GetNode<Node3D>("Pivot");
        _aimPoint = GetNode<Node3D>("Pivot/AimPoint");
        _board = GetNode<AnimatableBody3D>("Pivot/Board");
        _origin = Position;
        foreach (Node n in _board.GetChildren())
            if (n is MeshInstance3D m && m.GetSurfaceOverrideMaterial(0) is StandardMaterial3D mat)
            {
                var copy = (StandardMaterial3D)mat.Duplicate();
                m.SetSurfaceOverrideMaterial(0, copy);
                _materials.Add(copy);
            }
        if (All.Count == 0)
            RegisterRangeCommands();
        All.Add(this);
        AimTargets.Add(_aimPoint);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        AimTargets.Remove(_aimPoint);
        if (All.Count == 0)
            DevConsole.UnregisterOwner(typeof(ShootingTarget));
    }

    public HitResult ReceiveHit(in HitInfo hit)
    {
        if (_down)
            return new HitResult(false, false, false);
        bool head = hit.Zone == HitZone.Head;
        TotalHits++;
        if (head) TotalHeadshots++;
        _flash = 0.12f;
        _hits++;
        bool drop = DropOnHit && (_hits >= HitsToDrop || head);
        if (drop)
        {
            _down = true;
            _downTimer = ResetDelay;
            TotalDrops++;
            AimTargets.Remove(_aimPoint);
        }
        return new HitResult(true, head, drop);
    }

    public void ResetTarget()
    {
        _down = false;
        _hits = 0;
        _fall = 0f;
        AimTargets.Add(_aimPoint);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        if (MoveAmplitude > 0f)
            Position = _origin + Basis.X * Mathf.Sin(_time / MovePeriod * Mathf.Tau) * MoveAmplitude;

        if (_down && ResetDelay > 0f)
        {
            _downTimer -= dt;
            if (_downTimer <= 0f)
                ResetTarget();
        }
        _fall = Mathf.MoveToward(_fall, _down ? 1f : 0f, dt * (_down ? 7f : 3f));
        _pivot.Rotation = new Vector3(-Mathf.DegToRad(88f) * EaseOutBack(_fall), 0f, 0f);

        _flash = Mathf.Max(0f, _flash - dt);
        foreach (var m in _materials)
        {
            m.EmissionEnabled = _flash > 0f;
            m.Emission = new Color(1f, 0.9f, 0.6f);
            m.EmissionEnergyMultiplier = _flash / 0.12f * 1.5f;
        }
    }

    private static float EaseOutBack(float x)
    {
        const float c1 = 1.2f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    private static void RegisterRangeCommands()
    {
        object owner = typeof(ShootingTarget);
        DevConsole.Command("range.reset", "Stand all targets back up and clear stats.", "Range", _ =>
        {
            foreach (var t in All) t.ResetTarget();
            TotalHits = TotalHeadshots = TotalDrops = 0;
            DevConsole.Log("Targets reset.");
        }, owner: owner);
        DevConsole.Command("range.stats", "Hits, headshots and drops since the last reset.", "Range", _ =>
            DevConsole.Log($"Hits {TotalHits}   Headshots {TotalHeadshots}   Targets dropped {TotalDrops}"), owner: owner);
        DevConsole.Variable("range.moving_targets", "Moving targets move (off = freeze them).", "Range", DevVarKind.Bool,
            () => All.Exists(t => t.MoveAmplitude > 0f && t.IsPhysicsProcessing()),
            v => { foreach (var t in All) if (t.MoveAmplitude > 0f) t.SetPhysicsProcess(v.AsBool()); }, owner: owner);
    }
}
