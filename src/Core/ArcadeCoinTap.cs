namespace UnifiedEmulatorSetup.Core;

public sealed class ArcadeCoinTap
{
    internal const ushort Select = 0x0020;
    private enum Press { Idle, Solo, Suppressed }
    private Press press = Press.Suppressed;

    public void Reset() => press = Press.Suppressed;

    public bool Update(ushort buttons, bool triggerPressed = false)
    {
        var companion = (buttons & ~Select) != 0 || triggerPressed;
        if ((buttons & Select) == 0)
        {
            var credit = press == Press.Solo && !companion;
            press = Press.Idle;
            return credit;
        }

        if (companion)
            press = Press.Suppressed;
        else if (press == Press.Idle)
            press = Press.Solo;

        return false;
    }
}
