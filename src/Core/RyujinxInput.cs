using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Ryujinx (Switch) in any folder, like PCSX2 and Dolphin: player 1 gets RetroArch's controls, the pad by position
/// and the plugin's keyboard (see <see cref="KeyboardKeys"/>) together, with a game's changes from game-controls.json.
/// Ryujinx names a pad by its SDL3 GUID, which only SDL itself knows, so the plugin's helper asks Ryujinx's own
/// SDL3.dll (see <see cref="GamepadId"/>). Pad and keyboard work together through Ryujinx's dynamic input swap: the
/// keyboard's keys come from a keyboard profile of the plugin (profiles\keyboard\UnifiedEmulatorSetup.json). Only
/// player 1's entries change in Config.json; the file as it was is kept once as .original.
/// </summary>
public static class RyujinxInput
{
    public const string ProfileName = "UnifiedEmulatorSetup";

    /// <summary>Switch inputs and the RetroPad input RetroArch's layout puts there (by position).</summary>
    public static readonly (string Input, string Id)[] Inputs =
    [
        ("A", "a"), ("B", "b"), ("X", "x"), ("Y", "y"), ("L", "l"), ("R", "r"), ("ZL", "l2"), ("ZR", "r2"),
        ("Left stick button", "l3"), ("Right stick button", "r3"), ("-", "select"), ("+", "start"),
        ("D-Pad Up", "up"), ("D-Pad Down", "down"), ("D-Pad Left", "left"), ("D-Pad Right", "right"),
        ("Left stick Up", "l_y_minus"), ("Left stick Down", "l_y_plus"), ("Left stick Left", "l_x_minus"), ("Left stick Right", "l_x_plus"),
        ("Right stick Up", "r_y_minus"), ("Right stick Down", "r_y_plus"), ("Right stick Left", "r_x_minus"), ("Right stick Right", "r_x_plus")
    ];

    // Config.json's place for each RetroPad input: (group, field). Stick directions exist only on the keyboard.
    private static readonly (string Group, string Field, string Id)[] Fields =
    [
        ("left_joycon", "button_minus", "select"), ("left_joycon", "button_l", "l"), ("left_joycon", "button_zl", "l2"),
        ("left_joycon", "dpad_up", "up"), ("left_joycon", "dpad_down", "down"), ("left_joycon", "dpad_left", "left"),
        ("left_joycon", "dpad_right", "right"),
        ("right_joycon", "button_plus", "start"), ("right_joycon", "button_r", "r"), ("right_joycon", "button_zr", "r2"),
        ("right_joycon", "button_a", "a"), ("right_joycon", "button_b", "b"), ("right_joycon", "button_x", "x"),
        ("right_joycon", "button_y", "y"),
        ("left_joycon_stick", "stick_button", "l3"), ("right_joycon_stick", "stick_button", "r3")
    ];

    private static readonly (string Group, string Field, string Id)[] KeyboardSticks =
    [
        ("left_joycon_stick", "stick_up", "l_y_minus"), ("left_joycon_stick", "stick_down", "l_y_plus"),
        ("left_joycon_stick", "stick_left", "l_x_minus"), ("left_joycon_stick", "stick_right", "l_x_plus"),
        ("right_joycon_stick", "stick_up", "r_y_minus"), ("right_joycon_stick", "stick_down", "r_y_plus"),
        ("right_joycon_stick", "stick_left", "r_x_minus"), ("right_joycon_stick", "stick_right", "r_x_plus")
    ];

    // SDL3's positional names, as Ryujinx writes them (A is the bottom button).
    private static readonly IReadOnlyDictionary<string, string> Pad = new Dictionary<string, string>
    {
        ["b"] = "A", ["a"] = "B", ["y"] = "X", ["x"] = "Y", ["l"] = "LeftShoulder", ["r"] = "RightShoulder",
        ["l2"] = "LeftTrigger", ["r2"] = "RightTrigger", ["l3"] = "LeftStick", ["r3"] = "RightStick",
        ["select"] = "Minus", ["start"] = "Plus", ["up"] = "DpadUp", ["down"] = "DpadDown", ["left"] = "DpadLeft", ["right"] = "DpadRight"
    };

    /// <summary>The settings window's list: each RetroPad input with the Switch inputs on it.</summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls() =>
        Inputs.GroupBy(entry => entry.Id).Select(group => (group.Key, group.Select(entry => entry.Input).ToArray())).ToList();

    /// <summary>Ryujinx's settings folder: portable beside it when that folder exists, else %AppData%\Ryujinx.</summary>
    public static string DataDirectory(string executableDirectory, string? appData = null)
    {
        var portable = Path.Combine(executableDirectory, "portable");
        return Directory.Exists(portable) ? portable
            : Path.Combine(appData ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ryujinx");
    }

    /// <summary>
    /// Ryujinx's name for a pad from its SDL3 GUID bytes (32 hex digits, as SDL keeps them): SDL's GUID text with
    /// Ryujinx's byte order, the first 4 digits (SDL's CRC) zeroed, and the pad's number among identical pads.
    /// </summary>
    public static string? GamepadId(string guidHex, int duplicate = 0)
    {
        if (!Regex.IsMatch(guidHex, "^[0-9a-fA-F]{32}$"))
            return null;
        var s = guidHex.ToLowerInvariant();
        var text = $"{s[4..6]}{s[6..8]}{s[2..4]}{s[0..2]}-{s[10..12]}{s[8..10]}-{s[12..16]}-{s[16..20]}-{s[20..32]}";
        if (!Guid.TryParse(text, out var guid) || guid == Guid.Empty)
            return null;
        return duplicate.ToString(CultureInfo.InvariantCulture) + "-0000" + guid.ToString()[4..];
    }

    /// <summary>
    /// The helper's lines ("guid&lt;TAB&gt;XInput player&lt;TAB&gt;name", in SDL's order) as Ryujinx's pad names;
    /// identical pads are numbered in that order, as Ryujinx does.
    /// </summary>
    public static IReadOnlyList<(string Id, int Player, string Name)> ReadPads(IEnumerable<string> lines)
    {
        var pads = new List<(string, int, string)>();
        var seen = new Dictionary<string, int>();
        foreach (var line in lines)
        {
            var parts = line.Split('\t');
            if (parts.Length < 3 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var player))
                continue;
            var plain = GamepadId(parts[0]);
            if (plain is null)
                continue;
            var count = seen.GetValueOrDefault(plain);
            seen[plain] = count + 1;
            pads.Add((GamepadId(parts[0], count)!, player, parts[2].Trim()));
        }
        return pads;
    }

    /// <summary>The pad on this XInput slot, else the first pad; null with no pad.</summary>
    public static (string Id, string Name)? Choose(IReadOnlyList<(string Id, int Player, string Name)> pads, int? slot)
    {
        if (pads.Count == 0)
            return null;
        var pick = slot is int wanted && pads.Any(pad => pad.Player == wanted) ? pads.First(pad => pad.Player == wanted) : pads[0];
        return (pick.Id, pick.Name);
    }

    /// <summary>Player 1's keyboard: the plugin's keys, with this game's changes.</summary>
    public static JsonObject Keyboard(ControlSetup? controls = null, string playerIndex = "Player1")
    {
        controls ??= ControlSetup.Default;
        var config = new JsonObject
        {
            ["left_joycon_stick"] = new JsonObject(), ["right_joycon_stick"] = new JsonObject(),
            ["left_joycon"] = new JsonObject { ["button_sl"] = "Unbound", ["button_sr"] = "Unbound" },
            ["right_joycon"] = new JsonObject { ["button_sl"] = "Unbound", ["button_sr"] = "Unbound" }
        };
        foreach (var (group, field, id) in Fields.Concat(KeyboardSticks))
            config[group]![field] = Key(controls.Keyboard.GetValueOrDefault(controls.Input(id))) ?? "Unbound";
        config["version"] = 1;
        config["backend"] = "WindowKeyboard";
        config["id"] = "0";
        config["name"] = "Keyboard";
        config["controller_type"] = "ProController";
        config["player_index"] = playerIndex;
        config["enable_dynamic_gamepad_swap"] = false;
        return config;
    }

    /// <summary>Player 1's pad by position, with this game's changes; Ryujinx's own defaults otherwise.</summary>
    public static JsonObject Gamepad(string id, string name, ControlSetup? controls = null, bool rumble = true)
    {
        controls ??= ControlSetup.Default;
        var config = new JsonObject
        {
            ["left_joycon_stick"] = new JsonObject
            {
                ["joystick"] = "Left", ["invert_stick_x"] = false, ["invert_stick_y"] = false, ["rotate90_cw"] = false
            },
            ["right_joycon_stick"] = new JsonObject
            {
                ["joystick"] = "Right", ["invert_stick_x"] = false, ["invert_stick_y"] = false, ["rotate90_cw"] = false
            },
            ["deadzone_left"] = 0.1, ["deadzone_right"] = 0.1, ["range_left"] = 1.0, ["range_right"] = 1.0,
            ["trigger_threshold"] = 0.5,
            ["motion"] = new JsonObject
            {
                ["motion_backend"] = "GamepadDriver", ["sensitivity"] = 100, ["gyro_deadzone"] = 1, ["enable_motion"] = true
            },
            ["rumble"] = new JsonObject
            {
                ["strong_rumble"] = 1.0, ["weak_rumble"] = 1.0, ["enable_rumble"] = rumble, ["use_hdrumble"] = false
            },
            ["left_joycon"] = new JsonObject { ["button_sl"] = "SingleLeftTrigger0", ["button_sr"] = "SingleRightTrigger0" },
            ["right_joycon"] = new JsonObject { ["button_sl"] = "SingleLeftTrigger1", ["button_sr"] = "SingleRightTrigger1" }
        };
        foreach (var (group, field, id2) in Fields)
            config[group]![field] = Pad.GetValueOrDefault(controls.Input(id2)) ?? "Unbound";
        config["version"] = 1;
        config["backend"] = "GamepadSDL3";
        config["id"] = id;
        config["name"] = name;
        config["controller_type"] = "ProController";
        config["player_index"] = "Player1";
        config["enable_dynamic_gamepad_swap"] = true;
        return config;
    }

    /// <summary>
    /// Config.json with player 1 on this pad (or the keyboard alone without one); other players and settings stay.
    /// With a pad, player 1 swaps between the pad and the keyboard profile named <see cref="ProfileName"/>.
    /// </summary>
    public static string Render(string json, (string Id, string Name)? pad, ControlSetup? controls = null, bool rumble = true)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("Config.json is not a JSON object.");
        var inputs = new JsonArray();
        if (root["input_config"] is JsonArray old)
            foreach (var entry in old)
                if (entry is JsonObject item && (string?)item["player_index"] != "Player1")
                    inputs.Add(item.DeepClone());
        var devices = new JsonArray { new JsonObject { ["type"] = "Keyboard", ["id"] = "0", ["profile_name"] = pad is null ? null : ProfileName } };
        if (pad is var (id, name))
        {
            inputs.Insert(0, Gamepad(id, name, controls, rumble));
            devices.Add(new JsonObject { ["type"] = "Controller", ["id"] = id, ["profile_name"] = null });
        }
        else
            inputs.Insert(0, Keyboard(controls));
        var assignments = new JsonArray
        {
            new JsonObject { ["player_index"] = "Player1", ["enable_dynamic_input_swap"] = pad is not null, ["devices"] = devices }
        };
        if (root["player_input_assignments"] is JsonArray oldAssignments)
            foreach (var entry in oldAssignments)
                if (entry is JsonObject item && (string?)item["player_index"] != "Player1")
                    assignments.Add(item.DeepClone());
        root["input_config"] = inputs;
        root["player_input_assignments"] = assignments;
        return Write(root);
    }

    /// <summary>The keyboard profile Ryujinx reads for player 1 while the pad and keyboard swap.</summary>
    public static string KeyboardProfile(ControlSetup? controls = null) => Write(Keyboard(controls));

    /// <summary>
    /// Ryujinx's own display and exit settings: full screen without its console window, no "are you sure" on exit, and
    /// the resolution scale for this screen (sharp: the screen's height over the 1080 lines of a docked Switch, 1 to 4).
    /// </summary>
    public static string Display(string json, int height, bool fullscreen, bool sharp, bool quietExit)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("Config.json is not a JSON object.");
        root["start_fullscreen"] = fullscreen;
        if (fullscreen)
            root["show_console"] = false;
        root["show_confirm_exit"] = !quietExit;
        root["res_scale"] = sharp && height > 0 ? Math.Clamp((int)Math.Round(height / 1080.0), 1, 4) : 1;
        return Write(root);
    }

    private static string Write(JsonNode node) =>
        node.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n");

    /// <summary>Ryujinx's name for a RetroArch key (left and right keys apart).</summary>
    public static string? Key(string? name) => name switch
    {
        null => null,
        { Length: 1 } when char.IsAsciiLetterLower(name[0]) => name.ToUpperInvariant(),
        _ when name.StartsWith("num", StringComparison.Ordinal) && name.Length == 4 => "Number" + name[3..],
        _ when name.StartsWith("keypad", StringComparison.Ordinal) && name.Length == 7 => "Keypad" + name[6..],
        _ when Regex.IsMatch(name, "^f[0-9]+$") => name.ToUpperInvariant(),
        "up" => "Up", "down" => "Down", "left" => "Left", "right" => "Right",
        "enter" => "Enter", "kp_enter" => "KeypadEnter", "rshift" => "ShiftRight", "shift" => "ShiftLeft", "ctrl" => "ControlLeft",
        "rctrl" => "ControlRight", "alt" => "AltLeft", "ralt" => "AltRight", "space" => "Space", "tab" => "Tab",
        "backspace" => "BackSpace", "insert" => "Insert", "del" => "Delete", "home" => "Home", "end" => "End",
        "pageup" => "PageUp", "pagedown" => "PageDown", "comma" => "Comma", "period" => "Period", "slash" => "Slash",
        "semicolon" => "Semicolon", "quote" => "Quote", "leftbracket" => "BracketLeft", "rightbracket" => "BracketRight",
        "backslash" => "BackSlash", "minus" => "Minus", "equals" => "Plus", "backquote" => "Grave",
        _ => null
    };
}
