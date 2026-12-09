using System.Globalization;

namespace UnifiedEmulatorSetup.Core;

internal static class EmulatorHotkeys
{
    internal static readonly (string Action, string Button)[] Pcsx2Bindings =
    [
        ("OpenPauseMenu", "A"),
        ("ShutdownVM", "Start"),
        ("SaveStateToSlot", "X"),
        ("LoadStateFromSlot", "Y"),
        ("NextSaveStateSlot", "DPadUp"),
        ("PreviousSaveStateSlot", "DPadDown"),
        ("ToggleSlowMotion", "DPadLeft"),
        ("HoldTurbo", "DPadRight"),
        ("Screenshot", "RightStick"),
        ("TogglePause", "LeftStick")
    ];

    internal static readonly (string Action, string Button)[] DolphinBindings =
    [
        ("General/Toggle Pause", "Button A"),
        ("General/Exit", "Start"),
        ("Save State/Save to Selected Slot", "Button X"),
        ("Load State/Load from Selected Slot", "Button Y"),
        ("Other State Hotkeys/Increase Selected State Slot", "Pad N"),
        ("Other State Hotkeys/Decrease Selected State Slot", "Pad S"),
        ("Emulation Speed/Decrease Emulation Speed", "Pad W"),
        ("Emulation Speed/Increase Emulation Speed", "Pad E"),
        ("General/Take Screenshot", "Thumb R"),
        ("General/Toggle Fullscreen", "Thumb L"),
        ("General/Eject Disc", "Shoulder L"),
        ("General/Change Disc", "Trigger L")
    ];

    internal static string AddPcsx2(string profile, int slot)
    {
        var source = "XInput-" + slot.ToString(CultureInfo.InvariantCulture) + "/";
        var bindings = Pcsx2Bindings.ToDictionary(item => item.Action,
            item => $"{source}Back & {source}{item.Button}", StringComparer.OrdinalIgnoreCase);
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["UseProfileHotkeyBindings"] = "true"
        };
        return IniSection.AppendBindings(IniSection.Merge(profile, "Pad", options), "Hotkeys", bindings);
    }

    internal static string AddDolphin(string baseline, int slot)
    {
        var source = "XInput/" + slot.ToString(CultureInfo.InvariantCulture) + "/Gamepad:";
        var bindings = DolphinBindings.ToDictionary(item => item.Action,
            item => $"`{source}Back` & `{source}{item.Button}`", StringComparer.OrdinalIgnoreCase);
        return IniSection.Merge(baseline, "Hotkeys", bindings, combine: (previous, chord) =>
            string.IsNullOrWhiteSpace(previous) ? chord : $"({previous.Trim()}) | ({chord})");
    }
}
