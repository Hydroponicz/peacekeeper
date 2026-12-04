using Godot;

namespace Peacekeeper.Core.Controls;

/// <summary>
/// Single source of truth for input action names. Bindings live in project.godot
/// (Project Settings → Input Map) so they can be edited in the editor and rebound later.
/// Cached StringNames avoid per-frame string allocations.
/// </summary>
public static class InputActions
{
    // On foot
    public static readonly StringName MoveForward = "move_forward";
    public static readonly StringName MoveBack = "move_back";
    public static readonly StringName MoveLeft = "move_left";
    public static readonly StringName MoveRight = "move_right";
    public static readonly StringName Sprint = "sprint";
    public static readonly StringName Walk = "walk";

    // Camera (gamepad stick; mouse is handled as motion events)
    public static readonly StringName LookUp = "look_up";
    public static readonly StringName LookDown = "look_down";
    public static readonly StringName LookLeft = "look_left";
    public static readonly StringName LookRight = "look_right";

    // System
    public static readonly StringName Pause = "pause";
    public static readonly StringName DebugToggle = "debug_toggle";
}
