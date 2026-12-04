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
    [Export(PropertyHint.Range, "2,8,0.05")] public float RunSpeed { get; set; } = 4.0f;
    [Export(PropertyHint.Range, "4,12,0.05")] public float SprintSpeed { get; set; } = 7.2f;

    [ExportGroup("Analog stick")]
    /// <summary>Stick tilt below this walks, above it runs (scales smoothly in between).</summary>
    [Export(PropertyHint.Range, "0.1,0.95,0.01")] public float WalkStickThreshold { get; set; } = 0.55f;
    /// <summary>Stick tilt under this cancels a toggled sprint.</summary>
    [Export(PropertyHint.Range, "0,0.9,0.01")] public float SprintCancelThreshold { get; set; } = 0.3f;

    [ExportGroup("Acceleration (m/s²)")]
    [Export(PropertyHint.Range, "1,100,0.5")] public float Acceleration { get; set; } = 35f;
    [Export(PropertyHint.Range, "1,100,0.5")] public float SprintAcceleration { get; set; } = 20f;
    [Export(PropertyHint.Range, "1,100,0.5")] public float Deceleration { get; set; } = 40f;
    /// <summary>0 = no steering in the air, 1 = full ground control.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float AirControl { get; set; } = 0.15f;

    [ExportGroup("Turning (degrees/s)")]
    /// <summary>How fast the movement direction follows the stick (higher = snappier, lower = more momentum).</summary>
    [Export(PropertyHint.Range, "90,3600,10")] public float DirectionChangeSpeed { get; set; } = 1440f;
    /// <summary>Stick changes sharper than this (degrees) brake and re-launch instead of curving.</summary>
    [Export(PropertyHint.Range, "60,180,1")] public float PivotAngle { get; set; } = 135f;
    /// <summary>How fast the body visually rotates to face the movement direction.</summary>
    [Export(PropertyHint.Range, "60,1440,10")] public float TurnSpeed { get; set; } = 1080f;
    [Export(PropertyHint.Range, "60,1440,10")] public float SprintTurnSpeed { get; set; } = 540f;

    [ExportGroup("Aiming")]
    /// <summary>Top speed while aiming down sights (L2).</summary>
    [Export(PropertyHint.Range, "0.5,5,0.05")] public float AimMoveSpeed { get; set; } = 2.4f;
    /// <summary>How fast the body turns to face the aim direction.</summary>
    [Export(PropertyHint.Range, "180,3600,10")] public float AimTurnSpeed { get; set; } = 1800f;

    [ExportGroup("Physics")]
    [Export(PropertyHint.Range, "0.1,4,0.05")] public float GravityScale { get; set; } = 2.0f;
    [Export(PropertyHint.Range, "10,80,1")] public float MaxSlopeDegrees { get; set; } = 46f;
    [Export(PropertyHint.Range, "0,1,0.01")] public float FloorSnapLength { get; set; } = 0.35f;
    /// <summary>Tallest ledge (curb, stair) the character walks up without jumping. 0 disables.</summary>
    [Export(PropertyHint.Range, "0,0.6,0.01")] public float MaxStepHeight { get; set; } = 0.35f;
    /// <summary>Seconds for the model/camera to glide up after a step (0 = instant pop).</summary>
    [Export(PropertyHint.Range, "0,0.4,0.01")] public float StepSmoothingTime { get; set; } = 0.1f;
}
