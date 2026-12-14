using UnifiedEmulatorSetup.Core;
using Unbroken.LaunchBox.Plugins;
using Unbroken.LaunchBox.Plugins.Data;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>
/// Adds --appendconfig for the plugin's pad settings to RetroArch's command lines in LaunchBox (the emulator's, each
/// platform's and a game's own), so RetroArch works on a new install with no manual setup. Only while the controller
/// part is on, and only for the RetroArch the settings name (any RetroArch when they name none).
/// </summary>
internal static class RetroArchSetup
{
    private static readonly object Gate = new();

    public static void Ensure(string pluginDirectory, IGame? game = null)
    {
        try
        {
            var settings = PluginSettings.Load(pluginDirectory);
            if (!settings.Get("Enabled") || PluginHelper.DataManager is not { } data)
                return;
            var overlay = Path.Combine(pluginDirectory, LaunchPreparation.OverlayName);
            lock (Gate)
            {
                var changed = 0;
                var emulators = data.GetAllEmulators().Where(emulator => IsRetroArch(emulator)
                    && (string.IsNullOrEmpty(settings.EmulatorId)
                        || string.Equals(emulator.Id, settings.EmulatorId, StringComparison.OrdinalIgnoreCase))).ToList();
                foreach (var emulator in emulators)
                {
                    changed += Fix(emulator.CommandLine, overlay, line => emulator.CommandLine = line);
                    foreach (var platform in emulator.GetAllEmulatorPlatforms() ?? [])
                        if (!string.IsNullOrWhiteSpace(platform.CommandLine))
                            changed += Fix(platform.CommandLine, overlay, line => platform.CommandLine = line);
                }
                var ids = emulators.Select(emulator => emulator.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var own in game is null ? data.GetAllGames() : [game])
                    if (!string.IsNullOrWhiteSpace(own.CommandLine) && own.EmulatorId is { } id && ids.Contains(id))
                        changed += Fix(own.CommandLine, overlay, line => own.CommandLine = line);
                if (changed == 0)
                    return;
                data.Save(false);
                DiagnosticLog.Write($"Setup: RetroArch reads the plugin's pad settings: --appendconfig added to {changed} command line(s).");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Text.Json.JsonException or InvalidOperationException)
        {
            DiagnosticLog.Write($"Setup: could not add --appendconfig to RetroArch's command lines: {ex.Message}");
        }
    }

    private static bool IsRetroArch(IEmulator emulator) =>
        Path.GetFileName(emulator.ApplicationPath ?? "").Equals("retroarch.exe", StringComparison.OrdinalIgnoreCase);

    private static int Fix(string? line, string overlay, Action<string> set)
    {
        if (RetroArchCommandLine.HasOverlay(line, overlay))
            return 0;
        set(RetroArchCommandLine.WithOverlay(line, overlay));
        return 1;
    }
}
