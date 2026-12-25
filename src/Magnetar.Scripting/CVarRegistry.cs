namespace Magnetar.Scripting;

/// <summary>
/// Fast console variable &amp; command registry supporting typed live tweaking and prefix autocomplete.
/// </summary>
public sealed class CVarRegistry
{
    private abstract class Entry(string name, string description)
    {
        public string Name { get; } = name;
        public string Description { get; } = description;
        public abstract string GetValueString();
        public abstract bool TrySetFromString(string valueText);
    }

    private sealed class FloatEntry(string name, string desc, float defaultValue, float min, float max) : Entry(name, desc)
    {
        public float Value { get; private set; } = Math.Clamp(defaultValue, min, max);
        public override string GetValueString() => Value.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
        public override bool TrySetFromString(string valueText)
        {
            if (!float.TryParse(valueText, System.Globalization.CultureInfo.InvariantCulture, out float parsed))
            {
                return false;
            }
            Value = Math.Clamp(parsed, min, max);
            return true;
        }
    }

    private sealed class IntEntry(string name, string desc, int defaultValue, int min, int max) : Entry(name, desc)
    {
        public int Value { get; private set; } = Math.Clamp(defaultValue, min, max);
        public override string GetValueString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public override bool TrySetFromString(string valueText)
        {
            if (!int.TryParse(valueText, System.Globalization.CultureInfo.InvariantCulture, out int parsed))
            {
                return false;
            }
            Value = Math.Clamp(parsed, min, max);
            return true;
        }
    }

    private sealed class BoolEntry(string name, string desc, bool defaultValue) : Entry(name, desc)
    {
        public bool Value { get; private set; } = defaultValue;
        public override string GetValueString() => Value ? "true" : "false";
        public override bool TrySetFromString(string valueText)
        {
            if (valueText is "1" || valueText.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                Value = true;
                return true;
            }
            if (valueText is "0" || valueText.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                Value = false;
                return true;
            }
            return false;
        }
    }

    private readonly Dictionary<string, Entry> _cvars = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Action<string[]>> _commands = new(StringComparer.OrdinalIgnoreCase);

    public void RegisterFloat(string name, float defaultValue, string description = "", float min = float.MinValue, float max = float.MaxValue) =>
        _cvars[name] = new FloatEntry(name, description, defaultValue, min, max);

    public void RegisterInt(string name, int defaultValue, string description = "", int min = int.MinValue, int max = int.MaxValue) =>
        _cvars[name] = new IntEntry(name, description, defaultValue, min, max);

    public void RegisterBool(string name, bool defaultValue, string description = "") =>
        _cvars[name] = new BoolEntry(name, description, defaultValue);

    public void RegisterCommand(string name, Action<string[]> handler) =>
        _commands[name] = handler;

    public float GetFloat(string name) => ((FloatEntry)_cvars[name]).Value;
    public int GetInt(string name) => ((IntEntry)_cvars[name]).Value;
    public bool GetBool(string name) => ((BoolEntry)_cvars[name]).Value;

    /// <summary>Executes a console line (either a command or <c>&lt;cvar&gt; [value]</c>).</summary>
    public (bool Success, string Output) Execute(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return (false, string.Empty);
        }

        string[] parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string key = parts[0];

        if (_commands.TryGetValue(key, out Action<string[]>? cmd))
        {
            cmd(parts.Length > 1 ? parts[1..] : []);
            return (true, $"Executed '{key}'.");
        }

        if (_cvars.TryGetValue(key, out Entry? entry))
        {
            if (parts.Length == 1)
            {
                return (true, $"{entry.Name} = {entry.GetValueString()}");
            }

            if (entry.TrySetFromString(parts[1]))
            {
                return (true, $"{entry.Name} = {entry.GetValueString()}");
            }

            return (false, $"Invalid value '{parts[1]}' for '{entry.Name}'.");
        }

        return (false, $"Unknown command or CVar '{key}'.");
    }

    /// <summary>Returns matching CVar/command names for console autocomplete.</summary>
    public string[] Suggest(string prefix)
    {
        var results = new List<string>();
        foreach (string k in _cvars.Keys)
        {
            if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(k);
            }
        }
        foreach (string k in _commands.Keys)
        {
            if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(k);
            }
        }
        results.Sort(StringComparer.OrdinalIgnoreCase);
        return [.. results];
    }
}
