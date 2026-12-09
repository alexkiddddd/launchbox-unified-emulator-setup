namespace UnifiedEmulatorSetup.Core;

/// <summary>One XInput pad reading: buttons, triggers and sticks (Y up is positive, as XInput gives it).</summary>
public readonly record struct PadState(ushort Buttons, byte LeftTrigger, byte RightTrigger,
    short LeftX, short LeftY, short RightX, short RightY);

/// <summary>
/// Model 2 games with no analog control are played through the keyboard file even with a pad: the emulator keeps one
/// input per control, so the plugin presses the keys of the pad's RetroPad inputs itself. The keyboard keeps working,
/// and the d-pad and the left stick both move, as in RetroArch.
/// </summary>
public static class Model2PadKeys
{
    private const int StickThreshold = 16384; // half way
    private const byte TriggerThreshold = 128;

    // XInput buttons by RetroPad input, by position: Xbox A is RetroPad B, Xbox Y is RetroPad X.
    private static readonly (ushort Mask, string Id)[] Buttons =
    [
        (0x0001, "up"), (0x0002, "down"), (0x0004, "left"), (0x0008, "right"),
        (0x0010, "start"), (0x0020, "select"), (0x0040, "l3"), (0x0080, "r3"),
        (0x0100, "l"), (0x0200, "r"), (0x1000, "b"), (0x2000, "a"), (0x4000, "y"), (0x8000, "x")
    ];

    // The d-pad and the left stick stand for each other.
    private static readonly IReadOnlyDictionary<string, string> Twin = new Dictionary<string, string>
    {
        ["up"] = "l_y_minus", ["down"] = "l_y_plus", ["left"] = "l_x_minus", ["right"] = "l_x_plus",
        ["l_y_minus"] = "up", ["l_y_plus"] = "down", ["l_x_minus"] = "left", ["l_x_plus"] = "right"
    };

    /// <summary>
    /// The DirectInput key for each RetroPad input the game's keyboard file uses, or null when the game is unknown or
    /// has an analog control (XInput pads keep the pad file for steering and pedals). With <paramref name="analog"/>
    /// analog games too: their keyboard file steers and works the pedals with keys.
    /// </summary>
    public static IReadOnlyDictionary<string, byte>? For(string rom, ControlSetup? controls = null, bool analog = false)
    {
        controls ??= ControlSetup.Default;
        if (!analog && !Model2Input.IsDigital(rom) || Model2Input.RenderKeyboard(rom, controls) is not { } file)
            return null;
        var used = new HashSet<byte>();
        for (var i = 0; i < Model2Input.ServiceOffset(rom); i += 4)
            if (file[i] != 0)
                used.Add(file[i]);
        var keys = new Dictionary<string, byte>();
        foreach (var (id, key) in controls.Keyboard)
            if (RetroPad.DirectInputCode(key) is { } code && used.Contains(code))
                keys[id] = code;
        return keys;
    }

    /// <summary>The RetroPad inputs the pad holds, each direction on the d-pad and the left stick alike.</summary>
    public static HashSet<string> Pressed(PadState state)
    {
        var pressed = new HashSet<string>();
        foreach (var (mask, id) in Buttons)
            if ((state.Buttons & mask) != 0)
                pressed.Add(id);
        if (state.LeftTrigger >= TriggerThreshold) pressed.Add("l2");
        if (state.RightTrigger >= TriggerThreshold) pressed.Add("r2");
        Stick(state.LeftX, state.LeftY, "l");
        Stick(state.RightX, state.RightY, "r");
        foreach (var id in pressed.ToList())
            if (Twin.TryGetValue(id, out var twin))
                pressed.Add(twin);
        return pressed;

        void Stick(short x, short y, string side)
        {
            if (x <= -StickThreshold) pressed.Add(side + "_x_minus");
            if (x >= StickThreshold) pressed.Add(side + "_x_plus");
            if (y >= StickThreshold) pressed.Add(side + "_y_minus");
            if (y <= -StickThreshold) pressed.Add(side + "_y_plus");
        }
    }

    /// <summary>The keys to hold for this reading.</summary>
    public static HashSet<byte> Keys(IReadOnlyDictionary<string, byte> keys, PadState state) =>
        Pressed(state).Where(keys.ContainsKey).Select(id => keys[id]).ToHashSet();
}
