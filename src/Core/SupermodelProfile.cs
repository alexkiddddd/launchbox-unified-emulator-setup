using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Supermodel's inputs with RetroArch's controls: every input gets the RetroPad inputs RetroArch's layout gives it
/// (RetroBat's XInput layout for one pad, Supermodel.Controllers.cs), then for each one the pad binding in XInput
/// mode and the plugin's keyboard key (see <see cref="KeyboardKeys"/>). A game's changes move inputs like a
/// RetroArch remap. Mouse bindings (light guns) stay as the file has them; Star Wars Trilogy's stick gets the mouse the same way round as the pad.
/// </summary>
public static class SupermodelProfile
{
    /// <summary>Supermodel input (without "Input") and its RetroPad inputs; ":inv" inverts an axis.</summary>
    private static readonly (string Input, string[] Ids)[] Inputs =
    [
        ("Start1", ["start"]), ("Coin1", ["select"]),
        ("JoyUp", ["l_y_minus", "up"]), ("JoyDown", ["l_y_plus", "down"]),
        ("JoyLeft", ["l_x_minus", "left"]), ("JoyRight", ["l_x_plus", "right"]),
        ("Punch", ["y"]), ("Kick", ["b"]), ("Guard", ["a"]), ("Escape", ["x"]),
        ("Steering", ["l_x"]), ("Accelerator", ["r2_axis"]), ("Brake", ["l2_axis"]),
        // Racing: RB/LB shift up/down; the right stick is the 4-speed lever; face buttons change views.
        ("GearShiftUp", ["r"]), ("GearShiftDown", ["l"]),
        ("GearShift1", ["r_y_minus"]), ("GearShift2", ["r_y_plus"]), ("GearShift3", ["r_x_minus"]), ("GearShift4", ["r_x_plus"]),
        ("VR1", ["x"]), ("VR2", ["b"]), ("VR3", ["y"]), ("VR4", ["a"]), ("ViewChange", ["x"]),
        ("HandBrake", ["b"]), ("RearBrake", ["b"]), ("MusicSelect", ["a"]),
        // Spikeout and Virtua Striker.
        ("Shift", ["a", "r"]), ("Beat", ["b"]), ("Charge", ["y"]), ("Jump", ["x"]),
        ("ShortPass", ["y"]), ("LongPass", ["b"]), ("Shoot", ["a"]),
        // Virtual On: left stick moves, right stick turns, triggers shoot.
        ("TwinJoyTurnLeft", ["r_x_minus"]), ("TwinJoyTurnRight", ["r_x_plus"]),
        ("TwinJoyForward", ["l_y_minus"]), ("TwinJoyReverse", ["l_y_plus"]),
        ("TwinJoyStrafeLeft", ["l_x_minus"]), ("TwinJoyStrafeRight", ["l_x_plus"]),
        ("TwinJoyJump", ["x"]), ("TwinJoyCrouch", ["b"]), ("TwinJoyShot1", ["l2"]), ("TwinJoyShot2", ["r2"]),
        ("TwinJoyTurbo1", ["y", "l"]), ("TwinJoyTurbo2", ["a", "r"]),
        // Star Wars Trilogy's analog stick.
        ("AnalogJoyX", ["l_x"]), ("AnalogJoyY", ["l_y:inv"]), ("AnalogJoyTrigger", ["r2", "y"]),
        ("AnalogJoyEvent", ["b"]), ("AnalogJoyTrigger2", ["l2", "a"]),
        // Ski Champ, Magical Truck Adventure, Sega Bass Fishing.
        ("SkiX", ["l_x"]), ("SkiY", ["r_x"]), ("SkiPollLeft", ["l2"]), ("SkiPollRight", ["r2"]),
        ("SkiSelect1", ["y"]), ("SkiSelect2", ["b"]), ("SkiSelect3", ["a"]),
        ("MagicalLever1", ["l_y"]), ("MagicalPedal1", ["b"]),
        ("FishingRodX", ["l_x"]), ("FishingRodY", ["l_y"]), ("FishingStickX", ["r_x"]), ("FishingStickY", ["r_y"]),
        ("FishingReel", ["r2_axis"]), ("FishingCast", ["y"]), ("FishingSelect", ["b"]),
        // Light guns (The Lost World, L.A. Machineguns, The Ocean Hunter): the left stick aims, RT or B fires and
        // RB or A is the second button (off screen, reload), as with RetroArch's gun games. The mouse stays as well.
        ("GunX", ["l_x"]), ("GunY", ["l_y"]), ("Trigger", ["r2", "b"]), ("Offscreen", ["r", "a"]),
        ("AnalogGunX", ["l_x"]), ("AnalogGunY", ["l_y"]), ("AnalogTriggerLeft", ["r2", "b"]), ("AnalogTriggerRight", ["r", "a"])
    ];

    // Light-gun games, clones included: the pad helper aims them with a gyro pad (see Model2GunPad).
    private static readonly HashSet<string> Guns = ["lostwsga", "lostwsgp", "lamachin", "oceanhun", "oceanhuna"];

    public static bool IsGun(string rom) => Guns.Contains(rom.ToLowerInvariant());

    // Star Wars Trilogy's analog stick also follows the mouse, so a gyro pad moves it as it aims a gun.
    private static readonly HashSet<string> GyroSticks = ["swtrilgy", "swtrilgya", "swtrilgyp", "swtrilgypa"];

    // Sega Bass Fishing (Get Bass).
    internal static bool IsFishing(string rom) =>
        rom.StartsWith("bass", StringComparison.OrdinalIgnoreCase) || rom.StartsWith("getbass", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Games the pad helper aims with a gyro pad through the mouse: the light-gun games and Star Wars Trilogy's stick.
    /// (Sega Bass Fishing's rod was tried with the gyro: the game barely shows the rod, so it stays on the stick.)
    /// </summary>
    public static bool AimsWithGyro(string rom) => IsGun(rom) || GyroSticks.Contains(rom.ToLowerInvariant());

    /// <summary>The gyro helper's options for a game: rumble when it has a force-feedback board (Star Wars Trilogy).</summary>
    // Games whose wheel turns too much at full lock from a stick: the share of its travel the stick reaches, unless
    // Supermodel.ini narrows it with the game's own saturation. Dirt Devils' buggy and Daytona USA 2's car swerved at the
    // slightest push.
    private static readonly Dictionary<string, double> SteerRanges = new() { ["dirtdvls"] = 0.6, ["daytona2"] = 0.6, ["dayto2pe"] = 0.6 };

    public static string GyroOptions(string rom, string? gamesXml = null) =>
        Rumble(gamesXml, rom) is { } commands ? "--rumble " + DriveRumble.Argument(commands) : "";

    /// <summary>
    /// The force-feedback commands a game sends: those this knows, or by default the Daytona USA 2 ones for any other game
    /// Supermodel gives a wheel or joystick board (Games.xml's drive_board; a clone's from its parent). The billboard
    /// (lamps only) and games without a board send nothing to rumble with.
    /// </summary>
    private static DriveRumble.CommandSet? Rumble(string? gamesXml, string rom)
    {
        if (DriveRumble.For(rom) is { } known)
            return known;
        var name = rom.ToLowerInvariant();
        for (var depth = 0; gamesXml is not null && depth < 4; depth++)
        {
            var game = Regex.Match(gamesXml, $@"<game\s+name=""{Regex.Escape(name)}""(?<attributes>[^>]*)>(?<body>.*?)</game>",
                RegexOptions.Singleline);
            if (!game.Success)
                return null;
            if (Regex.Match(game.Groups["body"].Value, @"<drive_board>\s*(?<type>\w+)\s*</drive_board>") is { Success: true } board)
                return board.Groups["type"].Value is "Wheel" or "Joystick" ? DriveRumble.CommandSet.Scud : null;
            if (Regex.Match(game.Groups["attributes"].Value, @"parent=""(?<parent>[^""]+)""") is not { Success: true } parent)
                return null;
            name = parent.Groups["parent"].Value;
        }
        return null;
    }

    /// <summary>Keyboard-only inputs Supermodel has for an analog one: (analog, minus side, plus side).</summary>
    private static readonly (string Analog, string Minus, string Plus)[] KeyPairs =
    [
        ("Steering", "SteeringLeft", "SteeringRight"), ("AnalogJoyX", "AnalogJoyLeft", "AnalogJoyRight"),
        ("AnalogJoyY", "AnalogJoyUp", "AnalogJoyDown"), ("SkiX", "SkiLeft", "SkiRight"), ("SkiY", "SkiUp", "SkiDown"),
        ("MagicalLever1", "MagicalLeverUp1", "MagicalLeverDown1"), ("FishingRodX", "FishingRodLeft", "FishingRodRight"),
        ("FishingRodY", "FishingRodUp", "FishingRodDown"), ("FishingStickX", "FishingStickLeft", "FishingStickRight"),
        ("FishingStickY", "FishingStickUp", "FishingStickDown"), ("GunX", "GunLeft", "GunRight"), ("GunY", "GunUp", "GunDown"),
        ("AnalogGunX", "AnalogGunLeft", "AnalogGunRight"), ("AnalogGunY", "AnalogGunUp", "AnalogGunDown")
    ];

    /// <summary>The inputs of each Games.xml input type.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> InputTypes = new Dictionary<string, string[]>
    {
        ["common"] = ["Start1", "Coin1"], ["joystick1"] = ["JoyUp", "JoyDown", "JoyLeft", "JoyRight"],
        ["fighting"] = ["Punch", "Kick", "Guard", "Escape"], ["vehicle"] = ["Steering", "Accelerator", "Brake"],
        ["shift4"] = ["GearShift1", "GearShift2", "GearShift3", "GearShift4"], ["shiftupdown"] = ["GearShiftUp", "GearShiftDown"],
        ["vr4"] = ["VR1", "VR2", "VR3", "VR4"], ["viewchange"] = ["ViewChange"], ["handbrake"] = ["HandBrake"],
        ["harley"] = ["MusicSelect", "RearBrake"], ["spikeout"] = ["Shift", "Beat", "Charge", "Jump"],
        ["soccer"] = ["ShortPass", "LongPass", "Shoot"],
        ["twin_joysticks"] = ["TwinJoyTurnLeft", "TwinJoyTurnRight", "TwinJoyForward", "TwinJoyReverse", "TwinJoyStrafeLeft",
            "TwinJoyStrafeRight", "TwinJoyJump", "TwinJoyCrouch", "TwinJoyShot1", "TwinJoyShot2", "TwinJoyTurbo1", "TwinJoyTurbo2"],
        ["analog_joystick"] = ["AnalogJoyX", "AnalogJoyY", "AnalogJoyTrigger", "AnalogJoyEvent", "AnalogJoyTrigger2"],
        ["ski"] = ["SkiX", "SkiY", "SkiPollLeft", "SkiPollRight", "SkiSelect1", "SkiSelect2", "SkiSelect3"],
        ["magtruck"] = ["MagicalLever1", "MagicalPedal1"],
        ["fishing"] = ["FishingRodX", "FishingRodY", "FishingStickX", "FishingStickY", "FishingReel", "FishingCast", "FishingSelect"],
        ["gun1"] = ["GunX", "GunY", "Trigger", "Offscreen"],
        ["analog_gun1"] = ["AnalogGunX", "AnalogGunY", "AnalogTriggerLeft", "AnalogTriggerRight"]
    };

    private static readonly HashSet<string> Axes = ["l_x", "l_y", "r_x", "r_y"];

    // Supermodel's XInput names for each RetroPad input.
    private static readonly IReadOnlyDictionary<string, string> Joy = new Dictionary<string, string>
    {
        ["b"] = "BUTTON1", ["a"] = "BUTTON2", ["y"] = "BUTTON3", ["x"] = "BUTTON4", ["l"] = "BUTTON5", ["r"] = "BUTTON6",
        ["select"] = "BUTTON7", ["start"] = "BUTTON8", ["l3"] = "BUTTON9", ["r3"] = "BUTTON10",
        ["l2"] = "ZAXIS_POS", ["r2"] = "RZAXIS_POS", ["l2_axis"] = "ZAXIS_POS", ["r2_axis"] = "RZAXIS_POS",
        ["up"] = "POV1_UP", ["down"] = "POV1_DOWN", ["left"] = "POV1_LEFT", ["right"] = "POV1_RIGHT",
        ["l_x_minus"] = "XAXIS_NEG", ["l_x_plus"] = "XAXIS_POS", ["l_y_minus"] = "YAXIS_NEG", ["l_y_plus"] = "YAXIS_POS",
        ["r_x_minus"] = "RXAXIS_NEG", ["r_x_plus"] = "RXAXIS_POS", ["r_y_minus"] = "RYAXIS_NEG", ["r_y_plus"] = "RYAXIS_POS",
        ["l_x"] = "XAXIS", ["l_y"] = "YAXIS", ["r_x"] = "RXAXIS", ["r_y"] = "RYAXIS"
    };

    /// <summary>
    /// [ Global ] with every known input on RetroArch's pad button and key. With <paramref name="hotkeys"/> the coin is
    /// F13, which the input session presses when Select is let go without a hotkey, and Start works only without Select.
    /// Without <paramref name="pad"/> (no XInput pad) there are no pad bindings: Supermodel would read a pad that is not
    /// XInput (a Switch-mode pad) through DirectInput with other button numbers, so the pad helper presses the keys instead
    /// (see <see cref="PadKeys"/>).
    /// </summary>
    public static string Render(string baseline, bool hotkeys, ControlSetup? controls = null, bool pad = true)
    {
        controls ??= ControlSetup.Default;
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var moved = Inputs.ToDictionary(entry => entry.Input, entry => entry.Ids.Select(Move).ToArray());
        foreach (var (input, ids) in moved)
        {
            var keys = ids.Select(id => KeyFor(id.Split(':')[0])).OfType<string>();
            var padBindings = pad ? ids.Select(PadFor).OfType<string>() : [];
            if (hotkeys && pad && input == "Coin1")
                padBindings = ["KEY_F13"];
            else if (hotkeys && pad && input == "Start1" && PadFor(moved["Coin1"][0]) is { } select)
                padBindings = padBindings.Select(start => start + "+!" + select).ToList();
            bindings["Input" + input] = string.Join(",", keys.Concat(padBindings).Distinct());
        }
        // Keyboard for analog inputs: the two directions of the axis the input has, as Supermodel's key inputs.
        foreach (var (analog, minus, plus) in KeyPairs)
        {
            var axis = moved[analog][0].Split(':')[0];
            bindings["Input" + minus] = KeyFor(axis + "_minus") ?? "";
            bindings["Input" + plus] = KeyFor(axis + "_plus") ?? "";
        }
        // Service and test on 9 and 0, as in the Model 2 Emulator.
        bindings["InputServiceA"] = "KEY_9";
        bindings["InputTestA"] = "KEY_0";
        var quoted = bindings.ToDictionary(entry => entry.Key, entry => Quote(entry.Value.Length == 0 ? "NONE" : entry.Value),
            StringComparer.OrdinalIgnoreCase);
        var merged = IniSection.Merge(baseline, "Global", quoted, combine: KeepMouse, usePreamble: true);
        // Triggers are separate axes only through XInput.
        var global = new Dictionary<string, string> { ["InputSystem"] = "xinput" };
        // Light-gun games show player 1's sight (Supermodel draws it only in gun games) unless the file says otherwise.
        if (!Regex.IsMatch(merged, @"^\s*Crosshairs\s*=", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            global["Crosshairs"] = "1";
        // Without an XInput pad: the helper sends the force-feedback commands to the pad as rumble, read from
        // Supermodel's Windows outputs (turned on only when the file has none; network outputs stay).
        if (!pad && !Regex.IsMatch(merged, @"^\s*Outputs\s*=\s*""?(?!none\b)\w", RegexOptions.Multiline | RegexOptions.IgnoreCase))
            global["Outputs"] = "win";
        merged = IniSection.Merge(merged, "Global", global, usePreamble: true);
        // Without an XInput pad the helper steers through the cursor (Supermodel reads it as the mouse in XInput
        // mode), so steering is analog; with one, a mouse left from that would pull the wheel, so it goes.
        // Sega Bass Fishing's reel reads 0x80 when still: less is winding backwards ("Winding opposite!" all the time at
        // Supermodel's resting 0), more winds in (played: about 0x78 already backwards, 0x87 already winding). Without an
        // XInput pad its binding gets the lower half of the mouse's Y (Supermodel takes only half axes for it), and the
        // helper parks the cursor half way down it (--reel on); the reel key still winds in fully. The rod no longer follows
        // the mouse (the gyro there showed too little), so a mouse left from that build goes.
        foreach (var (input, mice, add) in new[]
        {
            ("Steering", new[] { "MOUSE_XAXIS" }, !pad), ("SkiX", ["MOUSE_XAXIS"], !pad), ("SkiY", ["MOUSE_YAXIS"], !pad),
            ("MagicalLever1", ["MOUSE_YAXIS"], !pad),
            ("FishingReel", ["MOUSE_YAXIS_POS", "MOUSE_YAXIS"], !pad),
            ("FishingRodX", ["MOUSE_XAXIS", "MOUSE_XAXIS_INV"], false), ("FishingRodY", ["MOUSE_YAXIS", "MOUSE_YAXIS_INV"], false)
        })
            merged = IniSection.Merge(merged, "Global", new Dictionary<string, string> { ["Input" + input] = "" },
                combine: (existing, _) => AxisMouse(existing, mice, add), usePreamble: true);
        // Star Wars Trilogy's stick follows the mouse (the gyro helper moves it): the same way round as the pad's stick,
        // with the left button firing and the right one the event button, as ZR and R do in the gun games. Supermodel
        // reads an XInput stick's Y growing upwards and the mouse's growing downwards, so the mouse's Y is the other
        // way round from the pad's binding (played: the stick's ":inv" with an inverted mouse aimed upside down).
        foreach (var (input, mouse, axis) in new[]
        {
            ("AnalogJoyX", "MOUSE_XAXIS" + (moved["AnalogJoyX"][0].EndsWith(":inv", StringComparison.Ordinal) ? "_INV" : ""), true),
            ("AnalogJoyY", "MOUSE_YAXIS" + (moved["AnalogJoyY"][0].EndsWith(":inv", StringComparison.Ordinal) ? "" : "_INV"), true),
            ("AnalogJoyTrigger", "MOUSE_LEFT_BUTTON", false), ("AnalogJoyEvent", "MOUSE_RIGHT_BUTTON", false)
        })
            merged = IniSection.Merge(merged, "Global", new Dictionary<string, string> { ["Input" + input] = "" },
                combine: (existing, _) => WithMouse(existing, mouse, axis), usePreamble: true);
        return merged;

        string Move(string id)
        {
            var parts = id.Split(':');
            var to = controls.Input(parts[0]);
            return parts.Length > 1 ? to + ":" + parts[1] : to;
        }

        string? KeyFor(string id) => RetroPad.SupermodelKey(controls.Keyboard.GetValueOrDefault(id));

        static string? PadFor(string id)
        {
            var parts = id.Split(':');
            return Joy.TryGetValue(parts[0], out var name) ? "JOY1_" + name + (parts.Length > 1 ? "_INV" : "") : null;
        }
    }

    /// <summary>
    /// For the pad helper: the DirectInput key of every RetroPad input the game uses, as <see cref="Render"/> binds them
    /// (the pad's input after the game's changes, the plugin's key for it). An analog input gets the keys of its two
    /// directions, so steering and pedals are all-or-nothing. Empty when the game is not in Games.xml.
    /// </summary>
    public static IReadOnlyDictionary<string, byte> PadKeys(string gamesXml, string rom, ControlSetup? controls = null)
    {
        controls ??= ControlSetup.Default;
        var keys = new Dictionary<string, byte>(StringComparer.Ordinal);
        foreach (var (id, _) in Controls(gamesXml, rom))
        {
            var moved = controls.Input(id);
            foreach (var each in Axes.Contains(moved) ? [moved + "_minus", moved + "_plus"] : new[] { moved })
                if (RetroPad.DirectInputCode(controls.Keyboard.GetValueOrDefault(each)) is { } code)
                    keys[each] = code;
        }
        return keys;
    }

    /// <summary>
    /// The game's inputs from Supermodel's Games.xml (a clone without its own list takes its parent's), one entry per
    /// RetroPad input with the Supermodel inputs on it. Empty when the game is not in the file.
    /// </summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls(string gamesXml, string rom)
    {
        var found = new List<(string Id, List<string> Names)>();
        foreach (var input in InputsOf(gamesXml, rom.ToLowerInvariant(), 0))
            foreach (var id in Inputs.FirstOrDefault(entry => entry.Input == input).Ids ?? [])
            {
                var plain = id.Split(':')[0];
                var entry = found.FirstOrDefault(item => item.Id == plain);
                if (entry.Id is null)
                    found.Add((plain, [input]));
                else if (!entry.Names.Contains(input))
                    entry.Names.Add(input);
            }
        return found.Select(item => (item.Id, item.Names.ToArray())).ToList();
    }

    private static List<string> InputsOf(string gamesXml, string rom, int depth)
    {
        var game = Regex.Match(gamesXml, $@"<game\s+name=""{Regex.Escape(rom)}""(?<attributes>[^>]*)>(?<body>.*?)</game>", RegexOptions.Singleline);
        if (!game.Success || depth > 3)
            return [];
        var types = Regex.Matches(game.Groups["body"].Value, @"<input\s+type=""(?<type>[^""]+)""").Select(m => m.Groups["type"].Value).ToList();
        if (types.Count == 0 && Regex.Match(game.Groups["attributes"].Value, @"parent=""(?<parent>[^""]+)""") is { Success: true } parent)
            return InputsOf(gamesXml, parent.Groups["parent"].Value, depth + 1);
        return types.SelectMany(type => InputTypes.GetValueOrDefault(type) ?? []).Distinct().ToList();
    }

    /// <summary>
    /// For the pad helper with a pad that is not XInput: "--steer l_x" when the game steers (the stick that steers
    /// after the game's changes; the helper moves the cursor instead of pressing that stick's keys) and "--rumble 1"
    /// (or "rally") for the racing games whose force-feedback commands <see cref="DriveRumble"/> knows. When the game's section of
    /// Supermodel.ini (or [ Global ]) saturates the pad's X axis above 100 %, "--steer-range" keeps the cursor to the
    /// same share of the wheel's travel (Le Mans 24 turns too sharply otherwise).
    /// </summary>
    public static string HelperOptions(string gamesXml, string rom, ControlSetup? controls = null, string? ini = null)
    {
        controls ??= ControlSetup.Default;
        var options = new List<string>();
        var found = Controls(gamesXml, rom);
        // Steering, and Ski Champ's swing, through the cursor's x; Ski Champ's tilt through its y.
        if (found.FirstOrDefault(entry => entry.Names.Contains("Steering") || entry.Names.Contains("SkiX")).Id is { } id
            && controls.Input(id) is var steer && Axes.Contains(steer))
        {
            options.Add("--steer " + steer);
            double? range = (Saturation(ini, rom) ?? Saturation(ini, "Global")) is int saturation and > 100 ? 100.0 / saturation
                : SteerRanges.TryGetValue(rom.ToLowerInvariant(), out var own) ? own : null;
            if (range is { } value)
                options.Add("--steer-range " + value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (found.FirstOrDefault(entry => entry.Names.Contains("SkiY") || entry.Names.Contains("MagicalLever1")).Id is { } yId && controls.Input(yId) is var steerY
            && Axes.Contains(steerY))
            options.Add("--steer-y " + steerY);
        if (IsFishing(rom))
            options.Add("--reel on");
        if (Rumble(gamesXml, rom) is { } commands)
            options.Add("--rumble " + DriveRumble.Argument(commands));
        return string.Join(" ", options);
    }

    private static int? Saturation(string? ini, string section)
    {
        if (ini is null)
            return null;
        var body = Regex.Match(ini, $@"(?ms)^[ \t]*\[\s*{Regex.Escape(section)}\s*\][^\r\n]*\r?\n(?<body>.*?)(?=^[ \t]*\[|\z)",
            RegexOptions.IgnoreCase);
        return body.Success && Regex.Match(body.Groups["body"].Value, @"(?m)^[ \t]*InputJoy1XSaturation[ \t]*=[ \t]*""?(?<value>\d+)",
            RegexOptions.IgnoreCase) is { Success: true } value ? int.Parse(value.Groups["value"].Value) : null;
    }

    /// <summary>The binding with this mouse part; for an axis, any other mouse axis it had goes (one way round only).</summary>
    private static string WithMouse(string existing, string mouse, bool axis)
    {
        var parts = Alternatives(existing).Where(part => !part.Equals("NONE", StringComparison.OrdinalIgnoreCase)
            && !(axis && part.StartsWith("MOUSE_", StringComparison.OrdinalIgnoreCase) && part.Contains("AXIS", StringComparison.OrdinalIgnoreCase))
            && !part.Equals(mouse, StringComparison.OrdinalIgnoreCase)).ToList();
        parts.Add(mouse);
        return Quote(string.Join(",", parts));
    }

    /// <summary>The binding without these mouse parts, plus the first when <paramref name="add"/>.</summary>
    private static string AxisMouse(string existing, string[] mice, bool add)
    {
        var parts = Alternatives(existing).Where(part => !part.Equals("NONE", StringComparison.OrdinalIgnoreCase)
            && !mice.Contains(part, StringComparer.OrdinalIgnoreCase)).ToList();
        if (add)
            parts.Add(mice[0]);
        return Quote(parts.Count == 0 ? "NONE" : string.Join(",", parts));
    }

    /// <summary>The new binding plus any mouse alternative the file had.</summary>
    private static string KeepMouse(string existing, string generated)
    {
        var mouse = Alternatives(existing).Where(part => part.StartsWith("MOUSE", StringComparison.OrdinalIgnoreCase));
        var parts = Alternatives(generated).Where(part => !part.Equals("NONE", StringComparison.OrdinalIgnoreCase)).Concat(mouse)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return Quote(parts.Count == 0 ? "NONE" : string.Join(",", parts));
    }

    private static string[] Alternatives(string mapping)
    {
        var value = mapping.Trim();
        if (value.StartsWith('"') && value.IndexOf('"', 1) is > 0 and var end)
            value = value[1..end];
        else
            value = value.Split([';', '#'], 2)[0].Trim('"');
        return value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Quote(string value) => "\"" + value + "\"";
}
