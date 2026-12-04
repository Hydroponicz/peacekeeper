using Godot;

namespace Peacekeeper.Gameplay.Characters;

/// <summary>
/// What a character wants to do this tick. Produced by a controller (player input today;
/// AI officers, suspects or a co-op partner later) and consumed by <see cref="CharacterMotor"/>.
/// Keeping "who decides" separate from "how the body moves" lets any brain drive any body.
/// </summary>
public struct CharacterIntent
{
    /// <summary>World-space desired direction on the XZ plane. Length 0..1 = how hard to move.</summary>
    public Vector3 Move;

    /// <summary>Player/AI wants to sprint.</summary>
    public bool Sprint;

    /// <summary>Force a walking pace (keyboard has no analog stick).</summary>
    public bool Walk;
}
