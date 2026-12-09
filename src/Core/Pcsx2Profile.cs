using System.Globalization;

namespace UnifiedEmulatorSetup.Core;

public static class Pcsx2Profile
{
    public const string FileName = "UnifiedEmulatorSetup.ini";
    private static readonly string[] ButtonNames =
    [
        "FaceSouth", "FaceEast", "FaceWest", "FaceNorth", "Back", "Guide", "Start",
        "LeftStick", "RightStick", "LeftShoulder", "RightShoulder",
        "DPadUp", "DPadDown", "DPadLeft", "DPadRight"
    ];
    private static readonly string[] AxisNames = ["LeftX", "LeftY", "RightX", "RightY", "LeftTrigger", "RightTrigger"];
    private static readonly string[] XInputFaces = ["A", "B", "X", "Y"];
    private static readonly (string Source, string Destination)[] Buttons =
    [
        ("b", "Cross"), ("a", "Circle"), ("y", "Square"), ("x", "Triangle"),
        ("start", "Start"), ("select", "Select"),
        ("pageup", "L1"), ("pagedown", "R1"), ("l2", "L2"), ("r2", "R2"),
        ("l3", "L3"), ("r3", "R3"),
        ("up", "Up"), ("down", "Down"), ("left", "Left"), ("right", "Right")
    ];
    private static readonly (string Source, string Negative, string Positive)[] Sticks =
    [
        ("joystick1left", "LLeft", "LRight"), ("joystick1up", "LUp", "LDown"),
        ("joystick2left", "RLeft", "RRight"), ("joystick2up", "RUp", "RDown")
    ];

    public static string Render(string esInputPath, string deviceGuid, string deviceName, int joypadIndex) =>
        IniSection.Merge("", "Pad1", Bindings(
            EsInputProfile.Load(esInputPath, deviceGuid, deviceName, joypadIndex).Read,
            joypadIndex, xinput: false, includeEmpty: false));

    internal static string Merge(string existing, string path, string guid, string name, int joypadIndex) =>
        IniSection.Merge(existing, "Pad1", Bindings(EsInputProfile.Load(path, guid, name, joypadIndex).Read,
            joypadIndex, xinput: false, includeEmpty: true));

    internal static string MergeGeneric(string existing, int? slot)
    {
        if (slot is int index)
            return IniSection.Merge(existing, "Pad1", Bindings(StandardGamepad.Read,
                index, xinput: true, includeEmpty: true));

        return existing.Length == 0 ? "[Pad1]\nType = DualShock2\n"
            : IniSection.Merge(existing, "Pad1", Bindings(_ => null, null, xinput: true, includeEmpty: true));
    }

    private static IReadOnlyDictionary<string, string> Bindings(
        Func<string, (string? Type, int Id, int Value)?> read, int? index, bool xinput, bool includeEmpty)
    {
        var sourceName = xinput ? "XInput" : "SDL";
        var prefix = $"{sourceName}-{index?.ToString(CultureInfo.InvariantCulture)}/";
        var output = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Type"] = "DualShock2" };
        var mapped = false;

        foreach (var (source, destination) in Buttons)
        {
            if (read(source) is not { } entry)
            {
                Add(destination, null);
                continue;
            }

            var binding = entry switch
            {
                ("button", var id, 1) when id < ButtonNames.Length =>
                    xinput && id < XInputFaces.Length ? XInputFaces[id] : ButtonNames[id],
                ("axis", var id, var sign) when id < AxisNames.Length && sign is -1 or 1 => Axis(id, sign),
                _ => throw new InvalidDataException($"Expected an SDL Gamepad button or axis for '{source}'.")
            };
            Add(destination, binding);
        }

        foreach (var (source, negative, positive) in Sticks)
        {
            if (read(source) is not { } entry)
            {
                Add(negative, null);
                Add(positive, null);
                continue;
            }
            if (entry.Type != "axis" || entry.Id >= 4 || entry.Value is not (-1 or 1))
                throw new InvalidDataException($"Expected a signed SDL Gamepad stick axis for '{source}'.");

            Add(negative, Axis(entry.Id, entry.Value));
            Add(positive, Axis(entry.Id, -entry.Value));
        }

        if (!mapped && index.HasValue)
            throw new InvalidDataException("The selected joystick has no supported gameplay bindings.");
        return output;

        void Add(string key, string? binding)
        {
            if (binding is not null)
            {
                output.Add(key, prefix + binding);
                mapped = true;
            }
            else if (includeEmpty)
                output.Add(key, "");
        }
    }

    private static string Axis(int axis, int sign) => (sign < 0 ? "-" : "+") + AxisNames[axis];
}
