namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Esc closes the game in front: at once, or, with <paramref name="hold"/>, only once held as long as Back + Start
/// (<see cref="ExitHold"/>). MS-DOS games use Esc themselves (menus, skipping videos), so there a tap is the game's.
/// </summary>
public sealed class EscapeExit(bool hold)
{
    private readonly ExitHold held = new();
    private bool wasDown = true; // a press already held when the game appears does not count

    /// <summary>True when the game should close.</summary>
    public bool Update(bool down, bool front, long nowMilliseconds)
    {
        if (hold)
            return held.Update(down && front, nowMilliseconds);
        var pressed = down && !wasDown && front;
        wasDown = down;
        return pressed;
    }

    /// <summary>Whether a RetroArch core plays MS-DOS games: DOSBox Pure, the other DOSBox cores and rust-dos.</summary>
    public static bool IsDos(string? corePath) => corePath is not null
        && RetroArchVideo.CoreId(corePath) is var core && (core.StartsWith("dosbox", StringComparison.OrdinalIgnoreCase)
            || core.Equals("rust_dos", StringComparison.OrdinalIgnoreCase));
}
