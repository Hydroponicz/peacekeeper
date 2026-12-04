using System.Collections.Generic;
using Godot;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Combat;

namespace Peacekeeper.Gameplay.Props;

/// <summary>
/// A physics object that can be shot around and reset to where it started.
/// Breakable props (bottles) shatter into shards when hit.
/// </summary>
[GlobalClass]
public partial class PhysicsProp : RigidBody3D, IHitReceiver
{
    private static readonly List<PhysicsProp> All = new();

    [Export] public bool Breakable { get; set; }
    /// <summary>Fastest a single shot can launch this prop (m/s). Keeps light things from rocketing away.</summary>
    [Export(PropertyHint.Range, "0.5,40,0.5")] public float MaxShotSpeed { get; set; } = 7f;
    [Export(PropertyHint.Range, "2,24,1")] public int ShardCount { get; set; } = 8;
    [Export] public Color ShardColor { get; set; } = new(0.3f, 0.55f, 0.35f, 0.8f);

    private Transform3D _start;
    private bool _broken;
    private uint _layer, _mask;
    private readonly List<Node3D> _shards = new();

    public bool AcceptsDecals => false;

    public override void _Ready()
    {
        _start = GlobalTransform;
        _layer = CollisionLayer;
        _mask = CollisionMask;
        if (All.Count == 0)
        {
            object owner = typeof(PhysicsProp);
            DevConsole.Command("props.reset", "Put every prop back where it started (and un-break bottles).", "Range", _ =>
            {
                foreach (var p in All) p.ResetProp();
                DevConsole.Log("Props reset.");
            }, owner: owner);
            DevConsole.Command("props.wake", "Nudge all props (check physics is alive).", "Range", _ =>
            {
                foreach (var p in All) p.ApplyCentralImpulse(Vector3.Up * p.Mass * 2f);
            }, owner: owner);
        }
        All.Add(this);
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        if (All.Count == 0)
            DevConsole.UnregisterOwner(typeof(PhysicsProp));
    }

    public HitResult ReceiveHit(in HitInfo hit)
    {
        if (_broken)
            return new HitResult(false, false, false);
        if (Breakable)
        {
            Shatter(hit);
            return new HitResult(true, false, true);
        }
        float impulse = Mathf.Min(hit.Impulse, Mass * MaxShotSpeed);
        ApplyImpulse(hit.Direction * impulse, hit.Point - GlobalPosition);
        return new HitResult(false, false, false); // props don't count as "hits" on the HUD
    }

    public void ResetProp()
    {
        foreach (var s in _shards) s.QueueFree();
        _shards.Clear();
        _broken = false;
        Visible = true;
        CollisionLayer = _layer;
        CollisionMask = _mask;
        Freeze = false;
        GlobalTransform = _start;
        LinearVelocity = AngularVelocity = Vector3.Zero;
        Sleeping = true;
    }

    private void Shatter(in HitInfo hit)
    {
        _broken = true;
        Visible = false;
        CollisionLayer = CollisionMask = 0;
        Freeze = true;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = ShardColor, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.1f, Metallic = 0.2f,
        };
        var parent = GetParent<Node3D>();
        for (int i = 0; i < ShardCount; i++)
        {
            var shard = new RigidBody3D
            {
                Mass = 0.02f, CollisionLayer = 0, CollisionMask = 1,
            };
            var size = new Vector3((float)GD.RandRange(0.015, 0.04), (float)GD.RandRange(0.02, 0.06), 0.006f);
            shard.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            shard.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = mat } });
            parent.AddChild(shard);
            shard.GlobalPosition = GlobalPosition + new Vector3((float)GD.RandRange(-0.03, 0.03), (float)GD.RandRange(0.02, 0.22), (float)GD.RandRange(-0.03, 0.03));
            Vector3 burst = hit.Direction * (float)GD.RandRange(1.0, 3.0)
                            + new Vector3((float)GD.RandRange(-1.5, 1.5), (float)GD.RandRange(0.5, 2.5), (float)GD.RandRange(-1.5, 1.5));
            shard.LinearVelocity = burst;
            shard.AngularVelocity = new Vector3((float)GD.RandRange(-20, 20), (float)GD.RandRange(-20, 20), (float)GD.RandRange(-20, 20));
            _shards.Add(shard);
        }
        // Shards clean themselves up after a while.
        GetTree().CreateTimer(6.0).Timeout += () =>
        {
            foreach (var s in _shards) if (IsInstanceValid(s)) s.QueueFree();
            _shards.Clear();
        };
    }
}
