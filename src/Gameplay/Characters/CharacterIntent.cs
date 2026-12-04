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

    // ---- Combat -----------------------------------------------------------------

    /// <summary>Deliberate aiming (L2): tighter accuracy, slower movement, body faces <see cref="AimYaw"/>.</summary>
    public bool Aim;

    /// <summary>Face <see cref="AimYaw"/> instead of the movement direction (aiming or hip-firing).</summary>
    public bool FaceAim;

    /// <summary>World-space yaw (radians) to face while <see cref="FaceAim"/>.</summary>
    public float AimYaw;

    /// <summary>World-space point the character is trying to hit.</summary>
    public Vector3 AimTarget;

    /// <summary>Trigger held this tick (automatic fire).</summary>
    public bool FireHeld;

    /// <summary>Trigger pulled since the last tick (semi-automatic fire).</summary>
    public bool FirePressed;

    public bool Reload;

    /// <summary>-1 previous weapon, +1 next, 0 none.</summary>
    public int CycleWeapon;

    /// <summary>Weapon slot to equip directly, or -1.</summary>
    public int SelectSlot;

    public bool Holster;

    // ---- Cover ------------------------------------------------------------------

    /// <summary>Cover button pressed since the last tick (enter / leave cover).</summary>
    public bool CoverPressed;

    /// <summary>Flat world direction the view is looking (finds cover when the stick is idle).</summary>
    public Vector3 ViewForward;
}
