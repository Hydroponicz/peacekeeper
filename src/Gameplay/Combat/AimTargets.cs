using System.Collections.Generic;
using Godot;

namespace Peacekeeper.Gameplay.Combat;

/// <summary>
/// Things aim assist may help you hit. A plain list (no group queries per frame).
/// Targets add themselves while "alive" and remove themselves when down or freed.
/// </summary>
public static class AimTargets
{
    private static readonly List<Node3D> Points = new();

    public static IReadOnlyList<Node3D> All => Points;

    public static void Add(Node3D aimPoint)
    {
        if (!Points.Contains(aimPoint))
            Points.Add(aimPoint);
    }

    public static void Remove(Node3D aimPoint) => Points.Remove(aimPoint);
}
