using System.Text;
using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Sega Model 2 Emulator (ElSemi) input files, CFG\&lt;rom&gt;.input, for one XInput pad. Byte layout and the XInput
/// codes follow RetroBat's emulatorLauncher (Model2.Controllers.cs, one pad, no wheel, no light gun, no shoulder
/// gears): every record is four bytes, code then device (XInput pad index + 1). Driving games get the left stick for
/// steering, RT for the accelerator and LT for the brake, both analog, as on a real cabinet.
/// </summary>
public static class Model2Input
{
    // XInput codes in Model 2's input records.
    private const byte DpadUp = 0x02, DpadDown = 0x03, DpadLeft = 0x00, DpadRight = 0x01;
    private const byte StickUp = 0x06, StickDown = 0x07, StickLeft = 0x04, StickRight = 0x05;
    private const byte RightStickLeft = 0x08, RightStickRight = 0x09, RightStickUp = 0x0A, RightStickDown = 0x0B;
    private const byte ButtonY = 0x10, ButtonX = 0x20, ButtonA = 0x30, ButtonB = 0x40, ShoulderLeft = 0x50, ShoulderRight = 0x60;
    private const byte TriggerLeftButton = 0x70, TriggerRightButton = 0x80, Start = 0xB0, Back = 0xC0;
    // Analog axes.
    private const byte AxisStickX = 0x02, AxisStickY = 0x03, AxisRightX = 0x04, AxisRightY = 0x05;
    private const byte AxisLeftTrigger = 0x06, AxisRightTrigger = 0x07;

    /// <summary>Clones and other sets that share their parent's input file layout.</summary>
    public static readonly IReadOnlyDictionary<string, string> Parents = new Dictionary<string, string>
    {
        ["dayton93"] = "daytona", ["daytonam"] = "daytona", ["daytonas"] = "daytona", ["daytonase"] = "daytona",
        ["daytonat"] = "daytona", ["daytonata"] = "daytona", ["daytonagtx"] = "daytona",
        ["doaa"] = "doa",
        ["dynmcopb"] = "dynamcop", ["dynmcopc"] = "dynamcop", ["dyndeka2"] = "dynamcop", ["dyndek2b"] = "dynamcop",
        ["indy500d"] = "indy500", ["indy500to"] = "indy500",
        ["lastbrnxj"] = "lastbrnx", ["lastbrnxu"] = "lastbrnx",
        ["pltkidsa"] = "pltkids",
        ["overrevb"] = "overrev",
        ["srallycb"] = "srallyc", ["srallyp"] = "srallyc",
        ["stcca"] = "stcc", ["stccb"] = "stcc",
        ["topskatrj"] = "topskatr", ["topskatru"] = "topskatr",
        ["sfight"] = "schamp",
        ["vcopa"] = "vcop",
        ["vf2o"] = "vf2", ["vf2a"] = "vf2", ["vf2b"] = "vf2",
        ["vstrikro"] = "vstriker",
        ["vonj"] = "von",
        ["zerogunaj"] = "zerogun", ["zerogunj"] = "zerogun", ["zeroguna"] = "zerogun"
    };

    /// <summary>Every known game: file length and where the service/test records start.</summary>
    private static readonly IReadOnlyDictionary<string, (int Length, int Service)> Layouts =
        new Dictionary<string, (int, int)>
        {
            ["bel"] = (108, 80), ["daytona"] = (104, 76), ["desert"] = (100, 72), ["doa"] = (108, 80),
            ["dynabb97"] = (116, 88), ["dynamcop"] = (108, 80), ["fvipers"] = (108, 80), ["gunblade"] = (108, 80),
            ["hotd"] = (108, 80), ["indy500"] = (80, 52), ["lastbrnx"] = (108, 80), ["manxtt"] = (76, 48),
            ["manxttc"] = (76, 48), ["motoraid"] = (76, 48), ["overrev"] = (80, 52), ["pltkids"] = (108, 80),
            ["rchase2"] = (108, 80), ["schamp"] = (108, 80), ["segawski"] = (68, 40), ["sgt24h"] = (80, 52),
            ["skisuprg"] = (76, 48), ["skytargt"] = (76, 48), ["srallyc"] = (92, 64), ["stcc"] = (80, 52),
            ["topskatr"] = (76, 48), ["vcop"] = (108, 80), ["vcop2"] = (108, 80), ["vf2"] = (108, 80),
            ["von"] = (84, 56), ["vstriker"] = (108, 80), ["waverunr"] = (72, 44), ["zerogun"] = (108, 80)
        };

    private static readonly string[] Lever = ["daytona", "srallyc"];
    private static readonly string[] UpDown = ["indy500", "motoraid", "overrev", "sgt24h", "stcc", "manxtt", "manxttc"];
    private static readonly string[] Shooters = ["bel", "gunblade", "hotd", "rchase2", "vcop", "vcop2"];
    private static readonly string[] Fighters = ["doa", "fvipers", "lastbrnx", "schamp", "vf2"];
    private static readonly string[] Standard = ["dynamcop", "pltkids", "vstriker", "zerogun"];

    public static string ParentOf(string rom)
    {
        var name = rom.ToLowerInvariant();
        return Parents.GetValueOrDefault(name, name);
    }

    public static bool IsKnown(string rom) => Layouts.ContainsKey(ParentOf(rom));

    /// <summary>A known game whose controls are all buttons (no steering, pedal or other analog record).</summary>
    public static bool IsDigital(string rom)
    {
        if (RenderDefault(rom, 0) is not { } bytes)
            return false;
        for (var i = 0; i < Layouts[ParentOf(rom)].Service; i += 4)
            if (bytes[i + 1] != 0 && bytes[i + 3] == 0xFF)
                return false;
        return true;
    }

    /// <summary>Where a known game's service/test records start (its game controls come before).</summary>
    public static int ServiceOffset(string rom) => Layouts[ParentOf(rom)].Service;

    /// <summary>A light-gun game (player 1's gun follows the mouse).</summary>
    public static bool IsShooter(string rom) => Shooters.Contains(ParentOf(rom));

    public static bool IsDriving(string rom) => ParentOf(rom) is var parent && (Lever.Contains(parent) || UpDown.Contains(parent));

    /// <summary>
    /// The input file for a known game, or null. pad is the XInput slot (0–3). Every control sits on the pad button
    /// RetroArch's layout gives it, or on the one the game's changes in <paramref name="controls"/> choose.
    /// </summary>
    public static byte[]? Render(string rom, int pad, ControlSetup? controls = null)
    {
        var bytes = RenderDefault(rom, pad);
        if (bytes is null || controls is null || controls.Remap.Count == 0)
            return bytes;
        var service = Layouts[ParentOf(rom)].Service;
        for (var i = 0; i < service; i += 4)
        {
            if (bytes[i + 1] == 0 || IdOf(bytes[i], bytes[i + 3] == 0xFF) is not { } id || controls.Input(id) is var to && to == id)
                continue;
            if (CodeOf(to) is { } code)
                bytes[i] = code;
        }
        return bytes;
    }

    // XInput codes by RetroPad input (matched by position: Xbox A is RetroPad B, Xbox Y is RetroPad X).
    private static readonly IReadOnlyDictionary<string, byte> ButtonCodes = new Dictionary<string, byte>
    {
        ["left"] = DpadLeft, ["right"] = DpadRight, ["up"] = DpadUp, ["down"] = DpadDown,
        ["l_x_minus"] = StickLeft, ["l_x_plus"] = StickRight, ["l_y_minus"] = StickUp, ["l_y_plus"] = StickDown,
        ["r_x_minus"] = RightStickLeft, ["r_x_plus"] = RightStickRight, ["r_y_minus"] = RightStickUp, ["r_y_plus"] = RightStickDown,
        ["x"] = ButtonY, ["y"] = ButtonX, ["b"] = ButtonA, ["a"] = ButtonB, ["l"] = ShoulderLeft, ["r"] = ShoulderRight,
        ["l2"] = TriggerLeftButton, ["r2"] = TriggerRightButton, ["l3"] = 0x90, ["r3"] = 0xA0, ["start"] = Start, ["select"] = Back
    };

    private static readonly IReadOnlyDictionary<string, byte> AxisCodes = new Dictionary<string, byte>
    {
        ["l_x"] = AxisStickX, ["l_y"] = AxisStickY, ["r_x"] = AxisRightX, ["r_y"] = AxisRightY,
        ["l2_axis"] = AxisLeftTrigger, ["r2_axis"] = AxisRightTrigger
    };

    private static string? IdOf(byte code, bool axis) =>
        (axis ? AxisCodes : ButtonCodes).FirstOrDefault(entry => entry.Value == code).Key;

    private static byte? CodeOf(string id) =>
        ButtonCodes.TryGetValue(id, out var button) ? button : AxisCodes.TryGetValue(id, out var axis) ? axis : null;

    /// <summary>
    /// The game's controls as RetroArch's layout places them, one entry per RetroPad input, with the game's names for
    /// what it does where known. Empty for unknown games.
    /// </summary>
    public static IReadOnlyList<(string Id, string[] Names)> Controls(string rom)
    {
        var parent = ParentOf(rom);
        if (RenderDefault(rom, 0) is not { } bytes)
            return [];
        var service = Layouts[parent].Service;
        var found = new List<(string Id, List<string> Names)>();
        for (var i = 0; i < service; i += 4)
        {
            if (bytes[i + 1] == 0 || IdOf(bytes[i], bytes[i + 3] == 0xFF) is not { } id)
                continue;
            var name = NameOf(parent, i, id);
            var entry = found.FirstOrDefault(item => item.Id == id);
            if (entry.Id is null)
                found.Add((id, name is null ? [] : [name]));
            else if (name is not null && !entry.Names.Contains(name))
                entry.Names.Add(name);
        }
        return found.Select(item => (item.Id, item.Names.ToArray())).ToList();
    }

    // Button names in record order from offset 16 (RetroBat's model2Buttons), and the driving games' own controls.
    private static readonly IReadOnlyDictionary<string, string[]> ButtonNames = new Dictionary<string, string[]>
    {
        ["doa"] = ["Hold", "Punch", "Kick"], ["fvipers"] = ["Punch", "Kick", "Guard", "Guard 2"],
        ["lastbrnx"] = ["Punch", "Kick", "Guard"], ["schamp"] = ["Punch", "Kick", "Barrier"], ["vf2"] = ["Punch", "Kick", "Guard"],
        ["dynamcop"] = ["Punch", "Kick", "Jump"], ["pltkids"] = ["Shot", "Bomb"], ["vstriker"] = ["Long Pass", "Shoot", "Short Pass"],
        ["zerogun"] = ["Shot", "Bomb"]
    };

    private static string? NameOf(string parent, int offset, string id)
    {
        if (id is "start")
            return "Start";
        if (id is "select")
            return "Coin";
        if ((Lever.Contains(parent) || UpDown.Contains(parent)) && offset is 16 or 20 or 24)
            return offset switch { 16 => "Steering", 20 => "Accelerate", _ => "Brake" };
        if (Lever.Contains(parent) && offset is >= 28 and <= 40)
            return "Gear " + ((offset - 28) / 4 + 1);
        if (UpDown.Contains(parent) && parent is not "motoraid" && offset is >= 28 and <= 40)
            return parent is "manxtt" or "manxttc"
                ? offset switch { 28 => "Shift Up", 32 => "Shift Down", _ => null }
                : offset switch { 28 or 40 => "View", 32 => "Shift Down", _ => "Shift Up" };
        if (ButtonNames.TryGetValue(parent, out var names) && offset >= 16 && (offset - 16) / 4 < names.Length)
            return names[(offset - 16) / 4];
        return null;
    }

    private static byte[]? RenderDefault(string rom, int pad)
    {
        var parent = ParentOf(rom);
        if (!Layouts.TryGetValue(parent, out var layout))
            return null;
        var bytes = new byte[layout.Length];
        var device = (byte)(pad + 1);

        // Service and test stay on the keyboard (9 and 0); the next records show the stats screen.
        bytes[layout.Service] = 0x0A;
        bytes[layout.Service + 4] = 0x0B;
        bytes[layout.Service + 8] = 0x42;
        bytes[layout.Service + 12] = 0x41;
        bytes[layout.Service + 16] = 0x40;

        if (Lever.Contains(parent))
        {
            Devices(57);
            Dpad();
            Axis(16, AxisStickX); Axis(20, AxisRightTrigger); Axis(24, AxisLeftTrigger);
            // Four-speed lever on the right stick, RB for neutral, X for the view.
            Set(28, RightStickUp, RightStickDown, RightStickLeft, RightStickRight, ShoulderRight, ButtonX);
            if (parent == "daytona")
            {
                bytes[61] = bytes[65] = bytes[69] = device;
                Set(52, ButtonA, ButtonY, ButtonB, Start, Back);
                bytes[96] = bytes[97] = bytes[98] = 0x01;
            }
            else
            {
                Set(52, Start, Back);
                bytes[84] = bytes[85] = bytes[86] = 0x01;
            }
        }
        else if (UpDown.Contains(parent))
        {
            Devices(49);
            Dpad();
            Axis(16, AxisStickX); Axis(20, AxisRightTrigger); Axis(24, AxisLeftTrigger);
            // These sets read their pedals from the XInput trigger device (index + 16).
            if (parent is not ("indy500" or "stcc" or "motoraid" or "manxtt" or "manxttc"))
                bytes[21] = bytes[25] = (byte)(device + 16);
            if (parent == "motoraid")
            {
                Set(28, ButtonA, ButtonY, Start, Back);
                bytes[44] = bytes[45] = 0x00;
                bytes[68] = bytes[69] = bytes[70] = 0x01;
            }
            else if (parent is "manxtt" or "manxttc")
            {
                // Y shifts up, A shifts down.
                Set(28, ButtonY, ButtonA, Start, Back);
                bytes[44] = bytes[45] = 0x00;
                bytes[68] = bytes[69] = bytes[70] = 0x01;
            }
            else
            {
                // B and X change the view, A shifts down, Y shifts up.
                Set(28, ButtonB, ButtonA, ButtonY, ButtonX, Start, Back);
                bytes[72] = bytes[73] = bytes[74] = 0x01;
            }
        }
        else if (Shooters.Contains(parent))
        {
            // Without a light gun the d-pad moves the sight.
            Devices(29);
            Dpad();
            Set(16, ButtonA, ButtonB, ButtonY, ButtonX, Start, Back);
            bytes[33] = bytes[37] = device;
        }
        else if (Fighters.Contains(parent))
        {
            Devices(37);
            Dpad();
            bytes[16] = parent == "doa" ? ButtonB : ButtonY;
            bytes[20] = parent == "doa" ? ButtonY : ButtonX;
            bytes[24] = parent == "fvipers" ? ButtonB : ButtonA;
            bytes[28] = parent switch { "doa" => ButtonX, "fvipers" => ButtonA, _ => ButtonB };
            Set(32, Start, Back);
        }
        else if (Standard.Contains(parent))
        {
            Devices(37);
            Stick();
            Set(16, parent switch
            {
                "vstriker" => [ButtonA, ButtonB, ButtonY, ButtonX],
                "dynamcop" => [ButtonY, ButtonX, ButtonA, ButtonB],
                "pltkids" => [ButtonY, ButtonA, ButtonX, ButtonB],
                _ => [ButtonY, ButtonA, ButtonB, ButtonX]
            });
            // Zero Gunner has only Shot and Bomb; its third and fourth inputs pause and resume the game.
            if (parent == "zerogun")
                for (var i = 24; i < 32; i++)
                    bytes[i] = 0;
            Set(32, Start, Back);
        }
        else if (parent == "waverunr")
        {
            Devices(37);
            bytes[41] = device;
            Set(0, RightStickLeft, RightStickRight, StickLeft, StickRight, TriggerRightButton);
            Axis(20, AxisStickX); Axis(24, AxisRightX); Axis(28, AxisRightTrigger);
            Set(32, ButtonX, Start, Back);
            bytes[64] = bytes[65] = bytes[66] = 0x01;
        }
        else if (parent == "skisuprg")
        {
            Devices(37);
            bytes[41] = bytes[45] = device;
            Set(0, StickLeft, StickRight, RightStickLeft, RightStickRight);
            Axis(16, AxisRightX); Axis(20, AxisStickX);
            bytes[21] = (byte)(device + 16);
            Set(24, DpadDown, DpadUp, ButtonY, ButtonA, ButtonB, Back);
            bytes[68] = bytes[69] = 0x01;
        }
        else if (parent is "topskatr" or "segawski")
        {
            Devices(37);
            if (parent == "topskatr")
                bytes[41] = bytes[45] = device;
            Stick();
            Axis(16, AxisStickX);
            bytes[17] = (byte)(device + 16);
            if (parent == "topskatr")
            {
                Axis(20, AxisRightX);
                Set(24, ButtonX, ButtonA, ButtonY, ButtonB, Start, Back);
                bytes[68] = bytes[69] = 0x01;
            }
            else
            {
                Set(20, ButtonA, TriggerLeftButton, TriggerRightButton, Start, Back);
                bytes[60] = 0x01;
            }
        }
        else if (parent == "desert")
        {
            Devices(69);
            Set(0, RightStickLeft, RightStickRight, RightStickUp, RightStickDown, StickUp, StickDown);
            Axis(24, AxisRightX); Axis(28, AxisRightY); Axis(32, AxisStickY);
            Set(36, TriggerLeftButton, ShoulderRight, TriggerRightButton, ButtonX, ButtonA, ButtonY, Start, Back);
            bytes[68] = 0x07;
            bytes[69] = 0x00;
        }
        else
        {
            // Dynamite Baseball '97, Sky Target and Virtual On move with the left stick.
            Devices(41);
            Stick();
            if (parent == "dynabb97")
            {
                Axis(16, AxisRightTrigger);
                bytes[17] = (byte)(device + 16);
                Set(20, ButtonY, ButtonA, ButtonB, ButtonX, Start, Back);
                bytes[108] = 0x01;
            }
            else if (parent == "skytargt")
            {
                Axis(16, AxisStickX); Axis(20, AxisStickY);
                Set(24, TriggerRightButton, TriggerLeftButton, ButtonX, Start, Back);
                bytes[44] = 0x07;
                bytes[45] = 0x00;
                bytes[68] = 0x01;
            }
            else if (parent == "von")
            {
                bytes[45] = bytes[49] = bytes[53] = device;
                Set(16, TriggerLeftButton, ButtonY, Start, Back, RightStickUp, RightStickDown, RightStickLeft,
                    RightStickRight, TriggerRightButton, ButtonB);
            }
        }
        return bytes;

        void Devices(int last)
        {
            for (var i = 1; i <= last; i += 4)
                bytes[i] = device;
        }
        void Dpad() => Set(0, DpadUp, DpadDown, DpadLeft, DpadRight);
        void Stick() => Set(0, StickUp, StickDown, StickLeft, StickRight);
        void Set(int offset, params byte[] codes)
        {
            for (var i = 0; i < codes.Length; i++)
                bytes[offset + 4 * i] = codes[i];
        }
        void Axis(int offset, byte code)
        {
            bytes[offset] = code;
            bytes[offset + 3] = 0xFF;
        }
    }

    /// <summary>
    /// The input file for playing a known game on the keyboard with the plugin's keys: each control on the key of the
    /// RetroPad input it has with a pad (see <see cref="KeyboardKeys"/>), the game's changes included. Null for
    /// unknown games. A driving game's steering and pedals are analog only with their "analog" flags set (the
    /// checkboxes in the emulator's controls window, three bytes after the stats records); with the flags off the
    /// emulator steers with the Left/Right records and accelerates and brakes with Up/Down, which get the keys of the
    /// steering axis and of the pedals.
    /// </summary>
    public static byte[]? RenderKeyboard(string rom, ControlSetup? controls = null)
    {
        controls ??= ControlSetup.Default;
        var parent = ParentOf(rom);
        if (!Layouts.TryGetValue(parent, out var layout) || Render(rom, 0, controls) is not { } bytes)
            return null;
        for (var i = 0; i < layout.Service; i += 4)
        {
            if (bytes[i + 1] == 0 || bytes[i + 3] == 0xFF)
                continue;
            var id = IdOf(bytes[i], false);
            bytes[i] = id is null ? (byte)0 : RetroPad.DirectInputCode(controls.Keyboard.GetValueOrDefault(id)) ?? 0;
            bytes[i + 1] = 0;
        }
        if (IsDriving(parent))
        {
            // Steering, accelerator and brake are the analog records at 16, 20 and 24 (moved by the game's changes).
            var steering = IdOf(bytes[16], true);
            bytes[0] = KeyOf(Pedal(IdOf(bytes[20], true)));
            bytes[4] = KeyOf(Pedal(IdOf(bytes[24], true)));
            bytes[8] = KeyOf(steering is null ? null : steering + "_minus");
            bytes[12] = KeyOf(steering is null ? null : steering + "_plus");
            bytes[1] = bytes[5] = bytes[9] = bytes[13] = 0;
            bytes[3] = bytes[7] = bytes[11] = bytes[15] = 0;
            bytes[layout.Service + 20] = bytes[layout.Service + 21] = bytes[layout.Service + 22] = 0;
        }
        else
        {
            // The other analog games have digital records for their axes (Wave Runner's handle and throttle, the
            // skiing games' sticks): with the analog flags after the stats records off, those records play them.
            var analog = false;
            for (var i = 0; i < layout.Service; i += 4)
                if (bytes[i + 3] == 0xFF)
                {
                    bytes[i] = bytes[i + 1] = bytes[i + 2] = bytes[i + 3] = 0;
                    analog = true;
                }
            if (analog)
                Array.Clear(bytes, layout.Service + 20, bytes.Length - layout.Service - 20);
        }
        return bytes;

        byte KeyOf(string? id) => id is null ? (byte)0 : RetroPad.DirectInputCode(controls.Keyboard.GetValueOrDefault(id)) ?? 0;

        // A pedal on a trigger has the trigger's key; on a stick, the key that pushes it up.
        static string? Pedal(string? axis) => axis is null or "l2_axis" or "r2_axis" ? axis : axis + "_minus";
    }

    /// <summary>Whether an input file for a known game sends any of its game controls to a pad.</summary>
    public static bool UsesPad(string rom, ReadOnlySpan<byte> file)
    {
        if (!Layouts.TryGetValue(ParentOf(rom), out var layout))
            return false;
        for (var i = 1; i < Math.Min(layout.Service, file.Length); i += 4)
            if (file[i] is >= 1 and <= 4 or >= 17 and <= 20)
                return true;
        return false;
    }

    /// <summary>Whether a folder holds the Model 2 Emulator: its EMULATOR.INI has an [Input] section.</summary>
    public static bool IsEmulatorFolder(string directory)
    {
        var ini = Path.Combine(directory, "EMULATOR.INI");
        return File.Exists(ini) && Regex.IsMatch(File.ReadAllText(ini, Encoding.Latin1), @"^\s*\[Input\]", RegexOptions.Multiline | RegexOptions.IgnoreCase);
    }

    /// <summary>EMULATOR.INI with XInput=1 in [Input]; every other line, comment and the file's line endings stay.</summary>
    public static string EnableXInput(string ini)
    {
        var newline = ini.Contains("\r\n") ? "\r\n" : "\n";
        var lines = ini.Replace("\r\n", "\n").Split('\n').ToList();
        var start = lines.FindIndex(line => Regex.IsMatch(line, @"^\s*\[Input\]", RegexOptions.IgnoreCase));
        if (start < 0)
            return ini;
        var end = lines.FindIndex(start + 1, line => Regex.IsMatch(line, @"^\s*\["));
        if (end < 0)
            end = lines.Count;
        for (var i = start + 1; i < end; i++)
        {
            var match = Regex.Match(lines[i], @"^(\s*XInput\s*=\s*)(\d+)(.*)$", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                lines[i] = match.Groups[1].Value + "1" + match.Groups[3].Value;
                return string.Join(newline, lines);
            }
        }
        lines.Insert(start + 1, "XInput=1");
        return string.Join(newline, lines);
    }
}
