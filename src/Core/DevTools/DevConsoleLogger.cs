using Godot;

namespace Peacekeeper.Core.DevTools;

/// <summary>
/// Mirrors engine output (prints, warnings, errors, script errors) into the dev console,
/// so problems are visible in-game without the editor. Called from any thread; the
/// console queues messages thread-safely.
/// </summary>
public partial class DevConsoleLogger : Logger
{
    private static DevConsoleLogger? _installed;

    public static void Install()
    {
        if (_installed is not null)
            return;
        _installed = new DevConsoleLogger();
        OS.AddLogger(_installed);
    }

    public override void _LogMessage(string message, bool error)
    {
        string text = message.TrimEnd('\n', '\r');
        if (text.Length == 0)
            return;
        if (error) DevConsole.Error(text);
        else DevConsole.Log(text);
    }

    public override void _LogError(string function, string file, int line, string code, string rationale,
        bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        string msg = string.IsNullOrEmpty(rationale) ? code : rationale;
        string where = $"{System.IO.Path.GetFileName(file)}:{line}";
        if (errorType == (int)ErrorType.Warning)
            DevConsole.Warn($"WARNING: {msg}  ({where})");
        else
            DevConsole.Error($"ERROR: {msg}  ({where})");
    }
}
