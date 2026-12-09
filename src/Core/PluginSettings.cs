using System.Text.Json;
using System.Text.Json.Nodes;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Reads and writes the on/off switches in unified-emulator-setup.json for the settings window, keeping every other
/// value in the file (EmulatorId, device fields, options this version does not know) exactly as it was.
/// </summary>
public sealed class PluginSettings
{
    public const string FileName = "unified-emulator-setup.json";

    /// <summary>The switches the window shows, with the value each one has when the file leaves it out.</summary>
    public static readonly IReadOnlyList<(string Key, bool Default)> Switches =
    [
        ("Enabled", false),
        ("RetroBatHotkeys", false),
        ("RetroArchDirectExit", false),
        ("RetroArchSdlFallback", false),
        ("BigBoxSdlNavigation", true),
        ("RetroArchGyroAim", true)
    ];

    /// <summary>The emulator setup switches (their own tab), on or off whether or not the controller part is.</summary>
    public static readonly IReadOnlyList<(string Key, bool Default)> EmulatorSwitches = EmulatorOptions.All.ToList();

    private readonly JsonObject root;

    private PluginSettings(JsonObject root) => this.root = root;

    public string? EmulatorId => root["EmulatorId"]?.GetValue<string>();

    public static PluginSettings Load(string directory)
    {
        var path = Path.Combine(directory, FileName);
        if (!File.Exists(path))
            return new PluginSettings(new JsonObject());
        return new PluginSettings(JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException($"Expected a {FileName} settings object."));
    }

    public bool Get(string key) =>
        root[key] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : Fallback(key);

    public void Set(string key, bool value)
    {
        _ = Fallback(key);
        root[key] = value;
    }

    private static bool Fallback(string key)
    {
        foreach (var (name, fallback) in Switches.Concat(EmulatorSwitches))
            if (name == key)
                return fallback;
        throw new ArgumentOutOfRangeException(nameof(key), key, "Not a switch the settings window manages.");
    }

    public void Save(string directory)
    {
        var path = Path.Combine(directory, FileName);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>The plugin's own files from when it was called Controller Manager, given their new names.</summary>
public static class OldPluginNames
{
    private const string OldPrefix = "controller-manager", NewPrefix = "unified-emulator-setup";

    /// <summary>
    /// Renames controller-manager*.json (and the log and the other files with that prefix) in the plugin folder to
    /// unified-emulator-setup*, keeping a file that already has the new name. Returns the files renamed.
    /// </summary>
    public static IReadOnlyList<string> Migrate(string directory)
    {
        var renamed = new List<string>();
        if (!Directory.Exists(directory))
            return renamed;
        foreach (var file in Directory.GetFiles(directory, OldPrefix + "*"))
        {
            var target = Path.Combine(directory, NewPrefix + Path.GetFileName(file)[OldPrefix.Length..]);
            if (File.Exists(target))
                continue;
            try
            {
                File.Move(file, target);
                renamed.Add(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        return renamed;
    }
}
