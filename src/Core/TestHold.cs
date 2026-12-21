namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Start held alone for <see cref="HoldMilliseconds"/> opens an arcade game's test menu (Model 2, Supermodel, Triforce),
/// as FBNeo's "Hold Start" does in RetroArch. Select with it is the exit's chord (see <see cref="ExitHold"/>), so it
/// never counts until Start is let go. A press held when watching starts must be let go first, and after firing too.
/// </summary>
public sealed class TestHold(bool releaseFirst = true)
{
    public const int HoldMilliseconds = 2000;

    /// <summary>Test's key in every arcade emulator the plugin sets up: 0 (DirectInput scan code).</summary>
    public const byte TestKey = 0x0B;

    /// <summary>Service's key in the same emulators: 9. It moves through the test menu's items.</summary>
    public const byte ServiceKey = 0x0A;

    private bool released = !releaseFirst;
    private long since = -1;
    /// <summary>How long the test menu counts as open after Test or Service was last pressed.</summary>
    public const int MenuMilliseconds = 30000;

    private long menuUsed = -1;
    private bool buttonDown, withStart;

    /// <summary>
    /// True once per tap (on release) of the right face button (RetroPad A, Xbox B) while the test menu this hold opened
    /// is in use, so the pad moves through the menu as with FBNeo in RetroArch. Never with Start down. The menu counts
    /// as closed <see cref="MenuMilliseconds"/> after its last Test or Service, so the button is the game's again.
    /// </summary>
    public bool Service(bool start, bool button, long nowMilliseconds)
    {
        if (menuUsed < 0 || nowMilliseconds - menuUsed > MenuMilliseconds)
        {
            (menuUsed, buttonDown) = (-1, false);
            return false;
        }
        if (button)
        {
            if (!buttonDown)
                (buttonDown, withStart) = (true, false);
            withStart |= start;
            return false;
        }
        if (!buttonDown)
            return false;
        buttonDown = false;
        if (withStart || start)
            return false;
        menuUsed = nowMilliseconds;
        return true;
    }

    /// <summary>One Service press per tap across processes, as <see cref="TryTakeGate"/> for Test.</summary>
    public static bool TryTakeServiceGate()
    {
        if (!ServiceGate.WaitOne(0))
            return false;
        _ = Task.Delay(300).ContinueWith(_ => ServiceGate.Set());
        return true;
    }

    private static readonly EventWaitHandle ServiceGate = new(true, EventResetMode.AutoReset, "Local\\UnifiedEmulatorSetup.ServiceKey");

    /// <summary>
    /// One Test press per hold across processes: the plugin (XInput) and its pad helper (SDL, which sees XInput pads
    /// too) can both see the same hold. The first to take the gate presses; the gate opens again after a second.
    /// </summary>
    public static bool TryTakeGate()
    {
        if (!Gate.WaitOne(0))
            return false;
        _ = Task.Delay(1000).ContinueWith(_ => Gate.Set());
        return true;
    }

    // Kept open for the process's life: a named event lives only while some process holds it.
    private static readonly EventWaitHandle Gate = new(true, EventResetMode.AutoReset, "Local\\UnifiedEmulatorSetup.TestKey");

    /// <summary>True once, when Start has been held alone long enough.</summary>
    public bool Update(bool start, bool select, long nowMilliseconds)
    {
        if (!start)
        {
            (released, since) = (true, -1);
            return false;
        }
        if (select)
            (released, since) = (false, -1);
        if (!released)
            return false;
        if (since < 0)
            since = nowMilliseconds;
        if (nowMilliseconds - since < HoldMilliseconds)
            return false;
        (released, since, menuUsed) = (false, -1, nowMilliseconds);
        return true;
    }
}
