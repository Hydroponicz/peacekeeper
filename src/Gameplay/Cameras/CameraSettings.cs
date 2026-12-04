using Godot;

namespace Peacekeeper.Gameplay.Cameras;

/// <summary>Tunable third-person camera values (edit the .tres in the Inspector).</summary>
[GlobalClass]
public partial class CameraSettings : Resource
{
    [ExportGroup("Framing")]
    [Export(PropertyHint.Range, "1,8,0.05")] public float Distance { get; set; } = 3.2f;
    [Export(PropertyHint.Range, "1,8,0.05")] public float SprintDistance { get; set; } = 3.6f;
    /// <summary>Height of the orbit pivot above the character's feet.</summary>
    [Export(PropertyHint.Range, "0.5,2.5,0.01")] public float PivotHeight { get; set; } = 1.55f;
    /// <summary>Sideways offset; positive = over the right shoulder.</summary>
    [Export(PropertyHint.Range, "-1,1,0.01")] public float ShoulderOffset { get; set; } = 0.35f;
    [Export(PropertyHint.Range, "40,100,0.5")] public float Fov { get; set; } = 70f;
    [Export(PropertyHint.Range, "40,110,0.5")] public float SprintFov { get; set; } = 74f;

    [ExportGroup("Aiming (L2)")]
    [Export(PropertyHint.Range, "0.5,5,0.05")] public float AimDistance { get; set; } = 1.7f;
    [Export(PropertyHint.Range, "-1,1.5,0.01")] public float AimShoulderOffset { get; set; } = 0.65f;
    [Export(PropertyHint.Range, "0.5,2.5,0.01")] public float AimPivotHeight { get; set; } = 1.6f;
    [Export(PropertyHint.Range, "20,100,0.5")] public float AimFov { get; set; } = 52f;
    /// <summary>Look speed multiplier while aiming (precision).</summary>
    [Export(PropertyHint.Range, "0.1,1.5,0.01")] public float AimLookSpeedScale { get; set; } = 0.55f;
    /// <summary>How fast the camera blends into/out of aim framing.</summary>
    [Export(PropertyHint.Range, "1,40,0.5")] public float AimBlendSharpness { get; set; } = 14f;

    [ExportGroup("Cover")]
    /// <summary>In cover, move the camera to the shoulder on the side the character faces / leans.</summary>
    [Export] public bool CoverShoulderSwap { get; set; } = true;
    [Export(PropertyHint.Range, "1,30,0.5")] public float ShoulderSwapSharpness { get; set; } = 7f;
    /// <summary>How far the camera drops when the character crouches behind low cover.</summary>
    [Export(PropertyHint.Range, "0,1.2,0.01")] public float CrouchPivotDrop { get; set; } = 0.5f;

    [ExportGroup("Recoil & shake")]
    /// <summary>Multiplier on weapon recoil applied to the view.</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float RecoilScale { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float ShakeScale { get; set; } = 1f;

    [ExportGroup("Smoothing")]
    /// <summary>How tightly the camera follows the character (higher = snappier).</summary>
    [Export(PropertyHint.Range, "1,60,0.5")] public float FollowSharpness { get; set; } = 16f;
    /// <summary>How fast distance/FOV blend when changing gait.</summary>
    [Export(PropertyHint.Range, "0.5,20,0.1")] public float ZoomSharpness { get; set; } = 3.5f;

    [ExportGroup("Gamepad look")]
    [Export(PropertyHint.Range, "30,600,5")] public float StickYawSpeed { get; set; } = 220f;
    [Export(PropertyHint.Range, "30,600,5")] public float StickPitchSpeed { get; set; } = 140f;
    /// <summary>Response curve exponent. 1 = linear, higher = more precision near centre.</summary>
    [Export(PropertyHint.Range, "1,3,0.05")] public float StickCurve { get; set; } = 1.8f;
    [Export(PropertyHint.Range, "0,0.5,0.01")] public float StickDeadzone { get; set; } = 0.12f;

    [ExportGroup("Mouse look")]
    /// <summary>Degrees per pixel.</summary>
    [Export(PropertyHint.Range, "0.01,1,0.005")] public float MouseSensitivity { get; set; } = 0.12f;

    [ExportGroup("Limits & options")]
    [Export(PropertyHint.Range, "-89,0,1")] public float PitchMin { get; set; } = -70f;
    [Export(PropertyHint.Range, "0,89,1")] public float PitchMax { get; set; } = 55f;
    [Export] public bool InvertX { get; set; }
    [Export] public bool InvertY { get; set; }
    /// <summary>Radius of the collision probe that keeps the camera out of walls.</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.01")] public float CollisionRadius { get; set; } = 0.2f;
    /// <summary>How quickly the camera eases back out after a wall stops blocking it.</summary>
    [Export(PropertyHint.Range, "0.5,30,0.5")] public float CollisionReturnSharpness { get; set; } = 6f;
}
