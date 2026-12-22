using System.Diagnostics;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// Starts UnifiedEmulatorSetup.PadHelper next to the plugin. The helper does SDL work in its own process: SDL loaded
/// into Big Box left Big Box unable to finish its UI work after games, and SDL3 never belongs in the frontend.
/// </summary>
internal static class PadHelper
{
    internal const string FileName = "UnifiedEmulatorSetup.PadHelper.exe";

    /// <summary>Returns the started helper, or null (logged) when it is missing or cannot start.</summary>
    internal static Process? Start(string pluginDirectory, string arguments)
    {
        var path = Path.Combine(pluginDirectory, FileName);
        if (!File.Exists(path))
        {
            DiagnosticLog.Write($"{FileName} is missing next to the plugin.");
            return null;
        }
        // Shell execution starts the helper without inheriting the frontend's handles (such as pipes it may
        // watch for the emulator), so the frontend never waits on the helper.
        return Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = pluginDirectory,
            Arguments = arguments
        });
    }

    /// <summary>
    /// Runs the helper to completion and returns its output lines, or null (logged) when it is missing, fails or
    /// takes longer than the timeout. Only for quick questions such as --sdl-pads.
    /// </summary>
    internal static IReadOnlyList<string>? Ask(string pluginDirectory, string arguments, int timeoutMilliseconds = 5000)
    {
        var path = Path.Combine(pluginDirectory, FileName);
        if (!File.Exists(path))
        {
            DiagnosticLog.Write($"{FileName} is missing next to the plugin.");
            return null;
        }
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                WorkingDirectory = pluginDirectory,
                Arguments = arguments
            });
            if (process is null)
                return null;
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(timeoutMilliseconds) || !output.Wait(1000))
            {
                try { process.Kill(); } catch (InvalidOperationException) { }
                DiagnosticLog.Write($"{FileName} {arguments}: no answer in time.");
                return null;
            }
            return output.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            DiagnosticLog.Write($"{FileName} {arguments}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Starts the helper that installs the waiting update once LaunchBox and Big Box close, from a copy in the
    /// temporary folder: the plugin's own helper is one of the files replaced. False when it could not start.
    /// </summary>
    internal static bool StartUpdate(string pluginDirectory)
    {
        var copy = Path.Combine(Path.GetTempPath(), "UnifiedEmulatorSetup-update");
        try
        {
            Directory.CreateDirectory(copy);
            foreach (var file in Core.PluginUpdate.HelperFiles)
                File.Copy(Path.Combine(pluginDirectory, file), Path.Combine(copy, file), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The copy in use is a helper already waiting for this folder.
            DiagnosticLog.Write($"Update: helper not copied: {ex.Message}");
            return ex is not FileNotFoundException && Process.GetProcessesByName(Path.GetFileNameWithoutExtension(FileName))
                .Any(process => { using (process) try { return process.MainModule?.FileName == Path.Combine(copy, FileName); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } });
        }
        try
        {
            using var started = Process.Start(new ProcessStartInfo(Path.Combine(copy, FileName))
            {
                UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = copy,
                Arguments = "--install-update " + Quote(pluginDirectory)
            });
            return started is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            DiagnosticLog.Write($"Update: helper not started: {ex.Message}");
            return false;
        }
    }

    internal static string Quote(string value) => "\"" + value.Replace("\"", "'") + "\"";
}
