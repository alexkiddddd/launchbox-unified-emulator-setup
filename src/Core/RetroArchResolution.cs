using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// The internal resolution of RetroArch's 3D cores and integer scaling, per LaunchBox platform. A CRT shader draws
/// one scanline per line of the picture it gets, so under a shader the core draws at its native size; without one it
/// draws at the largest size that fits the screen.
/// </summary>
public static class RetroArchResolution
{
    public const string ModesKey = "RetroArchPlatformResolution", IntegerKey = "RetroArchPlatformInteger";

    /// <summary>A platform's choice; none is automatic (native under a shader, the screen's size without).</summary>
    public const string Screen = "screen", Native = "native";

    private static readonly string[] Cores = ["flycast", "mupen64plus_next", "swanstation", "ppsspp", "desmume", "fbneo"];

    /// <summary>Whether the plugin sets this core's internal resolution (FBNeo: its Sega Model 2 games).</summary>
    public static bool Supports(string coreId) => Cores.Contains(coreId);

    public static bool UseScreen(string? mode, bool hasShader) => mode == Screen || (mode != Native && !hasShader);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The core options that give this core the screen's size or its native one. Empty for other cores.</summary>
    public static IReadOnlyList<(string Key, string Value)> Values(string coreId, bool screen, int width, int height)
    {
        switch (coreId)
        {
            case "flycast":
                return [("reicast_internal_resolution", screen ? DisplayResolution.FlycastResolution(width, height) : "640x480")];
            case "mupen64plus_next":
            {
                // GLideN64 draws at the 4:3 size; ParaLLEl-RDP multiplies 240 lines by 1, 2, 4 or 8.
                int[] lines = [240, 480, 720, 960, 1080, 1200, 1440, 1680, 1920, 2160, 2400, 2640, 2880];
                var size = screen ? lines.Where(line => line <= height && line * 4 / 3 <= width).DefaultIfEmpty(240).Max() : 240;
                var upscale = screen ? new[] { 1, 2, 4, 8 }.Where(factor => 240 * factor <= height).DefaultIfEmpty(1).Max() : 1;
                return [("mupen64plus-43screensize", $"{Number(size * 4 / 3)}x{Number(size)}"),
                    ("mupen64plus-EnableNativeResFactor", "0"), ("mupen64plus-parallel-rdp-upscaling", Number(upscale) + "x")];
            }
            case "swanstation":
                // The scales the core itself names for each screen: 3x for 720p, 5x for 1080p, 6x for 1440p, 9x for 4K.
                var scale = !screen ? 1 : height >= 2160 ? 9 : height >= 1440 ? 6 : height >= 1080 ? 5 : height >= 720 ? 3 : 2;
                return [("swanstation_GPU_ResolutionScale", Number(scale))];
            case "ppsspp":
            {
                // 480x272 times 1 to 10; 1920x1088 counts as fitting 1080 lines.
                var factor = screen ? Enumerable.Range(1, 10).Where(k => 272 * k <= height + 16).DefaultIfEmpty(1).Max() : 1;
                return [("ppsspp_internal_resolution", $"{Number(480 * factor)}x{Number(272 * factor)}")];
            }
            case "desmume":
            {
                // Two 256x192 screens one above the other.
                var factor = screen ? Enumerable.Range(1, 10).Where(k => 384 * k <= height).DefaultIfEmpty(1).Max() : 1;
                return [("desmume_internal_resolution", $"{Number(256 * factor)}x{Number(192 * factor)}")];
            }
            default:
                return [];
        }
    }

    /// <summary>
    /// Before a RetroArch game: the internal resolution of its core for the platform's choice (see
    /// <see cref="UseScreen"/>), in the core's options file; FBNeo only for Sega Model 2 games (their "Resolution"
    /// DIP switch). Other options stay. Returns the files changed.
    /// </summary>
    public static IReadOnlyList<string> Prepare(string retroArch, string? corePath, string? rom, bool model2Platform,
        string? mode, bool hasShader, int width, int height)
    {
        if (corePath is null || width < 320 || height < 240 || !Path.IsPathFullyQualified(retroArch)
            || !DisplayResolution.IsLocalDirectory(retroArch))
            return [];
        var screen = UseScreen(mode, hasShader);
        var id = RetroArchVideo.CoreId(corePath);
        if (id == "fbneo")
            return RetroArchVideo.Model2Resolution(retroArch, corePath, rom, screen ? height : 0, model2Platform) is { } dip ? [dip] : [];
        return WriteOptions(retroArch, corePath, Values(id, screen, width, height)) is { } changed ? [changed] : [];
    }

    /// <summary>
    /// SwanStation's PGXP (steady polygons and textures that no longer warp), on or off: the geometry, texture
    /// correction and culling. The CPU mode and the depth buffer stay as they are (slow, and glitchy in many games).
    /// Returns the options file when it changed; null for other cores.
    /// </summary>
    public static string? Pgxp(string retroArch, string? corePath, bool on)
    {
        if (corePath is null || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || RetroArchVideo.CoreId(corePath) != "swanstation")
            return null;
        var value = on ? "true" : "false";
        return WriteOptions(retroArch, corePath, [("swanstation_GPU_PGXPEnable", value),
            ("swanstation_GPU_PGXPTextureCorrection", value), ("swanstation_GPU_PGXPCulling", value)]);
    }

    /// <summary>
    /// Kronos's Test and Service buttons for Sega ST-V (Titan) games, which the core has switched off by default (see
    /// <see cref="StvTestMenu"/>). Its Saturn games ignore the option. Returns the options file when it changed; null for other cores.
    /// </summary>
    public static string? StvService(string retroArch, string? corePath, bool on)
    {
        if (corePath is null || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || RetroArchVideo.CoreId(corePath) != "kronos")
            return null;
        return WriteOptions(retroArch, corePath, [("kronos_service_enabled", on ? "enabled" : "disabled")]);
    }

    /// <summary>
    /// DOSBox Pure reading the dosbox.conf inside a game's zip (as eXoDOS-style zips have), so the game starts at once
    /// instead of showing the list of programs. Off puts back the core's default only where the option says "inside";
    /// "outside" (a .conf beside the zip) is the player's own choice and stays. Returns the options file when it
    /// changed; null for other cores.
    /// </summary>
    public static string? DosConf(string retroArch, string? corePath, bool on)
    {
        const string Key = "dosbox_pure_conf";
        if (corePath is null || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || RetroArchVideo.CoreId(corePath) != "dosbox_pure" || RetroArchVideo.CoreName(retroArch, corePath) is not { } coreName
            || RetroArchVideo.CoreOptionsPath(retroArch, coreName) is not { } options)
            return null;
        var value = File.Exists(options) ? RetroArchVideo.Value(File.ReadAllText(options, Encoding.Latin1), Key) : null;
        if (value == "outside" || !on && value != "inside")
            return null;
        return WriteOptions(retroArch, corePath, [(Key, on ? "inside" : "false")]);
    }

    /// <summary>
    /// A DOS game that ends closes RetroArch instead of leaving DOS's prompt (or the core's start menu) on the screen.
    /// Two settings: the core shuts down when the game it started ends (its "3": the "exit" command at once, a program
    /// that just ends after 3 seconds), and RetroArch then closes instead of going to its own menu, written to the
    /// core's override file so other cores keep RetroArch's choice. A time the player chose stays; so does "-1" (always
    /// show the start menu), which is not closed at all. Returns the files changed.
    /// </summary>
    public static IReadOnlyList<string> DosExit(string retroArch, string? corePath, bool on)
    {
        const string Key = "dosbox_pure_menu_time", Close = "load_dummy_on_core_shutdown";
        if (corePath is null || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || RetroArchVideo.CoreId(corePath) != "dosbox_pure" || RetroArchVideo.CoreName(retroArch, corePath) is not { } coreName
            || RetroArchVideo.CoreOptionsPath(retroArch, coreName) is not { } options)
            return [];
        var changed = new List<string>();
        var value = File.Exists(options) ? RetroArchVideo.Value(File.ReadAllText(options, Encoding.Latin1), Key) : null;
        if (value == "-1")
            return [];
        if ((on ? value is null or "99" : value == "3") && WriteOptions(retroArch, corePath, [(Key, on ? "3" : "99")]) is { } core)
            changed.Add(core);
        var own = Path.Combine(RetroArchVideo.ConfigDirectory(retroArch), coreName, coreName + ".cfg");
        var text = File.Exists(own) ? File.ReadAllText(own, Encoding.Latin1) : "";
        var wanted = on ? RetroArchVideo.SetValue(text, Close, "false")
            : Regex.Replace(text, $@"^[ \t]*{Close}[ \t]*=[ \t]*""false""[^\r\n]*(\r?\n|$)", "", RegexOptions.Multiline);
        if (wanted == text)
            return changed;
        if (wanted.Length == 0)
            File.Delete(own);
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(own)!);
            File.WriteAllText(own, wanted, Encoding.Latin1);
        }
        changed.Add(own);
        return changed;
    }

    /// <summary>
    /// The rest of <see cref="DosExit"/>: the core only shuts down on the "exit" command, and many zips' dosbox.conf just
    /// ends with the game's name. The core lays the game's saves (NAME.pure.zip) over its zip, so the same dosbox.conf
    /// with "exit" at the end goes there; the game's zip is not changed and the other saved files are copied as they
    /// are. Off takes it out again; a different dosbox.conf there is the player's. Returns the saves file when it changed.
    /// </summary>
    public static string? DosConfExit(string retroArch, string? corePath, string? contentPath, bool on)
    {
        // In the saves the core writes DOS names: eight letters and three.
        const string Name = "dosbox.conf", ShortName = "DOSBOX.CON";
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        if (corePath is null || contentPath is null || !Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch)
            || !contentPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || !File.Exists(contentPath) || !File.Exists(cfg)
            || RetroArchVideo.CoreId(corePath) != "dosbox_pure" || RetroArchVideo.CoreName(retroArch, corePath) is not { } coreName)
            return null;
        var settings = File.ReadAllText(cfg, Encoding.Latin1);
        if (RetroArchVideo.Value(settings, "savefiles_in_content_dir") == "true" || RetroArchVideo.Value(settings, "sort_savefiles_by_content_enable") == "true")
            return null;
        try
        {
            string conf;
            using (var game = ZipFile.OpenRead(contentPath))
            {
                if (game.Entries.FirstOrDefault(entry => entry.FullName.Equals(Name, StringComparison.OrdinalIgnoreCase)) is not { Length: < 1 << 20 } entry)
                    return null;
                conf = Encoding.Latin1.GetString(Bytes(entry));
            }
            var start = conf.LastIndexOf("[autoexec]", StringComparison.OrdinalIgnoreCase);
            var commands = start < 0 ? [] : conf[start..].Split('\n').Skip(1).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').ToList();
            if (commands.Count == 0 || commands.Any(line => line[0] == '[') || commands[^1].TrimStart('@').Equals("exit", StringComparison.OrdinalIgnoreCase))
                return null;
            var ours = Encoding.Latin1.GetBytes(conf.TrimEnd() + "\r\nexit\r\n");

            var folder = RetroArchVideo.Folder(retroArch, "savefile_directory", "saves");
            if (RetroArchVideo.Value(settings, "sort_savefiles_enable") == "true")
                folder = Path.Combine(folder, coreName);
            var saves = Path.Combine(folder, Path.GetFileNameWithoutExtension(contentPath) + ".pure.zip");
            var files = new List<(string Name, DateTimeOffset Time, byte[] Data)>();
            if (File.Exists(saves))
                using (var zip = ZipFile.OpenRead(saves))
                    files.AddRange(zip.Entries.Select(entry => (entry.FullName, entry.LastWriteTime, Bytes(entry))));
            var there = files.FindIndex(file => file.Name.Equals(ShortName, StringComparison.OrdinalIgnoreCase) || file.Name.Equals(Name, StringComparison.OrdinalIgnoreCase));
            if (on ? there >= 0 : there < 0 || !files[there].Data.AsSpan().SequenceEqual(ours))
                return null;
            if (on)
                files.Add((ShortName, DateTimeOffset.Now, ours));
            else
                files.RemoveAt(there);
            if (files.Count == 0)
            {
                File.Delete(saves);
                return saves;
            }
            Directory.CreateDirectory(folder);
            var temporary = Path.Combine(folder, $".unified-emulator-setup-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
                    foreach (var file in files)
                    {
                        // Stored, as the core writes them.
                        var entry = zip.CreateEntry(file.Name, CompressionLevel.NoCompression);
                        entry.LastWriteTime = file.Time;
                        using var stream = entry.Open();
                        stream.Write(file.Data);
                    }
                File.Move(temporary, saves, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
            return saves;
        }
        catch (InvalidDataException)
        {
            return null; // A zip that cannot be read: left as it is.
        }

        static byte[] Bytes(ZipArchiveEntry entry)
        {
            using var stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    /// <summary>
    /// RetroArch's VSync on or off. DOS games run at 70 frames a second, and RetroArch gives VSync up when a game is
    /// faster than the screen ("Game FPS > Monitor FPS. Cannot rely on VSync."): with VSync on and a slower screen,
    /// DOSBox Pure gives 60 frames (its value "true"; the game's own speed stays). Any other rate chosen in the core
    /// is left alone. Returns the files changed.
    /// </summary>
    public static IReadOnlyList<string> VSync(string retroArch, string? corePath, bool on)
    {
        const string Key = "dosbox_pure_force60fps";
        const double DosRate = 70;
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        if (!Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch) || !File.Exists(cfg))
            return [];
        var changed = new List<string>();
        if (DisplayResolution.Apply(cfg, text => RetroArchVideo.SetValue(text, "video_vsync", on ? "true" : "false")) is { } config)
            changed.Add(config);
        if (corePath is null || RetroArchVideo.CoreId(corePath) != "dosbox_pure" || RetroArchVideo.CoreName(retroArch, corePath) is not { } coreName
            || RetroArchVideo.CoreOptionsPath(retroArch, coreName) is not { } options)
            return changed;
        // The rate RetroArch itself compares the game with; 60 is its default.
        var screen = double.TryParse(RetroArchVideo.Value(File.ReadAllText(cfg, Encoding.Latin1), "video_refresh_rate"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rate) && rate > 0 ? rate : 60;
        var limit = on && screen < DosRate;
        var value = File.Exists(options) ? RetroArchVideo.Value(File.ReadAllText(options, Encoding.Latin1), Key) : null;
        if ((limit ? value is null or "false" : value == "true") && WriteOptions(retroArch, corePath, [(Key, limit ? "true" : "false")]) is { } core)
            changed.Add(core);
        return changed;
    }

    /// <summary>These lines in the core's options file, the others kept. Returns the file when it changed.</summary>
    private static string? WriteOptions(string retroArch, string corePath, IReadOnlyList<(string Key, string Value)> values)
    {
        if (values.Count == 0 || RetroArchVideo.CoreName(retroArch, corePath) is not { } coreName
            || RetroArchVideo.CoreOptionsPath(retroArch, coreName) is not { } options)
            return null;
        string Change(string text) => values.Aggregate(text, (current, entry) => RetroArchVideo.SetValue(current, entry.Key, entry.Value));
        if (!File.Exists(options))
        {
            // Not made yet (RetroArch writes it when the core's options first change): only these lines, which
            // RetroArch keeps when it adds the rest.
            Directory.CreateDirectory(Path.GetDirectoryName(options)!);
            File.WriteAllText(options, Change(""), Encoding.Latin1);
            return options;
        }
        return DisplayResolution.Apply(options, Change);
    }

    /// <summary>RetroArch's integer scaling (video_scale_integer) on or off. Returns retroarch.cfg when it changed.</summary>
    public static string? IntegerScale(string retroArch, bool on)
    {
        var cfg = Path.Combine(retroArch, "retroarch.cfg");
        if (!Path.IsPathFullyQualified(retroArch) || !DisplayResolution.IsLocalDirectory(retroArch) || !File.Exists(cfg))
            return null;
        return DisplayResolution.Apply(cfg, text => RetroArchVideo.SetValue(text, "video_scale_integer", on ? "true" : "false"));
    }
}
