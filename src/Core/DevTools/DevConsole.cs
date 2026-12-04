using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Peacekeeper.Core.Controls;

namespace Peacekeeper.Core.DevTools;

/// <summary>
/// Autoload. In-game developer console usable entirely with a gamepad.
///
/// Gamepad: hold Create/Back to open · D-pad/left stick select · left/right adjust ·
///          Cross/A run or toggle · L1/R1 category · Circle/B close.
/// Keyboard: ` (backtick) to open · type commands · Tab autocomplete · Up/Down history.
///
/// Features register entries with <see cref="Register"/> (and remove them with
/// <see cref="UnregisterOwner"/> when they leave the scene). Settings resources can be
/// exposed wholesale with <see cref="DevResourceExposer"/>.
/// </summary>
public partial class DevConsole : CanvasLayer
{
    public const string CategoryAll = "All";
    public const string CategoryRecent = "Recent";

    private const float HoldToOpenSeconds = 0.4f;
    private const float RepeatDelay = 0.32f;
    private const float RepeatInterval = 0.06f;
    private const int MaxOutputLines = 300;
    private const int MaxRecent = 12;

    private static readonly StringName ActUp = "console_up";
    private static readonly StringName ActDown = "console_down";
    private static readonly StringName ActLeft = "console_left";
    private static readonly StringName ActRight = "console_right";
    private static readonly StringName ActAccept = "console_accept";
    private static readonly StringName ActBack = "console_back";
    private static readonly StringName ActPrevTab = "console_prev_tab";
    private static readonly StringName ActNextTab = "console_next_tab";
    private static readonly StringName ActOpenKey = "dev_console";

    // ------------------------------------------------------------------ registry

    private static readonly Dictionary<string, DevEntry> Entries = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> Recent = new();
    private static readonly ConcurrentQueue<(string text, Color color)> PendingOutput = new();
    private static bool _entriesDirty = true;

    public static DevConsole? Instance { get; private set; }
    public static bool IsOpen => Instance?._open ?? false;

    /// <summary>Raised when the debug button is tapped (not held). The debug overlay listens.</summary>
    public static event Action? DebugTapped;

    public static void Register(DevEntry entry)
    {
        Entries[entry.Name] = entry;
        _entriesDirty = true;
    }

    public static DevCommand Command(string name, string description, string category,
        Action<string[]> execute, Func<IReadOnlyList<string>>? choices = null, object? owner = null)
    {
        var cmd = new DevCommand(name, description, category, execute, choices, owner);
        Register(cmd);
        return cmd;
    }

    public static DevVariable Variable(string name, string description, string category, DevVarKind kind,
        Func<Variant> get, Action<Variant> set, float min = float.NegativeInfinity,
        float max = float.PositiveInfinity, float step = 0f, object? owner = null)
    {
        var v = new DevVariable(name, description, category, kind, get, set, min, max, step, owner);
        Register(v);
        return v;
    }

    public static void UnregisterOwner(object owner)
    {
        var names = Entries.Values.Where(e => ReferenceEquals(e.Owner, owner)).Select(e => e.Name).ToList();
        foreach (string n in names)
            Entries.Remove(n);
        if (names.Count > 0)
            _entriesDirty = true;
    }

    public static bool TryGet(string name, out DevEntry entry) => Entries.TryGetValue(name, out entry!);
    public static IEnumerable<DevEntry> AllEntries => Entries.Values;

    // Thread-safe: may be called from the engine logger on any thread.
    public static void Log(string text) => PendingOutput.Enqueue((text, new Color(0.86f, 0.88f, 0.9f)));
    public static void Warn(string text) => PendingOutput.Enqueue((text, new Color(1f, 0.8f, 0.35f)));
    public static void Error(string text) => PendingOutput.Enqueue((text, new Color(1f, 0.42f, 0.4f)));
    public static void Echo(string text) => PendingOutput.Enqueue(("> " + text, new Color(0.5f, 0.75f, 1f)));

    /// <summary>Run a typed line, e.g. "player.walk_speed 2" or "tp stairs".</summary>
    public static void Execute(string line)
    {
        var tokens = Tokenize(line);
        if (tokens.Count == 0)
            return;

        Echo(line);
        string name = tokens[0];
        if (!Entries.TryGetValue(name, out var entry))
        {
            var close = Entries.Keys.Where(k => k.Contains(name, StringComparison.OrdinalIgnoreCase)).Take(5).ToList();
            Error($"Unknown command '{name}'." + (close.Count > 0 ? " Did you mean: " + string.Join(", ", close) : " Type 'help'."));
            return;
        }

        entry.Run(tokens.Skip(1).ToArray());
        NoteRecent(entry.Name);
    }

    private static void NoteRecent(string name)
    {
        Recent.Remove(name);
        Recent.Insert(0, name);
        if (Recent.Count > MaxRecent)
            Recent.RemoveAt(Recent.Count - 1);
        if (Instance?._categories.ElementAtOrDefault(Instance._categoryIndex) == CategoryRecent)
            _entriesDirty = true;
    }

    private static List<string> Tokenize(string line)
    {
        var tokens = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        foreach (char c in line.Trim())
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (sb.Length > 0) { tokens.Add(sb.ToString()); sb.Clear(); }
                continue;
            }
            sb.Append(c);
        }
        if (sb.Length > 0)
            tokens.Add(sb.ToString());
        return tokens;
    }

    // ------------------------------------------------------------------ UI state

    private bool _open;
    private bool _pausedGame;
    private Input.MouseModeEnum _mouseModeBeforeOpen;

    private readonly List<string> _categories = new();
    private int _categoryIndex;
    private readonly List<DevEntry> _visible = new();
    private int _selected;

    private readonly List<string> _history = new();
    private int _historyIndex = -1;

    private float _debugHeldTime = -1f;
    private bool _debugHoldConsumed;

    private int _repeatDirV, _repeatDirH;
    private float _repeatTimerV, _repeatTimerH, _heldTimeH;
    private float _valueRefreshTimer;

    private Control _root = null!;
    private HBoxContainer _tabs = null!;
    private VBoxContainer _list = null!;
    private ScrollContainer _listScroll = null!;
    private RichTextLabel _output = null!;
    private Label _description = null!;
    private Label _hints = null!;
    private LineEdit _input = null!;
    private readonly List<(PanelContainer row, Label value)> _rows = new();
    private StyleBoxFlat _rowStyle = null!;
    private StyleBoxFlat _rowSelectedStyle = null!;

    public bool PauseGameWhileOpen { get; set; }

    /// <summary>Instance wrapper of <see cref="Execute"/> so scripts/tests can call it.</summary>
    public void Submit(string line) => Execute(line);

    public string CurrentCategory => _categories.ElementAtOrDefault(_categoryIndex) ?? CategoryAll;
    public string SelectedEntryName => _selected >= 0 && _selected < _visible.Count ? _visible[_selected].Name : string.Empty;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        Layer = 100;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public override void _Ready()
    {
        BuildUi();
        _root.Visible = false;
        DevCoreCommands.Register();
        DevConsoleLogger.Install();
        Log("Dev console ready. Hold Create (gamepad) or press ` (keyboard). Type 'help'.");
    }

    // ------------------------------------------------------------------ open / close

    public void Toggle() => SetOpen(!_open);

    public void SetOpen(bool open)
    {
        if (open == _open)
            return;
        _open = open;
        _root.Visible = open;

        if (open)
        {
            InputGate.Block(this);
            _mouseModeBeforeOpen = Input.MouseMode;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            if (PauseGameWhileOpen && !GetTree().Paused)
            {
                GetTree().Paused = true;
                _pausedGame = true;
            }
            _entriesDirty = true;
            if (!(InputDeviceTracker.Instance?.IsUsingGamepad ?? false))
                _input.CallDeferred(Control.MethodName.GrabFocus);
        }
        else
        {
            InputGate.Unblock(this);
            _input.ReleaseFocus();
            if (_pausedGame)
            {
                GetTree().Paused = false;
                _pausedGame = false;
            }
            // Only restore capture if nothing else (pause menu) wants the cursor.
            if (!GetTree().Paused)
                Input.MouseMode = _mouseModeBeforeOpen;
        }
        UpdateHints();
    }

    // ------------------------------------------------------------------ input

    public override void _Input(InputEvent @event)
    {
        // Keyboard toggle works even while typing.
        if (@event is InputEventKey { Pressed: true, Echo: false } key && @event.IsAction(ActOpenKey))
        {
            Toggle();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_open)
            return;

        if (@event is InputEventKey { Pressed: true } k)
        {
            switch (k.Keycode)
            {
                case Key.Escape:
                    SetOpen(false);
                    GetViewport().SetInputAsHandled();
                    return;
                case Key.Tab:
                    Autocomplete();
                    GetViewport().SetInputAsHandled();
                    return;
                case Key.Up when _input.HasFocus():
                    BrowseHistory(+1);
                    GetViewport().SetInputAsHandled();
                    return;
                case Key.Down when _input.HasFocus():
                    BrowseHistory(-1);
                    GetViewport().SetInputAsHandled();
                    return;
            }
            if (!_input.HasFocus())
                _input.GrabFocus(); // start typing anywhere
            return; // let the LineEdit receive it
        }

        // Gamepad: the console owns it while open (handled in _Process by polling).
        if (@event is InputEventJoypadButton or InputEventJoypadMotion)
        {
            if (_input.HasFocus())
                _input.ReleaseFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        FlushOutput();
        HandleDebugButton(dt);

        if (!_open)
            return;

        if (_entriesDirty)
            RebuildList();

        if (Input.IsActionJustPressed(ActBack))
        {
            SetOpen(false);
            return;
        }
        if (Input.IsActionJustPressed(ActPrevTab)) ChangeCategory(-1);
        if (Input.IsActionJustPressed(ActNextTab)) ChangeCategory(+1);
        if (Input.IsActionJustPressed(ActAccept)) ActivateSelected();

        int v = (Input.IsActionPressed(ActDown) ? 1 : 0) - (Input.IsActionPressed(ActUp) ? 1 : 0);
        if (Repeat(v, ref _repeatDirV, ref _repeatTimerV, dt))
            MoveSelection(v);

        int h = (Input.IsActionPressed(ActRight) ? 1 : 0) - (Input.IsActionPressed(ActLeft) ? 1 : 0);
        _heldTimeH = h != 0 ? _heldTimeH + dt : 0f;
        if (Repeat(h, ref _repeatDirH, ref _repeatTimerH, dt))
        {
            // Holding speeds up big number changes.
            float mult = _heldTimeH > 2.0f ? 10f : _heldTimeH > 1.0f ? 4f : 1f;
            AdjustSelected(h, mult);
        }

        _valueRefreshTimer -= dt;
        if (_valueRefreshTimer <= 0f)
        {
            _valueRefreshTimer = 0.1f;
            RefreshValues();
        }
    }

    /// <summary>Tap = debug overlay, hold = console. Works for the gamepad button and F1.</summary>
    private void HandleDebugButton(float dt)
    {
        bool held = Input.IsActionPressed(Controls.InputActions.DebugToggle);
        if (held)
        {
            if (_debugHeldTime < 0f)
            {
                _debugHeldTime = 0f;
                _debugHoldConsumed = false;
                if (_open) // any press closes an open console
                {
                    SetOpen(false);
                    _debugHoldConsumed = true;
                }
            }
            _debugHeldTime += dt;
            if (!_debugHoldConsumed && _debugHeldTime >= HoldToOpenSeconds)
            {
                _debugHoldConsumed = true;
                SetOpen(true);
            }
        }
        else if (_debugHeldTime >= 0f)
        {
            if (!_debugHoldConsumed)
                DebugTapped?.Invoke();
            _debugHeldTime = -1f;
        }
    }

    private static bool Repeat(int dir, ref int lastDir, ref float timer, float dt)
    {
        if (dir == 0)
        {
            lastDir = 0;
            return false;
        }
        if (dir != lastDir)
        {
            lastDir = dir;
            timer = RepeatDelay;
            return true;
        }
        timer -= dt;
        if (timer > 0f)
            return false;
        timer = RepeatInterval;
        return true;
    }

    // ------------------------------------------------------------------ list behaviour

    private void ChangeCategory(int dir)
    {
        if (_categories.Count == 0)
            return;
        _categoryIndex = Mathf.PosMod(_categoryIndex + dir, _categories.Count);
        _selected = 0;
        _entriesDirty = true;
    }

    private void MoveSelection(int dir)
    {
        if (_visible.Count == 0)
            return;
        _selected = Mathf.PosMod(_selected + dir, _visible.Count);
        UpdateSelection();
    }

    private void ActivateSelected()
    {
        if (_selected < 0 || _selected >= _visible.Count)
            return;
        var entry = _visible[_selected];
        if (entry is DevVariable { Kind: not DevVarKind.Bool } variable)
        {
            variable.Run(Array.Empty<string>()); // print value + description
            return;
        }
        entry.Activate();
        NoteRecent(entry.Name);
        RefreshValues();
    }

    private void AdjustSelected(int dir, float mult)
    {
        if (_selected < 0 || _selected >= _visible.Count)
            return;
        var entry = _visible[_selected];
        entry.Adjust(dir, mult);
        if (entry is DevVariable)
            NoteRecent(entry.Name);
        RefreshValues();
    }

    private void RebuildList()
    {
        _entriesDirty = false;

        string current = _categories.ElementAtOrDefault(_categoryIndex) ?? CategoryAll;
        _categories.Clear();
        _categories.Add(CategoryAll);
        _categories.Add(CategoryRecent);
        _categories.AddRange(Entries.Values.Select(e => e.Category).Distinct().OrderBy(c => c));
        _categoryIndex = Math.Max(0, _categories.IndexOf(current));
        string cat = _categories[_categoryIndex];

        _visible.Clear();
        if (cat == CategoryRecent)
        {
            foreach (string n in Recent)
                if (Entries.TryGetValue(n, out var e))
                    _visible.Add(e);
        }
        else
        {
            _visible.AddRange(Entries.Values
                .Where(e => cat == CategoryAll || e.Category == cat)
                .OrderBy(e => e.Category).ThenBy(e => e.Name));
        }
        _selected = Mathf.Clamp(_selected, 0, Math.Max(0, _visible.Count - 1));

        // Tabs
        foreach (Node c in _tabs.GetChildren())
            c.QueueFree();
        for (int i = 0; i < _categories.Count; i++)
        {
            var tab = new Label { Text = _categories[i] };
            tab.AddThemeFontSizeOverride("font_size", 17);
            tab.Modulate = i == _categoryIndex ? new Color(1f, 0.85f, 0.3f) : new Color(0.6f, 0.62f, 0.66f);
            _tabs.AddChild(tab);
        }

        // Rows (reuse nodes where possible)
        while (_rows.Count < _visible.Count)
            _rows.Add(CreateRow(_rows.Count));
        for (int i = 0; i < _rows.Count; i++)
        {
            var (row, value) = _rows[i];
            bool used = i < _visible.Count;
            row.Visible = used;
            if (!used)
                continue;
            ((Label)row.GetChild(0).GetChild(0)).Text = _visible[i].Name;
            value.Text = _visible[i].DisplayValue;
        }

        UpdateSelection();
    }

    private (PanelContainer, Label) CreateRow(int index)
    {
        var row = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        row.AddThemeStyleboxOverride("panel", _rowStyle);
        var hb = new HBoxContainer();
        var name = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        name.AddThemeFontSizeOverride("font_size", 17);
        var value = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        value.AddThemeFontSizeOverride("font_size", 17);
        value.Modulate = new Color(0.55f, 0.85f, 1f);
        hb.AddChild(name);
        hb.AddChild(value);
        row.AddChild(hb);
        row.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true } mb)
            {
                _selected = index;
                UpdateSelection();
                if (mb.ButtonIndex == MouseButton.Left) ActivateSelected();
                else if (mb.ButtonIndex == MouseButton.WheelUp) AdjustSelected(+1, 1f);
                else if (mb.ButtonIndex == MouseButton.WheelDown) AdjustSelected(-1, 1f);
            }
        };
        _list.AddChild(row);
        return (row, value);
    }

    private void UpdateSelection()
    {
        for (int i = 0; i < _visible.Count; i++)
            _rows[i].row.AddThemeStyleboxOverride("panel", i == _selected ? _rowSelectedStyle : _rowStyle);

        if (_selected < _visible.Count)
        {
            var e = _visible[_selected];
            string extra = e switch
            {
                DevVariable { Kind: DevVarKind.Bool } => "   [Cross: toggle]",
                DevVariable dv => $"   [←/→ adjust, step {dv.Step:0.###}]",
                DevCommand c when c.Choices.Count > 0 => "   [←/→ choose, Cross: run]",
                _ => "   [Cross: run]",
            };
            _description.Text = $"{e.Name}: {e.Description}{extra}";
            _listScroll.EnsureControlVisible(_rows[_selected].row);
        }
        else
        {
            _description.Text = _categories.ElementAtOrDefault(_categoryIndex) == CategoryRecent
                ? "Nothing used yet. Commands you run show up here."
                : "No entries.";
        }
    }

    private void RefreshValues()
    {
        for (int i = 0; i < _visible.Count; i++)
            _rows[i].value.Text = _visible[i].DisplayValue;
    }

    // ------------------------------------------------------------------ keyboard line

    private void OnSubmitted(string text)
    {
        _input.Clear();
        if (string.IsNullOrWhiteSpace(text))
            return;
        _history.Insert(0, text);
        _historyIndex = -1;
        Execute(text);
        _entriesDirty = true;
    }

    private void BrowseHistory(int dir)
    {
        if (_history.Count == 0)
            return;
        _historyIndex = Mathf.Clamp(_historyIndex + dir, -1, _history.Count - 1);
        _input.Text = _historyIndex >= 0 ? _history[_historyIndex] : string.Empty;
        _input.CaretColumn = _input.Text.Length;
    }

    private void Autocomplete()
    {
        string prefix = _input.Text.Trim();
        var matches = Entries.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k).ToList();
        if (matches.Count == 0)
            return;
        if (matches.Count == 1)
        {
            _input.Text = matches[0] + " ";
        }
        else
        {
            // Extend to the longest common prefix and list options.
            string common = matches[0];
            foreach (string m in matches)
            {
                int n = 0;
                while (n < common.Length && n < m.Length && char.ToLowerInvariant(common[n]) == char.ToLowerInvariant(m[n]))
                    n++;
                common = common[..n];
            }
            _input.Text = common;
            Log(string.Join("   ", matches.Take(30)));
        }
        _input.CaretColumn = _input.Text.Length;
    }

    // ------------------------------------------------------------------ output

    private void FlushOutput()
    {
        if (PendingOutput.IsEmpty || _output is null)
            return;
        while (PendingOutput.TryDequeue(out var line))
        {
            _output.PushColor(line.color);
            _output.AddText(line.text);
            _output.Pop();
            _output.Newline();
        }
        while (_output.GetParagraphCount() > MaxOutputLines)
            _output.RemoveParagraph(0);
    }

    public void ClearOutput() => _output.Clear();

    // ------------------------------------------------------------------ hints

    private void UpdateHints()
    {
        var family = InputDeviceTracker.Instance?.ActiveGamepadFamily ?? GamepadFamily.None;
        _hints.Text = family switch
        {
            GamepadFamily.PlayStation => "D-pad select   ←/→ adjust (hold = faster)   ✕ run/toggle   L1/R1 category   ○ close",
            GamepadFamily.Nintendo => "D-pad select   ←/→ adjust (hold = faster)   B run/toggle   L/R category   A close",
            GamepadFamily.None => "Type a command + Enter   Tab autocomplete   ↑/↓ history   click a row   ` or Esc close",
            _ => "D-pad select   ←/→ adjust (hold = faster)   A run/toggle   LB/RB category   B close",
        };
    }

    // ------------------------------------------------------------------ construction

    private void BuildUi()
    {
        _rowStyle = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.03f), ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 2, ContentMarginBottom = 2 };
        _rowSelectedStyle = (StyleBoxFlat)_rowStyle.Duplicate();
        _rowSelectedStyle.BgColor = new Color(0.25f, 0.45f, 0.85f, 0.55f);

        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        panel.AnchorBottom = 0.62f;
        panel.OffsetLeft = 24; panel.OffsetRight = -24; panel.OffsetTop = 24;
        var bg = new StyleBoxFlat
        {
            BgColor = new Color(0.04f, 0.05f, 0.07f, 0.94f),
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8, CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            BorderWidthBottom = 2, BorderColor = new Color(0.25f, 0.45f, 0.85f),
        };
        panel.AddThemeStyleboxOverride("panel", bg);
        _root.AddChild(panel);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 8);
        panel.AddChild(vb);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 18);
        var title = new Label { Text = "DEV CONSOLE" };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.Modulate = new Color(0.45f, 0.65f, 1f);
        header.AddChild(title);
        _tabs = new HBoxContainer();
        _tabs.AddThemeConstantOverride("separation", 16);
        header.AddChild(_tabs);
        vb.AddChild(header);

        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 12);
        vb.AddChild(split);

        _listScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsStretchRatio = 0.9f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        split.AddChild(_listScroll);
        _list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 1);
        _listScroll.AddChild(_list);

        _output = new RichTextLabel
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ScrollFollowing = true,
            SelectionEnabled = true,
            FocusMode = Control.FocusModeEnum.None,
        };
        _output.AddThemeFontSizeOverride("normal_font_size", 15);
        split.AddChild(_output);

        _description = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _description.AddThemeFontSizeOverride("font_size", 16);
        _description.Modulate = new Color(0.85f, 0.85f, 0.75f);
        vb.AddChild(_description);

        _input = new LineEdit { PlaceholderText = "type a command (Tab completes, 'help' lists all)" };
        _input.AddThemeFontSizeOverride("font_size", 17);
        _input.TextSubmitted += OnSubmitted;
        vb.AddChild(_input);

        _hints = new Label();
        _hints.AddThemeFontSizeOverride("font_size", 15);
        _hints.Modulate = new Color(0.6f, 0.62f, 0.66f);
        vb.AddChild(_hints);

        if (InputDeviceTracker.Instance is { } tracker)
            tracker.DeviceChanged += UpdateHints;
        UpdateHints();
    }
}
