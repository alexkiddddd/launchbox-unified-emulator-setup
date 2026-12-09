using System.Diagnostics;

namespace UnifiedEmulatorSetup.LaunchBox;

/// <summary>Appends short diagnostic lines to unified-emulator-setup.log next to the plugin (kept under 256 KB).</summary>
internal static class DiagnosticLog
{
    private const long MaxBytes = 256 * 1024;
    private static readonly object Gate = new();
    private static readonly string? FilePath = ResolvePath();

    internal static void Write(string message)
    {
        Trace.TraceInformation("Unified Emulator Setup: {0}", message);
        if (FilePath is null)
            return;
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}:{Thread.CurrentThread.Name ?? Environment.CurrentManagedThreadId.ToString()}] {message}{Environment.NewLine}";
        lock (Gate)
        {
            // The gyro helper appends from its own process; retry briefly when it holds the file.
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    var info = new FileInfo(FilePath);
                    if (info.Exists && info.Length > MaxBytes)
                        File.Move(FilePath, FilePath + ".old", overwrite: true);
                    File.AppendAllText(FilePath, line);
                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(20);
                }
                catch (UnauthorizedAccessException)
                {
                    return;
                }
            }
        }
    }

    private static string? ResolvePath()
    {
        var directory = Path.GetDirectoryName(typeof(DiagnosticLog).Assembly.Location);
        return string.IsNullOrEmpty(directory) ? null : Path.Combine(directory, "unified-emulator-setup.log");
    }
}
