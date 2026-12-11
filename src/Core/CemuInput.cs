using System.Globalization;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Cemu (Wii U) in any folder, like Ryujinx: player 1's Wii U GamePad gets RetroArch's controls by position, with a
/// game's changes from game-controls.json. An XInput pad is named by its slot; otherwise a pad SDL sees (a Switch-mode
/// pad, say) is named by its SDL GUID, which the plugin's helper reads, and its gyro moves the GamePad. With no pad,
/// the plugin's keyboard (Cemu ties each GamePad input to one device, so pad and keyboard cannot share it). Only
/// controllerProfiles\controller0.xml changes; the file as it was is kept once as .original.
/// </summary>
public static class CemuInput
{
    /// <summary>Wii U GamePad inputs, Cemu's number for each and the RetroPad input RetroArch's layout puts there.</summary>
    public static readonly (string Input, int Mapping, string Id)[] Inputs =
    [
        ("A", 1, "a"), ("B", 2, "b"), ("X", 3, "x"), ("Y", 4, "y"), ("L", 5, "l"), ("R", 6, "r"), ("ZL", 7, "l2"),
        ("ZR", 8, "r2"), ("+", 9, "start"), ("-", 10, "select"), ("D-Pad Up", 11, "up"), ("D-Pad Down", 12, "down"),
        ("D-Pad Left", 13, "left"), ("D-Pad Right", 14, "right"), ("Left stick button", 15, "l3"), ("Right stick button", 16, "r3")
    ];

    // Cemu's numbers for the pad's own buttons (its Buttons2 list): SDL's button order, and XInput's bit order.
    private static readonly IReadOnlyDictionary<string, int> Sdl = new Dictionary<string, int>
    {
        ["b"] = 0, ["a"] = 1, ["y"] = 2, ["x"] = 3, ["select"] = 4, ["start"] = 6, ["l3"] = 7, ["r3"] = 8, ["l"] = 9,
        ["r"] = 10, ["up"] = 11, ["down"] = 12, ["left"] = 13, ["right"] = 14, ["l2"] = TriggerLeft, ["r2"] = TriggerRight
    };

    // SDL2 reports a Nintendo pad's face buttons by their labels (SDL_GAMECONTROLLER_USE_BUTTON_LABELS, on by
    // default and left on by Cemu): its button 0 is the A on the right, so the face buttons swap to stay by position.
    private static readonly IReadOnlyDictionary<string, int> SdlNintendo = new Dictionary<string, int>(Sdl)
    {
        ["b"] = 1, ["a"] = 0, ["y"] = 3, ["x"] = 2
    };

    private static readonly IReadOnlyDictionary<string, int> XInput = new Dictionary<string, int>
    {
        ["up"] = 0, ["down"] = 1, ["left"] = 2, ["right"] = 3, ["start"] = 4, ["select"] = 5, ["l3"] = 6, ["r3"] = 7,
        ["l"] = 8, ["r"] = 9, ["b"] = 12, ["a"] = 13, ["y"] = 14, ["x"] = 15, ["l2"] = TriggerLeft, ["r2"] = TriggerRight
    };

    private const int AxisXP = 38, AxisYP = 39, RotationXP = 40, RotationYP = 41, TriggerLeft = 42, TriggerRight = 43,
        AxisXN = 44, AxisYN = 45, RotationXN = 46, RotationYN = 47;

    /// <summary>The settings window's list: each RetroPad input with the Wii U inputs on it.</summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls() =>
        Inputs.GroupBy(entry => entry.Id).Select(group => (group.Key, group.Select(entry => entry.Input).ToArray())).ToList();

    /// <summary>
    /// Cemu's settings folder: "portable" beside it when that folder exists, the folder itself when its settings.xml is
    /// there (older installs), else %AppData%\Cemu.
    /// </summary>
    public static string DataDirectory(string executableDirectory, string? appData = null)
    {
        var portable = Path.Combine(executableDirectory, "portable");
        if (Directory.Exists(portable))
            return portable;
        if (File.Exists(Path.Combine(executableDirectory, "settings.xml")))
            return executableDirectory;
        return Path.Combine(appData ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cemu");
    }

    /// <summary>
    /// The pad for Cemu's SDL input from the helper's lines ("guid&lt;TAB&gt;XInput player&lt;TAB&gt;name", in SDL's
    /// order): a pad that is not an XInput pad first, else the first. Cemu names it "number_GUID", the number counting
    /// identical pads before it. The helper reads SDL3 GUIDs; Cemu's SDL2 (2.30) marks every HIDAPI pad (driver
    /// signature 'h') as USB, so a Bluetooth bus (0x05) becomes USB (0x03).
    /// </summary>
    public static (string Uuid, string Name)? SdlPad(IEnumerable<string> lines)
    {
        var pads = new List<(string Uuid, string Player, string Name)>();
        var seen = new Dictionary<string, int>();
        foreach (var line in lines)
        {
            var parts = line.Split('\t');
            if (parts.Length < 3 || !Regex.IsMatch(parts[0], "^[0-9a-fA-F]{32}$") || parts[2].Trim().Length == 0)
                continue;
            var guid = Sdl2Guid(parts[0].ToLowerInvariant());
            var count = seen.GetValueOrDefault(guid);
            seen[guid] = count + 1;
            pads.Add((count.ToString(CultureInfo.InvariantCulture) + "_" + guid, parts[1].Trim(), parts[2].Trim()));
        }
        if (pads.Count == 0)
            return null;
        var pick = pads.FirstOrDefault(pad => pad.Player == "-1");
        pick = pick.Uuid is null ? pads[0] : pick;
        return (pick.Uuid, pick.Name);
    }

    /// <summary>An SDL3 GUID as SDL 2.30 gives it: HIDAPI pads are always on the USB bus there.</summary>
    public static string Sdl2Guid(string guid) =>
        guid.Length == 32 && guid.StartsWith("0500", StringComparison.Ordinal) && guid.Substring(28, 2) == "68"
            ? "0300" + guid[4..] : guid;

    /// <summary>A Nintendo pad (vendor 057E) on SDL's HIDAPI driver, whose face buttons SDL2 names by label.</summary>
    public static bool NintendoLabels(string uuid) =>
        uuid[(uuid.IndexOf('_') + 1)..] is { Length: 32 } guid && guid.Substring(8, 4) == "7e05" && guid.Substring(28, 2) == "68";

    // The keyboard's keys for the sticks, as RetroArch's analog keys.
    private static readonly (int Mapping, string Id)[] KeyboardSticks =
    [
        (17, "l_y_minus"), (18, "l_y_plus"), (19, "l_x_minus"), (20, "l_x_plus"),
        (21, "r_y_minus"), (22, "r_y_plus"), (23, "r_x_minus"), (24, "r_x_plus")
    ];

    /// <summary>
    /// controller0.xml: the Wii U GamePad on the XInput pad in this slot, or else on this SDL pad (with its motion),
    /// or else on the plugin's keyboard. Other settings in the file (the GamePad's screen toggle) stay.
    /// </summary>
    public static string Render(string previous, int? slot, (string Uuid, string Name)? sdl, ControlSetup? controls = null)
    {
        controls ??= ControlSetup.Default;
        if (slot is null && sdl is null)
            return RenderKeyboard(previous, controls);
        var xinput = slot is not null;
        var buttons = xinput ? XInput : NintendoLabels(sdl!.Value.Uuid) ? SdlNintendo : Sdl;
        var text = Start(previous).Append("\t<controller>\n");
        text.Append($"\t\t<api>{(xinput ? "XInput" : "SDLController")}</api>\n");
        text.Append($"\t\t<uuid>{SecurityElement.Escape(xinput ? slot!.Value.ToString(CultureInfo.InvariantCulture) : sdl!.Value.Uuid)}</uuid>\n");
        text.Append($"\t\t<display_name>{SecurityElement.Escape(xinput ? $"Controller {slot!.Value + 1}" : sdl!.Value.Name)}</display_name>\n");
        if (!xinput)
            text.Append("\t\t<motion>true</motion>\n");
        text.Append("\t\t<rumble>0.5</rumble>\n");
        foreach (var group in new[] { "axis", "rotation", "trigger" })
            text.Append($"\t\t<{group}>\n\t\t\t<deadzone>0.15</deadzone>\n\t\t\t<range>1</range>\n\t\t</{group}>\n");
        var entries = new List<(int Mapping, int Button)>();
        foreach (var (_, mapping, id) in Inputs)
            if (buttons.TryGetValue(controls.Input(id), out var button))
                entries.Add((mapping, button));
        // The sticks stay on the sticks; SDL's Y axis grows downwards, XInput's upwards.
        entries.AddRange([
            (17, xinput ? AxisYP : AxisYN), (18, xinput ? AxisYN : AxisYP), (19, AxisXN), (20, AxisXP),
            (21, xinput ? RotationYP : RotationYN), (22, xinput ? RotationYN : RotationYP), (23, RotationXN), (24, RotationXP)
        ]);
        return Finish(text, entries);
    }

    private static string RenderKeyboard(string previous, ControlSetup controls)
    {
        var text = Start(previous);
        text.Append("\t<controller>\n\t\t<api>Keyboard</api>\n\t\t<uuid>keyboard</uuid>\n\t\t<display_name>Keyboard</display_name>\n");
        var entries = new List<(int Mapping, int Button)>();
        foreach (var (mapping, id) in Inputs.Select(input => (input.Mapping, input.Id)).Concat(KeyboardSticks))
            if (VirtualKey(controls.Keyboard.GetValueOrDefault(controls.Input(id))) is int key)
                entries.Add((mapping, key));
        return Finish(text, entries);
    }

    private static StringBuilder Start(string previous)
    {
        var toggle = Regex.Match(previous, "<toggle_display>([^<]*)</toggle_display>") is { Success: true } kept ? kept.Groups[1].Value.Trim() : "0";
        return new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<emulated_controller>\n\t<type>Wii U GamePad</type>\n")
            .Append($"\t<toggle_display>{SecurityElement.Escape(toggle)}</toggle_display>\n");
    }

    private static string Finish(StringBuilder text, IEnumerable<(int Mapping, int Button)> entries)
    {
        text.Append("\t\t<mappings>\n");
        foreach (var (mapping, button) in entries)
            text.Append($"\t\t\t<entry>\n\t\t\t\t<mapping>{mapping}</mapping>\n\t\t\t\t<button>{button}</button>\n\t\t\t</entry>\n");
        text.Append("\t\t</mappings>\n\t</controller>\n</emulated_controller>\n");
        return text.ToString();
    }

    /// <summary>
    /// Cemu's number for a RetroArch key: the Windows virtual-key code, with left and right Shift and Ctrl apart
    /// (Cemu reads both Alt keys as the left one).
    /// </summary>
    public static int? VirtualKey(string? name) => name switch
    {
        null => null,
        { Length: 1 } when char.IsAsciiLetterLower(name[0]) => char.ToUpperInvariant(name[0]),
        _ when name.StartsWith("num", StringComparison.Ordinal) && name.Length == 4 && char.IsAsciiDigit(name[3]) => name[3],
        _ when name.StartsWith("keypad", StringComparison.Ordinal) && name.Length == 7 && char.IsAsciiDigit(name[6]) => 0x60 + (name[6] - '0'),
        _ when Regex.IsMatch(name, "^f([1-9]|1[0-9]|2[0-4])$") => 0x6F + int.Parse(name[1..], CultureInfo.InvariantCulture),
        "up" => 0x26, "down" => 0x28, "left" => 0x25, "right" => 0x27, "enter" or "kp_enter" => 0x0D,
        "shift" => 0xA0, "rshift" => 0xA1, "ctrl" => 0xA2, "rctrl" => 0xA3, "alt" or "ralt" => 0xA4,
        "space" => 0x20, "tab" => 0x09, "backspace" => 0x08, "insert" => 0x2D, "del" => 0x2E, "home" => 0x24, "end" => 0x23,
        "pageup" => 0x21, "pagedown" => 0x22, "comma" => 0xBC, "period" => 0xBE, "slash" => 0xBF, "semicolon" => 0xBA,
        "quote" => 0xDE, "leftbracket" => 0xDB, "rightbracket" => 0xDD, "backslash" => 0xDC, "minus" => 0xBD,
        "equals" => 0xBB, "backquote" => 0xC0,
        _ => null
    };

    /// <summary>
    /// settings.xml: full screen, and VSync on (Cemu's first choice, double buffering, unless another one is already
    /// chosen) or off. Everything else stays.
    /// </summary>
    public static string Display(string xml, bool fullscreen, bool vsync)
    {
        var text = Regex.Replace(xml, "<fullscreen>[^<]*</fullscreen>", $"<fullscreen>{(fullscreen ? "true" : "false")}</fullscreen>");
        return Regex.Replace(text, "<VSync>([^<]*)</VSync>", match =>
            $"<VSync>{(!vsync ? "0" : int.TryParse(match.Groups[1].Value, out var chosen) && chosen > 0 ? chosen : 1)}</VSync>");
    }
}
