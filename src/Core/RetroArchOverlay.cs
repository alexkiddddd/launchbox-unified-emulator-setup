using System.Globalization;
using System.Text;

namespace UnifiedEmulatorSetup.Core;

public static class RetroArchOverlay
{
    private const string CoinKey = "f13";
    private const string Player = "input_player1_";
    private static readonly (string Source, string Destination)[] Controls =
    [
        ("a", "a"), ("b", "b"), ("x", "x"), ("y", "y"),
        ("start", "start"), ("select", "select"),
        ("pageup", "l"), ("pagedown", "r"), ("l2", "l2"), ("r2", "r2"),
        ("l3", "l3"), ("r3", "r3"),
        ("up", "up"), ("down", "down"), ("left", "left"), ("right", "right")
    ];
    private static readonly (string Source, string Destination)[] StickAxes =
    [
        ("joystick1left", "l_x"), ("joystick1up", "l_y"),
        ("joystick2left", "r_x"), ("joystick2up", "r_y")
    ];
    private static readonly string[] XInputButtons =
    [
        "0", "1", "2", "3", "7", "10", "6", "8", "9", "4", "5",
        "h0up", "h0down", "h0left", "h0right"
    ];
    private static readonly int[] NintendoFaceButtons = [1, 0, 3, 2];
    internal static readonly (string Control, string Action)[] RetroBatHotkeys =
    [
        ("select", "enable_hotkey"), ("b", "menu_toggle"),
        ("y", "save_state"), ("x", "load_state"), ("r3", "screenshot"), ("l3", "pause_toggle"),
        ("up", "state_slot_increase"), ("down", "state_slot_decrease"),
        ("left", "rewind"), ("right", "hold_fast_forward"),
        ("pageup", "disk_eject_toggle"), ("l2", "disk_prev"), ("r2", "disk_next"),
        ("pagedown", "ai_service")
    ];

    public static string Render(string esInputPath, string deviceGuid, string deviceName, int joypadIndex) =>
        Render(EsInputProfile.Load(esInputPath, deviceGuid, deviceName, joypadIndex).Read, joypadIndex, xinput: false);

    internal static string RenderGeneric(int? slot, bool retroBatHotkeys, bool directExit, bool releaseCoin,
        bool sdlFallback) => slot is int index
        ? Render(StandardGamepad.Read, index, xinput: true, retroBatHotkeys, directExit, releaseCoin,
            joypadDriver: sdlFallback ? "xinput" : null)
        : sdlFallback ? "# No supported XInput or SDL2 gamepad found at launch. Use the base configuration.\n"
            : "# No XInput gamepad found at launch. Use the base configuration.\n";

    internal static string RenderSdl(SdlGamepad gamepad, bool retroBatHotkeys, bool directExit)
    {
        return Render(Read, gamepad.Index, xinput: false, retroBatHotkeys, directExit, joypadDriver: "sdl2");

        (string? Type, int Id, int Value)? Read(string action)
        {
            var input = StandardGamepad.Read(action);
            return gamepad.NintendoLabels && input is { Type: "button", Id: < 4 } face
                ? (face.Type, NintendoFaceButtons[face.Id], face.Value) : input;
        }
    }

    private static string Render(Func<string, (string? Type, int Id, int Value)?> read,
        int joypadIndex, bool xinput, bool retroBatHotkeys = false, bool directExit = false, bool releaseCoin = false,
        string? joypadDriver = null)
    {
        var result = new StringBuilder();
        if (joypadDriver is not null)
            AddSetting("input_joypad_driver", joypadDriver);
        Add("joypad_index", Number(joypadIndex));
        var mapped = 0;

        foreach (var (source, destination) in Controls)
        {
            var binding = read(source);
            if (binding is not { } input)
                continue;

            var button = input.Type switch
            {
                "button" when input.Value == 1 => xinput ? XInputButtons[input.Id] : Number(input.Id),
                "hat" => $"h{Number(input.Id)}{HatDirection(input.Value)}",
                "axis" when input.Value is -1 or 1 => "nul",
                _ => throw new InvalidDataException($"Unsupported binding for '{source}'.")
            };
            WriteBinding(destination, releaseCoin && destination == "select" ? "nul" : button,
                input.Type == "axis" ? Signed(input.Value, input.Id) : "nul");
        }

        foreach (var (source, destination) in StickAxes)
        {
            var binding = read(source);
            if (binding is not { } input)
                continue;
            if (input.Type != "axis" || input.Value is not (-1 or 1))
                throw new InvalidDataException($"Expected a signed axis for '{source}'.");

            var sign = xinput && input.Id % 2 == 1 ? -input.Value : input.Value;
            WriteBinding(destination + "_minus", "nul", Signed(sign, input.Id));
            WriteBinding(destination + "_plus", "nul", Signed(-sign, input.Id));
        }

        if (mapped == 0)
            throw new InvalidDataException("The selected joystick has no supported gameplay bindings.");
        if (retroBatHotkeys)
        {
            foreach (var (control, action) in RetroBatHotkeys)
            {
                var (type, id, value) = read(control)!.Value;
                var isAxis = type == "axis";
                WriteHotkey(action, isAxis ? "nul" : xinput ? XInputButtons[id] : Number(id),
                    isAxis ? Signed(value, id) : "nul");
            }

            // The current layout reserves East for the frontend and uses hold-to-fast-forward.
            // Select + Start held 1.5 s closes RetroArch through the plugin (see ExitHold), never at the first press.
            WriteHotkey("exit_emulator", "nul", "nul");
            WriteHotkey("reset", "nul", "nul");
            WriteHotkey("toggle_fast_forward", "nul", "nul");
            AddSetting("input_menu_toggle_gamepad_combo", "0");
            AddSetting("input_quit_gamepad_combo", "0");
            if (directExit)
                AddSetting("quit_press_twice", "false");
        }
        if (releaseCoin)
        {
            Add("select", CoinKey);
            AddSetting("input_hotkey_block_delay", "0");
        }
        return result.ToString();

        void WriteBinding(string action, string button, string axis)
        {
            Add(action + "_btn", button);
            Add(action + "_axis", axis);
            mapped++;
        }

        void WriteHotkey(string action, string button, string axis)
        {
            AddSetting("input_" + action + "_btn", button);
            AddSetting("input_" + action + "_axis", axis);
        }

        void Add(string key, string value) => AddSetting(Player + key, value);

        void AddSetting(string key, string value) => result.Append(key).Append(" = \"")
            .Append(value).Append("\"\n");
    }

    /// <summary>
    /// The overlay with a system's button changes (see <see cref="SystemControls"/>): RetroPad input "from" takes the
    /// pad binds "to" had. Hotkeys keep their buttons.
    /// </summary>
    public static string ApplyRemap(string overlay, IReadOnlyDictionary<string, string>? remap)
    {
        if (remap is null || remap.Count == 0)
            return overlay;
        var lines = overlay.Split('\n');
        var values = new Dictionary<string, string>();
        foreach (var line in lines)
            if (line.StartsWith(Player, StringComparison.Ordinal) && line.IndexOf(" = ", StringComparison.Ordinal) is var at and > 0)
                values[line[Player.Length..at]] = line[(at + 3)..];
        var changed = new Dictionary<string, string>();
        foreach (var (from, to) in remap)
            foreach (var kind in new[] { "_btn", "_axis" })
                if (values.ContainsKey(from + kind) || values.ContainsKey(to + kind))
                    changed[from + kind] = values.GetValueOrDefault(to + kind) ?? "\"nul\"";
        var result = new StringBuilder();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.StartsWith(Player, StringComparison.Ordinal) && line.IndexOf(" = ", StringComparison.Ordinal) is var at and > 0
                && changed.Remove(line[Player.Length..at], out var value))
                line = line[..(at + 3)] + value;
            result.Append(line);
            if (index < lines.Length - 1)
                result.Append('\n');
        }
        foreach (var (key, value) in changed)
            result.Append(Player).Append(key).Append(" = ").Append(value).Append('\n');
        return result.ToString();
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Signed(int sign, int id) => (sign < 0 ? "-" : "+") + Number(id);

    private static string HatDirection(int mask) => mask switch
    {
        1 => "up", 2 => "right", 4 => "down", 8 => "left",
        _ => throw new InvalidDataException("Expected a single hat direction.")
    };
}
