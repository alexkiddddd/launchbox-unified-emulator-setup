using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// RetroArch's RetroPad as the common language for every emulator that is not RetroArch: each emulator control is
/// given the RetroPad input that sits where RetroArch would put it, then that input's pad button (matched by position)
/// and its key in the plugin's keyboard (see <see cref="KeyboardKeys"/>). Ids are RetroArch's own names from retroarch.cfg
/// (input_player1_&lt;id&gt;); analog axes as a whole are l_x, l_y, r_x, r_y and, for the analog triggers, l2_axis, r2_axis.
/// </summary>
public static class RetroPad
{
    public static readonly string[] Buttons =
        ["b", "a", "y", "x", "l", "r", "l2", "r2", "l3", "r3", "select", "start", "up", "down", "left", "right"];

    public static readonly string[] StickDirections =
        ["l_x_minus", "l_x_plus", "l_y_minus", "l_y_plus", "r_x_minus", "r_x_plus", "r_y_minus", "r_y_plus"];

    public static readonly string[] Axes = ["l_x", "l_y", "r_x", "r_y", "l2_axis", "r2_axis"];

    public static bool IsAxis(string id) => Axes.Contains(id);

    public static bool IsDigital(string id) => Buttons.Contains(id) || StickDirections.Contains(id);

    /// <summary>Whether a control with this default can be moved to that input: buttons to buttons, axes to axes.</summary>
    public static bool CanRemap(string from, string to) => IsAxis(from) ? IsAxis(to) : IsDigital(from) && IsDigital(to);

    /// <summary>
    /// The plugin's default keyboard for every emulator that is not RetroArch, the same for all of them and for every
    /// game (the settings window can change it, see <see cref="KeyboardKeys"/>).
    /// Where RetroArch has a default key (player 1 as shipped) it is that key: Z/X/A/S for B/A/Y/X, Q/W for L/R,
    /// Right Shift for Select, Enter for Start, the arrows for the d-pad. RetroArch leaves the rest without a key, so
    /// the plugin adds E/R for L2/R2 next to Q/W, the arrows for the left stick (as the d-pad), I/K/J/L for the right
    /// stick, and Up/Down for the analog triggers as pedals (accelerator and brake), as Supermodel has them.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> DefaultKeyboard = new Dictionary<string, string>
    {
        ["b"] = "z", ["a"] = "x", ["y"] = "a", ["x"] = "s", ["l"] = "q", ["r"] = "w",
        ["select"] = "rshift", ["start"] = "enter", ["up"] = "up", ["down"] = "down", ["left"] = "left", ["right"] = "right",
        ["l2"] = "e", ["r2"] = "r",
        ["l_x_minus"] = "left", ["l_x_plus"] = "right", ["l_y_minus"] = "up", ["l_y_plus"] = "down",
        ["r_x_minus"] = "j", ["r_x_plus"] = "l", ["r_y_minus"] = "i", ["r_y_plus"] = "k",
        ["l2_axis"] = "down", ["r2_axis"] = "up"
    };

    /// <summary>RetroArch key names with their DirectInput scancode (Model 2) and Supermodel name.</summary>
    private static readonly IReadOnlyDictionary<string, (byte Dik, string Supermodel)> Keys = BuildKeys();

    /// <summary>Every key name the plugin knows, in a sensible order for a list.</summary>
    public static IReadOnlyList<string> KeyNames { get; } = Keys.Keys.ToList();

    public static bool IsKey(string? name) => name is not null && Keys.ContainsKey(name);

    /// <summary>A key name as people read it on the keyboard.</summary>
    public static string KeyLabel(string name) => name switch
    {
        "up" => "↑", "down" => "↓", "left" => "←", "right" => "→",
        "enter" => "Enter", "kp_enter" => "Num Enter", "rshift" => "Right Shift", "shift" => "Left Shift",
        "ctrl" => "Left Ctrl", "rctrl" => "Right Ctrl", "alt" => "Left Alt", "ralt" => "Right Alt",
        "space" => "Space", "tab" => "Tab", "backspace" => "Backspace", "insert" => "Insert", "del" => "Delete",
        "home" => "Home", "end" => "End", "pageup" => "Page Up", "pagedown" => "Page Down",
        "comma" => ",", "period" => ".", "slash" => "/", "semicolon" => ";", "quote" => "'", "leftbracket" => "[",
        "rightbracket" => "]", "backslash" => "\\", "minus" => "-", "equals" => "=", "backquote" => "`",
        _ when name.StartsWith("num", StringComparison.Ordinal) => name[3..],
        _ when name.StartsWith("keypad", StringComparison.Ordinal) => "Num " + name[6..],
        _ => name.ToUpperInvariant()
    };

    public static byte? DirectInputCode(string? retroArchKey) => retroArchKey is not null && Keys.TryGetValue(retroArchKey, out var key) ? key.Dik : null;

    public static string? SupermodelKey(string? retroArchKey) => retroArchKey is not null && Keys.TryGetValue(retroArchKey, out var key) ? key.Supermodel : null;

    private static Dictionary<string, (byte, string)> BuildKeys()
    {
        var keys = new Dictionary<string, (byte, string)>();
        const string letters = "qwertyuiopasdfghjklzxcvbnm";
        byte[] letterCodes =
        [
            0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26,
            0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32
        ];
        for (var i = 0; i < letters.Length; i++)
            keys[letters[i].ToString()] = (letterCodes[i], "KEY_" + char.ToUpperInvariant(letters[i]));
        for (var digit = 1; digit <= 9; digit++)
            keys["num" + digit] = ((byte)(digit + 1), "KEY_" + digit);
        keys["num0"] = (0x0B, "KEY_0");
        byte[] keypad = [0x52, 0x4F, 0x50, 0x51, 0x4B, 0x4C, 0x4D, 0x47, 0x48, 0x49];
        for (var digit = 0; digit <= 9; digit++)
            keys["keypad" + digit] = (keypad[digit], "KEY_KEYPAD" + digit);
        for (var f = 1; f <= 10; f++)
            keys["f" + f] = ((byte)(0x3A + f), "KEY_F" + f);
        keys["f11"] = (0x57, "KEY_F11");
        keys["f12"] = (0x58, "KEY_F12");
        keys["up"] = (0xC8, "KEY_UP");
        keys["down"] = (0xD0, "KEY_DOWN");
        keys["left"] = (0xCB, "KEY_LEFT");
        keys["right"] = (0xCD, "KEY_RIGHT");
        keys["enter"] = (0x1C, "KEY_RETURN");
        keys["kp_enter"] = (0x9C, "KEY_KEYPADENTER");
        keys["rshift"] = (0x36, "KEY_RIGHTSHIFT");
        keys["shift"] = (0x2A, "KEY_LEFTSHIFT");
        keys["ctrl"] = (0x1D, "KEY_LEFTCTRL");
        keys["rctrl"] = (0x9D, "KEY_RIGHTCTRL");
        keys["alt"] = (0x38, "KEY_LEFTALT");
        keys["ralt"] = (0xB8, "KEY_RIGHTALT");
        keys["space"] = (0x39, "KEY_SPACE");
        keys["tab"] = (0x0F, "KEY_TAB");
        keys["backspace"] = (0x0E, "KEY_BACKSPACE");
        keys["insert"] = (0xD2, "KEY_INS");
        keys["del"] = (0xD3, "KEY_DEL");
        keys["home"] = (0xC7, "KEY_HOME");
        keys["end"] = (0xCF, "KEY_END");
        keys["pageup"] = (0xC9, "KEY_PGUP");
        keys["pagedown"] = (0xD1, "KEY_PGDN");
        keys["comma"] = (0x33, "KEY_COMMA");
        keys["period"] = (0x34, "KEY_PERIOD");
        keys["slash"] = (0x35, "KEY_SLASH");
        keys["semicolon"] = (0x27, "KEY_SEMICOLON");
        keys["quote"] = (0x28, "KEY_APOSTROPHE");
        keys["leftbracket"] = (0x1A, "KEY_LEFTBRACKET");
        keys["rightbracket"] = (0x1B, "KEY_RIGHTBRACKET");
        keys["backslash"] = (0x2B, "KEY_BACKSLASH");
        keys["minus"] = (0x0C, "KEY_MINUS");
        keys["equals"] = (0x0D, "KEY_EQUALS");
        keys["backquote"] = (0x29, "KEY_GRAVE");
        return keys;
    }
}

/// <summary>What a launch needs to give a non-RetroArch emulator its controls: the keyboard and the game's changes.</summary>
public sealed record ControlSetup(IReadOnlyDictionary<string, string> Keyboard, IReadOnlyDictionary<string, string> Remap)
{
    public static ControlSetup Default { get; } = new(RetroPad.DefaultKeyboard, new Dictionary<string, string>());

    /// <summary>The input the player uses for a control whose RetroArch input is <paramref name="id"/>.</summary>
    public string Input(string id) => Remap.TryGetValue(id, out var to) && RetroPad.CanRemap(id, to) ? to : id;
}

/// <summary>
/// Per-game control changes for non-RetroArch emulators, like RetroArch's game remap files, in
/// Plugins\UnifiedEmulatorSetup\game-controls.json: { "model2/daytona": { "r2_axis": "r_y" } } means the control
/// RetroArch's layout puts on R2 is played with the right stick instead.
/// </summary>
public static class GameControls
{
    public const string FileName = "game-controls.json";
    public const string Model2 = "model2", Supermodel = "supermodel", Pcsx2 = "pcsx2", Dolphin = "dolphin", Ryujinx = "ryujinx", Cemu = "cemu", Eden = "eden";

    /// <summary>RetroArch's kind in <see cref="EmulatorOptions"/>; its controls are not per-game here (see <see cref="EmulatorFor"/>).</summary>
    public const string RetroArch = "retroarch";

    public static string Key(string emulator, string rom) => $"{emulator}/{rom.ToLowerInvariant()}";

    public static Dictionary<string, Dictionary<string, string>> ReadAll(string path)
    {
        try
        {
            var all = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path)) ?? [] : [];
            return all.ToDictionary(entry => entry.Key.ToLowerInvariant(),
                entry => entry.Value.Where(pair => RetroPad.CanRemap(pair.Key, pair.Value) && pair.Key != pair.Value)
                    .ToDictionary(pair => pair.Key, pair => pair.Value));
        }
        catch (Exception ex) when (ex is JsonException or IOException or ArgumentException)
        {
            return [];
        }
    }

    public static Dictionary<string, string> Read(string path, string emulator, string? rom) =>
        string.IsNullOrEmpty(rom) ? [] : ReadAll(path).GetValueOrDefault(Key(emulator, rom)) ?? [];

    /// <summary>The emulator key for an executable this file knows, or null.</summary>
    public static string? EmulatorFor(string? executablePath) => Path.GetFileName(executablePath ?? "").ToLowerInvariant() switch
    {
        "emulator.exe" or "emulator_multicpu.exe" => Model2,
        "supermodel.exe" => Supermodel,
        "pcsx2-qt.exe" => Pcsx2,
        "dolphin.exe" => Dolphin,
        "ryujinx.exe" => Ryujinx,
        "cemu.exe" => Cemu,
        "eden.exe" => Eden,
        _ => null
    };

    /// <summary>The controls for one launch: the keyboard and this game's changes, both from the plugin folder.</summary>
    public static ControlSetup For(string pluginDirectory, string? executablePath, string? gamePath)
    {
        var emulator = EmulatorFor(executablePath);
        var rom = Path.GetFileNameWithoutExtension(gamePath);
        return new ControlSetup(KeyboardKeys.Read(Path.Combine(pluginDirectory, KeyboardKeys.FileName)),
            emulator is null ? [] : Read(Path.Combine(pluginDirectory, FileName), emulator, rom));
    }

    /// <summary>Replaces the file; games without changes are left out.</summary>
    public static void WriteAll(string path, IReadOnlyDictionary<string, Dictionary<string, string>> games)
    {
        var kept = games.Select(entry => (entry.Key, Map: entry.Value.Where(pair => pair.Key != pair.Value && RetroPad.CanRemap(pair.Key, pair.Value))
                .ToDictionary(pair => pair.Key, pair => pair.Value)))
            .Where(entry => entry.Map.Count > 0).ToDictionary(entry => entry.Key, entry => entry.Map);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(kept, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>
/// The keyboard as the player set it, in Plugins\UnifiedEmulatorSetup\keyboard.json: only the keys that differ from
/// <see cref="RetroPad.DefaultKeyboard"/>, { "start": "num1", "l2": "" } ("" is no key).
/// </summary>
public static class KeyboardKeys
{
    public const string FileName = "keyboard.json";

    /// <summary>The inputs that can have a key: buttons, stick directions and the analog triggers as pedals.</summary>
    public static IEnumerable<string> Inputs => RetroPad.Buttons.Concat(RetroPad.StickDirections).Concat(["l2_axis", "r2_axis"]);

    public static Dictionary<string, string> Read(string path)
    {
        var keys = RetroPad.DefaultKeyboard.ToDictionary(entry => entry.Key, entry => entry.Value);
        Dictionary<string, string>? changes;
        try
        {
            changes = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or ArgumentException)
        {
            changes = null;
        }
        foreach (var (id, key) in changes ?? [])
        {
            if (!Inputs.Contains(id))
                continue;
            var name = key?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(name))
                keys.Remove(id);
            else if (RetroPad.IsKey(name))
                keys[id] = name;
        }
        return keys;
    }

    /// <summary>Writes the differences from the defaults; with none, the file is removed.</summary>
    public static void Write(string path, IReadOnlyDictionary<string, string> keys)
    {
        var changes = new Dictionary<string, string>();
        foreach (var id in Inputs)
        {
            var key = keys.GetValueOrDefault(id) ?? "";
            if (key != (RetroPad.DefaultKeyboard.GetValueOrDefault(id) ?? "") && (key.Length == 0 || RetroPad.IsKey(key)))
                changes[id] = key;
        }
        if (changes.Count == 0)
        {
            File.Delete(path);
            return;
        }
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(changes, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }
}
