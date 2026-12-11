namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Back + Start closes an emulator only once held for <see cref="HoldMilliseconds"/>, so pressing both by accident
/// (opening a menu) never quits a game without saving. A press already held when watching starts must be let go
/// first, and after firing the buttons must be let go before it can fire again.
/// </summary>
public sealed class ExitHold(bool releaseFirst = true)
{
    public const int HoldMilliseconds = 1500;

    private bool released = !releaseFirst;
    private long since = -1;

    /// <summary>True once, when the buttons have been held long enough.</summary>
    public bool Update(bool down, long nowMilliseconds)
    {
        if (!down)
        {
            (released, since) = (true, -1);
            return false;
        }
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
