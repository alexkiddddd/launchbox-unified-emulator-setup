using System.Diagnostics;
using UnifiedEmulatorSetup.Core;

namespace UnifiedEmulatorSetup.PadHelper;

/// <summary>
/// Installs the update waiting in the plugin's folder once LaunchBox and Big Box are closed. Runs from a copy of the
/// helper outside that folder, since the helper's own files are replaced too.
/// </summary>
internal static class UpdateInstaller
{
    internal static int Run(string pluginDirectory, Action<string> write)
    {
        using var single = new Mutex(true, "UnifiedEmulatorSetup.Update", out var first);
        if (!first)
            return 0;
        var root = Path.GetFullPath(Path.Combine(pluginDirectory, "..", ".."));
        var failures = 0;
        while (PluginUpdate.Pending(pluginDirectory) is { } version)
        {
            // Seen closed twice in a row: switching between LaunchBox and Big Box closes one before the other opens.
            if (FrontendRunning(root) || Pause(1500) || FrontendRunning(root))
            {
                Thread.Sleep(1000);
                continue;
            }
            try
            {
                PluginUpdate.Install(pluginDirectory);
                write($"Update: version {version} installed.");
                return 0;
            }
            catch (InvalidDataException ex)
            {
                write($"Update: {version} not installed: {ex.Message}");
                PluginUpdate.Cancel(pluginDirectory);
                return 1;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A game's helper or the frontend still closing holds a file. It waits for the next start after a minute.
                if (++failures < 20)
                {
                    Thread.Sleep(3000);
                    continue;
                }
                write($"Update: {version} not installed, tried again at the next start: {ex.Message}");
                return 1;
            }
        }
        return 0;
    }

    private static bool Pause(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        return false;
    }

    /// <summary>Whether this folder's LaunchBox or Big Box runs (one whose path cannot be read counts).</summary>
    private static bool FrontendRunning(string root)
    {
        var running = false;
        foreach (var process in Process.GetProcessesByName("LaunchBox").Concat(Process.GetProcessesByName("BigBox")))
            using (process)
            {
                try
                {
                    running |= process.MainModule?.FileName is not { } path
                        || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                }
                catch (InvalidOperationException)
                {
                    // It has just closed.
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    running = true;
                }
            }
        return running;
    }
}
