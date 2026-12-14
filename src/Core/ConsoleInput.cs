using System.Globalization;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// PCSX2 in any folder, like the Model 2 Emulator and Supermodel: player 1 gets RetroArch's controls, the pad by
/// position (XInput, the first pad connected, or the first slot so a pad plugged in later works) and the plugin's
/// keyboard (see <see cref="KeyboardKeys"/>) together, with a game's changes from game-controls.json. Only [Pad1], the
/// XInput source and the pad's hotkey chords change in PCSX2.ini; the file as it was is kept once as .original.
/// </summary>
public static class Pcsx2Input
{
    /// <summary>DualShock 2 inputs and the RetroPad input RetroArch's layout puts there (by position).</summary>
    public static readonly (string Input, string Id)[] Inputs =
    [
        ("Cross", "b"), ("Circle", "a"), ("Square", "y"), ("Triangle", "x"),
        ("L1", "l"), ("R1", "r"), ("L2", "l2"), ("R2", "r2"), ("L3", "l3"), ("R3", "r3"),
        ("Select", "select"), ("Start", "start"),
        ("Up", "up"), ("Down", "down"), ("Left", "left"), ("Right", "right"),
        ("LUp", "l_y_minus"), ("LDown", "l_y_plus"), ("LLeft", "l_x_minus"), ("LRight", "l_x_plus"),
        ("RUp", "r_y_minus"), ("RDown", "r_y_plus"), ("RLeft", "r_x_minus"), ("RRight", "r_x_plus")
    ];

    private static readonly IReadOnlyDictionary<string, string> Pad = new Dictionary<string, string>
    {
        ["b"] = "A", ["a"] = "B", ["y"] = "X", ["x"] = "Y", ["l"] = "LeftShoulder", ["r"] = "RightShoulder",
        ["l2"] = "+LeftTrigger", ["r2"] = "+RightTrigger", ["l3"] = "LeftStick", ["r3"] = "RightStick",
        ["select"] = "Back", ["start"] = "Start", ["up"] = "DPadUp", ["down"] = "DPadDown", ["left"] = "DPadLeft", ["right"] = "DPadRight",
        ["l_x_minus"] = "-LeftX", ["l_x_plus"] = "+LeftX", ["l_y_minus"] = "-LeftY", ["l_y_plus"] = "+LeftY",
        ["r_x_minus"] = "-RightX", ["r_x_plus"] = "+RightX", ["r_y_minus"] = "-RightY", ["r_y_plus"] = "+RightY"
    };

    /// <summary>The settings window's list: each RetroPad input with the DualShock 2 inputs on it.</summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls() =>
        Inputs.GroupBy(entry => entry.Id).Select(group => (group.Key, group.Select(entry => entry.Input).ToArray())).ToList();

    /// <summary>
    /// The folder PCSX2 keeps its settings in: beside it when portable (portable.ini or portable.txt), otherwise
    /// Documents\PCSX2.
    /// </summary>
    public static string DataDirectory(string executableDirectory, string? documents = null) =>
        File.Exists(Path.Combine(executableDirectory, "portable.ini")) || File.Exists(Path.Combine(executableDirectory, "portable.txt"))
            ? executableDirectory
            : Path.Combine(documents ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PCSX2");

    /// <summary>PCSX2.ini with player 1 on this XInput slot and the plugin's keyboard; other settings stay.</summary>
    public static string Render(string ini, int slot, ControlSetup? controls = null, bool hotkeys = true)
    {
        controls ??= ControlSetup.Default;
        var source = "XInput-" + slot.ToString(CultureInfo.InvariantCulture) + "/";
        var entries = new List<(string, IReadOnlyList<string>)> { ("Type", ["DualShock2"]) };
        foreach (var (input, id) in Inputs)
        {
            var to = controls.Input(id);
            var values = new List<string>();
            if (Key(controls.Keyboard.GetValueOrDefault(to)) is { } key)
                values.Add("Keyboard/" + key);
            if (Pad.TryGetValue(to, out var button))
                values.Add(source + button);
            entries.Add((input, values));
        }
        var result = IniSection.MergeLists(ini, "Pad1", entries);
        result = IniSection.Merge(result, "InputSources", new Dictionary<string, string> { ["XInput"] = "true" });
        // Select + a button, as RetroBat: the player's own hotkeys stay, the pad chords are added once. Esc ends the game,
        // as in the other emulators (PCSX2 opens its pause menu with it; Select + A still does).
        const string Escape = "Keyboard/Escape";
        var chords = new List<(string, IReadOnlyList<string>)>();
        foreach (var (action, button) in EmulatorHotkeys.Pcsx2Bindings)
        {
            var values = new List<string>();
            if (action == "ShutdownVM")
                values.Add(Escape);
            if (hotkeys && button is not null)
                values.Add($"{source}Back & {source}{button}");
            chords.Add((action, values));
        }
        return IniSection.MergeLists(result, "Hotkeys", chords, value => !value.StartsWith("XInput-", StringComparison.OrdinalIgnoreCase)
            && !value.Equals(Escape, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>PCSX2's name for a RetroArch key (PCSX2 has one Shift, Control and Alt for both sides).</summary>
    public static string? Key(string? name) => name switch
    {
        null => null,
        { Length: 1 } when char.IsAsciiLetterLower(name[0]) => name.ToUpperInvariant(),
        _ when name.StartsWith("num", StringComparison.Ordinal) && name.Length == 4 => name[3..],
        _ when name.StartsWith("keypad", StringComparison.Ordinal) => "Numpad" + name[6..],
        _ when Regex.IsMatch(name, "^f[0-9]+$") => name.ToUpperInvariant(),
        "up" => "Up", "down" => "Down", "left" => "Left", "right" => "Right",
        "enter" => "Return", "kp_enter" => "NumpadEnter", "rshift" or "shift" => "Shift", "ctrl" or "rctrl" => "Control",
        "alt" or "ralt" => "Alt", "space" => "Space", "tab" => "Tab", "backspace" => "Backspace", "insert" => "Insert",
        "del" => "Delete", "home" => "Home", "end" => "End", "pageup" => "PageUp", "pagedown" => "PageDown",
        "comma" => "Comma", "period" => "Period", "slash" => "Slash", "semicolon" => "Semicolon", "quote" => "Apostrophe",
        "leftbracket" => "BracketLeft", "rightbracket" => "BracketRight", "backslash" => "Backslash", "minus" => "Minus",
        "equals" => "Equal", "backquote" => "QuoteLeft",
        _ => null
    };
}

/// <summary>
/// Dolphin in any folder: the GameCube pad (GCPadNew.ini [GCPad1]) and the Wii Remote with Nunchuk (WiimoteNew.ini
/// [Wiimote1]) of player 1 get RetroArch's controls, the XInput pad by position and the plugin's keyboard together
/// (Dolphin reads the keyboard through its full device name, `DInput/0/Keyboard Mouse:KEY`), with a game's changes.
/// </summary>
public static class DolphinInput
{
    public const string Keyboard = "DInput/0/Keyboard Mouse";

    /// <summary>GameCube inputs and their RetroPad input.</summary>
    public static readonly (string Input, string Id)[] GameCube =
    [
        ("Buttons/A", "b"), ("Buttons/B", "a"), ("Buttons/X", "y"), ("Buttons/Y", "x"), ("Buttons/Z", "r"), ("Buttons/Start", "start"),
        ("D-Pad/Up", "up"), ("D-Pad/Down", "down"), ("D-Pad/Left", "left"), ("D-Pad/Right", "right"),
        ("Main Stick/Up", "l_y_minus"), ("Main Stick/Down", "l_y_plus"), ("Main Stick/Left", "l_x_minus"), ("Main Stick/Right", "l_x_plus"),
        ("C-Stick/Up", "r_y_minus"), ("C-Stick/Down", "r_y_plus"), ("C-Stick/Left", "r_x_minus"), ("C-Stick/Right", "r_x_plus"),
        ("Triggers/L", "l2"), ("Triggers/L-Analog", "l2"), ("Triggers/R", "r2"), ("Triggers/R-Analog", "r2"),
        // Triforce arcade games (Dolphin attaches the baseboard by itself): Select inserts a coin, as in the other arcades.
        ("Triforce/Coin", "select")
    ];

    // Triforce Test and Service are keyboard only, on Supermodel's keys (0 and 9).
    private static readonly (string Input, string Key)[] TriforceKeys = [("Triforce/Test", "0"), ("Triforce/Service", "9")];

    /// <summary>Wii Remote with Nunchuk inputs and their RetroPad input (the right stick points).</summary>
    public static readonly (string Input, string Id)[] Wii =
    [
        ("Buttons/A", "b"), ("Buttons/B", "a"), ("Buttons/1", "y"), ("Buttons/2", "x"),
        ("Buttons/+", "start"), ("Buttons/-", "select"), ("Buttons/Home", "r3"),
        ("D-Pad/Up", "up"), ("D-Pad/Down", "down"), ("D-Pad/Left", "left"), ("D-Pad/Right", "right"),
        ("Shake/X", "r"), ("Shake/Y", "r"), ("Shake/Z", "r"),
        ("IR/Up", "r_y_minus"), ("IR/Down", "r_y_plus"), ("IR/Left", "r_x_minus"), ("IR/Right", "r_x_plus"),
        ("Nunchuk/Buttons/C", "l"), ("Nunchuk/Buttons/Z", "l2"),
        ("Nunchuk/Shake/X", "r2"), ("Nunchuk/Shake/Y", "r2"), ("Nunchuk/Shake/Z", "r2"),
        ("Nunchuk/Stick/Up", "l_y_minus"), ("Nunchuk/Stick/Down", "l_y_plus"),
        ("Nunchuk/Stick/Left", "l_x_minus"), ("Nunchuk/Stick/Right", "l_x_plus")
    ];

    // Dolphin's XInput names; its Y axes are positive upwards.
    private static readonly IReadOnlyDictionary<string, string> Pad = new Dictionary<string, string>
    {
        ["b"] = "Button A", ["a"] = "Button B", ["y"] = "Button X", ["x"] = "Button Y", ["l"] = "Shoulder L", ["r"] = "Shoulder R",
        ["l2"] = "Trigger L", ["r2"] = "Trigger R", ["l3"] = "Thumb L", ["r3"] = "Thumb R", ["select"] = "Back", ["start"] = "Start",
        ["up"] = "Pad N", ["down"] = "Pad S", ["left"] = "Pad W", ["right"] = "Pad E",
        ["l_x_minus"] = "Left X-", ["l_x_plus"] = "Left X+", ["l_y_minus"] = "Left Y+", ["l_y_plus"] = "Left Y-",
        ["r_x_minus"] = "Right X-", ["r_x_plus"] = "Right X+", ["r_y_minus"] = "Right Y+", ["r_y_plus"] = "Right Y-"
    };

    /// <summary>The settings window's list for a GameCube or Wii game.</summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls(bool wii) =>
        (wii ? Wii : GameCube).GroupBy(entry => entry.Id)
            .Select(group => (group.Key, group.Select(entry => entry.Input).Distinct().ToArray())).ToList();

    /// <summary>[GCPad1] or [Wiimote1] bindings for this XInput slot and the plugin's keyboard.</summary>
    public static IReadOnlyDictionary<string, string> Render(int slot, bool wii, ControlSetup? controls = null, string? device = null,
        bool stickMovesDpad = false)
    {
        controls ??= ControlSetup.Default;
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Device"] = device ?? XInputDevice(slot)
        };
        var curve = !wii && device?.StartsWith("SDL/", StringComparison.Ordinal) == true;
        if (wii)
        {
            bindings["Source"] = "1";
            bindings["Extension"] = "Nunchuk";
        }
        foreach (var (input, id) in wii ? Wii : GameCube)
        {
            var to = controls.Input(id);
            var parts = new List<string>();
            if (Pad.TryGetValue(to, out var button))
                // A Switch-mode pad (SDL) reaches the stick's end early, so its GameCube stick gets a softer centre.
                parts.Add(curve && input.StartsWith("Main Stick/", StringComparison.Ordinal) && Regex.IsMatch(button, @"^(Left|Right) [XY][+-]$")
                    ? $"pow(`{button}`, {SdlStickCurve})" : $"`{button}`");
            if (Key(controls.Keyboard.GetValueOrDefault(to)) is { } key)
                parts.Add($"`{Keyboard}:{key}`");
            bindings[input] = string.Join(" | ", parts);
        }
        if (!wii)
        {
            foreach (var (input, key) in TriforceKeys)
                bindings[input] = $"`{Keyboard}:{key}`";
            // Dolphin ignores the whole pad, keyboard included, while its device is unplugged.
            bindings["Options/Always Connected"] = "True";
            // Games that only read the D-pad also take the left stick there.
            if (stickMovesDpad)
                foreach (var direction in new[] { "Up", "Down", "Left", "Right" })
                    if (Pad.TryGetValue(controls.Input(GameCube.First(entry => entry.Input == "Main Stick/" + direction).Id), out var axis))
                        bindings["D-Pad/" + direction] = string.Join(" | ",
                            new[] { bindings["D-Pad/" + direction], $"`{axis}`" }.Where(part => part.Length > 0));
        }
        return bindings;
    }

    /// <summary>
    /// Triforce games whose players move with the D-pad only (Dolphin's Virtua Striker 2002 adapter reads no stick).
    /// </summary>
    public static bool StickMovesDpad(string? gameId) => gameId is { Length: >= 3 } && gameId.StartsWith("GEY", StringComparison.Ordinal);

    // Dolphin's pow(input, exponent): 1.5 halves a third of the way out (0.33 -> 0.19) and keeps the end at 1.
    private const string SdlStickCurve = "1.5";

    private static string XInputDevice(int slot) => $"XInput/{slot.ToString(CultureInfo.InvariantCulture)}/Gamepad";

    // The plugin's earlier chords: any XInput binding, or an SDL Select chord.
    private static bool IsPluginChord(string part) =>
        part.Contains("XInput/") || (part.StartsWith("`SDL/", StringComparison.Ordinal) && part.Contains(":Back` &"));

    /// <summary>
    /// Dolphin's device for a pad that is not XInput (a Switch-mode pad), from PadHelper's SDL3 list
    /// ("guid, XInput player or -1, name"): Dolphin names SDL pads by SDL3's name, and its SDL buttons and axes
    /// answer to the XInput names (south button is "Button A"), so the same bindings work. Null without one.
    /// </summary>
    public static string? SdlDevice(IEnumerable<string> lines)
    {
        var pads = lines.Select(line => line.Split('\t')).Where(parts => parts.Length >= 3 && parts[0] != "error"
            && parts[2].Trim().Length > 0).Select(parts => (Player: parts[1].Trim(), Name: parts[2].Trim())).ToList();
        var pad = pads.FirstOrDefault(entry => entry.Player == "-1");
        pad = pad.Name is null ? pads.FirstOrDefault() : pad;
        return pad.Name is null ? null : "SDL/0/" + pad.Name;
    }

    /// <summary>Hotkeys.ini with the pad's Select chords (as RetroBat) added once to the player's own hotkeys.</summary>
    public static string Hotkeys(string ini, int slot, string? device = null)
    {
        var source = (device ?? XInputDevice(slot)) + ":";
        var bindings = EmulatorHotkeys.DolphinBindings.ToDictionary(item => item.Action,
            item => item.Button is null ? "" : $"`{source}Back` & `{source}{item.Button}`", StringComparer.OrdinalIgnoreCase);
        return IniSection.Merge(ini, "Hotkeys", bindings, combine: (previous, chord) =>
        {
            // Earlier chords of the plugin (any slot) go, the player's own bindings stay.
            var own = TopLevel(previous.Trim()).Select(Unwrap).Where(part => part.Length > 0 && !IsPluginChord(part)).ToList();
            var parts = chord.Length == 0 ? own : own.Append(chord).ToList();
            return parts.Count switch { 0 => "", 1 => parts[0], _ => string.Join(" | ", parts.Select(part => $"({part})")) };
        });
    }

    /// <summary>
    /// Dolphin's own default hotkeys on Windows (HotkeyManager::LoadDefaults), for a Dolphin without Hotkeys.ini:
    /// Dolphin only uses its defaults when the file is missing, and a key the file leaves out is unbound.
    /// </summary>
    public static string DefaultHotkeys()
    {
        var lines = new List<string>
        {
            "[Hotkeys]",
            "Device = DInput/0/Keyboard Mouse",
            "General/Open = @(Ctrl+O)",
            "General/Toggle Pause = F10",
            "General/Stop = ESCAPE",
            "General/Toggle Fullscreen = @(Alt+RETURN)",
            "General/Take Screenshot = F9",
            "General/Open Achievements = @(Alt+A)",
            "Emulation Speed/Disable Emulation Speed Limit = TAB",
            "Stepping/Step Into = F11",
            "Stepping/Step Over = @(Shift+F10)",
            "Stepping/Step Out = @(Shift+F11)",
            "Breakpoint/Toggle Breakpoint = @(Shift+F9)",
            "Wii/Connect Wii Remote 1 = @(Alt+F5)",
            "Wii/Connect Wii Remote 2 = @(Alt+F6)",
            "Wii/Connect Wii Remote 3 = @(Alt+F7)",
            "Wii/Connect Wii Remote 4 = @(Alt+F8)",
            "Wii/Connect Balance Board = @(Alt+F9)"
        };
        for (var slot = 1; slot <= 8; slot++)
            lines.Add($"Load State/Load State Slot {slot} = F{slot}");
        for (var slot = 1; slot <= 8; slot++)
            lines.Add($"Save State/Save State Slot {slot} = @(Shift+F{slot})");
        lines.AddRange(
        [
            "Other State Hotkeys/Undo Load State = F12",
            "Other State Hotkeys/Undo Save State = @(Shift+F12)",
            "GBA Core/Load ROM = @(`Ctrl`+`Shift`+`O`)",
            "GBA Core/Unload ROM = @(`Ctrl`+`Shift`+`W`)",
            "GBA Core/Reset = @(`Ctrl`+`Shift`+`R`)",
            "GBA Volume/Volume Down = `SUBTRACT`",
            "GBA Volume/Volume Up = `ADD`",
            "GBA Volume/Volume Toggle Mute = `M`",
            "GBA Window Size/1x = `NUMPAD1`",
            "GBA Window Size/2x = `NUMPAD2`",
            "GBA Window Size/3x = `NUMPAD3`",
            "GBA Window Size/4x = `NUMPAD4`",
            "USB Emulation Devices/Show Skylanders Portal = @(Ctrl+P)",
            "USB Emulation Devices/Show Infinity Base = @(Ctrl+I)"
        ]);
        return string.Join("\r\n", lines) + "\r\n";
    }

    /// <summary>An expression's alternatives: its parts split at the | signs outside brackets.</summary>
    private static IEnumerable<string> TopLevel(string expression)
    {
        var depth = 0;
        var start = 0;
        for (var index = 0; index < expression.Length; index++)
        {
            depth += expression[index] switch { '(' => 1, ')' => -1, _ => 0 };
            if (expression[index] == '|' && depth == 0)
            {
                yield return expression[start..index].Trim();
                start = index + 1;
            }
        }
        yield return expression[start..].Trim();
    }

    private static string Unwrap(string part)
    {
        if (part.Length < 2 || part[0] != '(' || part[^1] != ')')
            return part;
        var depth = 0;
        for (var index = 0; index < part.Length - 1; index++)
        {
            depth += part[index] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth == 0)
                return part; // the first bracket closes before the end: (a) & (b)
        }
        return Unwrap(part[1..^1].Trim());
    }

    /// <summary>
    /// Dolphin's user folder for this Dolphin.exe: --user/-u on the command line, User beside it when portable
    /// (portable.txt), else Documents\Dolphin Emulator when it exists, else %AppData%\Dolphin Emulator.
    /// </summary>
    public static string UserDirectory(string executableDirectory, string? commandLine, string? documents = null, string? appData = null)
    {
        if (commandLine is not null && Regex.Match(commandLine, @"(?:--user[= ]|-u\s+)\s*(?:""(?<path>[^""]+)""|(?<path>[^\s""]+))")
            is { Success: true } user)
            return Path.GetFullPath(Path.Combine(executableDirectory, user.Groups["path"].Value));
        if (File.Exists(Path.Combine(executableDirectory, "portable.txt")))
            return Path.Combine(executableDirectory, "User");
        var old = Path.Combine(documents ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Dolphin Emulator");
        return Directory.Exists(old) ? old
            : Path.Combine(appData ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dolphin Emulator");
    }

    /// <summary>
    /// The disc's six-character game id (GALE01): at the start of an ISO/GCM, after the 32 KiB header of a CISO, inside
    /// the second header of a WIA/RVZ. Null for other files (GCZ, DOL, ELF) or anything that does not look like an id.
    /// </summary>
    /// <summary>
    /// The game ID Dolphin itself uses, from DolphinTool beside it: Triforce games are known by their boot ID, not the
    /// disc header's (Virtua Striker 2002 is GEYP6E, its header GVSJ8P). Without DolphinTool, the header's.
    /// </summary>
    public static string? DolphinGameId(string? path, string? dolphinFolder)
    {
        var tool = dolphinFolder is null ? null : Path.Combine(dolphinFolder, "DolphinTool.exe");
        if (tool is not null && File.Exists(tool) && !string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo(tool) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                start.ArgumentList.Add("header");
                start.ArgumentList.Add("-i");
                start.ArgumentList.Add(Path.GetFullPath(path));
                using var process = System.Diagnostics.Process.Start(start);
                if (process is not null)
                {
                    var output = process.StandardOutput.ReadToEndAsync();
                    if (process.WaitForExit(10000) && ToolGameId(output.Result) is { } id)
                        return id;
                    if (!process.HasExited)
                        process.Kill();
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
            }
        }
        return GameId(path);
    }

    /// <summary>The "Game ID: …" line of DolphinTool's header output.</summary>
    public static string? ToolGameId(string output) =>
        Regex.Match(output, @"^Game ID:\s*([A-Z0-9]{6})\s*$", RegexOptions.Multiline) is { Success: true } match ? match.Groups[1].Value : null;

    public static string? GameId(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;
        try
        {
            using var file = File.OpenRead(path);
            var head = new byte[0x8006];
            var read = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            var offset = read >= 4 && head[0] == 'R' && head[1] == 'V' && head[2] == 'Z' && head[3] == 1 ? 0x58
                : read >= 4 && head[0] == 'W' && head[1] == 'I' && head[2] == 'A' && head[3] == 1 ? 0x58
                : read >= 4 && head[0] == 'C' && head[1] == 'I' && head[2] == 'S' && head[3] == 'O' ? 0x8000
                : 0;
            if (read < offset + 6)
                return null;
            var id = System.Text.Encoding.ASCII.GetString(head, offset, 6);
            return id.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)) ? id : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The widescreen code Dolphin ships for this game (Sys\GameSettings\ID6.ini, then ID3.ini): its section
    /// (Gecko or ActionReplay) and its name, "$16:9 Widescreen" when there are several.
    /// </summary>
    public static (string Section, string Name)? WidescreenCode(string gameSettings, string id)
    {
        foreach (var file in new[] { id, id[..3] }.Select(name => Path.Combine(gameSettings, name + ".ini")).Where(File.Exists))
        {
            var section = "";
            var found = new List<(string, string)>();
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (line.StartsWith('[') && line.EndsWith(']'))
                    section = line[1..^1];
                else if (section is "Gecko" or "ActionReplay" && line.StartsWith('$')
                    && Regex.IsMatch(line, "widescreen|16:9", RegexOptions.IgnoreCase))
                    found.Add((section, line));
            }
            if (found.Count > 0)
                return found.FirstOrDefault(code => code.Item2 == "$16:9 Widescreen") is { Item1: not null } best ? best : found[0];
        }
        return null;
    }

    /// <summary>A game's settings with one code listed (or not) under [Gecko_Enabled] / [ActionReplay_Enabled].</summary>
    public static string EnableCode(string ini, string section, string name, bool on)
    {
        var newline = ini.Contains("\r\n") ? "\r\n" : "\n";
        var lines = ini.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        var header = $"[{section}_Enabled]";
        var start = lines.FindIndex(line => line.Trim().Equals(header, StringComparison.OrdinalIgnoreCase));
        var end = start < 0 ? -1 : lines.FindIndex(start + 1, line => line.TrimStart().StartsWith('['));
        if (end < 0)
            end = lines.Count;
        var before = string.Join(newline, lines);
        var present = start >= 0 && lines.Skip(start + 1).Take(end - start - 1).Any(line => line.Trim() == name);
        if (on && !present)
        {
            if (start < 0)
            {
                lines.Add(header);
                end = lines.Count;
            }
            lines.Insert(end, name);
        }
        else if (!on && present)
            lines.RemoveAt(lines.FindIndex(start + 1, line => line.Trim() == name));
        var after = string.Join(newline, lines);
        return after == before ? ini : after + newline;
    }

    /// <summary>Dolphin's name for a RetroArch key (DirectInput names; left and right keys apart).</summary>
    public static string? Key(string? name) => name switch
    {
        null => null,
        { Length: 1 } when char.IsAsciiLetterLower(name[0]) => name.ToUpperInvariant(),
        _ when name.StartsWith("num", StringComparison.Ordinal) && name.Length == 4 => name[3..],
        _ when name.StartsWith("keypad", StringComparison.Ordinal) => "NUMPAD" + name[6..],
        _ when Regex.IsMatch(name, "^f[0-9]+$") => name.ToUpperInvariant(),
        "up" => "UP", "down" => "DOWN", "left" => "LEFT", "right" => "RIGHT",
        "enter" => "RETURN", "kp_enter" => "NUMPADENTER", "rshift" => "RSHIFT", "shift" => "LSHIFT", "ctrl" => "LCONTROL",
        "rctrl" => "RCONTROL", "alt" => "LMENU", "ralt" => "RMENU", "space" => "SPACE", "tab" => "TAB", "backspace" => "BACK",
        "insert" => "INSERT", "del" => "DELETE", "home" => "HOME", "end" => "END", "pageup" => "PRIOR", "pagedown" => "NEXT",
        "comma" => "COMMA", "period" => "PERIOD", "slash" => "SLASH", "semicolon" => "SEMICOLON", "quote" => "APOSTROPHE",
        "leftbracket" => "LBRACKET", "rightbracket" => "RBRACKET", "backslash" => "BACKSLASH", "minus" => "MINUS",
        "equals" => "EQUALS", "backquote" => "GRAVE",
        _ => null
    };
}
