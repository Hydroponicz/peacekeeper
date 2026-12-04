using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Peacekeeper.Core.DevTools;

/// <summary>Something that appears in the dev console: a command or a variable.</summary>
public abstract class DevEntry
{
    protected DevEntry(string name, string description, string category, object? owner)
    {
        Name = name;
        Description = description;
        Category = category;
        Owner = owner;
    }

    /// <summary>Lowercase dotted name, e.g. "player.walk_speed".</summary>
    public string Name { get; }
    public string Description { get; }
    public string Category { get; }
    /// <summary>Whoever registered it; used to remove its entries when it leaves the scene.</summary>
    public object? Owner { get; }

    /// <summary>Short value text shown beside the name in the list.</summary>
    public abstract string DisplayValue { get; }

    /// <summary>Cross / A / click.</summary>
    public abstract void Activate();

    /// <summary>D-pad left/right. <paramref name="direction"/> is -1 or +1; <paramref name="multiplier"/> grows while held.</summary>
    public abstract void Adjust(int direction, float multiplier);

    /// <summary>Typed form: "name arg1 arg2 ...".</summary>
    public abstract void Run(string[] args);
}

/// <summary>
/// An action. Optionally offers a list of choices (e.g. teleport targets) that the
/// controller cycles with left/right before running with Cross.
/// </summary>
public sealed class DevCommand : DevEntry
{
    private readonly Action<string[]> _execute;
    private readonly Func<IReadOnlyList<string>>? _choices;
    private int _choiceIndex;

    public DevCommand(string name, string description, string category, Action<string[]> execute,
        Func<IReadOnlyList<string>>? choices = null, object? owner = null)
        : base(name, description, category, owner)
    {
        _execute = execute;
        _choices = choices;
    }

    public IReadOnlyList<string> Choices => _choices?.Invoke() ?? Array.Empty<string>();

    public override string DisplayValue
    {
        get
        {
            var choices = Choices;
            if (choices.Count == 0)
                return "▶";
            _choiceIndex = Mathf.PosMod(_choiceIndex, choices.Count);
            return $"◀ {choices[_choiceIndex]} ▶";
        }
    }

    public override void Activate()
    {
        var choices = Choices;
        if (choices.Count == 0)
        {
            Run(Array.Empty<string>());
            return;
        }
        _choiceIndex = Mathf.PosMod(_choiceIndex, choices.Count);
        Run(new[] { choices[_choiceIndex] });
    }

    public override void Adjust(int direction, float multiplier)
    {
        if (Choices.Count > 0)
            _choiceIndex += direction;
    }

    public override void Run(string[] args)
    {
        try
        {
            _execute(args);
        }
        catch (Exception e)
        {
            DevConsole.Error($"{Name} failed: {e.Message}");
        }
    }
}

public enum DevVarKind
{
    Bool,
    Int,
    Float,
}

/// <summary>A live value: bool toggles, numbers nudge with left/right or are typed.</summary>
public sealed class DevVariable : DevEntry
{
    private readonly Func<Variant> _get;
    private readonly Action<Variant> _set;

    public DevVariable(string name, string description, string category, DevVarKind kind,
        Func<Variant> get, Action<Variant> set,
        float min = float.NegativeInfinity, float max = float.PositiveInfinity, float step = 0f,
        object? owner = null)
        : base(name, description, category, owner)
    {
        Kind = kind;
        _get = get;
        _set = set;
        Min = min;
        Max = max;
        Step = step > 0f ? step : kind == DevVarKind.Float ? 0.1f : 1f;
    }

    public DevVarKind Kind { get; }
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }

    public Variant Value
    {
        get => _get();
        set => _set(value);
    }

    public override string DisplayValue => Kind switch
    {
        DevVarKind.Bool => _get().AsBool() ? "ON" : "OFF",
        DevVarKind.Int => _get().AsInt64().ToString(CultureInfo.InvariantCulture),
        _ => FormatFloat(_get().AsSingle()),
    };

    private string FormatFloat(float v)
    {
        // Show as many decimals as the step needs.
        int decimals = Step >= 1f ? 0 : Mathf.Clamp(Mathf.CeilToInt(-Mathf.Log(Step) / Mathf.Log(10f)), 1, 4);
        return v.ToString("F" + decimals, CultureInfo.InvariantCulture);
    }

    public override void Activate()
    {
        if (Kind == DevVarKind.Bool)
            SetAndReport(!_get().AsBool());
    }

    public override void Adjust(int direction, float multiplier)
    {
        switch (Kind)
        {
            case DevVarKind.Bool:
                SetAndReport(direction > 0, quiet: true);
                break;
            case DevVarKind.Int:
                SetAndReport(Clamp(_get().AsInt64() + direction * Mathf.Max(1, Mathf.RoundToInt(Step * multiplier))), quiet: true);
                break;
            default:
                float v = _get().AsSingle() + direction * Step * multiplier;
                v = Mathf.Snapped(v, Step);
                SetAndReport(Clamp(v), quiet: true);
                break;
        }
    }

    public override void Run(string[] args)
    {
        if (args.Length == 0)
        {
            DevConsole.Log($"{Name} = {DisplayValue}   ({Description})");
            return;
        }

        string a = args[0].ToLowerInvariant();
        switch (Kind)
        {
            case DevVarKind.Bool:
                bool? b = a switch
                {
                    "1" or "on" or "true" or "yes" => true,
                    "0" or "off" or "false" or "no" => false,
                    "toggle" => !_get().AsBool(),
                    _ => null,
                };
                if (b is null) { DevConsole.Error($"{Name}: expected on/off/toggle"); return; }
                SetAndReport(b.Value);
                break;
            case DevVarKind.Int:
                if (!long.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                { DevConsole.Error($"{Name}: expected a whole number"); return; }
                SetAndReport(Clamp(l));
                break;
            default:
                if (!float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                { DevConsole.Error($"{Name}: expected a number"); return; }
                SetAndReport(Clamp(f));
                break;
        }
    }

    private float Clamp(float v) => Mathf.Clamp(v, Min, Max);
    private long Clamp(long v) => (long)Mathf.Clamp(v, Min, Max);

    private void SetAndReport(Variant v, bool quiet = false)
    {
        _set(v);
        if (!quiet)
            DevConsole.Log($"{Name} = {DisplayValue}");
    }
}
