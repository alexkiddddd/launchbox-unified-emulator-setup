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

    private bool released = !releaseFirst;
    private long since = -1;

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
        (released, since) = (false, -1);
        return true;
    }
}
