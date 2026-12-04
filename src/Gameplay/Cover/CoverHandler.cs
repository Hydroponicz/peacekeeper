using System.Collections.Generic;
using Godot;
using Peacekeeper.Core.DevTools;
using Peacekeeper.Gameplay.Characters;

namespace Peacekeeper.Gameplay.Cover;

public enum CoverPhase { None, Entering, InCover }
public enum CoverHeight { Low, High }
public enum ExposeMode { None, PopUp, Lean }

/// <summary>
/// Hybrid cover: a button snaps the character into the nearest wall; inside cover the stick slides
/// along it and stops at edges; aiming/firing automatically leans out at an edge or pops up over low
/// cover; pushing away from the wall (or pressing the button again) leaves.
///
/// Driven by <see cref="CharacterIntent"/> from inside <see cref="CharacterMotor"/>'s physics step,
/// so the same code works for AI officers later. Cover is found with raycasts against world and
/// vehicle geometry; no level markup is needed.
/// </summary>
[GlobalClass]
public partial class CoverHandler : Node
{
    [Export] public CharacterMotor? Character { get; set; }
    [Export] public CoverSettings Settings { get; set; } = new();
    /// <summary>World (1) + vehicles (4). Props are excluded: they move when shot.</summary>
    [Export(PropertyHint.Layers3DPhysics)] public uint CoverMask { get; set; } = 1 | 4;
    [Export] public bool RegisterDevCommands { get; set; }

    [ExportGroup("Placeholder body (crouch)")]
    [Export] public Node3D? BodyMesh { get; set; }
    [Export] public Node3D? Visor { get; set; }
    [Export] public Node3D? WeaponVisual { get; set; }

    public CoverPhase Phase { get; private set; } = CoverPhase.None;
    public CoverHeight Height { get; private set; }
    public ExposeMode Mode { get; private set; }
    /// <summary>Points out of the wall, toward the character (flat).</summary>
    public Vector3 WallNormal { get; private set; }
    /// <summary>0 = safe behind cover, 1 = fully popped up / leaned out.</summary>
    public float Exposure { get; private set; }
    /// <summary>0 = standing, 1 = fully crouched (visual + camera).</summary>
    public float CrouchAmount { get; private set; }
    public bool AtEdgeLeft { get; private set; }
    public bool AtEdgeRight { get; private set; }

    /// <summary>
    /// World direction the camera should put its shoulder toward while in cover (the way the character
    /// faces along the wall, or the edge it leans around). Null outside cover.
    /// </summary>
    public Vector3? ShoulderHint => Phase == CoverPhase.InCover ? Tangent * (Mode == ExposeMode.Lean ? _leanSide : _faceSide) : null;

    /// <summary>True when the gun must not fire (sliding in, or still behind the wall).</summary>
    public bool BlocksFire => Phase == CoverPhase.Entering
                              || Phase == CoverPhase.InCover && Exposure < Settings.FireReadyExposure;

    public bool InCover => Phase != CoverPhase.None;

    /// <summary>Height of the low cover's top above the feet (metres).</summary>
    public float CoverTop { get; private set; }

    /// <summary>
    /// When popped up over low cover, shots leave from just above the cover's top (never into it).
    /// Null = use the normal chest height.
    /// </summary>
    public float? FireHeight(float normal) =>
        Phase == CoverPhase.InCover && Mode == ExposeMode.PopUp
            ? Mathf.Clamp(CoverTop + 0.12f, normal, 1.65f)
            : null;

    /// <summary>Along the wall. +Tangent is "side +1".</summary>
    public Vector3 Tangent => Vector3.Up.Cross(WallNormal).Normalized();

    private Vector3 _anchor;       // where we stand in cover (exposing returns here)
    private float _enterTimer;
    private float _awayTimer;
    private int _faceSide = 1;     // which way along the wall the character faces
    private int _leanSide;
    private bool _wantExpose;
    private float _fireLinger;
    private float _radius = 0.35f;
    private readonly Godot.Collections.Array<Rid> _exclude = new();

    // Debug drawing
    private bool _debugDraw;
    private MeshInstance3D? _debugMesh;
    private ImmediateMesh? _debugImmediate;
    private readonly List<(Vector3 a, Vector3 b, Color c)> _debugLines = new();

    // Rest pose of the placeholder body parts (for crouch scaling)
    private Vector3 _bodyPos, _bodyScale = Vector3.One, _visorPos, _weaponPos;

    public override void _Ready()
    {
        if (Character is not null)
        {
            _exclude.Add(Character.GetRid());
            _radius = Character.BodyRadius;
        }
        if (BodyMesh is not null) { _bodyPos = BodyMesh.Position; _bodyScale = BodyMesh.Scale; }
        if (Visor is not null) _visorPos = Visor.Position;
        if (WeaponVisual is not null) _weaponPos = WeaponVisual.Position;
        if (RegisterDevCommands)
            RegisterCommands();
    }

    public override void _ExitTree() => DevConsole.UnregisterOwner(this);

    // ------------------------------------------------------------------ called by CharacterMotor

    /// <summary>Handles entering/leaving. Call once per physics tick before movement.</summary>
    public void Tick(in CharacterIntent intent, float dt)
    {
        if (Character is null)
            return;
        _debugLines.Clear();

        if (intent.CoverPressed)
        {
            if (Phase != CoverPhase.None)
                Exit();
            else
                TryEnter(intent);
        }
        // Expose while aiming, or briefly after hip-firing; releasing aim ducks straight back.
        if (intent.FireHeld || intent.FirePressed)
            _fireLinger = Settings.HipFireExposeTime;
        else
            _fireLinger = Mathf.Max(0f, _fireLinger - dt);
        _wantExpose = intent.Aim || _fireLinger > 0f;
    }

    /// <summary>Horizontal velocity while cover owns movement. <paramref name="faceYaw"/> null = face the aim.</summary>
    public Vector3 ComputeVelocity(in CharacterIntent intent, float dt, out float? faceYaw)
    {
        faceYaw = null;
        var s = Settings;
        Vector3 pos = Flat(Character!.GlobalPosition);

        if (Phase == CoverPhase.Entering)
        {
            _enterTimer += dt;
            Vector3 to = Flat(_anchor) - pos;
            float dist = to.Length();
            bool touching = WallDistance(pos, 0.5f, out _) <= s.WallGap + 0.03f;
            if (dist < 0.04f || touching)
            {
                Phase = CoverPhase.InCover;
                _anchor = Character.GlobalPosition;
                _awayTimer = 0f;
                faceYaw = YawOf(Tangent * _faceSide);
                return Vector3.Zero;
            }
            if (_enterTimer > s.EnterDistance / s.EnterSpeed + 0.35f)
            {
                Exit(); // blocked on the way
                return Vector3.Zero;
            }
            faceYaw = YawOf(to);
            return to / dist * Mathf.Min(s.EnterSpeed, dist / dt);
        }

        // Teleported / shoved far from where we took cover: we're not in cover any more.
        if (Flat(_anchor).DistanceTo(pos) > s.LeanDistance + 0.6f)
        {
            Exit();
            return Vector3.Zero;
        }

        // ---- In cover: follow the wall under us ----
        // While leaned out past the edge there's no wall behind the body: probe from the hidden spot.
        Vector3 probePos = Mode == ExposeMode.Lean ? Flat(_anchor) : pos;
        float gap = WallDistance(probePos, 0.5f, out Vector3 normal);
        if (gap > s.WallGap + 0.5f)
        {
            Exit(); // the wall is gone (or we were pushed off it)
            return Vector3.Zero;
        }
        WallNormal = normal;
        Height = ProbeWall(probePos, s.HighCoverHeight, 0.3f) ? CoverHeight.High : CoverHeight.Low;
        if (Height == CoverHeight.Low)
            CoverTop = MeasureTop(probePos, gap);

        Vector3 t = Tangent;
        bool stopL = !ProbeWall(probePos - t * s.EdgeStopMargin, s.MinCoverHeight, 0.35f);
        bool stopR = !ProbeWall(probePos + t * s.EdgeStopMargin, s.MinCoverHeight, 0.35f);
        AtEdgeLeft = !ProbeWall(probePos - t * s.LeanEdgeZone, s.MinCoverHeight, 0.35f);
        AtEdgeRight = !ProbeWall(probePos + t * s.LeanEdgeZone, s.MinCoverHeight, 0.35f);

        // ---- Expose (lean / pop) or stay hidden ----
        if (_wantExpose && Mode == ExposeMode.None)
        {
            int side = 0;
            if (AtEdgeLeft && AtEdgeRight) side = _faceSide;
            else if (AtEdgeLeft) side = -1;
            else if (AtEdgeRight) side = 1;

            if (side != 0)
            {
                Mode = ExposeMode.Lean;
                _leanSide = side;
                _faceSide = side;
            }
            else if (Height == CoverHeight.Low)
            {
                Mode = ExposeMode.PopUp;
            }
            // High cover away from an edge: nothing to shoot around; stay hidden.
        }

        float exposeRate = Mode == ExposeMode.Lean ? s.LeanSpeed / Mathf.Max(s.LeanDistance, 0.05f) : 1f / Mathf.Max(s.PopTime, 0.01f);
        if (_wantExpose && Mode != ExposeMode.None)
            Exposure = Mathf.MoveToward(Exposure, 1f, exposeRate * dt);
        else
        {
            Exposure = Mathf.MoveToward(Exposure, 0f, (Mode == ExposeMode.None ? 10f : exposeRate) * dt);
            // Lean only ends once the body is actually back behind the wall.
            if (Exposure <= 0f && (Mode != ExposeMode.Lean || Flat(_anchor).DistanceTo(pos) < 0.03f))
                Mode = ExposeMode.None;
        }

        Vector3 velocity;
        if (Mode == ExposeMode.Lean)
        {
            Vector3 target = Flat(_anchor) + t * (_leanSide * s.LeanDistance * Exposure);
            velocity = (target - pos) / dt;
            velocity = velocity.LimitLength(s.LeanSpeed * 1.5f);
        }
        else if (Mode == ExposeMode.PopUp)
        {
            velocity = PressToWall(gap, normal, dt);
        }
        else
        {
            float along = intent.Move.Dot(t);
            if (along < 0f && stopL || along > 0f && stopR)
                along = 0f;
            if (Mathf.Abs(along) > 0.2f)
                _faceSide = along > 0f ? 1 : -1;
            velocity = t * (along * s.MoveSpeed) + PressToWall(gap, normal, dt);
            _anchor = Character.GlobalPosition;

            // Leave by pushing away from the wall.
            float stick = intent.Move.Length();
            if (stick > 0.5f && intent.Move.Dot(normal) / stick > s.ExitDirectness)
            {
                _awayTimer += dt;
                if (_awayTimer >= s.ExitHoldTime)
                {
                    Exit();
                    return intent.Move.Normalized() * s.MoveSpeed;
                }
            }
            else
                _awayTimer = 0f;
        }

        faceYaw = Mode != ExposeMode.None && _wantExpose ? null : YawOf(t * _faceSide);
        return velocity;
    }

    public void Exit()
    {
        Phase = CoverPhase.None;
        Mode = ExposeMode.None;
        Exposure = 0f;
        _awayTimer = 0f;
    }

    // ------------------------------------------------------------------ finding cover

    private void TryEnter(in CharacterIntent intent)
    {
        var s = Settings;
        Vector3 pos = Flat(Character!.GlobalPosition);
        Vector3 dir = Flat(intent.Move);
        dir = dir.LengthSquared() > 0.04f ? dir.Normalized() : Flat(intent.ViewForward).Normalized();
        if (dir.LengthSquared() < 0.5f)
            dir = Character.Facing;

        float bestDist = float.MaxValue;
        Vector3 bestPoint = default, bestNormal = default;
        const int rays = 7;
        for (int i = 0; i < rays; i++)
        {
            float a = Mathf.DegToRad(Mathf.Lerp(-s.EnterFanDegrees, s.EnterFanDegrees, i / (float)(rays - 1)));
            Vector3 d = dir.Rotated(Vector3.Up, a);
            if (!Ray(pos + Vector3.Up * 0.5f, d * (s.EnterDistance + _radius), out Vector3 point, out Vector3 n))
                continue;
            n = Flat(n);
            if (n.LengthSquared() < 0.8f || n.Dot(d) > -0.3f)
                continue; // floor/ceiling-ish, or a glancing surface
            n = n.Normalized();
            float dist = Flat(point - pos).Dot(-n); // perpendicular distance to the wall plane
            // Rays hitting the same wall tie on distance: prefer the one nearest the centre of the fan.
            dist += Mathf.Abs(a) * 0.15f;
            if (dist < bestDist)
            {
                bestDist = dist;
                bestPoint = point;
                bestNormal = n;
            }
        }
        if (bestDist == float.MaxValue)
            return;

        // Where we'd stand: straight in toward the wall if it's there, else in front of the hit point.
        WallNormal = bestNormal;
        float perpendicular = Flat(bestPoint - pos).Dot(-bestNormal);
        Vector3 stand = pos - bestNormal * (perpendicular - _radius - s.WallGap);
        if (!ProbeWall(stand, s.MinCoverHeight, 0.3f))
        {
            stand = Flat(bestPoint) + bestNormal * (_radius + s.WallGap);
            // Must be tall enough to hide behind where we'll stand.
            if (!ProbeWall(stand, s.MinCoverHeight, 0.3f))
                return;
        }

        Height = ProbeWall(stand, s.HighCoverHeight, 0.3f) ? CoverHeight.High : CoverHeight.Low;
        _anchor = new Vector3(stand.X, Character.GlobalPosition.Y, stand.Z);
        Vector3 cam = Flat(intent.ViewForward);
        // Face the way the camera looks along the wall, so the shoulder doesn't flip on entry.
        _faceSide = cam.Dot(Tangent) >= 0f ? 1 : -1;
        Phase = CoverPhase.Entering;
        Mode = ExposeMode.None;
        Exposure = 0f;
        _enterTimer = 0f;
    }

    // ------------------------------------------------------------------ probes

    /// <summary>Distance from the body's surface to the wall (along -WallNormal), and the wall's normal there.</summary>
    private float WallDistance(Vector3 flatPos, float height, out Vector3 normal)
    {
        normal = WallNormal;
        Vector3 from = flatPos + Vector3.Up * (Character!.GlobalPosition.Y + height);
        if (!Ray(from, -WallNormal * (_radius + Settings.WallGap + 0.6f), out Vector3 point, out Vector3 n))
            return float.MaxValue;
        n = Flat(n);
        if (n.LengthSquared() > 0.8f)
            normal = n.Normalized();
        return Flat(point - from).Length() - _radius;
    }

    /// <summary>
    /// Highest point of the cover within ~0.7 m behind its face (rays straight down), so a car's
    /// cabin behind its lower hood counts.
    /// </summary>
    private float MeasureTop(Vector3 flatPos, float gap)
    {
        float y = Character!.GlobalPosition.Y;
        float drop = Settings.HighCoverHeight + 0.05f;
        float top = 0f;
        foreach (float depth in TopProbeDepths)
        {
            Vector3 over = flatPos - WallNormal * (_radius + Mathf.Max(gap, 0f) + depth);
            if (Ray(over + Vector3.Up * (y + drop), Vector3.Down * drop, out Vector3 hit, out _))
                top = Mathf.Max(top, hit.Y - y);
        }
        return top;
    }
    private static readonly float[] TopProbeDepths = [0.08f, 0.35f, 0.7f];

    /// <summary>Is there wall directly behind (toward -WallNormal) this spot at this height?</summary>
    private bool ProbeWall(Vector3 flatPos, float height, float extra)
    {
        Vector3 from = flatPos + Vector3.Up * (Character!.GlobalPosition.Y + height);
        return Ray(from, -WallNormal * (_radius + Settings.WallGap + extra), out _, out _);
    }

    private bool Ray(Vector3 from, Vector3 motion, out Vector3 point, out Vector3 normal)
    {
        var q = PhysicsRayQueryParameters3D.Create(from, from + motion, CoverMask, _exclude);
        var hit = Character!.GetWorld3D().DirectSpaceState.IntersectRay(q);
        bool ok = hit.Count > 0;
        point = ok ? hit["position"].AsVector3() : from + motion;
        normal = ok ? hit["normal"].AsVector3() : Vector3.Zero;
        if (_debugDraw)
            _debugLines.Add((from, point, ok ? new Color(0.3f, 1f, 0.3f) : new Color(1f, 0.35f, 0.3f)));
        return ok;
    }

    private Vector3 PressToWall(float gap, Vector3 normal, float dt)
    {
        float error = gap - Settings.WallGap;
        return -normal * Mathf.Clamp(error / dt * 0.5f, -1.5f, 1.5f);
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);
    private static float YawOf(Vector3 dir) => Mathf.Atan2(-dir.X, -dir.Z);

    // ------------------------------------------------------------------ visuals

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var s = Settings;
        bool crouch = Phase != CoverPhase.None && Height == CoverHeight.Low && Mode != ExposeMode.PopUp && Mode != ExposeMode.Lean;
        CrouchAmount = Mathf.Lerp(CrouchAmount, crouch ? 1f : 0f, 1f - Mathf.Exp(-s.CrouchSharpness * dt));

        float k = 1f - (1f - s.CrouchScale) * CrouchAmount; // height fraction
        if (BodyMesh is not null)
        {
            BodyMesh.Scale = new Vector3(_bodyScale.X, _bodyScale.Y * k, _bodyScale.Z);
            BodyMesh.Position = new Vector3(_bodyPos.X, _bodyPos.Y * k, _bodyPos.Z);
        }
        if (Visor is not null)
            Visor.Position = new Vector3(_visorPos.X, _visorPos.Y * k, _visorPos.Z);
        if (WeaponVisual is not null)
            WeaponVisual.Position = _weaponPos + Vector3.Down * (1.4f * (1f - k));

        DrawDebug();
    }

    private void DrawDebug()
    {
        if (!_debugDraw)
        {
            if (_debugMesh is not null) _debugMesh.Visible = false;
            return;
        }
        if (_debugMesh is null)
        {
            _debugImmediate = new ImmediateMesh();
            _debugMesh = new MeshInstance3D
            {
                Mesh = _debugImmediate,
                TopLevel = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    VertexColorUseAsAlbedo = true,
                    NoDepthTest = true,
                },
            };
            AddChild(_debugMesh);
        }
        _debugMesh.Visible = true;
        _debugMesh.GlobalTransform = Transform3D.Identity;
        _debugImmediate!.ClearSurfaces();
        if (_debugLines.Count == 0 && Phase == CoverPhase.None)
            return;
        _debugImmediate.SurfaceBegin(Mesh.PrimitiveType.Lines);
        foreach (var (a, b, c) in _debugLines)
        {
            _debugImmediate.SurfaceSetColor(c); _debugImmediate.SurfaceAddVertex(a);
            _debugImmediate.SurfaceSetColor(c); _debugImmediate.SurfaceAddVertex(b);
        }
        if (Phase != CoverPhase.None)
        {
            Vector3 p = _anchor + Vector3.Up * 0.05f;
            var blue = new Color(0.3f, 0.6f, 1f);
            _debugImmediate.SurfaceSetColor(blue); _debugImmediate.SurfaceAddVertex(p);
            _debugImmediate.SurfaceSetColor(blue); _debugImmediate.SurfaceAddVertex(p + WallNormal * 0.8f);
        }
        _debugImmediate.SurfaceEnd();
    }

    // ------------------------------------------------------------------ dev console

    private void RegisterCommands()
    {
        const string cat = "Cover";
        DevResourceExposer.Expose("cover", cat, Settings, owner: this);
        DevConsole.Variable("cover.debug", "Draw cover probes (green hit, red miss) and the wall normal (blue).", cat, DevVarKind.Bool,
            () => _debugDraw, v => _debugDraw = v.AsBool(), owner: this);
        DevConsole.Command("cover.status", "Print cover state.", cat, _ =>
            DevConsole.Log(Phase == CoverPhase.None
                ? "Not in cover"
                : $"{Phase} {Height}  expose {Mode} {Exposure:0.00}  edges L:{AtEdgeLeft} R:{AtEdgeRight}  facing side {_faceSide}  crouch {CrouchAmount:0.00}"),
            owner: this);
        DevConsole.Command("cover.exit", "Leave cover.", cat, _ => Exit(), owner: this);
    }
}
