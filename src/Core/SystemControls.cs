using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Button changes per system, made in the Buttons tab by pressing a pad button for a console button, in
/// Plugins\UnifiedEmulatorSetup\system-controls.json: { "playstation": { "b": "r", "r": "b" } } means, as in
/// game-controls.json, that the control RetroArch's layout puts on RetroPad B is played with R (and the other way
/// round: a change is always a swap, so no button is lost). Only buttons move, never sticks, the d-pad or pedals.
/// Every game of the system gets them from the next launch; a game's own changes (see <see cref="GameControls"/>) win.
/// </summary>
public static class SystemControls
{
    public const string FileName = "system-controls.json";
    public const string Arcade = "arcade";

    /// <summary>The player's pad buttons (Xbox positions, as in <see cref="ButtonLayouts.Sources"/>) and their RetroPad inputs.</summary>
    private static readonly Dictionary<string, string> RetroPadOf = new()
    {
        ["a"] = "b", ["b"] = "a", ["x"] = "y", ["y"] = "x", ["lb"] = "l", ["rb"] = "r", ["lt"] = "l2", ["rt"] = "r2",
        ["ls"] = "l3", ["rs"] = "r3", ["view"] = "select", ["menu"] = "start"
    };

    private static readonly Dictionary<string, string> PadOf = RetroPadOf.ToDictionary(entry => entry.Value, entry => entry.Key);

    // Console buttons read as analogue in their emulator: a button change would move only half of them.
    private static readonly HashSet<(string Art, string Target)> Analogue =
        [("gc", "L"), ("gc", "R"), ("arcade-drive", "gas"), ("arcade-drive", "brake")];

    /// <summary>The pad buttons a change can be made with (Xbox positions).</summary>
    public static IReadOnlyCollection<string> PadButtons => RetroPadOf.Keys;

    /// <summary>The system a layout belongs to: the console's name, or one for every arcade panel (they are the same buttons).</summary>
    public static string Key(ButtonLayout layout) =>
        ButtonLayouts.Arcade.Contains(layout) ? Arcade : layout.Name.ToLowerInvariant();

    /// <summary>The system of a launch, from LaunchBox's platform name and the emulator; null for systems with no layout.</summary>
    public static string? SystemFor(string? platform, string? executable)
    {
        if (Path.GetFileName(executable ?? "").ToLowerInvariant() is "emulator.exe" or "emulator_multicpu.exe" or "supermodel.exe")
            return Arcade;
        var name = (platform ?? "").ToLowerInvariant();
        bool Has(params string[] parts) => parts.Any(name.Contains);
        return Has("arcade", "model 2", "model 3", "naomi", "atomiswave", "triforce", "neo geo", "mame", "cps") ? Arcade
            : Has("super nintendo", "super famicom", "snes") ? "snes"
            : Has("nintendo entertainment system", "famicom") || name == "nes" ? "nes"
            : Has("master system") ? "master system"
            : Has("genesis", "mega drive", "megadrive") ? "mega drive"
            : Has("nintendo 64") ? "nintendo 64"
            : Has("playstation 2") ? "playstation 2"
            : Has("playstation") && !Has("playstation 3", "playstation 4", "playstation 5", "portable", "vita") ? "playstation"
            : Has("gamecube") ? "gamecube"
            : Has("wii") && !Has("wii u") ? "wii"
            : null;
    }

    /// <summary>
    /// Whether the console button <paramref name="target"/>, pressed by default with the pad's <paramref name="source"/>,
    /// can be given another pad button: buttons only (the sticks only as L3/R3 clicks), not the d-pad or analogue pedals.
    /// </summary>
    public static bool CanChange(ButtonLayout layout, string target, string source) =>
        RetroPadOf.ContainsKey(source)
        && (source is not ("ls" or "rs") || target is "l3" or "r3")
        && !Analogue.Contains((layout.Art, target));

    /// <summary>The pad button that now does what <paramref name="source"/> does by default (Xbox positions).</summary>
    public static string Actual(IReadOnlyDictionary<string, string> remap, string source) =>
        RetroPadOf.TryGetValue(source, out var input) && remap.TryGetValue(input, out var to) && PadOf.TryGetValue(to, out var pad)
            ? pad : source;

    /// <summary>
    /// The changes after the player pressed <paramref name="pressed"/> for what <paramref name="source"/> does by default:
    /// that one moves to the pressed button and whatever the pressed button did moves to the button it had.
    /// </summary>
    public static Dictionary<string, string> Assign(IReadOnlyDictionary<string, string> remap, string source, string pressed)
    {
        var result = new Dictionary<string, string>(remap);
        if (!RetroPadOf.TryGetValue(source, out var input) || !RetroPadOf.TryGetValue(pressed, out var wanted))
            return result;
        string Now(string id) => result.TryGetValue(id, out var to) ? to : id;
        var current = Now(input);
        if (current == wanted)
            return result;
        var other = PadOf.Keys.First(id => Now(id) == wanted);
        result[input] = wanted;
        result[other] = current;
        foreach (var same in result.Where(entry => entry.Key == entry.Value).Select(entry => entry.Key).ToList())
            result.Remove(same);
        return result;
    }

    /// <summary>The system's changes with the game's own on top.</summary>
    public static Dictionary<string, string> Merge(IReadOnlyDictionary<string, string> system, IReadOnlyDictionary<string, string> game)
    {
        var merged = new Dictionary<string, string>(system);
        foreach (var (from, to) in game)
            merged[from] = to;
        return merged;
    }

    public static Dictionary<string, Dictionary<string, string>> ReadAll(string path)
    {
        try
        {
            var all = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path)) ?? [] : [];
            return all.ToDictionary(entry => entry.Key.ToLowerInvariant(), entry => Valid(entry.Value));
        }
        catch (Exception ex) when (ex is JsonException or IOException or ArgumentException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static Dictionary<string, string> Read(string path, string? system) =>
        system is null ? [] : ReadAll(path).GetValueOrDefault(system) ?? [];

    /// <summary>Replaces the file; systems without changes are left out.</summary>
    public static void WriteAll(string path, IReadOnlyDictionary<string, Dictionary<string, string>> systems)
    {
        var kept = systems.Select(entry => (entry.Key, Map: Valid(entry.Value)))
            .Where(entry => entry.Map.Count > 0).ToDictionary(entry => entry.Key, entry => entry.Map);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(kept, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }

    private static Dictionary<string, string> Valid(IReadOnlyDictionary<string, string> map) =>
        map.Where(pair => pair.Key != pair.Value && PadOf.ContainsKey(pair.Key) && PadOf.ContainsKey(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
}

/// <summary>The names printed on the player's pad, by its kind as the helper reports it (xbox, nintendo, playstation).</summary>
public static class PadNames
{
    public static string Of(string? kind, string id) => (kind, id) switch
    {
        ("nintendo", "a") => "B", ("nintendo", "b") => "A", ("nintendo", "x") => "Y", ("nintendo", "y") => "X",
        ("nintendo", "lb") => "L", ("nintendo", "rb") => "R", ("nintendo", "lt") => "ZL", ("nintendo", "rt") => "ZR",
        ("nintendo", "view") => "−", ("nintendo", "menu") => "+",
        ("playstation", "a") => "✕", ("playstation", "b") => "○", ("playstation", "x") => "□", ("playstation", "y") => "△",
        ("playstation", "lb") => "L1", ("playstation", "rb") => "R1", ("playstation", "lt") => "L2", ("playstation", "rt") => "R2",
        ("playstation", "view") => "Select", ("playstation", "menu") => "Start",
        (_, "ls") => "L3", (_, "rs") => "R3", (_, "view") => "View", (_, "menu") => "Menu",
        _ => id.ToUpperInvariant()
    };

    /// <summary>The button in the helper's "button &lt;id&gt;" line (Xbox positions), or null for none or another line.</summary>
    public static string? FromHelper(string line) =>
        line.StartsWith("button ", StringComparison.Ordinal) && line[7..].Trim() is var id
        && (SystemControls.PadButtons.Contains(id) || id == "dpad") ? id : null;

    /// <summary>The pad's kind in the helper's "kind &lt;kind&gt;" line, or null.</summary>
    public static string? KindFromHelper(IEnumerable<string>? lines) =>
        lines?.FirstOrDefault(line => line.StartsWith("kind ", StringComparison.Ordinal))?[5..].Trim() is { Length: > 0 } kind
        && kind != "none" ? kind : null;
}
