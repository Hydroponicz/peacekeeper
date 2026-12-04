using System.Collections.Generic;

namespace Peacekeeper.Core.Controls;

/// <summary>
/// Lets overlays (dev console, menus) stop gameplay from reading input without
/// knowing about each other. Gameplay controllers check <see cref="GameplayBlocked"/>.
/// </summary>
public static class InputGate
{
    private static readonly HashSet<object> Blockers = new();

    public static bool GameplayBlocked => Blockers.Count > 0;

    public static void Block(object owner) => Blockers.Add(owner);
    public static void Unblock(object owner) => Blockers.Remove(owner);
}
