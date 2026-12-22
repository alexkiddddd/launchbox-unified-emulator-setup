using System.Diagnostics;
using UnifiedEmulatorSetup.Core;
using Unbroken.LaunchBox.Plugins;
using Unbroken.LaunchBox.Plugins.Data;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// Drives Big Box menus (including the Pause Screen) with pads only SDL can read. The pad helper sends the
/// keyboard keys Big Box is configured with while Big Box owns the foreground, from its own process.
/// </summary>
public sealed class BigBoxNavigationPlugin : ISystemEventsPlugin
{
    private static Process? helper;

    public void OnEventRaised(string eventType)
    {
        // Settings saved while the plugin was called Controller Manager get their new names before anything reads them.
        if (eventType is SystemEventTypes.LaunchBoxStartupCompleted or SystemEventTypes.BigBoxStartupCompleted
            && Path.GetDirectoryName(typeof(BigBoxNavigationPlugin).Assembly.Location) is { Length: > 0 } pluginDirectory)
        {
            foreach (var renamed in OldPluginNames.Migrate(pluginDirectory))
                DiagnosticLog.Write($"Setup: old settings file renamed to {Path.GetFileName(renamed)}.");
            RetroArchSetup.Ensure(pluginDirectory);
            // An update the player asked for that did not get installed (the PC was turned off): it waits again.
            if (PluginUpdate.Pending(pluginDirectory) is not null)
                PadHelper.StartUpdate(pluginDirectory);
            else
                PluginUpdate.Clean(pluginDirectory);
        }
        if (eventType == SystemEventTypes.BigBoxStartupCompleted)
            Start();
        else if (eventType == SystemEventTypes.BigBoxShutdownBeginning)
            Stop();
    }

    private static void Start()
    {
        if (helper is not null || !PluginHelper.StateManager.IsBigBox)
            return;
        var directory = Path.GetDirectoryName(typeof(BigBoxNavigationPlugin).Assembly.Location);
        if (string.IsNullOrEmpty(directory))
            return;
        var emulatorId = BigBoxNavigation.ReadEmulatorId(directory);
        var executable = emulatorId is null ? null : emulatorId.Length > 0
            ? PluginHelper.DataManager.GetEmulatorById(emulatorId)?.ApplicationPath
            : PluginHelper.DataManager.GetAllEmulators().Select(emulator => emulator.ApplicationPath)
                .FirstOrDefault(path => Path.GetFileName(path ?? "").Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(executable))
            return;

        var root = Path.GetFullPath(Path.Combine(directory, "..", ".."));
        var emulator = Path.GetFullPath(Path.IsPathRooted(executable) ? executable : Path.Combine(root, executable));
        try
        {
            helper = PadHelper.Start(directory,
                $"--navigate {Environment.ProcessId} --sdl {PadHelper.Quote(emulator)} --root {PadHelper.Quote(root)}");
            if (helper is not null)
                DiagnosticLog.Write($"Big Box navigation: helper {helper.Id} started.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            DiagnosticLog.Write($"Big Box navigation: could not start the helper: {ex.Message}");
        }
    }

    private static void Stop()
    {
        try
        {
            if (helper is { HasExited: false })
                helper.Kill();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        helper?.Dispose();
        helper = null;
    }
}
