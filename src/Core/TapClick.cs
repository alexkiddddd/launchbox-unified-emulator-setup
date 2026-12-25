namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// A tap on a touchpad is a click with no length: button down and up at once. RetroArch looks at the mouse once a frame,
/// so the game never sees it. What to do with each event of one mouse button, so a click that short is pressed again at
/// once and held for <see cref="HoldMilliseconds"/>; longer clicks and drags are left alone.
/// </summary>
public sealed class TapClick
{
    /// <summary>Shorter clicks than this may fall between two frames (16.7 ms at 60 a second).</summary>
    public const int ShortMilliseconds = 40;

    /// <summary>Three frames at 60 a second.</summary>
    public const int HoldMilliseconds = 50;

    public enum Step
    {
        /// <summary>The event goes on as it is.</summary>
        Pass,
        /// <summary>The event stops here: Windows already has the button down.</summary>
        Stop,
        /// <summary>The event stops here, and the button is pressed again, then let go after the hold.</summary>
        PressAgain
    }

    private long? downAt;

    /// <param name="ours">The event is one of those sent for <see cref="Step.PressAgain"/>.</param>
    /// <param name="front">The game is in front.</param>
    public Step Update(bool down, bool ours, bool front, long nowMilliseconds)
    {
        if (ours)
            return down ? Step.Stop : Step.Pass;
        if (down)
        {
            downAt = front ? nowMilliseconds : null;
            return Step.Pass;
        }
        var shortClick = downAt is { } at && front && nowMilliseconds - at < ShortMilliseconds;
        downAt = null;
        return shortClick ? Step.PressAgain : Step.Pass;
    }
}
