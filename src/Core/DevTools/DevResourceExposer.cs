using System.Text;
using Godot;

namespace Peacekeeper.Core.DevTools;

/// <summary>
/// Exposes every exported number/bool on a settings Resource as console variables, plus
/// <c>prefix.reset</c>, <c>prefix.print</c> and <c>prefix.save</c>. Uses Godot's own property
/// list (no .NET reflection), so it stays friendly to AOT/console builds.
///
/// One line gives a new feature full console tuning:
/// <code>DevResourceExposer.Expose("player", "Player", settings, owner: this);</code>
/// </summary>
public static class DevResourceExposer
{
    private const int UsageScriptVariable = (int)PropertyUsageFlags.ScriptVariable;
    private const int UsageEditor = (int)PropertyUsageFlags.Editor;

    public static void Expose<T>(string prefix, string category, T resource, object owner) where T : Resource, new()
    {
        foreach (var prop in resource.GetPropertyList())
        {
            int usage = prop["usage"].AsInt32();
            if ((usage & UsageScriptVariable) == 0 || (usage & UsageEditor) == 0)
                continue;

            string propName = prop["name"].AsString();
            var type = (Variant.Type)prop["type"].AsInt32();
            DevVarKind? kind = type switch
            {
                Variant.Type.Bool => DevVarKind.Bool,
                Variant.Type.Int => DevVarKind.Int,
                Variant.Type.Float => DevVarKind.Float,
                _ => null,
            };
            if (kind is null)
                continue;

            float min = float.NegativeInfinity, max = float.PositiveInfinity, step = 0f;
            if ((PropertyHint)prop["hint"].AsInt32() == PropertyHint.Range)
            {
                var parts = prop["hint_string"].AsString().Split(',');
                if (parts.Length >= 2)
                {
                    float.TryParse(parts[0], global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out min);
                    float.TryParse(parts[1], global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out max);
                }
                if (parts.Length >= 3)
                    float.TryParse(parts[2], global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out step);
            }

            var name = new StringName(propName);
            DevConsole.Variable($"{prefix}.{ToSnake(propName)}", $"{category} setting {propName}.", category, kind.Value,
                () => resource.Get(name), v => resource.Set(name, v), min, max, step, owner);
        }

        DevConsole.Command($"{prefix}.reset", $"Restore {category} settings to the last saved values (or code defaults if never saved).", category, _ =>
        {
            Resource defaults = !string.IsNullOrEmpty(resource.ResourcePath)
                ? ResourceLoader.Load(resource.ResourcePath, null, ResourceLoader.CacheMode.Ignore) ?? new T()
                : new T();
            foreach (var prop in defaults.GetPropertyList())
            {
                if ((prop["usage"].AsInt32() & UsageScriptVariable) != 0)
                    resource.Set(prop["name"].AsStringName(), defaults.Get(prop["name"].AsStringName()));
            }
            DevConsole.Log($"{category} settings restored.");
        }, owner: owner);

        DevConsole.Command($"{prefix}.print", $"Print all {category} settings (copy them to send to the dev team).", category, _ =>
        {
            var sb = new StringBuilder();
            foreach (var e in DevConsole.AllEntries)
                if (e is DevVariable && e.Name.StartsWith(prefix + ".") && ReferenceEquals(e.Owner, owner))
                    sb.Append(e.Name).Append(" = ").Append(e.DisplayValue).Append('\n');
            DevConsole.Log(sb.ToString().TrimEnd());
        }, owner: owner);

        DevConsole.Command($"{prefix}.save", $"Save current {category} settings into {resource.ResourcePath} (editor runs only).", category, _ =>
        {
            if (string.IsNullOrEmpty(resource.ResourcePath))
            {
                DevConsole.Error("These settings are not stored in a file.");
                return;
            }
            if (!OS.HasFeature("editor"))
            {
                DevConsole.Error("Saving only works when running from the Godot editor.");
                return;
            }
            var err = ResourceSaver.Save(resource, resource.ResourcePath);
            if (err == global::Godot.Error.Ok)
                DevConsole.Log($"Saved {resource.ResourcePath}. Commit it to keep these values.");
            else
                DevConsole.Error($"Save failed: {err}");
        }, owner: owner);
    }

    /// <summary>WalkSpeed → walk_speed.</summary>
    public static string ToSnake(string pascal)
    {
        var sb = new StringBuilder(pascal.Length + 8);
        for (int i = 0; i < pascal.Length; i++)
        {
            char c = pascal[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && (char.IsLower(pascal[i - 1]) || (i + 1 < pascal.Length && char.IsLower(pascal[i + 1]))))
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }
}
