using System.Collections.Generic;
using Godot;

namespace Peacekeeper.Core.Controls;

/// <summary>
/// Turns one input action (analog trigger, gamepad button, key or mouse button) into a clean
/// digital button: each physical press produces exactly one <see cref="ConsumePressed"/> edge.
///
/// Fed only from input events, so no press is missed between physics ticks and none is counted twice.
/// Analog axes use hysteresis: the button goes down at <see cref="PressThreshold"/> and only comes
/// back up below <see cref="ReleaseThreshold"/>, so a trigger resting near the fire point or a noisy
/// sensor can't chatter into repeated presses. Several devices can hold the action at once.
/// </summary>
public sealed class ActionButton
{
    public StringName Action { get; }
    public float PressThreshold { get; set; }
    public float ReleaseThreshold { get; set; }

    /// <summary>True while the button is down.</summary>
    public bool Held { get; private set; }

    /// <summary>Latest analog value (0..1) across all sources; digital sources count as 1.</summary>
    public float Value { get; private set; }

    private bool _pressedEdge;
    private readonly Dictionary<int, float> _axisByDevice = new();
    private readonly HashSet<long> _digitalDown = new();
    private readonly List<JoyAxis> _boundAxes = new();

    public ActionButton(StringName action, float pressThreshold = 0.5f, float releaseThreshold = 0.25f)
    {
        Action = action;
        PressThreshold = pressThreshold;
        ReleaseThreshold = releaseThreshold;
        RefreshBindings();
    }

    /// <summary>Re-read which axes the action is bound to (call after rebinding controls).</summary>
    public void RefreshBindings()
    {
        _boundAxes.Clear();
        if (!InputMap.HasAction(Action))
            return;
        foreach (var e in InputMap.ActionGetEvents(Action))
            if (e is InputEventJoypadMotion m && !_boundAxes.Contains(m.Axis))
                _boundAxes.Add(m.Axis);
    }

    /// <summary>
    /// Feed every input event. When <paramref name="allowPress"/> is false (menu/console open) the
    /// held state is still tracked, but no press edge is recorded.
    /// </summary>
    public void Feed(InputEvent e, bool allowPress = true)
    {
        switch (e)
        {
            case InputEventJoypadMotion m:
                // Matched by axis ourselves: action matching ignores motion below the action's deadzone,
                // and we need those values to see the trigger coming back up.
                if (!_boundAxes.Contains(m.Axis))
                    return;
                _axisByDevice[m.Device] = Mathf.Clamp(Mathf.Abs(m.AxisValue), 0f, 1f);
                break;
            default:
                if (e.IsEcho() || !e.IsAction(Action))
                    return;
                long key = SourceKey(e);
                if (e.IsPressed())
                    _digitalDown.Add(key);
                else
                    _digitalDown.Remove(key);
                break;
        }
        Update(allowPress);
    }

    /// <summary>Returns true once per press.</summary>
    public bool ConsumePressed()
    {
        bool p = _pressedEdge;
        _pressedEdge = false;
        return p;
    }

    public void ClearPressed() => _pressedEdge = false;

    /// <summary>Forget everything (e.g. window lost focus and releases may never arrive).</summary>
    public void Reset()
    {
        _axisByDevice.Clear();
        _digitalDown.Clear();
        Held = false;
        Value = 0f;
        _pressedEdge = false;
    }

    private void Update(bool allowPress)
    {
        float v = _digitalDown.Count > 0 ? 1f : 0f;
        foreach (float a in _axisByDevice.Values)
            v = Mathf.Max(v, a);
        Value = v;

        if (!Held && v >= PressThreshold)
        {
            Held = true;
            if (allowPress)
                _pressedEdge = true;
        }
        else if (Held && v < ReleaseThreshold)
        {
            Held = false;
        }
    }

    private static long SourceKey(InputEvent e) => e switch
    {
        InputEventKey k => 1L << 40 | (long)k.PhysicalKeycode | (long)k.Keycode << 20,
        InputEventMouseButton mb => 2L << 40 | (long)mb.ButtonIndex,
        InputEventJoypadButton jb => 3L << 40 | (long)(jb.Device + 1) << 8 | (long)jb.ButtonIndex,
        _ => 4L << 40, // InputEventAction (synthetic) and anything else
    };
}
