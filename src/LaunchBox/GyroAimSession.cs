using System.Diagnostics;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// Starts the pad helper's gyro mode for a light-gun game. The helper reads the gyro through
/// SDL3 in its own process, so SDL3 never loads into LaunchBox or Big Box, and it exits with the emulator.
/// </summary>
internal static class GyroAimSession
{
    internal static void Run(string pluginDirectory, string executable, DateTime launchTime, string game,
        Func<bool> isCurrent, string extraArguments = "")
    {
        try
        {
            using var emulator = EmulatorInputSession.WaitForProcess(executable, launchTime, isCurrent);
            if (emulator is null)
            {
                DiagnosticLog.Write($"Gyro aim: no new emulator process found for {executable}.");
                return;
            }

            using var helper = PadHelper.Start(pluginDirectory,
                $"--pid {emulator.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)} --game {PadHelper.Quote(game)} {extraArguments}".TrimEnd());
            if (helper is null)
                return;
            DiagnosticLog.Write($"Gyro aim: helper {helper.Id} started for pid {emulator.Id}.");
            while (isCurrent() && !emulator.HasExited && !helper.HasExited)
                Thread.Sleep(250);
            if (!helper.HasExited && !helper.WaitForExit(2000))
            {
                helper.Kill();
                DiagnosticLog.Write("Gyro aim: helper stopped by the plugin.");
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Gyro aim: failed with {ex.GetType().Name}: {ex.Message}");
        }
    }
}
