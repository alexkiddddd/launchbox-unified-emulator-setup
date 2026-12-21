using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Eden (Switch, the yuzu family) in any folder, like Ryujinx: player 1 gets RetroArch's controls by position, with a
/// game's changes from game-controls.json. Eden names a pad by its SDL GUID (CRC zeroed) and binds raw SDL joystick
/// buttons, hats and axes. The plugin's helper lists the pads with SDL3: pads on SDL's HIDAPI drivers (Switch,
/// PlayStation) get Eden's own button order, which SDL3 numbers differently; the others take their binds from SDL's
/// gamepad mapping. With no pad, the plugin's keyboard. Only player 1's input lines in qt-config.ini change; the file as
/// it was is kept once as .original.
/// </summary>
public static class EdenInput
{
    /// <summary>Switch inputs, Eden's key for each and the RetroPad input RetroArch's layout puts there.</summary>
    public static readonly (string Input, string Key, string Id)[] Inputs =
    [
        ("A", "button_a", "a"), ("B", "button_b", "b"), ("X", "button_x", "x"), ("Y", "button_y", "y"),
        ("L", "button_l", "l"), ("R", "button_r", "r"), ("ZL", "button_zl", "l2"), ("ZR", "button_zr", "r2"),
        ("Left stick button", "button_lstick", "l3"), ("Right stick button", "button_rstick", "r3"),
        ("-", "button_minus", "select"), ("+", "button_plus", "start"),
        ("D-Pad Up", "button_dup", "up"), ("D-Pad Down", "button_ddown", "down"),
        ("D-Pad Left", "button_dleft", "left"), ("D-Pad Right", "button_dright", "right")
    ];

    // Eden's SDL2 numbers for a HIDAPI pad (SDL's gamepad button order, by position: 0 is the bottom face button).
    private static readonly IReadOnlyDictionary<string, string> Hidapi = new Dictionary<string, string>
    {
        ["b"] = "button:0", ["a"] = "button:1", ["y"] = "button:2", ["x"] = "button:3", ["select"] = "button:4",
        ["start"] = "button:6", ["l3"] = "button:7", ["r3"] = "button:8", ["l"] = "button:9", ["r"] = "button:10",
        ["up"] = "button:11", ["down"] = "button:12", ["left"] = "button:13", ["right"] = "button:14",
        ["l2"] = "axis:4,threshold:0.500000,invert:+", ["r2"] = "axis:5,threshold:0.500000,invert:+"
    };

    // SDL's gamepad input for each RetroPad input (by position: SDL's "a" is the bottom button).
    private static readonly IReadOnlyDictionary<string, string> SdlNames = new Dictionary<string, string>
    {
        ["b"] = "a", ["a"] = "b", ["y"] = "x", ["x"] = "y", ["select"] = "back", ["start"] = "start",
        ["l3"] = "leftstick", ["r3"] = "rightstick", ["l"] = "leftshoulder", ["r"] = "rightshoulder",
        ["l2"] = "lefttrigger", ["r2"] = "righttrigger", ["up"] = "dpup", ["down"] = "dpdown", ["left"] = "dpleft", ["right"] = "dpright"
    };

    private static readonly (string Key, string Up, string Down, string Left, string Right)[] KeyboardSticks =
    [
        ("lstick", "l_y_minus", "l_y_plus", "l_x_minus", "l_x_plus"),
        ("rstick", "r_y_minus", "r_y_plus", "r_x_minus", "r_x_plus")
    ];

    /// <summary>The settings window's list: each RetroPad input with the Switch inputs on it.</summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls() =>
        Inputs.GroupBy(entry => entry.Id).Select(group => (group.Key, group.Select(entry => entry.Input).ToArray())).ToList();

    /// <summary>Eden's data folder: "user" beside it when that folder exists (portable), else %AppData%\eden.</summary>
    public static string DataDirectory(string executableDirectory, string? appData = null)
    {
        var portable = Path.Combine(executableDirectory, "user");
        return Directory.Exists(portable) ? portable
            : Path.Combine(appData ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "eden");
    }

    /// <summary>A pad for Eden: its GUID, its number among identical pads, name, HIDAPI or not, and SDL's mapping.</summary>
    public readonly record struct Pad(string Guid, int Port, string Name, bool Hidapi, string Mapping);

    /// <summary>
    /// Eden's GUID for an SDL3 GUID: SDL2's (a HIDAPI pad is always on the USB bus there, see
    /// <see cref="CemuInput.Sdl2Guid"/>) with the CRC (hex digits 4 to 7) zeroed, as Eden writes it.
    /// </summary>
    public static string EdenGuid(string sdl3Guid)
    {
        var guid = CemuInput.Sdl2Guid(sdl3Guid.ToLowerInvariant());
        return guid.Length == 32 ? guid[..4] + "0000" + guid[8..] : guid;
    }

    /// <summary>
    /// The pad for player 1 from the helper's lines ("guid&lt;TAB&gt;XInput player&lt;TAB&gt;name&lt;TAB&gt;mapping",
    /// in SDL's order): the pad on this XInput slot, else the first. Identical pads are numbered in that order.
    /// </summary>
    public static Pad? Choose(IEnumerable<string> lines, int? slot)
    {
        var pads = new List<(Pad Pad, int Player)>();
        var seen = new Dictionary<string, int>();
        foreach (var line in lines)
        {
            var parts = line.Split('\t');
            if (parts.Length < 3 || !Regex.IsMatch(parts[0], "^[0-9a-fA-F]{32}$")
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var player))
                continue;
            var guid = EdenGuid(parts[0]);
            var port = seen.GetValueOrDefault(guid);
            seen[guid] = port + 1;
            pads.Add((new Pad(guid, port, parts[2].Trim(), guid.Substring(28, 2) == "68", parts.Length > 3 ? parts[3] : ""), player));
        }
        if (pads.Count == 0)
            return null;
        return (slot is int wanted && pads.Any(pad => pad.Player == wanted) ? pads.First(pad => pad.Player == wanted) : pads[0]).Pad;
    }

    /// <summary>
    /// SDL's mapping as Eden's binds: "b3" → button:3, "h0.4" → hat:0,direction:down, "a5" → axis:5 (triggers as
    /// buttons pressed past half way), keyed by SDL's gamepad input name.
    /// </summary>
    public static Dictionary<string, string> MappingBinds(string mapping)
    {
        var binds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in mapping.Split(','))
        {
            var colon = part.IndexOf(':');
            if (colon <= 0)
                continue;
            var (name, bind) = (part[..colon], part[(colon + 1)..]);
            if (Regex.Match(bind, @"^b(\d+)$") is { Success: true } b)
                binds[name] = "button:" + b.Groups[1].Value;
            else if (Regex.Match(bind, @"^h(\d+)\.(1|2|4|8)$") is { Success: true } h)
                binds[name] = $"hat:{h.Groups[1].Value},direction:" + h.Groups[2].Value switch { "1" => "up", "2" => "right", "4" => "down", _ => "left" };
            else if (Regex.Match(bind, @"^\+?a(\d+)~?$") is { Success: true } a)
                binds[name] = "axis:" + a.Groups[1].Value;
        }
        return binds;
    }

    /// <summary>Player 1's lines: the pad by position (with its motion), or the plugin's keyboard without a pad.</summary>
    public static IReadOnlyList<(string Key, string Value)> Player1(Pad? pad, ControlSetup? controls = null)
    {
        controls ??= ControlSetup.Default;
        var values = new List<(string, string)> { ("type", "0"), ("connected", "true") };
        if (pad is not { } p)
        {
            foreach (var (_, key, id) in Inputs)
                values.Add((key, KeyboardButton(controls.Keyboard.GetValueOrDefault(controls.Input(id)))));
            foreach (var (key, up, down, left, right) in KeyboardSticks)
            {
                var directions = new[] { ("up", up), ("down", down), ("left", left), ("right", right) }
                    .Select(entry => entry.Item1 + ":" + Nested(KeyboardButton(controls.Keyboard.GetValueOrDefault(entry.Item2))));
                values.Add((key, "engine:analog_from_button," + string.Join(",", directions)
                    + ",modifier:" + Nested(KeyboardButton(null)) + ",modifier_scale:0.500000"));
            }
            return values;
        }
        var device = $"engine:sdl,port:{p.Port},guid:{p.Guid}";
        var mapped = p.Hidapi ? null : MappingBinds(p.Mapping);
        string? Bind(string id) => p.Hidapi ? Hidapi.GetValueOrDefault(id)
            : SdlNames.TryGetValue(id, out var name) && mapped!.TryGetValue(name, out var bind)
                ? (bind.StartsWith("axis:", StringComparison.Ordinal) ? bind + ",threshold:0.500000,invert:+" : bind) : null;
        foreach (var (_, key, id) in Inputs)
            values.Add((key, Bind(controls.Input(id)) is { } bind ? device + "," + bind : ""));
        string Stick(string x, string y, int defaultX, int defaultY)
        {
            var axisX = p.Hidapi ? $"{defaultX}" : mapped!.TryGetValue(x, out var bx) && bx.StartsWith("axis:", StringComparison.Ordinal) ? bx[5..] : $"{defaultX}";
            var axisY = p.Hidapi ? $"{defaultY}" : mapped!.TryGetValue(y, out var by) && by.StartsWith("axis:", StringComparison.Ordinal) ? by[5..] : $"{defaultY}";
            return $"{device},axis_x:{axisX},axis_y:{axisY},invert_x:+,invert_y:+,deadzone:0.150000";
        }
        values.Add(("lstick", Stick("leftx", "lefty", 0, 1)));
        values.Add(("rstick", Stick("rightx", "righty", 2, 3)));
        values.Add(("motionleft", $"engine:sdl,motion:0,port:{p.Port},guid:{p.Guid}"));
        values.Add(("motionright", $"engine:sdl,motion:0,port:{p.Port},guid:{p.Guid}"));
        return values;
    }

    /// <summary>qt-config.ini with player 1's lines; every other line stays.</summary>
    public static string Render(string ini, Pad? pad, ControlSetup? controls = null) =>
        SetKeys(ini, "Controls", Player1(pad, controls).Select(entry => ("player_0_" + entry.Key, entry.Value)).ToList());

    /// <summary>
    /// Eden's own display and exit settings: its full screen borderless, so at the desktop's resolution (full screen
    /// itself comes from -f on the command line: Eden resets its own start-in-full-screen setting when started with -g
    /// alone), the resolution for this screen (sharp: the screen's height over a docked Switch's 1080 lines, 1x to 4x)
    /// docked or handheld mode, AMD FSR to enlarge the picture to the screen (fsr; off leaves Eden's own filter) and stopping
    /// without asking.
    /// </summary>
    public static string Display(string ini, int height, bool fullscreen, bool sharp, bool quietExit, bool fsr = false,
        bool docked = true)
    {
        var scale = sharp && height > 0 ? Math.Clamp((int)Math.Round(height / 1080.0), 1, 4) : 1;
        var setup = scale switch { 1 => 3, 2 => 6, 3 => 7, _ => 8 }; // Eden's list: 3 = 1x, 6 = 2x, 7 = 3x, 8 = 4x
        var renderer = new List<(string, string)> { ("resolution_setup", setup.ToString(CultureInfo.InvariantCulture)) };
        if (fullscreen)
            renderer.Add(("fullscreen_mode", "0")); // borderless: the desktop's resolution, no display mode change
        if (fsr)
            renderer.Add(("scaling_filter", "6")); // Eden's list: 0 nearest neighbour (its default), 1 bilinear, 6 FSR
        var text = SetKeys(ini, "Renderer", renderer);
        // Docked (the Switch's higher resolution) or handheld as chosen, even after Home + X or F10 switched the last game.
        text = SetKeys(text, "System", [("use_docked_mode", docked ? "1" : "0")]);
        return SetKeys(text, "UI", [("confirmStop", quietExit ? "2" : "0")]);
    }

    /// <summary>Eden's keyboard bind for a RetroArch key (Qt key codes; Qt does not tell left and right keys apart).</summary>
    public static string KeyboardButton(string? name) =>
        $"engine:keyboard,code:{QtKey(name)?.ToString(CultureInfo.InvariantCulture) ?? "0"},toggle:0";

    public static int? QtKey(string? name) => name switch
    {
        null => null,
        { Length: 1 } when char.IsAsciiLetterLower(name[0]) => char.ToUpperInvariant(name[0]),
        _ when name.StartsWith("num", StringComparison.Ordinal) && name.Length == 4 && char.IsAsciiDigit(name[3]) => name[3],
        _ when name.StartsWith("keypad", StringComparison.Ordinal) && name.Length == 7 && char.IsAsciiDigit(name[6]) => name[6],
        _ when Regex.IsMatch(name, "^f([1-9]|1[0-9]|2[0-4])$") => 0x0100002F + int.Parse(name[1..], CultureInfo.InvariantCulture),
        "up" => 0x01000013, "down" => 0x01000015, "left" => 0x01000012, "right" => 0x01000014,
        "enter" => 0x01000004, "kp_enter" => 0x01000005, "shift" or "rshift" => 0x01000020, "ctrl" or "rctrl" => 0x01000021,
        "alt" or "ralt" => 0x01000023, "space" => 0x20, "tab" => 0x01000001, "backspace" => 0x01000003,
        "insert" => 0x01000006, "del" => 0x01000007, "home" => 0x01000010, "end" => 0x01000011,
        "pageup" => 0x01000016, "pagedown" => 0x01000017, "comma" => ',', "period" => '.', "slash" => '/',
        "semicolon" => ';', "quote" => '\'', "leftbracket" => '[', "rightbracket" => ']', "backslash" => '\\',
        "minus" => '-', "equals" => '=', "backquote" => '`',
        _ => null
    };

    // A bind inside another bind, escaped as Eden's ParamPackage does.
    private static string Nested(string value) => value.Replace("$", "$2").Replace(",", "$1").Replace(":", "$0");

    /// <summary>
    /// Sets "key=value" lines in one [section] of Eden's Qt-style ini, each with "key\default=false" so Eden reads the
    /// value; values with commas or colons are quoted as Eden writes them. Lines not named stay as they are.
    /// </summary>
    public static string SetKeys(string ini, string section, IReadOnlyList<(string Key, string Value)> values)
    {
        var newline = ini.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = ini.Replace("\r\n", "\n").Split('\n').ToList();
        var start = lines.FindIndex(line => line.Trim() == $"[{section}]");
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Length == 0)
                lines.RemoveAt(lines.Count - 1);
            lines.Add($"[{section}]");
            start = lines.Count - 1;
            lines.Add("");
        }
        var end = lines.FindIndex(start + 1, line => line.StartsWith('['));
        if (end < 0)
            end = lines.Count;
        var wanted = new List<string>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            names.Add(key);
            names.Add(key + "\\default");
            wanted.Add($"{key}\\default=false");
            wanted.Add($"{key}={(value.Contains(',') || value.Contains(':') ? "\"" + value + "\"" : value)}");
        }
        var kept = new List<string>();
        var insertAt = -1;
        for (var index = start + 1; index < end; index++)
        {
            var line = lines[index];
            var equals = line.IndexOf('=');
            if (equals > 0 && names.Contains(line[..equals]))
            {
                if (insertAt < 0)
                    insertAt = kept.Count;
                continue;
            }
            kept.Add(line);
        }
        if (insertAt < 0)
        {
            insertAt = kept.Count;
            while (insertAt > 0 && kept[insertAt - 1].Length == 0)
                insertAt--;
        }
        kept.InsertRange(insertAt, wanted);
        lines.RemoveRange(start + 1, end - start - 1);
        lines.InsertRange(start + 1, kept);
        return string.Join(newline, lines);
    }
}
