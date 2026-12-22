namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// One thing the plugin adds to a pad in an emulator: the buttons (pad names: a b x y lb rb lt rt ls rs up down left
/// right select start, Xbox positions), the Texts key of what it does, and whether it needs the "Select shortcuts in
/// the game" switch (RetroBatHotkeys).
/// </summary>
public sealed record PadShortcut(IReadOnlyList<string> Buttons, string Text, bool NeedsSelectShortcuts = false);

/// <summary>
/// The plugin's pad shortcuts per emulator, for the settings window's controller picture. Built from the same tables
/// the plugin writes into each emulator, so the picture says what the emulator does.
/// </summary>
public static class PadShortcuts
{
    /// <summary>The picture's button id for a pad name (the d-pad is one button there).</summary>
    public static string ArtId(string button) => button switch
    {
        "up" or "down" or "left" or "right" => "dpad",
        "select" => "view",
        "start" => "menu",
        _ => button
    };

    public static IReadOnlyList<PadShortcut> For(string kind)
    {
        var list = new List<PadShortcut> { new(["select", "start"], "ShortcutExit") };
        if (kind is GameControls.Model2 or GameControls.Supermodel or GameControls.Dolphin)
        {
            list.Add(new(["start"], kind == GameControls.Dolphin ? "ShortcutTestTriforce" : "ShortcutTest"));
            list.Add(new(["start"], "ShortcutTestChoose"));
            list.Add(new(["b"], "ShortcutService"));
        }
        if (kind == GameControls.RetroArch)
        {
            list.Add(new(["start"], "ShortcutTestStv"));
            list.Add(new(["start"], "ShortcutTestChoose"));
            list.Add(new(["b"], "ShortcutService"));
        }
        if (kind is GameControls.RetroArch or GameControls.Model2 or GameControls.Supermodel)
        {
            list.Add(new(["rs"], "ShortcutRecentre"));
            list.Add(new(["rs", "up"], "ShortcutAimFaster"));
            list.Add(new(["rs", "down"], "ShortcutAimSlower"));
        }
        IEnumerable<(string Button, string Text)> chords = kind switch
        {
            GameControls.RetroArch => RetroArchOverlay.RetroBatHotkeys.Where(item => item.Control != "select")
                .Select(item => (RetroPadButton(item.Control), RetroArchText(item.Action))),
            GameControls.Pcsx2 => EmulatorHotkeys.Pcsx2Bindings.Where(item => item.Button is not null)
                .Select(item => (Pcsx2Button(item.Button!), Pcsx2Text(item.Action))),
            GameControls.Dolphin => EmulatorHotkeys.DolphinBindings.Where(item => item.Button is not null)
                .Select(item => (DolphinButton(item.Button!), DolphinText(item.Action))),
            GameControls.Supermodel => SupermodelShortcuts.Bindings
                .Select(item => (XInputButton(item.Button), SupermodelText(item.Shortcut))),
            _ => []
        };
        list.AddRange(chords.Select(chord => new PadShortcut(["select", chord.Button], chord.Text, true)));
        return list;
    }

    // RetroArch's RetroPad names, at the Xbox positions (RetroPad B is the bottom button).
    private static string RetroPadButton(string control) => control switch
    {
        "b" => "a", "a" => "b", "y" => "x", "x" => "y",
        "l3" => "ls", "r3" => "rs", "l2" => "lt", "r2" => "rt", "pageup" => "lb", "pagedown" => "rb",
        _ => control
    };

    private static string RetroArchText(string action) => action switch
    {
        "menu_toggle" => "ShortcutMenu", "save_state" => "ShortcutSave", "load_state" => "ShortcutLoad",
        "screenshot" => "ShortcutScreenshot", "pause_toggle" => "ShortcutPause",
        "state_slot_increase" => "ShortcutSlotNext", "state_slot_decrease" => "ShortcutSlotPrevious",
        "rewind" => "ShortcutRewind", "hold_fast_forward" => "ShortcutFast", "disk_eject_toggle" => "ShortcutEject",
        "disk_prev" => "ShortcutDiscPrevious", "disk_next" => "ShortcutDiscNext", "ai_service" => "ShortcutTranslate",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
    };

    private static string Pcsx2Button(string button) => button switch
    {
        "A" => "a", "B" => "b", "X" => "x", "Y" => "y", "DPadUp" => "up", "DPadDown" => "down", "DPadLeft" => "left",
        "DPadRight" => "right", "LeftStick" => "ls", "RightStick" => "rs",
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, null)
    };

    private static string Pcsx2Text(string action) => action switch
    {
        "OpenPauseMenu" => "ShortcutMenu", "SaveStateToSlot" => "ShortcutSave", "LoadStateFromSlot" => "ShortcutLoad",
        "NextSaveStateSlot" => "ShortcutSlotNext", "PreviousSaveStateSlot" => "ShortcutSlotPrevious",
        "ToggleSlowMotion" => "ShortcutSlow", "HoldTurbo" => "ShortcutFast", "Screenshot" => "ShortcutScreenshot",
        "TogglePause" => "ShortcutPause",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
    };

    private static string DolphinButton(string button) => button switch
    {
        "Button A" => "a", "Button B" => "b", "Button X" => "x", "Button Y" => "y", "Pad N" => "up", "Pad S" => "down",
        "Pad W" => "left", "Pad E" => "right", "Thumb L" => "ls", "Thumb R" => "rs", "Shoulder L" => "lb",
        "Shoulder R" => "rb", "Trigger L" => "lt", "Trigger R" => "rt",
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, null)
    };

    private static string DolphinText(string action) => action switch
    {
        "General/Toggle Pause" => "ShortcutPause", "Save State/Save to Selected Slot" => "ShortcutSave",
        "Load State/Load from Selected Slot" => "ShortcutLoad",
        "Other State Hotkeys/Increase Selected State Slot" => "ShortcutSlotNext",
        "Other State Hotkeys/Decrease Selected State Slot" => "ShortcutSlotPrevious",
        "Emulation Speed/Decrease Emulation Speed" => "ShortcutSlow", "Emulation Speed/Increase Emulation Speed" => "ShortcutFast",
        "General/Take Screenshot" => "ShortcutScreenshot", "General/Toggle Fullscreen" => "ShortcutFullscreen",
        "General/Eject Disc" => "ShortcutEject", "General/Change Disc" => "ShortcutDiscNext",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
    };

    // XInput's button bits.
    private static string XInputButton(ushort bit) => bit switch
    {
        0x0001 => "up", 0x0002 => "down", 0x0004 => "left", 0x0008 => "right", 0x0040 => "ls", 0x0080 => "rs",
        0x0100 => "lb", 0x0200 => "rb", 0x1000 => "a", 0x2000 => "b", 0x4000 => "x", 0x8000 => "y",
        _ => throw new ArgumentOutOfRangeException(nameof(bit), bit, null)
    };

    private static string SupermodelText(SupermodelShortcut shortcut) => shortcut switch
    {
        SupermodelShortcut.Pause => "ShortcutPause", SupermodelShortcut.SaveState => "ShortcutSave",
        SupermodelShortcut.LoadState => "ShortcutLoad", SupermodelShortcut.ChangeSlot => "ShortcutSlotNext",
        SupermodelShortcut.Screenshot => "ShortcutScreenshot", SupermodelShortcut.FullScreen => "ShortcutFullscreen",
        _ => throw new ArgumentOutOfRangeException(nameof(shortcut), shortcut, null)
    };
}
