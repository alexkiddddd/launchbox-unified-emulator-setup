namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Model 2 light-gun games with a gyro pad (read through SDL3 by the pad helper): the gyro moves the mouse, which the
/// emulator uses as player 1's gun. ZR is the trigger (left mouse button) and R reloads (right mouse button, a shot
/// off screen), as with RetroArch's gun games. Every other button presses the key the game's keyboard file gives its
/// RetroPad input, so Start, coin and the game's buttons work as on a normal pad. R3 is left to the helper: tap to
/// recentre, hold with the d-pad for the speed (the d-pad keys are not pressed meanwhile).
/// Without a gyro the same helper plays the other games for pads that are not XInput (Switch mode): every button,
/// both sticks and the triggers press the keyboard file's keys, so steering and pedals are digital.
/// </summary>
public static class Model2GunPad
{
    // SDL3 gamepad buttons by position (south is the bottom face button), as RetroPad inputs.
    private static readonly string?[] SdlButtons =
    [
        "b", "a", "y", "x", "select", null, "start", "l3", null, "l", "r", "up", "down", "left", "right"
    ];

    private const int RightStickButton = 8;

    public const string Trigger = "r2", Reload = "r";
    public const byte Escape = 0x01;

    /// <summary>Select + Start: leave the game.</summary>
    public static bool IsExit(IReadOnlySet<string> pressed) => pressed.Contains("select") && pressed.Contains("start");

    private const short StickThreshold = 16384; // half way, as for XInput pads

    // The d-pad and the left stick stand for each other, as in Model2PadKeys.
    private static readonly (string Pad, string Stick)[] Twins =
        [("up", "l_y_minus"), ("down", "l_y_plus"), ("left", "l_x_minus"), ("right", "l_x_plus")];

    /// <summary>
    /// The RetroPad inputs an SDL3 pad holds: buttons (bit per button), the two triggers and the left stick (SDL's Y
    /// grows downwards), and the right stick. With the gyro, R3 belongs to the helper and holds back the d-pad; without
    /// it R3 is a button.
    /// </summary>
    public static HashSet<string> Pressed(int sdlButtons, bool leftTrigger, bool rightTrigger, bool gyro = true,
        short leftX = 0, short leftY = 0, short rightX = 0, short rightY = 0)
    {
        var pressed = new HashSet<string>();
        for (var index = 0; index < SdlButtons.Length; index++)
            if ((sdlButtons & (1 << index)) != 0 && SdlButtons[index] is { } id)
                pressed.Add(id);
        if (!gyro && (sdlButtons & (1 << RightStickButton)) != 0) pressed.Add("r3");
        // A trigger is both its button and its pedal (the keyboard file's key for an analog trigger).
        if (leftTrigger) pressed.UnionWith(["l2", "l2_axis"]);
        if (rightTrigger) pressed.UnionWith(["r2", "r2_axis"]);
        Stick(leftX, leftY, "l");
        Stick(rightX, rightY, "r");
        foreach (var (pad, stick) in Twins)
            if (pressed.Contains(pad) || pressed.Contains(stick))
                pressed.UnionWith([pad, stick]);
        if (gyro && (sdlButtons & (1 << RightStickButton)) != 0)
            foreach (var (pad, stick) in Twins)
                pressed.ExceptWith([pad, stick]);
        return pressed;

        void Stick(short x, short y, string side)
        {
            if (x <= -StickThreshold) pressed.Add(side + "_x_minus");
            if (x >= StickThreshold) pressed.Add(side + "_x_plus");
            if (y <= -StickThreshold) pressed.Add(side + "_y_minus");
            if (y >= StickThreshold) pressed.Add(side + "_y_plus");
        }
    }

    /// <summary>
    /// The keys to hold: the keyboard file's key of every held input; with the gyro, the trigger and reload are the
    /// mouse buttons instead.
    /// </summary>
    /// <param name="mouseButtons">False: the trigger and reload keep their keys with the gyro too (Sega Bass Fishing reels in on ZR).</param>
    public static HashSet<byte> Keys(IReadOnlyDictionary<string, byte> keys, IEnumerable<string> pressed, bool gyro = true,
        bool mouseButtons = true) =>
        pressed.Where(id => (!gyro || !mouseButtons || id is not Trigger and not Reload) && keys.ContainsKey(id)).Select(id => keys[id]).ToHashSet();

    /// <summary>The keys as one argument, "b=2C,start=1C" (DirectInput codes in hex).</summary>
    public static string Format(IReadOnlyDictionary<string, byte> keys) =>
        string.Join(",", keys.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => $"{entry.Key}={entry.Value:X2}"));

    public static Dictionary<string, byte> Parse(string? text)
    {
        var keys = new Dictionary<string, byte>(StringComparer.Ordinal);
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.Split('=') is [var id, var code] && id.Length > 0
                && byte.TryParse(code, System.Globalization.NumberStyles.HexNumber, null, out var value) && value != 0)
                keys[id] = value;
        return keys;
    }
}
