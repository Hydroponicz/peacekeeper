using Godot;

namespace Peacekeeper.Gameplay.Cover;

/// <summary>Tunables for the hybrid cover system. Exposed in the dev console as cover.*</summary>
[GlobalClass]
public partial class CoverSettings : Resource
{
    [ExportGroup("Entering")]
    /// <summary>How far away a wall can be to snap into it (metres, from the body's edge).</summary>
    [Export(PropertyHint.Range, "0.5,6,0.1")] public float EnterDistance { get; set; } = 2.5f;
    /// <summary>Half-angle of the search fan around the stick (or camera) direction.</summary>
    [Export(PropertyHint.Range, "0,90,1")] public float EnterFanDegrees { get; set; } = 35f;
    /// <summary>Speed of the slide into cover.</summary>
    [Export(PropertyHint.Range, "1,15,0.1")] public float EnterSpeed { get; set; } = 6.5f;

    [ExportGroup("In cover")]
    /// <summary>Speed when moving along the wall at full stick.</summary>
    [Export(PropertyHint.Range, "0.5,6,0.1")] public float MoveSpeed { get; set; } = 2.2f;
    /// <summary>Gap between the body and the wall.</summary>
    [Export(PropertyHint.Range, "0,0.3,0.01")] public float WallGap { get; set; } = 0.05f;
    /// <summary>How long the stick must point away from the wall to leave cover.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float ExitHoldTime { get; set; } = 0.15f;
    /// <summary>How directly the stick must point away from the wall to leave (1 = straight away).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float ExitDirectness { get; set; } = 0.6f;

    [ExportGroup("Heights")]
    /// <summary>A wall must reach at least this high to count as cover.</summary>
    [Export(PropertyHint.Range, "0.3,1.5,0.05")] public float MinCoverHeight { get; set; } = 0.75f;
    /// <summary>Walls reaching this high (about head height) are high cover: stand, lean out at edges.
    /// Lower walls, car bodies etc. are low cover: crouch, pop up over them.</summary>
    [Export(PropertyHint.Range, "0.8,2,0.05")] public float HighCoverHeight { get; set; } = 1.6f;
    /// <summary>Crouched body height as a fraction of standing.</summary>
    [Export(PropertyHint.Range, "0.4,1,0.01")] public float CrouchScale { get; set; } = 0.6f;
    [Export(PropertyHint.Range, "1,40,0.5")] public float CrouchSharpness { get; set; } = 14f;

    [ExportGroup("Edges and exposing")]
    /// <summary>The body stops this far (centre) from the end of the wall.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float EdgeStopMargin { get; set; } = 0.15f;
    /// <summary>Within this distance of an edge, aiming leans out around it.</summary>
    [Export(PropertyHint.Range, "0.1,1.5,0.05")] public float LeanEdgeZone { get; set; } = 0.5f;
    /// <summary>How far the body steps out when leaning around an edge.</summary>
    [Export(PropertyHint.Range, "0.2,1.5,0.05")] public float LeanDistance { get; set; } = 0.6f;
    /// <summary>Speed of leaning out/back.</summary>
    [Export(PropertyHint.Range, "1,15,0.1")] public float LeanSpeed { get; set; } = 6f;
    /// <summary>Time to pop up over low cover / duck back down.</summary>
    [Export(PropertyHint.Range, "0.02,0.6,0.01")] public float PopTime { get; set; } = 0.12f;
    /// <summary>Firing without aiming (hip fire) from cover stays exposed this long after the last shot.</summary>
    [Export(PropertyHint.Range, "0,1.5,0.05")] public float HipFireExposeTime { get; set; } = 0.3f;
    /// <summary>The gun can fire once this exposed (0..1); stops shooting into your own cover.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float FireReadyExposure { get; set; } = 0.8f;
}
