using Godot;

namespace Peacekeeper.Gameplay.Characters;

/// <summary>
/// Tunable on-foot movement values. Saved as a .tres so the producer can tweak feel
/// in the Inspector while the game is running, without touching code.
/// </summary>
[GlobalClass]
public partial class MovementSettings : Resource
{
    [ExportGroup("Speeds (m/s)")]
    [Export(PropertyHint.Range, "0.5,4,0.05")] public float WalkSpeed { get; set; } = 1.7f;
    [Export(PropertyHint.Range, "2,8,0.05")] public float RunSpeed { get; set; } = 4.6f;
    [Export(PropertyHint.Range, "4,12,0.05")] public float SprintSpeed { get; set; } = 7.2f;

    [ExportGroup("Analog stick")]
    /// <summary>Stick tilt below this walks, above it runs (scales smoothly in between).</summary>
    [Export(PropertyHint.Range, "0.1,0.95,0.01")] public float WalkStickThreshold { get; set; } = 0.55f;
    /// <summary>Stick tilt under this cancels a toggled sprint.</summary>
    [Export(PropertyHint.Range, "0,0.9,0.01")] public float SprintCancelThreshold { get; set; } = 0.3f;

    [ExportGroup("Acceleration (m/s²)")]
    [Export(PropertyHint.Range, "1,60,0.5")] public float Acceleration { get; set; } = 14f;
    [Export(PropertyHint.Range, "1,60,0.5")] public float SprintAcceleration { get; set; } = 8f;
    [Export(PropertyHint.Range, "1,60,0.5")] public float Deceleration { get; set; } = 18f;
    /// <summary>0 = no steering in the air, 1 = full ground control.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float AirControl { get; set; } = 0.15f;

    [ExportGroup("Turning (degrees/s)")]
    [Export(PropertyHint.Range, "60,1440,10")] public float TurnSpeed { get; set; } = 720f;
    [Export(PropertyHint.Range, "60,1440,10")] public float SprintTurnSpeed { get; set; } = 360f;

    [ExportGroup("Physics")]
    [Export(PropertyHint.Range, "0.1,4,0.05")] public float GravityScale { get; set; } = 1.0f;
    [Export(PropertyHint.Range, "10,80,1")] public float MaxSlopeDegrees { get; set; } = 46f;
    [Export(PropertyHint.Range, "0,1,0.01")] public float FloorSnapLength { get; set; } = 0.35f;
    /// <summary>Tallest ledge (curb, stair) the character walks up without jumping. 0 disables.</summary>
    [Export(PropertyHint.Range, "0,0.6,0.01")] public float MaxStepHeight { get; set; } = 0.35f;
}
