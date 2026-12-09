namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Pad rumble from the commands a Model 3 racing game sends its force-feedback (drive) board, which Supermodel
/// passes on as its "RawDrive" output with Outputs = win. The game sends them whether or not the drive board is
/// emulated, so this works without a working drive board ROM. Two command sets are known:
/// <list type="bullet">
/// <item>Scud Race, Daytona USA 2 and Le Mans 24 (Supermodel's WheelBoard.cpp): 0x3v vibrates at strength v, 0x5v/0x6v
/// turn the wheel right/left with strength v + 1, 0x80 and 0xCv stop everything. Centring and friction (0x1v, 0x2v)
/// mean nothing without a wheel.</item>
/// <item>Sega Rally 2 and Emergency Call Ambulance (as the FFB Arcade Plugin reads them): 0x01-0x3F pull the wheel
/// right and 0x41-0x7F left, with strength value &amp; 0x3F out of 63 (the game goes up to about 40 while racing);
/// 0x00 and 0x40 hold no force.</item>
/// <item>Scud Race uses the first set but only knocks the wheel when the car hits something, and lightly (strength 1 to
/// 8 of 16, played): its own set makes any knock at least a third and 8 full, so it rumbles as much as the others.</item>
/// <item>Dirt Devils uses the first set and also shakes the wheel on rough ground: 0x2F starts it, 0x27 or 0x30 stops it
/// (as the FFB Arcade Plugin reads it). Star Wars Trilogy's joystick board takes the first set too.</item>
/// <item>Ski Champ's vibrating ski pad (Supermodel's SkiBoard.cpp): 0x4v vibrates at strength v, 0x10 stops.</item>
/// </list>
/// A wheel motor holds a force for as long as the game wants, but a pad would just buzz (Daytona USA 2 sets a force
/// and leaves it), and Supermodel only reports changes. So each command is a pulse that fades: a wheel force (above
/// a small floor) on the strong motor for a moment, a vibration on both motors for about a second. Games that keep
/// changing the force while cornering (Le Mans 24) keep it going.
/// </summary>
public sealed class DriveRumble(DriveRumble.CommandSet commands = DriveRumble.CommandSet.Scud)
{
    public enum CommandSet { Scud, Rally, ScudRace, Ski, DirtDevils }

    // Sega Rally 2 pulls up to about 40 of 63 while racing; that is full rumble.
    private const int RallyFull = 40;
    private const long ForceHold = 150, ForceFade = 350, ShakeHold = 900, ShakeFade = 400;
    private double wheel, shake;
    private long wheelAt, shakeAt;
    // Dirt Devils' rough-ground shake, on until the game turns it off.
    private bool rough;

    /// <summary>The command set of a game, or null when it has none this knows (Harley-Davidson, Ski Champ...).</summary>
    public static CommandSet? For(string rom)
    {
        var name = rom.ToLowerInvariant();
        if (name.StartsWith("scud", StringComparison.Ordinal))
            return CommandSet.ScudRace;
        if (name.StartsWith("skichamp", StringComparison.Ordinal))
            return CommandSet.Ski;
        if (name.StartsWith("dirtdvls", StringComparison.Ordinal))
            return CommandSet.DirtDevils;
        // Star Wars Trilogy's force-feedback joystick takes the Daytona USA 2 commands.
        if (name.StartsWith("swtrilgy", StringComparison.Ordinal))
            return CommandSet.Scud;
        if (name.StartsWith("daytona2", StringComparison.Ordinal)
            || name.StartsWith("dayto2", StringComparison.Ordinal) || name.StartsWith("lemans24", StringComparison.Ordinal))
            return CommandSet.Scud;
        if (name.StartsWith("srally2", StringComparison.Ordinal) || name.StartsWith("eca", StringComparison.Ordinal))
            return CommandSet.Rally;
        return null;
    }

    /// <summary>The helper's argument for a command set ("1" was the only one before Sega Rally 2).</summary>
    public static string Argument(CommandSet set) => set switch
    {
        CommandSet.Rally => "rally",
        CommandSet.ScudRace => "scud",
        CommandSet.Ski => "ski",
        CommandSet.DirtDevils => "dirt",
        _ => "1"
    };

    public static CommandSet? Parse(string? argument) => argument switch
    {
        "1" => CommandSet.Scud,
        "scud" => CommandSet.ScudRace,
        "ski" => CommandSet.Ski,
        "dirt" => CommandSet.DirtDevils,
        "rally" => CommandSet.Rally,
        _ => null
    };

    /// <param name="now">Milliseconds on any steady clock (the same one as for <see cref="Motors"/>).</param>
    public void Feed(byte command, long now)
    {
        if (commands == CommandSet.Rally)
        {
            // The top bit is not a force (no game has been seen to send it); the rest is direction and strength.
            if (command < 0x80)
                Pull(command & 0x3F, RallyFull, 4, now);
            return;
        }
        var value = command & 0xF;
        if (commands == CommandSet.Ski)
        {
            // The game switches the pad on and off about 40 times a second (0x4v with 0x40 or 0x10 between, played), so
            // a stop only lets the last strength fade instead of cutting it.
            if (command >> 4 == 0x4 && value > 0)
                (shake, shakeAt) = (value / 15.0, now);
            return;
        }
        if (commands == CommandSet.DirtDevils)
        {
            if (command == 0x2F)
                rough = true;
            else if (command is 0x27 or 0x30 or 0x80 || command >> 4 == 0xC)
                rough = false;
        }
        switch (command >> 4)
        {
            case 0x3: (shake, shakeAt) = (value / 15.0, now); break;
            case 0x5 or 0x6 when commands == CommandSet.ScudRace:
                (wheel, wheelAt) = (Math.Max(0.35, Math.Min(1, (value + 1) / 8.0)), now);
                break;
            case 0x5 or 0x6: Pull(value + 1, 16, 3, now); break;
            case 0x8 when (value & 0x7) == 0: (wheel, shake) = (0, 0); break;
            case 0xC: (wheel, shake) = (0, 0); break;
        }
    }

    // A wheel force of strength out of full, ignoring the light ones games hold on straights.
    private void Pull(int strength, int full, int floor, long now) =>
        (wheel, wheelAt) = (Math.Max(0, strength - floor) / (double)(full - floor), now);

    /// <summary>The strong (low-frequency) and weak (high-frequency) motor at <paramref name="now"/>, 0 to 65535.</summary>
    public (ushort Low, ushort High) Motors(long now)
    {
        var force = wheel * Fade(now - wheelAt, ForceHold, ForceFade);
        var vibration = Math.Max(shake * Fade(now - shakeAt, ShakeHold, ShakeFade), rough ? 0.5 : 0);
        return (Level(Math.Max(force * 0.75, vibration)), Level(vibration * 0.6));
    }

    private static double Fade(long age, long hold, long fade) =>
        age <= hold ? 1 : age >= hold + fade ? 0 : 1 - (age - hold) / (double)fade;

    private static ushort Level(double level) => (ushort)Math.Round(Math.Clamp(level, 0, 1) * ushort.MaxValue);
}
