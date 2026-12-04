using Godot;

namespace Peacekeeper.Gameplay.Combat;

/// <summary>Controller aim assist tuning. Never applies to mouse input.</summary>
[GlobalClass]
public partial class AimAssistSettings : Resource
{
    [Export] public bool Enabled { get; set; } = true;
    [Export(PropertyHint.Range, "1,150,1")] public float MaxRange { get; set; } = 60f;

    [ExportGroup("Slowdown (look speed drops over targets)")]
    [Export] public bool SlowdownEnabled { get; set; } = true;
    /// <summary>0 = none, 1 = look stops completely on target.</summary>
    [Export(PropertyHint.Range, "0,0.9,0.01")] public float SlowdownStrength { get; set; } = 0.4f;
    /// <summary>Radius around a target's aim point, in metres (feels consistent at any distance).</summary>
    [Export(PropertyHint.Range, "0.1,2,0.05")] public float SlowdownRadius { get; set; } = 0.6f;
    [Export] public bool SlowdownWhenHipFiring { get; set; } = false;

    [ExportGroup("Snap (on starting to aim)")]
    [Export] public bool SnapEnabled { get; set; } = true;
    /// <summary>Only targets within this many degrees of the crosshair get snapped to.</summary>
    [Export(PropertyHint.Range, "0,20,0.5")] public float SnapAngle { get; set; } = 6f;
    /// <summary>Seconds the snap takes (eased).</summary>
    [Export(PropertyHint.Range, "0.02,0.5,0.01")] public float SnapTime { get; set; } = 0.12f;
    /// <summary>How much of the way to the target the snap goes (1 = dead centre).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float SnapStrength { get; set; } = 0.85f;
}
