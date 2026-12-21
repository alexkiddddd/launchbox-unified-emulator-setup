using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Sets the full screen resolution of the arcade emulators that only take it from their own settings file to the
/// Windows desktop's, so a freshly downloaded emulator opens sharp and full screen with no manual setup. Only the
/// resolution keys, the switch to full screen and (when chosen) Supermodel's widescreen change; every other line,
/// comment and the file's line endings stay. The file as it was before the plugin's first change is kept once, as
/// .original.
/// </summary>
public static class DisplayResolution
{
    /// <summary>
    /// Recognises Supermodel (supermodel.exe with Config\Supermodel.ini) and the Model 2 Emulator (emulator.exe or
    /// emulator_multicpu.exe with an EMULATOR.INI that has [Input]) and gives them this resolution; RetroArch with the
    /// Flycast core (from the command line) gets the internal resolution that fits it. Returns the files changed,
    /// none when the emulator is not one of these or already had it.
    /// </summary>
    public static IReadOnlyList<string> Prepare(string? executablePath, int width, int height, bool widescreen = false,
        string? commandLine = null, bool model2Stretch = false)
    {
        if (width < 320 || height < 240 || width > 16384 || height > 16384
            || string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath))
            return [];
        var full = Path.GetFullPath(executablePath);
        var folder = Path.GetDirectoryName(full);
        if (folder is null || !IsLocalDirectory(folder))
            return [];

        var changed = new List<string>();
        switch (Path.GetFileName(full).ToLowerInvariant())
        {
            case "supermodel.exe":
                var config = Path.Combine(folder, "Config");
                var ini = Path.Combine(config, "Supermodel.ini");
                if (!IsLocalDirectory(config) || !File.Exists(ini))
                    break;
                // Another plugin may rebuild Supermodel.ini from Supermodel.base.ini when the game starts; the base
                // gets the same keys so the order the plugins run in does not matter.
                foreach (var file in new[] { ini, Path.Combine(config, "Supermodel.base.ini") })
                    if (File.Exists(file) && Apply(file, text => Supermodel(text, width, height, widescreen)) is { } done)
                        changed.Add(done);
                break;
            case "emulator.exe" or "emulator_multicpu.exe" when IsModel2Folder(folder):
                if (Apply(Path.Combine(folder, "EMULATOR.INI"), text => Model2(text, width, height, model2Stretch)) is { } model2)
                    changed.Add(model2);
                break;
            case "retroarch.exe" when IsFlycast(commandLine) && FlycastOptionsPath(folder) is { } options:
                if (!File.Exists(options))
                {
                    // Not made yet (RetroArch writes it the first time the core's options change): only this line,
                    // and RetroArch keeps it when it adds the rest.
                    Directory.CreateDirectory(Path.GetDirectoryName(options)!);
                    File.WriteAllText(options, Flycast("", width, height), Encoding.Latin1);
                    changed.Add(options);
                }
                else if (Apply(options, text => Flycast(text, width, height)) is { } flycast)
                    changed.Add(flycast);
                break;
        }
        return changed;
    }

    /// <summary>Flycast's internal resolutions: 4:3, 480 lines up.</summary>
    private static readonly (int Width, int Height)[] FlycastSizes =
        [(640, 480), (800, 600), (960, 720), (1024, 768), (1280, 960), (1440, 1080), (1600, 1200), (1920, 1440),
         (2560, 1920), (2880, 2160), (3200, 2400), (3840, 2880), (4480, 3360), (5120, 3840), (5760, 4320)];

    /// <summary>
    /// The largest Flycast internal resolution that fits the screen: 2880x2160 on a 3840x2160 screen, 1440x1080 on
    /// 1920x1080. The image keeps its shape (4:3 inside the screen, as before); only its sharpness changes.
    /// </summary>
    public static string FlycastResolution(int width, int height)
    {
        var best = FlycastSizes[0];
        foreach (var size in FlycastSizes)
            if (size.Width <= width && size.Height <= height)
                best = size;
        return $"{Number(best.Width)}x{Number(best.Height)}";
    }

    /// <summary>RetroArch core options with reicast_internal_resolution set for this screen; other lines stay.</summary>
    public static string Flycast(string options, int width, int height)
    {
        const string Key = "reicast_internal_resolution";
        var line = $"{Key} = \"{FlycastResolution(width, height)}\"";
        var newline = options.Contains("\r\n") ? "\r\n" : "\n";
        var lines = options.Replace("\r\n", "\n").Split('\n').ToList();
        var pattern = new Regex($@"^\s*{Key}\s*=");
        var found = false;
        for (var index = 0; index < lines.Count; index++)
            if (pattern.IsMatch(lines[index]))
            {
                lines[index] = line;
                found = true;
            }
        if (!found)
        {
            if (lines.Count > 0 && lines[^1].Length == 0)
                lines[^1] = line;
            else
                lines.Add(line);
            lines.Add("");
        }
        return string.Join(newline, lines);
    }

    /// <summary>A RetroArch command line that loads the Flycast core (-L ...flycast_libretro.dll).</summary>
    public static bool IsFlycast(string? commandLine) =>
        commandLine is not null && Regex.IsMatch(commandLine, @"(-L|--libretro)\s*=?\s*""?[^""]*flycast_libretro[^""\s]*",
            RegexOptions.IgnoreCase);

    /// <summary>
    /// Where this RetroArch keeps Flycast's options: config\Flycast\Flycast.opt (per core, RetroArch's default), or
    /// the one shared file when retroarch.cfg has global_core_options = "true".
    /// </summary>
    public static string? FlycastOptionsPath(string retroArch)
    {
        return RetroArchVideo.CoreOptionsPath(retroArch, "Flycast");
    }

    /// <summary>
    /// Supermodel.ini with XResolution and YResolution in [ Global ], and FullScreen = 1 when [ Global ] does not
    /// say. A game's own section keeps any resolution it sets, and FullScreen = 0 (a window on purpose) stays.
    /// Widescreen (WideScreen = 1) widens the 3D view without stretching it, but the games do not know about it, so
    /// it is only set when chosen; not choosing it leaves the file's own setting.
    /// </summary>
    public static string Supermodel(string ini, int width, int height, bool widescreen = false)
    {
        var values = new List<(string, string)> { ("XResolution", Number(width)), ("YResolution", Number(height)) };
        if (!HasKey(ini, "Global", "FullScreen"))
            values.Add(("FullScreen", "1"));
        values.Add(("WideScreen", widescreen ? "1" : "0"));
        return SetKeys(ini, "Global", values, " = ");
    }

    /// <summary>
    /// EMULATOR.INI with FullScreenWidth and FullScreenHeight in [Renderer] (for the Video menu's full screen), but
    /// AutoFull=0 and WideScreenWindow=0: the emulator's full screen stretches the 4:3 picture, so, like RetroBat, the
    /// game runs in a 4:3 window that the plugin places centred over the monitor. With <paramref name="stretch"/> the
    /// emulator's own full screen (AutoFull=1), stretched to the whole screen. FullMode=4 is the Video menu's "Custom
    /// (Set in .ini)": the emulator reads FullScreenWidth and FullScreenHeight only then (0-3 are 640x480 to 1280x1024,
    /// and a fresh EMULATOR.INI has 0, which closed the emulator at once on a 1920x1080 monitor).
    /// </summary>
    public static string Model2(string ini, int width, int height, bool stretch = false) => stretch
        ? SetKeys(ini, "Renderer", [("FullScreenWidth", Number(width)), ("FullScreenHeight", Number(height)), ("FullMode", "4"), ("AutoFull", "1")], "=")
        : SetKeys(ini, "Renderer", [("FullScreenWidth", Number(width)), ("FullScreenHeight", Number(height)), ("FullMode", "4"), ("AutoFull", "0"),
            ("WideScreenWindow", "0")], "=");

    /// <summary>
    /// The 4:3 display mode for the Model 2 Emulator's own full screen, which is sharp but fills the whole mode: the
    /// one as tall as the desktop (1600x1200 on 1920x1200, 1440x1080 on 1920x1080), else the tallest 4:3 mode the
    /// monitor offers that is not taller than the desktop. Null when there is none (or the desktop is already 4:3).
    /// </summary>
    public static (int Width, int Height)? Model2FourThree(IEnumerable<(int Width, int Height)> modes, int width, int height)
    {
        if (width * 3 == height * 4)
            return null;
        return modes.Where(mode => mode.Width * 3 == mode.Height * 4 && mode.Height <= height && mode.Height >= 600)
            .OrderByDescending(mode => mode.Height).Select(mode => ((int, int)?)mode).FirstOrDefault();
    }

    /// <summary>
    /// How many times the console's own picture (about 480 lines) the emulators draw at for this screen: 3 (Dolphin's
    /// and PCSX2's "1080p") on 1080 lines, 4 on 1440, 6 on 2160. The picture keeps its shape; only its sharpness changes.
    /// </summary>
    public static int Upscale(int height) => Math.Clamp(height / 360, 1, 8);

    /// <summary>
    /// Dolphin and PCSX2 (recognised by their executable, settings where the controls part finds them) with the
    /// settings window's choices: full screen, the sharp picture for a screen this many lines high (0: unknown, the
    /// emulator's own setting stays), VSync and stopping without asking. Each switch writes its key on or off; the
    /// sharp picture only when on. Returns the files changed.
    /// </summary>
    public static IReadOnlyList<string> PrepareConsole(string? executablePath, int height, string? commandLine, ConsoleDisplay choices,
        string? gamePath = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath))
            return [];
        var full = Path.GetFullPath(executablePath);
        var folder = Path.GetDirectoryName(full);
        if (folder is null || !IsLocalDirectory(folder))
            return [];
        var changed = new List<string>();
        switch (Path.GetFileName(full).ToLowerInvariant())
        {
            case "dolphin.exe":
                var user = DolphinInput.UserDirectory(folder, commandLine);
                var config = Path.Combine(user, "Config");
                if (!IsLocalDirectory(user) || !IsLocalDirectory(config))
                    break;
                if (ApplyOrCreate(Path.Combine(config, "Dolphin.ini"), text => Dolphin(text, choices)) is { } dolphin)
                    changed.Add(dolphin);
                if (ApplyOrCreate(Path.Combine(config, "GFX.ini"), text => DolphinGraphics(text, height, choices)) is { } graphics)
                    changed.Add(graphics);
                if (DolphinWidescreen(folder, user, gamePath, choices.Widescreen, choices.WidescreenHack) is { } code)
                    changed.Add(code);
                break;
            case "pcsx2-qt.exe":
                var ini = Path.Combine(Pcsx2Input.DataDirectory(folder), "inis", "PCSX2.ini");
                if (File.Exists(ini) && IsLocalDirectory(Path.GetDirectoryName(ini)!) && Apply(ini, text => Pcsx2(text, height, choices)) is { } ps2)
                    changed.Add(ps2);
                break;
            case "ryujinx.exe":
                var ryujinx = Path.Combine(RyujinxInput.DataDirectory(folder), "Config.json");
                if (File.Exists(ryujinx) && IsLocalDirectory(Path.GetDirectoryName(ryujinx)!)
                    && Apply(ryujinx, text => RyujinxInput.Display(text, height, choices.Fullscreen, choices.Sharp, choices.QuietExit)) is { } switchConfig)
                    changed.Add(switchConfig);
                break;
            case "eden.exe":
                var edenData = EdenInput.DataDirectory(folder);
                var eden = Path.Combine(edenData, "config", "qt-config.ini");
                if (File.Exists(eden) && IsLocalDirectory(edenData)
                    && Apply(eden, text => EdenInput.Display(text, height, choices.Fullscreen, choices.Sharp, choices.QuietExit, choices.Fsr, choices.Docked)) is { } edenConfig)
                    changed.Add(edenConfig);
                break;
            case "cemu.exe":
                // Full screen, VSync and each resolution graphic pack on the screen's size (see CemuGraphicPacks).
                var cemuData = CemuInput.DataDirectory(folder);
                var cemu = Path.Combine(cemuData, "settings.xml");
                if (File.Exists(cemu) && IsLocalDirectory(cemuData)
                    && Apply(cemu, text => CemuGraphicPacks.Apply(CemuInput.Display(text, choices.Fullscreen, choices.VSync),
                        CemuGraphicPacks.Find(cemuData), height, choices.Sharp)) is { } wiiU)
                    changed.Add(wiiU);
                break;
        }
        return changed;
    }

    private static string Bool(bool value, string on, string off) => value ? on : off;

    /// <summary>
    /// Dolphin.ini: full screen and stopping a game without asking first; with widescreen, cheats on so the game's
    /// widescreen code runs (only the codes enabled for a game run).
    /// </summary>
    public static string Dolphin(string ini, ConsoleDisplay choices)
    {
        var text = SetKeys(SetKeys(ini, "Display", [("Fullscreen", Bool(choices.Fullscreen, "True", "False"))], " = ", plainHeader: true),
            "Interface", [("ConfirmStop", Bool(choices.QuietExit, "False", "True"))], " = ", plainHeader: true);
        return choices.Widescreen ? SetKeys(text, "Core", [("EnableCheats", "True")], " = ", plainHeader: true) : text;
    }

    /// <summary>
    /// A GameCube game's widescreen code from Dolphin's own game settings (Sys\GameSettings), enabled or disabled in the
    /// player's settings for that game (User\GameSettings\ID.ini). Returns the file changed, or null.
    /// </summary>
    private static string? DolphinWidescreen(string dolphin, string user, string? gamePath, bool on, bool hack = false)
    {
        if (DolphinInput.DolphinGameId(gamePath, dolphin) is not { } id || id[0] != 'G' && id[0] != 'D')
            return null;
        var code = DolphinInput.WidescreenCode(Path.Combine(dolphin, "Sys", "GameSettings"), id);
        var settings = Path.Combine(user, "GameSettings");
        var file = Path.Combine(settings, id + ".ini");
        if (code is null && !hack && (!File.Exists(file) || !File.ReadAllText(file).Contains("wideScreenHack")) || !on && !hack && !File.Exists(file))
            return null;
        Directory.CreateDirectory(settings);
        return IsLocalDirectory(settings) ? ApplyOrCreate(file, text => DolphinWideGame(text, code, on, hack)) : null;
    }

    /// <summary>
    /// A game's settings with its widescreen code on or off, and its picture forced to 16:9 while on (GameCube codes
    /// widen the 3D, but Dolphin's automatic aspect ratio keeps showing 4:3). With the hack, Dolphin's Widescreen Hack
    /// draws more of the 3D to the sides of a game without a code, also at 16:9.
    /// </summary>
    public static string DolphinWideGame(string ini, (string Section, string Name)? code, bool on, bool hack = false)
    {
        var text = code is var (section, name) ? DolphinInput.EnableCode(ini, section, name, on) : ini;
        var useHack = hack && !(on && code is not null);
        var wide = useHack || on && code is not null;
        text = SetKeys(text, "Video_Settings", [("AspectRatio", wide ? "1" : "0")], " = ", plainHeader: true);
        return hack || text.Contains("wideScreenHack")
            ? SetKeys(text, "Video_Settings", [("wideScreenHack", useHack ? "True" : "False")], " = ", plainHeader: true) : text;
    }

    private static int? Scale(ConsoleDisplay choices, int height) => !choices.Sharp ? 1 : height > 0 ? Upscale(height) : null;

    /// <summary>GFX.ini: VSync, and the internal resolution that fits the screen (see <see cref="Upscale"/>).</summary>
    public static string DolphinGraphics(string ini, int height, ConsoleDisplay choices)
    {
        var text = SetKeys(ini, "Hardware", [("VSync", Bool(choices.VSync, "True", "False"))], " = ", plainHeader: true);
        // Screen: the size that fits it (left alone when the screen is unknown); native: the console's own (1x).
        return Scale(choices, height) is { } scale
            ? SetKeys(text, "Settings", [("InternalResolution", Number(scale))], " = ", plainHeader: true) : text;
    }

    /// <summary>PCSX2.ini: full screen, shutting down without asking, VSync and the upscale that fits the screen.</summary>
    public static string Pcsx2(string ini, int height, ConsoleDisplay choices)
    {
        var text = SetKeys(ini, "UI", [("StartFullscreen", Bool(choices.Fullscreen, "true", "false")),
            ("ConfirmShutdown", Bool(choices.QuietExit, "false", "true"))], " = ", plainHeader: true);
        text = SetKeys(text, "EmuCore", [("EnableWideScreenPatches", Bool(choices.Widescreen, "true", "false"))], " = ", plainHeader: true);
        var graphics = new List<(string, string)> { ("VsyncEnable", Bool(choices.VSync, "true", "false")) };
        if (Scale(choices, height) is { } scale)
            graphics.Add(("upscale_multiplier", Number(scale)));
        return SetKeys(text, "EmuCore/GS", graphics, " = ", plainHeader: true);
    }

    private static string? ApplyOrCreate(string path, Func<string, string> change)
    {
        if (File.Exists(path))
            return Apply(path, change);
        File.WriteAllText(path, change(""), Encoding.Latin1);
        return path;
    }

    /// <summary>
    /// Supermodel's force feedback (ForceFeedback in [Global] of Config\Supermodel.ini, and of Supermodel.base.ini when
    /// there is one): the driving games' wheel motor, felt as the pad's vibration with XInput. It needs the game's
    /// drive board ROM in its zip. Returns the files changed.
    /// </summary>
    /// <summary>
    /// The Model 2 Emulator's VSync: ForceSync in EMULATOR.INI's [Renderer]. A fresh file has 0, and with the
    /// automatic frame skip the games then judder as if at 30 frames a second.
    /// </summary>
    public static IReadOnlyList<string> Model2Sync(string? executablePath, bool on)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath)
            || Path.GetFileName(executablePath).ToLowerInvariant() is not ("emulator.exe" or "emulator_multicpu.exe")
            || Path.GetDirectoryName(Path.GetFullPath(executablePath)) is not { } folder || !IsLocalDirectory(folder) || !IsModel2Folder(folder))
            return [];
        return Apply(Path.Combine(folder, "EMULATOR.INI"), text => SetKeys(text, "Renderer", [("ForceSync", on ? "1" : "0")], "=")) is { } done
            ? [done] : [];
    }

    public static IReadOnlyList<string> SupermodelVibration(string? executablePath, bool on)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath)
            || !string.Equals(Path.GetFileName(executablePath), "supermodel.exe", StringComparison.OrdinalIgnoreCase))
            return [];
        var config = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executablePath))!, "Config");
        if (!IsLocalDirectory(config))
            return [];
        var changed = new List<string>();
        foreach (var file in new[] { Path.Combine(config, "Supermodel.ini"), Path.Combine(config, "Supermodel.base.ini") })
            if (File.Exists(file) && Apply(file, text => SetKeys(text, "Global", [("ForceFeedback", on ? "1" : "0")], " = ")) is { } done)
                changed.Add(done);
        return changed;
    }

    /// <summary>
    /// The Model 2 Emulator's widescreen for one game: its LUA script (scripts\&lt;rom&gt;.lua) starts with wide=true
    /// or wide=false, and draws the 3D wider when true in a wide full screen. Only scripts that have widescreen
    /// change; the first change keeps the script as .original. Returns the changed file, or null.
    /// </summary>
    public static string? Model2Widescreen(string emulatorFolder, string rom, bool wide)
    {
        if (rom.Length == 0 || !rom.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            return null;
        var script = Path.Combine(emulatorFolder, "scripts", rom.ToLowerInvariant() + ".lua");
        return File.Exists(script) ? Apply(script, text => Model2WideScript(text, wide)) : null;
    }

    /// <summary>Whether the game's LUA script in the emulator's scripts folder can turn widescreen on.</summary>
    public static bool Model2HasWideScript(string emulatorFolder, string rom) =>
        rom.Length > 0 && rom.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
        && Path.Combine(emulatorFolder, "scripts", rom.ToLowerInvariant() + ".lua") is var script && File.Exists(script)
        && File.ReadAllText(script, Encoding.Latin1).Contains("SetWideScreen(1)");

    public static string Model2WideScript(string script, bool wide) => !script.Contains("SetWideScreen(1)")
        ? script
        : new Regex(@"^(\s*wide\s*=\s*)(true|false)\b", RegexOptions.Multiline).Replace(script, "${1}" + (wide ? "true" : "false"), 1);

    /// <summary>A Model 2 Emulator folder: EMULATOR.INI with an [Input] section.</summary>
    public static bool IsModel2Folder(string directory)
    {
        var ini = Path.Combine(directory, "EMULATOR.INI");
        return File.Exists(ini) && Regex.IsMatch(File.ReadAllText(ini, Encoding.Latin1), @"^\s*\[Input\]",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
    }

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static string? Apply(string path, Func<string, string> change)
    {
        // Latin-1 keeps every byte as it was, whatever the file's encoding.
        var text = File.ReadAllText(path, Encoding.Latin1);
        var changed = change(text);
        if (changed == text)
            return null;
        var original = path + ".original";
        if (!File.Exists(original))
            File.Copy(path, original);
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".unified-emulator-setup-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temporary, Encoding.Latin1.GetBytes(changed));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return path;
    }

    private static readonly Regex Header = new(@"^\s*\[(?<name>[^\]]*)\]");

    private static (int Start, int End) FindSection(List<string> lines, string section)
    {
        var start = lines.FindIndex(line => Header.Match(line) is { Success: true } match
            && string.Equals(match.Groups["name"].Value.Trim(), section, StringComparison.OrdinalIgnoreCase));
        if (start < 0)
            return (-1, -1);
        var end = lines.FindIndex(start + 1, line => Header.IsMatch(line));
        return (start, end < 0 ? lines.Count : end);
    }

    private static Regex KeyLine(string key) =>
        new($@"^(?<lead>\s*{Regex.Escape(key)}\s*=[ \t]*)(?<value>[^;\s]*)(?<rest>.*)$", RegexOptions.IgnoreCase);

    private static bool HasKey(string ini, string section, string key)
    {
        var lines = ini.Replace("\r\n", "\n").Split('\n').ToList();
        var (start, end) = FindSection(lines, section);
        var pattern = KeyLine(key);
        return start >= 0 && lines.Skip(start + 1).Take(end - start - 1).Any(line => pattern.IsMatch(line));
    }

    /// <summary>Replaces only the values of these keys in one section, adding the missing ones under its header.</summary>
    private static string SetKeys(string ini, string section, IReadOnlyList<(string Key, string Value)> values, string separator,
        bool plainHeader = false)
    {
        var newline = ini.Contains("\r\n") ? "\r\n" : "\n";
        var lines = ini.Replace("\r\n", "\n").Split('\n').ToList();
        var (start, end) = FindSection(lines, section);
        if (start < 0)
        {
            // Supermodel writes "[ Global ]"; Model 2 writes "[Renderer]".
            if (lines.Count > 0 && lines[^1].Length == 0)
                lines.RemoveAt(lines.Count - 1);
            lines.Add(separator == "=" || plainHeader ? $"[{section}]" : $"[ {section} ]");
            start = lines.Count - 1;
            end = lines.Count;
            lines.Add("");
        }

        var missing = new List<string>();
        foreach (var (key, value) in values)
        {
            var pattern = KeyLine(key);
            var found = false;
            for (var index = start + 1; index < end; index++)
            {
                if (pattern.Match(lines[index]) is not { Success: true } match)
                    continue;
                found = true;
                lines[index] = match.Groups["lead"].Value + value + match.Groups["rest"].Value;
            }
            if (!found)
                missing.Add(key + separator + value);
        }
        lines.InsertRange(start + 1, missing);
        return string.Join(newline, lines);
    }

    internal static bool IsLocalDirectory(string path) =>
        Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
}

/// <summary>The settings window's Dolphin and PCSX2 choices (see <see cref="DisplayResolution.PrepareConsole"/>).</summary>
public sealed record ConsoleDisplay(bool Fullscreen = true, bool Sharp = true, bool VSync = true, bool QuietExit = true,
    bool Widescreen = false, bool WidescreenHack = false, bool Fsr = false, bool Docked = true);
