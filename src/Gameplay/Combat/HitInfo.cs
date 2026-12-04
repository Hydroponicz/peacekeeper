using Godot;

namespace Peacekeeper.Gameplay.Combat;

public enum HitZone
{
    Generic,
    Head,
    Torso,
    Limb,
}

/// <summary>Everything a hit receiver needs to react to a bullet (or later: melee, explosion).</summary>
public readonly struct HitInfo
{
    public HitInfo(Vector3 point, Vector3 normal, Vector3 direction, float damage, float impulse,
        HitZone zone, Node? instigator, GodotObject? collider, int shapeIndex)
    {
        Point = point;
        Normal = normal;
        Direction = direction;
        Damage = damage;
        Impulse = impulse;
        Zone = zone;
        Instigator = instigator;
        Collider = collider;
        ShapeIndex = shapeIndex;
    }

    public Vector3 Point { get; }
    public Vector3 Normal { get; }
    /// <summary>Normalised travel direction of the shot.</summary>
    public Vector3 Direction { get; }
    public float Damage { get; }
    /// <summary>Physics push in N·s, applied along <see cref="Direction"/>.</summary>
    public float Impulse { get; }
    public HitZone Zone { get; }
    /// <summary>Who fired (for scoring, reputation, AI awareness later).</summary>
    public Node? Instigator { get; }
    public GodotObject? Collider { get; }
    public int ShapeIndex { get; }
}

/// <summary>Result a receiver reports back (drives hit markers and damage numbers).</summary>
public readonly record struct HitResult(bool Counted, bool Critical, bool Eliminated);

/// <summary>Anything that reacts to being shot. Put it on the collider or one of its parents.</summary>
public interface IHitReceiver
{
    HitResult ReceiveHit(in HitInfo hit);

    /// <summary>Whether bullet-hole decals may be placed on this (false for moving/breakable things).</summary>
    bool AcceptsDecals { get; }
}

public static class HitReceivers
{
    /// <summary>Find a receiver on the collider or up to three parents.</summary>
    public static IHitReceiver? Find(GodotObject? collider)
    {
        Node? node = collider as Node;
        for (int i = 0; i < 4 && node is not null; i++)
        {
            if (node is IHitReceiver r)
                return r;
            node = node.GetParent();
        }
        return null;
    }

    /// <summary>Hit zone from the name of the CollisionShape3D that was hit ("Head", "Torso", ...).</summary>
    public static HitZone ZoneFromShape(GodotObject? collider, int shapeIndex)
    {
        if (collider is not CollisionObject3D body || shapeIndex < 0)
            return HitZone.Generic;
        uint owner = body.ShapeFindOwner(shapeIndex);
        if (body.ShapeOwnerGetOwner(owner) is not Node shapeNode)
            return HitZone.Generic;
        string name = shapeNode.Name.ToString().ToLowerInvariant();
        if (name.Contains("head")) return HitZone.Head;
        if (name.Contains("torso") || name.Contains("chest")) return HitZone.Torso;
        if (name.Contains("arm") || name.Contains("leg")) return HitZone.Limb;
        return HitZone.Generic;
    }
}
