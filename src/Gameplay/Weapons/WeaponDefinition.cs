using Godot;

namespace Peacekeeper.Gameplay.Weapons;

public enum FireMode
{
    SemiAuto,
    FullAuto,
}

public enum PlaceholderModel
{
    Pistol,
    Carbine,
}

/// <summary>
/// Everything that makes a gun feel like itself. One .tres per weapon; all numbers are
/// tunable live from the dev console ("pistol.*", "carbine.*").
/// </summary>
[GlobalClass]
public partial class WeaponDefinition : Resource
{
    [Export] public string Id { get; set; } = "weapon";
    [Export] public string DisplayName { get; set; } = "Weapon";
    [Export] public PlaceholderModel Model { get; set; } = PlaceholderModel.Pistol;

    [ExportGroup("Firing")]
    [Export] public FireMode Mode { get; set; } = FireMode.SemiAuto;
    [Export(PropertyHint.Range, "30,1500,5")] public float RoundsPerMinute { get; set; } = 400f;
    [Export(PropertyHint.Range, "1,200,1")] public int MagazineSize { get; set; } = 15;
    [Export(PropertyHint.Range, "0,1000,1")] public int StartingReserve { get; set; } = 60;
    [Export(PropertyHint.Range, "0.2,5,0.05")] public float ReloadTime { get; set; } = 1.4f;
    [Export(PropertyHint.Range, "0.05,2,0.05")] public float EquipTime { get; set; } = 0.35f;

    [ExportGroup("Damage")]
    [Export(PropertyHint.Range, "1,200,1")] public float Damage { get; set; } = 25f;
    [Export(PropertyHint.Range, "1,5,0.1")] public float HeadshotMultiplier { get; set; } = 2.5f;
    [Export(PropertyHint.Range, "5,1000,5")] public float Range { get; set; } = 150f;
    /// <summary>Push given to physics objects (N·s).</summary>
    [Export(PropertyHint.Range, "0,50,0.5")] public float Impulse { get; set; } = 4f;

    [ExportGroup("Accuracy (degrees)")]
    [Export(PropertyHint.Range, "0,15,0.05")] public float HipSpread { get; set; } = 3.5f;
    [Export(PropertyHint.Range, "0,10,0.05")] public float AimSpread { get; set; } = 0.4f;
    /// <summary>Extra spread at full run speed.</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float MovingSpread { get; set; } = 1.2f;
    /// <summary>Spread added per shot (sustained fire gets less accurate).</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float BloomPerShot { get; set; } = 0.6f;
    [Export(PropertyHint.Range, "0,20,0.1")] public float MaxBloom { get; set; } = 3f;
    /// <summary>Degrees of bloom recovered per second when not firing.</summary>
    [Export(PropertyHint.Range, "0,60,0.5")] public float BloomRecovery { get; set; } = 8f;

    [ExportGroup("Recoil (degrees)")]
    [Export(PropertyHint.Range, "0,10,0.05")] public float RecoilPitch { get; set; } = 1.6f;
    [Export(PropertyHint.Range, "0,5,0.05")] public float RecoilPitchRandom { get; set; } = 0.4f;
    [Export(PropertyHint.Range, "0,5,0.05")] public float RecoilYawRandom { get; set; } = 0.5f;
    /// <summary>Share of the kick that stays (the rest springs back on its own).</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float RecoilPermanent { get; set; } = 0.25f;
    [Export(PropertyHint.Range, "1,40,0.5")] public float RecoilRecovery { get; set; } = 10f;
    [Export(PropertyHint.Range, "0,1,0.01")] public float ShakePerShot { get; set; } = 0.25f;
    /// <summary>How hard the model kicks back in the hands (visual only).</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float VisualKick { get; set; } = 1f;

    [ExportGroup("Controller feedback")]
    [Export(PropertyHint.Range, "0,1,0.05")] public float RumbleWeak { get; set; } = 0.5f;
    [Export(PropertyHint.Range, "0,1,0.05")] public float RumbleStrong { get; set; } = 0.35f;
    [Export(PropertyHint.Range, "0.01,0.5,0.01")] public float RumbleDuration { get; set; } = 0.09f;

    [ExportGroup("Audio")]
    /// <summary>Leave empty to use the generated placeholder sound.</summary>
    [Export] public AudioStream? FireSound { get; set; }
    [Export(PropertyHint.Range, "-30,12,0.5")] public float FireVolumeDb { get; set; } = 0f;
    [Export] public int SoundSeed { get; set; } = 1;
    [Export(PropertyHint.Range, "0.01,0.3,0.005")] public float SoundDecay { get; set; } = 0.045f;
    [Export(PropertyHint.Range, "30,300,1")] public float SoundThumpHz { get; set; } = 110f;
    [Export(PropertyHint.Range, "0,1,0.05")] public float SoundBrightness { get; set; } = 0.6f;

    public float SecondsPerShot => 60f / Mathf.Max(1f, RoundsPerMinute);
}
