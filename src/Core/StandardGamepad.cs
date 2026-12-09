namespace UnifiedEmulatorSetup.Core;

internal static class StandardGamepad
{
    // Use the same position-based SDL Gamepad numbering as the existing profile readers.
    internal static (string? Type, int Id, int Value)? Read(string action) => action switch
    {
        "b" => ("button", 0, 1),
        "a" => ("button", 1, 1),
        "y" => ("button", 2, 1),
        "x" => ("button", 3, 1),
        "select" => ("button", 4, 1),
        "start" => ("button", 6, 1),
        "l3" => ("button", 7, 1),
        "r3" => ("button", 8, 1),
        "pageup" => ("button", 9, 1),
        "pagedown" => ("button", 10, 1),
        "up" => ("button", 11, 1),
        "down" => ("button", 12, 1),
        "left" => ("button", 13, 1),
        "right" => ("button", 14, 1),
        "joystick1left" => ("axis", 0, -1),
        "joystick1up" => ("axis", 1, -1),
        "joystick2left" => ("axis", 2, -1),
        "joystick2up" => ("axis", 3, -1),
        "l2" => ("axis", 4, 1),
        "r2" => ("axis", 5, 1),
        _ => null
    };
}
