namespace UnifiedEmulatorSetup.Core;

/// <summary>The frontend keys Big Box navigation sends for pads only SDL can read.</summary>
public static class FrontendKeys
{
    public const int SdlBackButton = 4;

    /// <summary>Maps the WPF key values LaunchBox stores to Win32 virtual-key codes; 0 when unsupported.</summary>
    public static uint ToVirtualKey(int wpfKey) => wpfKey switch
    {
        2 => 0x08,                                   // Back
        3 => 0x09,                                   // Tab
        6 => 0x0D,                                   // Return
        7 => 0x13,                                   // Pause
        13 => 0x1B,                                  // Escape
        18 => 0x20,                                  // Space
        >= 19 and <= 26 => (uint)(0x21 + wpfKey - 19), // PageUp, Next, End, Home, Left, Up, Right, Down
        31 => 0x2D,                                  // Insert
        32 => 0x2E,                                  // Delete
        >= 34 and <= 43 => (uint)(0x30 + wpfKey - 34), // D0-D9
        >= 44 and <= 69 => (uint)(0x41 + wpfKey - 44), // A-Z
        >= 74 and <= 89 => (uint)(0x60 + wpfKey - 74), // NumPad0-9, Multiply, Add, Separator, Subtract, Decimal, Divide
        >= 90 and <= 113 => (uint)(0x70 + wpfKey - 90), // F1-F24
        115 => 0x91,                                 // Scroll
        _ => 0
    };
}
