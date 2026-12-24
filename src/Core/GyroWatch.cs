namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Watches a gyro whose readings stop. When a pad reconnects during a game, the emulator opens it too, and an SDL
/// that does not use the gyro can switch it off after this process switched it on: the buttons go on working and
/// the last reading repeats for ever. A real gyro has noise even at rest, so the same reading for
/// <see cref="StillMs"/> means it is off.
/// </summary>
public sealed class GyroWatch
{
    public const int StillMs = 1500, MaxRestarts = 5, ReturnMs = 5000;
    private float lastPitch, lastYaw;
    private long? since;

    /// <summary>Restarts asked for since the readings last changed.</summary>
    public int Restarts { get; private set; }

    /// <summary>True when the gyro should be switched on again (at most <see cref="MaxRestarts"/> times in a row).</summary>
    public bool Update(float pitch, float yaw, long now)
    {
        if (since is null || pitch != lastPitch || yaw != lastYaw)
        {
            (lastPitch, lastYaw, since, Restarts) = (pitch, yaw, now, 0);
            return false;
        }
        if (now - since < StillMs || Restarts >= MaxRestarts)
            return false;
        since = now;
        Restarts++;
        return true;
    }

    /// <summary>Another pad (or the same one again) was opened.</summary>
    public void Reset() => (since, Restarts) = (null, 0);

    /// <summary>
    /// Whether the left stick may aim with the pad found at <paramref name="seenAt"/>, whose gyro does not open. A pad
    /// that has just reconnected can take a moment to report its gyro, so a game that was aimed with one waits
    /// <see cref="ReturnMs"/>.
    /// </summary>
    public static bool StickMayAim(bool hadGyro, long seenAt, long now) => !hadGyro || now - seenAt >= ReturnMs;
}
