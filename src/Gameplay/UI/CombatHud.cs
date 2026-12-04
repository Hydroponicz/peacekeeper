using Godot;
using Peacekeeper.Gameplay.Cameras;
using Peacekeeper.Gameplay.Combat;
using Peacekeeper.Gameplay.Weapons;

namespace Peacekeeper.Gameplay.UI;

/// <summary>
/// Placeholder combat HUD: reticle whose gap shows the real spread cone, hit markers
/// (red = headshot), ammo and reload progress.
/// </summary>
public partial class CombatHud : CanvasLayer
{
    [Export] public WeaponHandler? Weapons { get; set; }
    [Export] public CameraRig? Rig { get; set; }

    private Control _canvas = null!;
    private Label _ammo = null!;
    private float _hitTimer;
    private Color _hitColor = Colors.White;
    private float _hitSize = 1f;

    public override void _Ready()
    {
        _canvas = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        _canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _canvas.Draw += DrawHud;
        AddChild(_canvas);

        _ammo = new Label { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        _ammo.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _ammo.OffsetLeft = -360; _ammo.OffsetTop = -110; _ammo.OffsetRight = -32; _ammo.OffsetBottom = -28;
        _ammo.AddThemeFontSizeOverride("font_size", 26);
        _ammo.AddThemeConstantOverride("outline_size", 6);
        _ammo.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        AddChild(_ammo);

        if (Weapons is not null)
            Weapons.HitConfirmed += OnHit;
    }

    public override void _ExitTree()
    {
        if (Weapons is not null)
            Weapons.HitConfirmed -= OnHit;
    }

    private void OnHit(HitResult result, HitZone zone)
    {
        _hitTimer = 0.16f;
        _hitColor = result.Critical ? new Color(1f, 0.3f, 0.25f) : Colors.White;
        _hitSize = result.Eliminated ? 1.4f : 1f;
    }

    public override void _Process(double delta)
    {
        _hitTimer = Mathf.Max(0f, _hitTimer - (float)delta);
        UpdateAmmo();
        _canvas.QueueRedraw();
    }

    private void UpdateAmmo()
    {
        var w = Weapons;
        var s = w?.Current;
        if (w is null || s is null)
        {
            _ammo.Text = w?.Phase == WeaponPhase.Switching ? "..." : "";
            return;
        }
        string reserve = w.InfiniteAmmo ? "∞" : s.Reserve.ToString();
        string state = w.Phase switch
        {
            WeaponPhase.Reloading => $"\nRELOADING {Mathf.RoundToInt(w.PhaseProgress * 100)}%",
            WeaponPhase.Switching => "\n...",
            _ when s.Magazine == 0 => "\nEMPTY (Square / R)",
            _ => "",
        };
        _ammo.Text = $"{s.Definition.DisplayName}\n{s.Magazine} | {reserve}{state}";
        _ammo.Modulate = s.Magazine == 0 ? new Color(1f, 0.5f, 0.4f) : Colors.White;
    }

    private void DrawHud()
    {
        var w = Weapons;
        if (w?.Current is null || Rig is null || w.Phase == WeaponPhase.Switching)
            return;

        Vector2 c = _canvas.Size * 0.5f;
        float halfFov = Mathf.DegToRad(Rig.Camera.Fov * 0.5f);
        float gap = Mathf.Tan(Mathf.DegToRad(w.CurrentSpread)) / Mathf.Tan(halfFov) * c.Y;
        gap = Mathf.Clamp(gap, 3f, c.Y * 0.5f);

        float alpha = Rig.TargetIsAiming ? 0.95f : 0.6f;
        if (w.Phase == WeaponPhase.Reloading) alpha *= 0.4f;
        var col = new Color(1f, 1f, 1f, alpha);
        var shadow = new Color(0f, 0f, 0f, alpha * 0.6f);
        const float len = 9f;

        foreach (var (dir, perp) in new[] { (Vector2.Up, Vector2.Right), (Vector2.Down, Vector2.Right), (Vector2.Left, Vector2.Down), (Vector2.Right, Vector2.Down) })
        {
            Vector2 a = c + dir * gap, b = c + dir * (gap + len);
            _canvas.DrawLine(a + Vector2.One, b + Vector2.One, shadow, 2f);
            _canvas.DrawLine(a, b, col, 2f);
        }
        _canvas.DrawCircle(c, 1.6f, col);

        if (_hitTimer > 0f)
        {
            float k = _hitTimer / 0.16f;
            var hc = _hitColor with { A = k };
            float r0 = 7f * _hitSize, r1 = 15f * _hitSize;
            foreach (var d in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
                _canvas.DrawLine(c + d.Normalized() * r0, c + d.Normalized() * r1, hc, 2.5f);
        }
    }
}
