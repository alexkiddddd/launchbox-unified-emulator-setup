using System.Globalization;

namespace UnifiedEmulatorSetup.Core;

public static class DolphinProfile
{
    private static readonly string[] Buttons =
    [
        "Button A", "Button B", "Button X", "Button Y", "Back", "Guide", "Start",
        "Thumb L", "Thumb R", "Shoulder L", "Shoulder R", "Pad N", "Pad S", "Pad W", "Pad E"
    ];
    private static readonly string[] Axes = ["Left X", "Left Y", "Right X", "Right Y"];
    private static readonly (string Source, string Destination)[] Digital =
    [
        ("b", "Buttons/A"), ("a", "Buttons/B"), ("y", "Buttons/X"), ("x", "Buttons/Y"),
        ("start", "Buttons/Start"), ("pagedown", "Buttons/Z"),
        ("up", "D-Pad/Up"), ("down", "D-Pad/Down"),
        ("left", "D-Pad/Left"), ("right", "D-Pad/Right")
    ];
    private static readonly (string Source, string Negative, string Positive)[] Sticks =
    [
        ("joystick1left", "Main Stick/Left", "Main Stick/Right"),
        ("joystick1up", "Main Stick/Up", "Main Stick/Down"),
        ("joystick2left", "C-Stick/Left", "C-Stick/Right"),
        ("joystick2up", "C-Stick/Up", "C-Stick/Down")
    ];
    private static readonly (string Source, string Destination)[] WiiDigital =
    [
        ("b", "Buttons/A"), ("a", "Buttons/B"), ("y", "Buttons/1"), ("x", "Buttons/2"),
        ("start", "Buttons/+"), ("select", "Buttons/-"), ("r3", "Buttons/Home"),
        ("up", "D-Pad/Up"), ("down", "D-Pad/Down"),
        ("left", "D-Pad/Left"), ("right", "D-Pad/Right"),
        ("pageup", "Nunchuk/Buttons/C"),
        ("pagedown", "Shake/X"), ("pagedown", "Shake/Y"), ("pagedown", "Shake/Z")
    ];
    private static readonly (string Source, string Negative, string Positive)[] WiiSticks =
    [
        ("joystick1left", "Nunchuk/Stick/Left", "Nunchuk/Stick/Right"),
        ("joystick1up", "Nunchuk/Stick/Up", "Nunchuk/Stick/Down"),
        ("joystick2left", "IR/Left", "IR/Right"),
        ("joystick2up", "IR/Up", "IR/Down")
    ];

    public static IReadOnlyDictionary<string, string> Render(
        string esInputPath, string deviceGuid, string deviceName, int xinputIndex, bool wii = false) =>
        Render(EsInputProfile.Load(esInputPath, deviceGuid, deviceName, xinputIndex).Read, xinputIndex, wii);

    internal static IReadOnlyDictionary<string, string> RenderGeneric(int xinputIndex, bool wii) =>
        Render(StandardGamepad.Read, xinputIndex, wii);

    private static IReadOnlyDictionary<string, string> Render(
        Func<string, (string? Type, int Id, int Value)?> read, int xinputIndex, bool wii)
    {
        if (xinputIndex is < 0 or > 3)
            throw new InvalidDataException("Dolphin XInput requires a controller slot from 0 to 3.");

        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Device"] = $"XInput/{xinputIndex.ToString(CultureInfo.InvariantCulture)}/Gamepad"
        };
        var mapped = false;
        foreach (var (source, destination) in wii ? WiiDigital : Digital)
        {
            if (read(source) is not { } input)
                bindings.Add(destination, "");
            else if (input is ("button", var id, 1) && id < Buttons.Length)
                Add(destination, Buttons[id]);
            else
                throw new InvalidDataException($"Expected a standard gamepad button for '{source}'.");
        }

        foreach (var (source, negative, positive) in wii ? WiiSticks : Sticks)
        {
            if (read(source) is not { } input)
            {
                bindings.Add(negative, "");
                bindings.Add(positive, "");
                continue;
            }
            if (input.Type != "axis" || input.Id >= Axes.Length || input.Value is not (-1 or 1))
                throw new InvalidDataException($"Expected a signed SDL Gamepad stick axis for '{source}'.");
            // SDL increases Y downwards; Dolphin's XInput axis names follow native XInput polarity.
            var sign = input.Id % 2 == 0 ? input.Value : -input.Value;
            Add(negative, Axis(input.Id, sign));
            Add(positive, Axis(input.Id, -sign));
        }

        if (wii)
        {
            bindings.Add("Source", "1");
            bindings.Add("Extension", "Nunchuk");
            AddTrigger("l2", "Nunchuk/Buttons/Z");
            AddTrigger("r2", "Nunchuk/Shake/X", "Nunchuk/Shake/Y", "Nunchuk/Shake/Z");
        }
        else
        {
            AddTrigger("l2", "Triggers/L", "Triggers/L-Analog");
            AddTrigger("r2", "Triggers/R", "Triggers/R-Analog");
        }
        if (!mapped)
            throw new InvalidDataException("The selected joystick has no supported Dolphin gameplay bindings.");
        return bindings;

        void Add(string key, string name)
        {
            bindings.Add(key, $"`{name}`");
            mapped = true;
        }

        void AddTrigger(string source, params string[] destinations)
        {
            var expression = read(source) switch
            {
                null => null,
                ("axis", 4, 1) => "Trigger L",
                ("axis", 5, 1) => "Trigger R",
                ("button", var id, 1) when id < Buttons.Length => Buttons[id],
                _ => throw new InvalidDataException($"Expected a standard gamepad trigger for '{source}'.")
            };
            foreach (var destination in destinations)
            {
                if (expression is null)
                    bindings.Add(destination, "");
                else
                    Add(destination, expression);
            }
        }
    }

    public static string Merge(string contents, IReadOnlyDictionary<string, string> bindings,
        bool wii = false, bool createSection = true) =>
        IniSection.Merge(contents, wii ? "Wiimote1" : "GCPad1", bindings, createSection);

    private static string Axis(int id, int sign) => Axes[id] + (sign < 0 ? "-" : "+");
}

