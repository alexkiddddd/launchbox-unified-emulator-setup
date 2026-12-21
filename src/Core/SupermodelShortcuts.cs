namespace UnifiedEmulatorSetup.Core;

public enum SupermodelShortcut { Exit, Pause, SaveState, LoadState, ChangeSlot, Screenshot, FullScreen }

public sealed class SupermodelShortcuts
{
    // No Select + Start: held 1.5 s it closes Supermodel through the plugin (see ExitHold), never at the first press.
    internal static readonly (ushort Button, SupermodelShortcut Shortcut)[] Bindings =
    [
        (0x1000, SupermodelShortcut.Pause),
        (0x4000, SupermodelShortcut.SaveState),
        (0x8000, SupermodelShortcut.LoadState),
        (0x0001, SupermodelShortcut.ChangeSlot),
        (0x0080, SupermodelShortcut.Screenshot),
        (0x0040, SupermodelShortcut.FullScreen)
    ];

    private bool waitForRelease = true;
    private ushort previous;

    public void Reset()
    {
        waitForRelease = true;
        previous = 0;
    }

    public SupermodelShortcut? Update(ushort buttons)
    {
        if ((buttons & ArcadeCoinTap.Select) == 0)
        {
            waitForRelease = false;
            previous = buttons;
            return null;
        }
        if (waitForRelease)
            return null;

        var pressed = buttons & ~previous;
        previous = buttons;
        foreach (var (button, shortcut) in Bindings)
            if ((pressed & button) != 0)
                return shortcut;
        return null;
    }
}
