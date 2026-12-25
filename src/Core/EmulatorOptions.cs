using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

/// <summary>The titled groups of an emulator's page, in the page's order (Texts key "Group." + name).</summary>
public enum OptionGroup { Picture, Controller, Games }

/// <summary>One emulator option: its key in unified-emulator-setup.json, its Texts key, default, and whether a game can change it.</summary>
public sealed record EmulatorOption(string Key, string Text, OptionGroup Group, bool Default, bool PerGame, string On = "Yes", string Off = "No");

/// <summary>An emulator the plugin sets up, with its options (Kind as in <see cref="GameControls"/>).</summary>
public sealed record EmulatorEntry(string Kind, string Name, IReadOnlyList<EmulatorOption> Options);

/// <summary>
/// The emulator setup options, by emulator: each emulator's defaults live in unified-emulator-setup.json and a game
/// can override the ones marked PerGame in game-options.json (see <see cref="GameOptions"/>).
/// </summary>
public static class EmulatorOptions
{
    public static readonly IReadOnlyList<EmulatorEntry> Emulators =
    [
        // RetroArch's options are for every game: SDL pads, the gyro light gun, FBNeo, the stick, ST-V's test menu, MS-DOS zips and,
        // last, beside the video driver on the page, the picture's: PGXP and VSync. Its 3D
        // resolution is chosen per platform (see RetroArchResolution).
        new(GameControls.RetroArch, "RetroArch",
        [
            new("RetroArchSdlFallback", "RetroArchSdlFallback", OptionGroup.Controller, false, false),
            new("RetroArchGyroAim", "RetroArchGyroAim", OptionGroup.Controller, true, false),
            new("RetroArchFbneoStrict", "RetroArchFbneoStrict", OptionGroup.Games, false, false),
            new("RetroArchStickDpad", "RetroArchStickDpad", OptionGroup.Controller, true, false),
            new("RetroArchFbneoModern", "RetroArchFbneoModern", OptionGroup.Controller, false, false),
            new("RetroArchStvService", "RetroArchStvService", OptionGroup.Controller, true, false),
            new("RetroArchDosTap", "RetroArchDosTap", OptionGroup.Controller, true, false),
            new("RetroArchDosConf", "RetroArchDosConf", OptionGroup.Games, true, false),
            new("RetroArchDosExit", "RetroArchDosExit", OptionGroup.Games, true, false),
            new("RetroArchPgxp", "RetroArchPgxp", OptionGroup.Picture, true, false),
            new("RetroArchVSync", "OptVSync", OptionGroup.Picture, true, false)
        ]),
        new(GameControls.Model2, "Model 2 Emulator",
            [new("Model2Fullscreen", "Model2Fullscreen", OptionGroup.Picture, true, false), new("FindRoms", "FindRoms", OptionGroup.Games, true, false), new("Model2Widescreen", "Model2Widescreen", OptionGroup.Picture, false, true),
             new("Model2VSync", "Model2VSync", OptionGroup.Picture, true, false), new("Model2GyroAim", "Model2GyroAim", OptionGroup.Controller, true, false),
             new("Model2TestHold", "OptTestHold", OptionGroup.Controller, true, false)]),
        new(GameControls.Supermodel, "Supermodel",
            [new("SupermodelFullscreen", "SupermodelFullscreen", OptionGroup.Picture, true, false), new("SupermodelWidescreen", "SupermodelWidescreen", OptionGroup.Picture, false, true), new("SupermodelVibration", "SupermodelVibration", OptionGroup.Controller, true, false),
             new("SupermodelGyroAim", "RetroArchGyroAim", OptionGroup.Controller, true, false), new("SupermodelTestHold", "OptTestHold", OptionGroup.Controller, true, false)]),
        new(GameControls.Dolphin, "Dolphin", Console("Dolphin")),
        new(GameControls.Pcsx2, "PCSX2", Console("Pcsx2")),
        new(GameControls.Ryujinx, "Ryujinx",
        [
            new("RyujinxFullscreen", "OptFullscreen", OptionGroup.Picture, true, false),
            new("RyujinxSharp", "RyujinxSharp", OptionGroup.Picture, true, true, "ResolutionScreen", "ResolutionNative"),
            new("RyujinxQuietExit", "OptQuietExit", OptionGroup.Games, true, false)
        ]),
        new(GameControls.Cemu, "Cemu",
        [
            new("CemuFullscreen", "OptFullscreen", OptionGroup.Picture, true, false),
            new("CemuSharp", "CemuSharp", OptionGroup.Picture, true, true, "ResolutionScreen", "ResolutionNative"),
            new("CemuVSync", "OptVSync", OptionGroup.Picture, true, true)
        ]),
        // Eden's full screen comes from its command line (-f), so it has no switch here.
        new(GameControls.Eden, "Eden",
        [
            new("EdenSharp", "EdenSharp", OptionGroup.Picture, true, true, "ResolutionScreen", "ResolutionNative"),
            new("EdenDocked", "EdenDocked", OptionGroup.Picture, true, true, "ModeDocked", "ModeHandheld"),
            new("EdenQuietExit", "OptQuietExit", OptionGroup.Games, true, false)
        ])
    ];

    private static EmulatorOption[] Console(string prefix) =>
    [
        new(prefix + "Fullscreen", "OptFullscreen", OptionGroup.Picture, true, false),
        new(prefix + "Sharp", "OptSharp", OptionGroup.Picture, true, true, "ResolutionScreen", "ResolutionNative"),
        new(prefix + "VSync", "OptVSync", OptionGroup.Picture, true, true),
        new(prefix + "QuietExit", "OptQuietExit", OptionGroup.Games, true, false),
        new(prefix + "Widescreen", prefix == "Dolphin" ? "OptWidescreenDolphin" : "OptWidescreenPcsx2", OptionGroup.Picture, false, true),
        // Dolphin runs the Triforce arcade games.
        .. prefix == "Dolphin" ? new[] { new EmulatorOption("DolphinTestHold", "OptTestHoldTriforce", OptionGroup.Controller, true, false) } : []
    ];

    /// <summary>
    /// The option for Start held 2 s opening the test menu (see <see cref="TestHold"/>) of an arcade emulator; null for
    /// the others.
    /// </summary>
    public static string? TestHoldKey(string? executableName) => Path.GetFileName(executableName ?? "").ToLowerInvariant() switch
    {
        "emulator.exe" or "emulator_multicpu.exe" => "Model2TestHold",
        "supermodel.exe" => "SupermodelTestHold",
        "dolphin.exe" => "DolphinTestHold",
        _ => null
    };

    /// <summary>Every option key with its default, for <see cref="PluginSettings"/>.</summary>
    public static IEnumerable<(string Key, bool Default)> All =>
        Emulators.SelectMany(emulator => emulator.Options).Select(option => (option.Key, option.Default));

    /// <summary>
    /// The option that lets a gyro pad aim this emulator's light-gun games (the same text in each emulator's page);
    /// null for the emulators without them.
    /// </summary>
    public static string? GyroAimKey(string? executableName) => Path.GetFileName(executableName ?? "").ToLowerInvariant() switch
    {
        "retroarch.exe" => "RetroArchGyroAim",
        "emulator.exe" or "emulator_multicpu.exe" => "Model2GyroAim",
        "supermodel.exe" => "SupermodelGyroAim",
        _ => null
    };

    /// <summary>The switch all of these shared before each emulator had its own (see <see cref="ResolutionKey"/>).</summary>
    public const string OldResolutionKey = "MatchDesktopResolution";

    /// <summary>The options the old shared switch became (RetroArch's is now per platform); a file that still has it gives them its value.</summary>
    public static readonly IReadOnlyList<string> ResolutionKeys = ["Model2Fullscreen", "SupermodelFullscreen"];

    /// <summary>
    /// The option that lets the plugin set this emulator's resolution (see <see cref="DisplayResolution.Prepare"/>):
    /// full screen at the screen's size in the Model 2 Emulator and Supermodel, Flycast's internal resolution in
    /// RetroArch. Null for the emulators with their own display options.
    /// </summary>
    public static string? ResolutionKey(string? executableName) => Path.GetFileName(executableName ?? "").ToLowerInvariant() switch
    {
        "emulator.exe" or "emulator_multicpu.exe" => "Model2Fullscreen",
        "supermodel.exe" => "SupermodelFullscreen",
        _ => null
    };

    public static EmulatorEntry? For(string? kind) => Emulators.FirstOrDefault(emulator => emulator.Kind == kind);

    /// <summary>The value for one game: the game's own choice when it has one, else the emulator's default.</summary>
    public static bool Value(PluginSettings settings, IReadOnlyDictionary<string, bool> game, string key) =>
        game.TryGetValue(key, out var own) ? own : settings.Get(key);

    /// <summary>
    /// A per-game option a game cannot change: the Texts key of the reason, or null. Gun games stay 4:3: in Model 2
    /// their gun still aims in 4:3 when the widescreen script draws the 3D wider, and Supermodel's widescreen hack
    /// is kept off them for the same reason.
    /// </summary>
    public static string? Fixed(string kind, string rom, string key) =>
        kind == GameControls.Model2 && key == "Model2Widescreen" && Model2Input.IsShooter(rom) ? "Model2GunFourThree"
        : kind == GameControls.Supermodel && key == "SupermodelWidescreen" && SupermodelProfile.IsGun(rom) ? "SupermodelGunFourThree"
        : null;

    /// <summary>Dolphin's or PCSX2's display choices for one game.</summary>
    public static ConsoleDisplay Display(PluginSettings settings, IReadOnlyDictionary<string, bool> game, string kind)
    {
        var prefix = kind == GameControls.Dolphin ? "Dolphin" : kind == GameControls.Ryujinx ? "Ryujinx"
            : kind == GameControls.Cemu ? "Cemu" : kind == GameControls.Eden ? "Eden" : "Pcsx2";
        bool Get(string name) => Value(settings, game, prefix + name);
        if (kind == GameControls.Eden)
            return new ConsoleDisplay(true, Get("Sharp"), true, Get("QuietExit"), Docked: Get("Docked"));
        if (kind == GameControls.Cemu)
            return new ConsoleDisplay(Get("Fullscreen"), Get("Sharp"), Get("VSync"), true);
        if (kind == GameControls.Ryujinx)
            return new ConsoleDisplay(Get("Fullscreen"), Get("Sharp"), true, Get("QuietExit"));
        return new ConsoleDisplay(Get("Fullscreen"), Get("Sharp"), Get("VSync"), Get("QuietExit"), Get("Widescreen"),
            // Dolphin's widescreen: the game's code, or else the Widescreen Hack (see DisplayResolution.DolphinWideGame).
            kind == GameControls.Dolphin && Get("Widescreen"));
    }
}

/// <summary>
/// Per-game emulator options in Plugins\UnifiedEmulatorSetup\game-options.json, only the ones that differ from the
/// emulator's default: { "pcsx2/gt4": { "Pcsx2Widescreen": true } }. Keys as in <see cref="GameControls.Key"/>.
/// </summary>
public static class GameOptions
{
    public const string FileName = "game-options.json";

    private static readonly HashSet<string> PerGame =
        EmulatorOptions.Emulators.SelectMany(emulator => emulator.Options).Where(option => option.PerGame)
            .Select(option => option.Key).ToHashSet();

    public static Dictionary<string, Dictionary<string, bool>> ReadAll(string path)
    {
        try
        {
            var all = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, bool>>>(File.ReadAllText(path)) ?? [] : [];
            return all.ToDictionary(entry => entry.Key.ToLowerInvariant(),
                entry => entry.Value.Where(pair => PerGame.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));
        }
        catch (Exception ex) when (ex is JsonException or IOException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>One game's own choices (none when it has none or the game is unknown).</summary>
    public static Dictionary<string, bool> Read(string pluginDirectory, string? executablePath, string? gamePath) =>
        GameControls.EmulatorFor(executablePath) is { } kind && Path.GetFileNameWithoutExtension(gamePath) is { Length: > 0 } rom
            ? ReadAll(Path.Combine(pluginDirectory, FileName)).GetValueOrDefault(GameControls.Key(kind, rom)) ?? [] : [];

    /// <summary>Replaces the file; games without choices are left out, and with none at all the file goes.</summary>
    public static void WriteAll(string path, IReadOnlyDictionary<string, Dictionary<string, bool>> games)
    {
        var kept = games.Select(entry => (entry.Key, Map: entry.Value.Where(pair => PerGame.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value)))
            .Where(entry => entry.Map.Count > 0).ToDictionary(entry => entry.Key, entry => entry.Map);
        if (kept.Count == 0)
        {
            File.Delete(path);
            return;
        }
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(kept, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }
}
