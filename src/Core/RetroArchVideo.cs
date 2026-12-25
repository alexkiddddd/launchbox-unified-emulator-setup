using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// RetroArch's picture, the way RetroArch itself stores it: the video driver in retroarch.cfg, a shader preset per
/// core (config\Core\Core.slangp, what "Save core preset" writes) or for every core (config\global.slangp), and
/// FBNeo's "allow patched romsets" core option.
/// </summary>
public static class RetroArchVideo
{
    public const string DriverKey = "RetroArchVideoDriver", ShadersKey = "RetroArchShaders", PlatformShadersKey = "RetroArchPlatformShaders";

    /// <summary>The key, in the shader choices, of the preset for the cores without their own.</summary>
    public const string AllCores = "*";

    /// <summary>The choice that shows the picture with no shader.</summary>
    public const string None = "none";

    public const string FbneoCore = "FinalBurn Neo", FbneoPatchedKey = "fbneo-allow-patched-romsets";

    /// <summary>The drivers the window offers; an empty choice leaves RetroArch's own.</summary>
    public static readonly IReadOnlyList<string> Drivers = ["vulkan", "d3d11", "d3d12", "glcore"];

    internal static string? Value(string text, string key) =>
        Regex.Match(text, $@"^\s*{Regex.Escape(key)}\s*=\s*""(?<value>[^""]*)""", RegexOptions.Multiline)
            is { Success: true } match ? match.Groups["value"].Value : null;

    private static string? ReadConfig(string retroArch) =>
        Path.Combine(retroArch, "retroarch.cfg") is var cfg && File.Exists(cfg) ? File.ReadAllText(cfg, Encoding.Latin1) : null;

    /// <summary>A directory setting of retroarch.cfg (":\x" is under RetroArch's folder), else the default folder.</summary>
    internal static string Folder(string retroArch, string key, string fallback)
    {
        var value = ReadConfig(retroArch) is { } text ? Value(text, key) : null;
        if (string.IsNullOrEmpty(value) || value == "default")
            return Path.Combine(retroArch, fallback);
        return Path.GetFullPath(value.StartsWith(':')
            ? Path.Combine(retroArch, value.TrimStart(':').TrimStart('\\', '/')) : Path.Combine(retroArch, value));
    }

    public static string ConfigDirectory(string retroArch) => Folder(retroArch, "rgui_config_directory", "config");

    public static string ShaderDirectory(string retroArch) => Folder(retroArch, "video_shader_dir", "shaders");

    /// <summary>The driver RetroArch will use: the plugin's choice, else retroarch.cfg's.</summary>
    public static string Driver(string retroArch, string? choice) => !string.IsNullOrEmpty(choice) ? choice
        : ReadConfig(retroArch) is { } text && Value(text, "video_driver") is { Length: > 0 } own ? own : "d3d11";

    /// <summary>Preset files of the shader format a driver reads: GLSL for "gl", Slang for the others.</summary>
    public static string Extension(string driver) => driver == "gl" ? ".glslp" : ".slangp";

    /// <summary>A core's short name: "fbneo" for cores\fbneo_libretro.dll.</summary>
    public static string CoreId(string corePath)
    {
        var name = Path.GetFileNameWithoutExtension(corePath).ToLowerInvariant();
        return name.EndsWith("_libretro") ? name[..^"_libretro".Length] : name;
    }

    /// <summary>The name RetroArch gives a core's folder under config ("FinalBurn Neo"), from the core's info file.</summary>
    public static string? CoreName(string retroArch, string corePath)
    {
        var info = Path.Combine(Folder(retroArch, "libretro_info_path", "info"), CoreId(corePath) + "_libretro.info");
        return File.Exists(info) && Value(File.ReadAllText(info), "corename") is { Length: > 0 } name ? name : null;
    }

    /// <summary>
    /// Every preset in RetroArch's shader folder that the driver can load, relative to that folder with forward
    /// slashes ("shaders_slang/crt/crt-geom.slangp"), in order.
    /// </summary>
    public static IReadOnlyList<string> Presets(string retroArch, string driver)
    {
        var folder = ShaderDirectory(retroArch);
        if (!Directory.Exists(folder))
            return [];
        return Directory.EnumerateFiles(folder, "*" + Extension(driver), SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Where RetroArch keeps a core's options: config\Core\Core.opt, or the shared file when it uses one.</summary>
    public static string? CoreOptionsPath(string retroArch, string coreName)
    {
        if (ReadConfig(retroArch) is not { } text)
            return null;
        if (Value(text, "global_core_options") == "true")
            return Value(text, "core_options_path") is { Length: > 0 } ? Folder(retroArch, "core_options_path", "")
                : Path.Combine(retroArch, "retroarch-core-options.cfg");
        return Path.Combine(ConfigDirectory(retroArch), coreName, coreName + ".opt");
    }

    /// <summary>A cfg/opt text with key = "value": the line replaced where it is, else added at the end.</summary>
    public static string SetValue(string text, string key, string value)
    {
        var line = $"{key} = \"{value}\"";
        var pattern = new Regex($@"^[ \t]*{Regex.Escape(key)}[ \t]*=[^\r\n]*", RegexOptions.Multiline);
        if (pattern.IsMatch(text))
            return pattern.Replace(text, line.Replace("$", "$$"), 1);
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        return text.Length == 0 || text.EndsWith('\n') ? text + line + newline : text + newline + line + newline;
    }

    /// <summary>
    /// What a preset file holds for a choice: a reference to the chosen preset (as RetroArch saves it), or for
    /// <see cref="None"/> one pass of RetroArch's stock shader. Null when the choice cannot be honoured (the preset
    /// is gone, is of the other shader format, or there is no stock shader).
    /// </summary>
    public static string? PresetText(string retroArch, string target, string choice, string driver)
    {
        var shaders = ShaderDirectory(retroArch);
        string Relative(string file) => Path.GetRelativePath(Path.GetDirectoryName(target)!, file).Replace('\\', '/');
        if (choice == None)
        {
            var stock = Directory.Exists(shaders) ? Directory.EnumerateFiles(shaders, "stock" + Extension(driver)[..^1], SearchOption.AllDirectories)
                .OrderBy(file => file.Length).FirstOrDefault() : null;
            return stock is null ? null : $"shaders = \"1\"\nshader0 = \"{Relative(stock)}\"\n";
        }
        return FindPreset(retroArch, choice, driver) is { } preset ? $"#reference \"{Relative(preset)}\"\n" : null;
    }

    /// <summary>
    /// The preset file of a choice (a path under RetroArch's shader folder) for this driver. When it is gone, as after
    /// renaming a folder (retro_crisis to retrocrisis), a preset of the same name elsewhere in the shader folder, in a
    /// folder of the same name when there are several (1080p Flat, 4K Flat). Null when there is none.
    /// </summary>
    public static string? FindPreset(string retroArch, string choice, string driver)
    {
        var shaders = Path.GetFullPath(ShaderDirectory(retroArch));
        if (choice.Length == 0 || choice == None || !choice.EndsWith(Extension(driver), StringComparison.OrdinalIgnoreCase))
            return null;
        var preset = Path.GetFullPath(Path.Combine(shaders, choice));
        if (!preset.StartsWith(shaders, StringComparison.OrdinalIgnoreCase))
            return null;
        if (File.Exists(preset))
            return preset;
        var parts = choice.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var name = parts[^1];
        if (!Directory.Exists(shaders) || name.IndexOfAny(['*', '?']) >= 0)
            return null;
        var found = Directory.EnumerateFiles(shaders, name, SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        var folder = parts.Length > 1 ? parts[^2] : null;
        var same = found.Where(file => folder is not null
            && Path.GetFileName(Path.GetDirectoryName(file)!).Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
        return (same.Count > 0 ? same : found.Count == 1 ? found : []).OrderBy(file => file.Length).FirstOrDefault();
    }

    /// <summary>Settings map of the shader chosen for one game, by <see cref="GameShaderKey"/>.</summary>
    public const string GameShadersKey = "RetroArchGameShaders";

    /// <summary>A game's key in <see cref="GameShadersKey"/>: "retroarch/" and its ROM's name, lower case.</summary>
    public static string GameShaderKey(string gamePath) => GameControls.Key(GameControls.RetroArch, Path.GetFileNameWithoutExtension(gamePath));

    /// <summary>
    /// The shader a game gets as its core's preset: its own choice, else its platform's; null for neither. Written
    /// the same way as a platform's (see <see cref="PlatformMark"/>), so the next game gets its own or its platform's.
    /// </summary>
    public static string? ShaderFor(IReadOnlyDictionary<string, string> gameShaders, string? gamePath,
        IReadOnlyDictionary<string, string> platformShaders, string? platform)
    {
        if (!string.IsNullOrEmpty(gamePath) && gameShaders.GetValueOrDefault(GameShaderKey(gamePath)) is { Length: > 0 } own)
            return own;
        return string.IsNullOrEmpty(platform) ? null : platformShaders.GetValueOrDefault(platform) is { Length: > 0 } shared ? shared : null;
    }

    /// <summary>The first line of a core preset the plugin wrote for one platform.</summary>
    public const string PlatformMark = "# Unified Emulator Setup: shader of the game's platform\n";

    /// <summary>The first line of the preset for every core, so it goes away with its choice.</summary>
    public const string AllMark = "# Unified Emulator Setup: shader for every platform\n";

    /// <summary>FBNeo's "Resolution" DIP switch value for a screen this tall: Original, 720p, 1080p, 1440p or 2160p.</summary>
    public static string Model2Lines(int height) =>
        new[] { 2160, 1440, 1080, 720 }.Where(lines => lines <= height).Select(lines => lines + "p").FirstOrDefault() ?? "Original";

    /// <summary>
    /// FBNeo draws its Sega Model 2 games larger through a DIP switch of each game, which RetroArch keeps with the
    /// core's options (fbneo-dipswitch-ROM-Resolution). Sets it to the largest size that fits the screen, for a game
    /// of a Model 2 platform, a known Model 2 romset, or one the core already listed that switch for. Returns the file when it changed.
    /// </summary>
    public static string? Model2Resolution(string retroArch, string? corePath, string? rom, int height, bool model2)
    {
        if (corePath is null || string.IsNullOrEmpty(rom) || !Regex.IsMatch(rom, @"^[A-Za-z0-9_]+$")
            || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || CoreName(retroArch, corePath) != FbneoCore || CoreOptionsPath(retroArch, FbneoCore) is not { } options)
            return null;
        // By its romset's name too: the game may sit in an "Arcade" platform.
        model2 |= Model2Input.IsKnown(rom.ToLowerInvariant());
        var key = $"fbneo-dipswitch-{rom}-Resolution";
        var value = Model2Lines(height);
        if (!File.Exists(options))
        {
            if (!model2)
                return null;
            Directory.CreateDirectory(Path.GetDirectoryName(options)!);
            File.WriteAllText(options, SetValue("", key, value), Encoding.Latin1);
            return options;
        }
        return DisplayResolution.Apply(options, text => model2 || Value(text, key) is not null ? SetValue(text, key, value) : text);
    }

    /// <summary>
    /// RetroArch's "Analog to Digital Type" for players 1 to 4: on, "Left Analog" (1) where it was none (0) or
    /// missing, so the left stick also moves games that only read the d-pad. RetroArch skips that mode for a port
    /// whose core reads the stick itself, so analog games keep their stick. Off puts "Left Analog" back to none; any
    /// other mode the user picked stays. The remap RetroArch loads for this game (game, content folder, then core)
    /// overrides retroarch.cfg, so its lines change too. Returns the files changed.
    /// </summary>
    public static IReadOnlyList<string> StickAsDpad(string retroArch, string? corePath, string? contentPath, bool on)
    {
        var changed = new List<string>();
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        if (!Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch) || !File.Exists(cfg))
            return changed;
        string Switch(string text, bool addMissing)
        {
            for (var player = 1; player <= 4; player++)
            {
                var key = $"input_player{player}_analog_dpad_mode";
                var value = Value(text, key);
                if (on && (value == "0" || value is null && addMissing))
                    text = SetValue(text, key, "1");
                else if (!on && value == "1")
                    text = SetValue(text, key, "0");
            }
            return text;
        }
        if (DisplayResolution.Apply(cfg, text => Switch(text, true)) is { } main)
            changed.Add(main);
        if (ReadConfig(retroArch) is { } config && Value(config, "auto_remaps_enable") != "false"
            && corePath is not null && CoreName(retroArch, corePath) is { } coreName)
        {
            var folder = Path.Combine(Folder(retroArch, "input_remapping_directory", Path.Combine("config", "remaps")), coreName);
            var names = new[]
            {
                string.IsNullOrEmpty(contentPath) ? null : Path.GetFileNameWithoutExtension(contentPath),
                string.IsNullOrEmpty(contentPath) ? null : Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(contentPath))),
                coreName
            };
            if (names.Where(name => !string.IsNullOrEmpty(name)).Select(name => Path.Combine(folder, name + ".rmp"))
                .FirstOrDefault(File.Exists) is { } remap && DisplayResolution.Apply(remap, text => Switch(text, false)) is { } done)
                changed.Add(done);
        }
        return changed;
    }

    /// <summary>Settings map of FBNeo's button layout chosen for one game (<see cref="GameShaderKey"/>): one of the two below.</summary>
    public const string GamePadsKey = "RetroArchGamePads", PadsModern = "modern", PadsClassic = "classic";

    /// <summary>Whether this core is FBNeo, the one with the Modern layout.</summary>
    public static bool IsFbneo(string? corePath) => corePath is not null && CoreId(corePath) == "fbneo";

    /// <summary>
    /// FBNeo's "Modern" button layout for players 1 to 4, made for arcade sticks (six-button games: strong punch on R1,
    /// strong kick on R2). RetroArch reads a core's device type only from remap files: the game's, else its content
    /// folder's, else the core's, which is created when there is none. <paramref name="choice"/> is the game's own
    /// (<see cref="PadsModern"/>, <see cref="PadsClassic"/> or none), <paramref name="modern"/> the switch for all games,
    /// which leaves games and folders with a remap of their own alone. With neither, what the plugin changed goes back
    /// to what the file's .original has. Only the plain pads (RetroPad, Classic, Modern) change, never a gun or mouse.
    /// Returns the file changed, or null.
    /// </summary>
    public static string? FbneoPads(string retroArch, string? corePath, string? contentPath, bool modern, string? choice)
    {
        const string normal = "1", classic = "5", modernDevice = "517"; // RETRO_DEVICE_JOYPAD, ANALOG and FBNeo's subclass of it
        if (!IsFbneo(corePath) || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || ReadConfig(retroArch) is not { } config || Value(config, "auto_remaps_enable") == "false"
            || CoreName(retroArch, corePath!) is not { } coreName)
            return null;
        var folder = Path.Combine(Folder(retroArch, "input_remapping_directory", Path.Combine("config", "remaps")), coreName);
        var shared = Path.Combine(folder, coreName + ".rmp");
        var own = string.IsNullOrEmpty(contentPath) ? null
            : new[] { Path.GetFileNameWithoutExtension(contentPath), Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(contentPath))) }
                .Where(name => !string.IsNullOrEmpty(name)).Select(name => Path.Combine(folder, name + ".rmp")).FirstOrDefault(File.Exists);
        var chosen = choice is PadsModern or PadsClassic;
        if (own is not null && !chosen && modern)
            return null;
        var remap = own ?? shared;
        var wanted = choice == PadsModern || !chosen && modern;
        string Key(int port) => $"input_libretro_device_p{port}";
        string Pads(string device) => string.Concat(Enumerable.Range(1, 4).Select(port => $"{Key(port)} = \"{device}\"\n"));
        if (!File.Exists(remap))
        {
            if (!wanted)
                return null;
            Directory.CreateDirectory(folder);
            File.WriteAllText(remap + ".original", Pads(normal), Encoding.Latin1);
            File.WriteAllText(remap, Pads(modernDevice), Encoding.Latin1);
            return remap;
        }
        var original = File.Exists(remap + ".original") ? File.ReadAllText(remap + ".original", Encoding.Latin1) : null;
        return DisplayResolution.Apply(remap, text =>
        {
            for (var port = 1; port <= 4; port++)
            {
                var device = Value(text, Key(port));
                if (device is not (null or normal or classic or modernDevice))
                    continue;
                var before = original is null ? device : Value(original, Key(port));
                var target = wanted || !chosen && before == modernDevice ? modernDevice
                    : device == modernDevice ? before is normal or classic ? before : normal : device;
                if (target is not null && target != device)
                    text = SetValue(text, Key(port), target);
            }
            return text;
        });
    }

    /// <summary>
    /// Before a RetroArch game: the chosen driver in retroarch.cfg, the preset for every core and the one of this
    /// game's core (with shaders turned on when there is one), and FBNeo's patched-romsets option when that is the
    /// core. The core's preset is the shader chosen for the game's platform when there is one (shaders made for one
    /// system), else the one chosen for the core. An empty or missing choice leaves RetroArch's own files alone. A
    /// file changed for the first time is kept beside it as .original. Returns the files changed.
    /// </summary>
    public static IReadOnlyList<string> Prepare(string retroArch, string? corePath, string? driver,
        IReadOnlyDictionary<string, string> shaders, bool refusePatchedRomsets, string? platformShader = null)
    {
        var byPlatform = !string.IsNullOrEmpty(platformShader) && corePath is not null;
        if (byPlatform)
            shaders = new Dictionary<string, string>(shaders) { [CoreId(corePath!)] = platformShader! };
        var changed = new List<string>();
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        if (!Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch) || !File.Exists(cfg))
            return changed;
        var active = Driver(retroArch, driver);
        var config = ConfigDirectory(retroArch);
        var coreName = corePath is null ? null : CoreName(retroArch, corePath);
        var wrote = false;
        foreach (var (key, target) in new[]
        {
            (AllCores, Path.Combine(config, "global" + Extension(active))),
            (corePath is null ? "" : CoreId(corePath), coreName is null ? "" : Path.Combine(config, coreName, coreName + Extension(active)))
        })
        {
            if (key.Length == 0 || target.Length == 0)
                continue;
            var mark = key == AllCores ? AllMark : PlatformMark;
            var marked = byPlatform || key == AllCores;
            // A preset that cannot be found counts as no choice, so another platform's shader is not left on the core.
            var text = shaders.TryGetValue(key, out var choice) && choice.Length > 0 ? PresetText(retroArch, target, choice, active) : null;
            if (text is null)
            {
                // A platform's shader left on a core this game's platform shares, or one for every platform no longer
                // chosen: back to what was there before.
                if (File.Exists(target) && File.ReadAllText(target, Encoding.Latin1).StartsWith(mark))
                {
                    if (File.Exists(target + ".user"))
                        File.Move(target + ".user", target, overwrite: true);
                    else
                        File.Delete(target);
                    changed.Add(target);
                }
                continue;
            }
            if (marked)
            {
                var plain = text;
                text = mark + text;
                // The preset the user had keeps aside meanwhile (not one an earlier version wrote for this same choice).
                if (File.Exists(target) && File.ReadAllText(target, Encoding.Latin1) is var had && !had.StartsWith(mark) && had != plain)
                    File.Copy(target, target + ".user", overwrite: true);
            }
            wrote = true;
            if (File.Exists(target))
            {
                if (DisplayResolution.Apply(target, _ => text) is { } done)
                    changed.Add(done);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, text, Encoding.Latin1);
                changed.Add(target);
            }
        }
        if (DisplayResolution.Apply(cfg, text =>
            {
                if (!string.IsNullOrEmpty(driver) && Drivers.Contains(driver))
                    text = SetValue(text, "video_driver", driver);
                return wrote ? SetValue(text, "video_shader_enable", "true") : text;
            }) is { } main)
            changed.Add(main);
        if (coreName == FbneoCore && CoreOptionsPath(retroArch, FbneoCore) is { } options)
        {
            if (File.Exists(options))
            {
                // Off puts back the core's default only where the option says "disabled".
                if (DisplayResolution.Apply(options, text => refusePatchedRomsets ? SetValue(text, FbneoPatchedKey, "disabled")
                    : text.Contains($"{FbneoPatchedKey} = \"disabled\"") ? SetValue(text, FbneoPatchedKey, "enabled") : text) is { } opt)
                    changed.Add(opt);
            }
            else if (refusePatchedRomsets)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(options)!);
                File.WriteAllText(options, SetValue("", FbneoPatchedKey, "disabled"), Encoding.Latin1);
                changed.Add(options);
            }
        }
        return changed;
    }
}
