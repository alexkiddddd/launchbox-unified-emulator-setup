using System.Text.Json;
using System.Xml.Linq;

namespace UnifiedEmulatorSetup.Core;

/// <summary>Buttons as a bit mask indexed by SDL GameController button, plus the left stick.</summary>
public readonly record struct SdlPadState(int Buttons, short LeftX, short LeftY)
{
    public bool Pressed(int button) => button is >= 0 and < 32 && (Buttons & (1 << button)) != 0;
}

/// <summary>Virtual keys for the four directions and the face/shoulder buttons Big Box navigates with.</summary>
public sealed record NavigationMap(uint Up, uint Down, uint Left, uint Right, IReadOnlyList<(int Button, uint Key)> Buttons);

/// <summary>
/// Lets Big Box menus be driven by pads only SDL can read (for example Switch-mode pads). Big Box reads
/// XInput and DirectInput, so the plugin turns SDL input into the keyboard keys Big Box is configured with.
/// Face buttons follow the frontend's own controller bindings by the letter on a Nintendo pad (A selects, on the right),
/// or by physical position when <see cref="ByLetter"/> is off.
/// </summary>
public static class BigBoxNavigation
{
    /// <summary>The switch: a Nintendo pad's A is Big Box's A, though it is on the right instead of at the bottom.</summary>
    public const string ByLetter = "BigBoxNintendoLetters";

    public const int SdlUp = 11, SdlDown = 12, SdlLeft = 13, SdlRight = 14;

    /// <summary>
    /// Returns the RetroArch emulator id whose SDL2 library is used, "" for any RetroArch (a settings file that names
    /// none, as on a new install), or null when navigation is off.
    /// </summary>
    public static string? ReadEmulatorId(string pluginDirectory)
    {
        var path = Path.Combine(pluginDirectory, "unified-emulator-setup.json");
        if (!File.Exists(path))
            return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            bool Flag(string name, bool fallback) => root.TryGetProperty(name, out var value)
                ? value.ValueKind == JsonValueKind.True : fallback;
            var id = root.TryGetProperty("EmulatorId", out var value) && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString() : null;
            if (!Flag("Enabled", false) || !Flag("GenericXInput", id is null) || !Flag("RetroArchSdlFallback", false)
                || !Flag("BigBoxSdlNavigation", true))
                return null;
            return id ?? "";
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Builds the map from BigBoxSettings.xml keys and InputBindings.xml buttons; Big Box defaults fill gaps.</summary>
    /// <remarks>LaunchBox keeps no navigation keys, so its <paramref name="actionPrefix"/> "LaunchBox" uses the defaults.</remarks>
    /// <param name="nintendoLabels">A Nintendo pad, whose face buttons SDL2 names by letter.</param>
    /// <param name="byLetter">Such a pad's letters count, not where the buttons are (see <see cref="ByLetter"/>).</param>
    public static NavigationMap ReadMap(string bigBoxSettings, string inputBindings, bool nintendoLabels,
        string actionPrefix = "BigBox", bool byLetter = false)
    {
        // SDL2's letters are the pad's own, so by letter there is nothing to swap.
        nintendoLabels &= !byLetter;
        var settings = Load(bigBoxSettings);
        var bindings = Load(inputBindings);

        uint Key(string name, int fallback)
        {
            var value = settings?.Descendants(name).FirstOrDefault()?.Value;
            return FrontendKeys.ToVirtualKey(int.TryParse(value, out var key) ? key : fallback);
        }

        var buttons = new List<(int, uint)>();
        foreach (var (action, key, fallbackKey, fallbackButton) in new[]
        {
            ("Select", "KeyboardSelect", 6, 1), ("Back", "KeyboardBack", 13, 2),
            ("PageUp", "KeyboardPageUp", 19, 5), ("PageDown", "KeyboardPageDown", 20, 6)
        })
        {
            var button = SdlButton(Binding(bindings, actionPrefix + action, fallbackButton), nintendoLabels);
            var virtualKey = Key(key, fallbackKey);
            if (button >= 0 && button != FrontendKeys.SdlBackButton && virtualKey != 0)
                buttons.Add((button, virtualKey));
        }

        return new NavigationMap(Key("KeyboardUp", 24), Key("KeyboardDown", 26), Key("KeyboardLeft", 23),
            Key("KeyboardRight", 25), buttons);
    }

    /// <summary>Maps a LaunchBox XInput button number (Button1 = A) to the SDL button at the same position.</summary>
    public static int SdlButton(int xinputButton, bool nintendoLabels) => xinputButton switch
    {
        1 => nintendoLabels ? 1 : 0,   // bottom
        2 => nintendoLabels ? 0 : 1,   // right
        3 => nintendoLabels ? 3 : 2,   // left
        4 => nintendoLabels ? 2 : 3,   // top
        5 => 9, 6 => 10,               // shoulders
        7 => 4, 8 => 6,                // Back/Select, Start
        9 => 7, 10 => 8,               // stick clicks
        _ => -1
    };

    private static int Binding(XDocument? bindings, string action, int fallback)
    {
        var entry = bindings?.Descendants("InputBinding")
            .FirstOrDefault(binding => (string?)binding.Element("InputAction") == action);
        if (entry is null)
            return fallback;
        var hold = (string?)entry.Element("ControllerHoldBinding");
        if (!string.IsNullOrEmpty(hold) && hold != "None")
            return -1;
        var value = (string?)entry.Element("ControllerBinding");
        return value is not null && value.StartsWith("Button", StringComparison.Ordinal)
            && int.TryParse(value.AsSpan(6), out var button) ? button : -1;
    }

    private static XDocument? Load(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            return XDocument.Load(path);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }
}

/// <summary>
/// Turns pad state into key taps. Directions repeat while held; buttons fire once per press. Anything held
/// when watching starts, or while Select is held for hotkeys, must be released before it fires.
/// </summary>
public sealed class NavigationRepeater
{
    public const short StickThreshold = 16000;
    public const long RepeatDelay = 500, RepeatInterval = 160;

    private readonly NavigationMap map;
    private readonly bool[] armed;
    private readonly bool[] held;
    private readonly long[] nextRepeat;

    public NavigationRepeater(NavigationMap map)
    {
        this.map = map;
        var count = 4 + map.Buttons.Count;
        armed = new bool[count];
        held = new bool[count];
        nextRepeat = new long[count];
    }

    public void Reset()
    {
        Array.Clear(armed);
        Array.Clear(held);
    }

    public List<uint> Update(SdlPadState state, long now)
    {
        var keys = new List<uint>();
        if (state.Pressed(FrontendKeys.SdlBackButton))
        {
            Reset();
            return keys;
        }

        Step(0, state.Pressed(BigBoxNavigation.SdlUp) || state.LeftY < -StickThreshold, map.Up, repeat: true);
        Step(1, state.Pressed(BigBoxNavigation.SdlDown) || state.LeftY > StickThreshold, map.Down, repeat: true);
        Step(2, state.Pressed(BigBoxNavigation.SdlLeft) || state.LeftX < -StickThreshold, map.Left, repeat: true);
        Step(3, state.Pressed(BigBoxNavigation.SdlRight) || state.LeftX > StickThreshold, map.Right, repeat: true);
        for (var i = 0; i < map.Buttons.Count; i++)
            Step(4 + i, state.Pressed(map.Buttons[i].Button), map.Buttons[i].Key, repeat: false);
        return keys;

        void Step(int input, bool down, uint key, bool repeat)
        {
            if (!down)
            {
                armed[input] = true;
                held[input] = false;
                return;
            }
            if (!armed[input])
                return;
            if (!held[input])
            {
                held[input] = true;
                nextRepeat[input] = now + RepeatDelay;
            }
            else if (!repeat || now < nextRepeat[input])
                return;
            else
                nextRepeat[input] = now + RepeatInterval;
            if (key != 0)
                keys.Add(key);
        }
    }
}
