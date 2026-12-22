using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace UnifiedEmulatorSetup.Core;

/// <summary>A published version of the plugin: its zip, with the size and SHA-256 GitHub gives for it.</summary>
public sealed record PluginRelease(string Version, string Notes, string PageUrl, string ZipUrl, long Size, string Sha256);

/// <summary>
/// Updates from the plugin's own GitHub releases, downloaded only when the player asks. The zip waits beside the plugin until
/// LaunchBox and Big Box are closed (they lock the plugin's files); the helper, run from a copy outside the plugin's
/// folder, then swaps the files. The player's settings are never in the zip's reach (see <see cref="Allowed"/>).
/// </summary>
public static class PluginUpdate
{
    public const string LatestUrl = "https://api.github.com/repos/alexkiddddd/launchbox-unified-emulator-setup/releases/latest";
    private const string Repository = "https://github.com/alexkiddddd/launchbox-unified-emulator-setup/releases/";
    public const string ZipName = "pending-update.zip", InfoName = "pending-update.json", OldSuffix = ".update-old";
    private const string Folder = "UnifiedEmulatorSetup/";
    private const long MaxBytes = 100L * 1024 * 1024;

    /// <summary>What the helper needs to run on its own, outside the plugin's folder.</summary>
    public static readonly IReadOnlyList<string> HelperFiles =
    [
        "UnifiedEmulatorSetup.PadHelper.exe", "UnifiedEmulatorSetup.PadHelper.dll", "UnifiedEmulatorSetup.PadHelper.deps.json",
        "UnifiedEmulatorSetup.PadHelper.runtimeconfig.json", "UnifiedEmulatorSetup.Core.dll"
    ];

    private static readonly string[] Needed = ["UnifiedEmulatorSetup.LaunchBox.dll", "UnifiedEmulatorSetup.Core.dll", "UnifiedEmulatorSetup.PadHelper.exe"];

    /// <summary>GitHub's answer about the latest release; null when it has no zip of the plugin with a checksum.</summary>
    public static PluginRelease? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        string Text(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        var version = Text(root, "tag_name").TrimStart('v', 'V');
        var page = Text(root, "html_url");
        if (Number(version) is null || !page.StartsWith(Repository, StringComparison.Ordinal) || !root.TryGetProperty("assets", out var assets))
            return null;
        foreach (var asset in assets.EnumerateArray())
        {
            var (name, url, digest) = (Text(asset, "name"), Text(asset, "browser_download_url"), Text(asset, "digest"));
            if (name.StartsWith("UnifiedEmulatorSetup-", StringComparison.Ordinal) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                && url.StartsWith(Repository + "download/", StringComparison.Ordinal) && digest.StartsWith("sha256:", StringComparison.Ordinal)
                && asset.TryGetProperty("size", out var size) && size.GetInt64() is > 0 and <= MaxBytes)
                return new PluginRelease(version, Text(root, "body"), page, url, size.GetInt64(), digest["sha256:".Length..]);
        }
        return null;
    }

    /// <summary>The version without its commit: "1.2.0-dev+9bc5e96…" and "1.2.0-dev (9bc5e96)" are "1.2.0-dev".</summary>
    private static string Bare(string version) => version.Split('+', ' ')[0];

    private static Version? Number(string version) => Version.TryParse(Bare(version).Split('-')[0], out var number) ? number : null;

    /// <summary>Above zero when the published version is newer; "1.2.0" is newer than its test version "1.2.0-dev".</summary>
    public static int Compare(string published, string installed)
    {
        if (Number(published) is not { } theirs || Number(installed) is not { } ours)
            return 0;
        static bool Final(string version) => !Bare(version).Contains('-');
        return theirs.CompareTo(ours) is var order and not 0 ? order : Final(published).CompareTo(Final(installed));
    }

    public static async Task<PluginRelease?> LatestAsync(HttpClient http, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        request.Headers.UserAgent.ParseAdd("UnifiedEmulatorSetup");
        using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));
    }

    /// <summary>Downloads the release, checks it, and leaves it waiting beside the plugin.</summary>
    public static async Task DownloadAsync(HttpClient http, PluginRelease release, string pluginDirectory, CancellationToken cancel = default)
    {
        var bytes = await http.GetByteArrayAsync(release.ZipUrl, cancel).ConfigureAwait(false);
        Check(bytes, release.Sha256);
        Cancel(pluginDirectory);
        var zip = Path.Combine(pluginDirectory, ZipName);
        File.WriteAllBytes(zip + ".tmp", bytes);
        File.Move(zip + ".tmp", zip, overwrite: true);
        // Last: an update is waiting only once this file is there.
        var info = Path.Combine(pluginDirectory, InfoName);
        File.WriteAllText(info + ".tmp", JsonSerializer.Serialize(new Waiting(release.Version, release.Sha256)));
        File.Move(info + ".tmp", info, overwrite: true);
    }

    private sealed record Waiting(string Version, string Sha256);

    private static Waiting? ReadWaiting(string pluginDirectory)
    {
        try
        {
            var info = Path.Combine(pluginDirectory, InfoName);
            return File.Exists(info) && File.Exists(Path.Combine(pluginDirectory, ZipName))
                && JsonSerializer.Deserialize<Waiting>(File.ReadAllText(info)) is { Version: not null, Sha256: not null } waiting ? waiting : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The version waiting to be installed, or null.</summary>
    public static string? Pending(string pluginDirectory) => ReadWaiting(pluginDirectory)?.Version;

    public static void Cancel(string pluginDirectory)
    {
        File.Delete(Path.Combine(pluginDirectory, InfoName));
        File.Delete(Path.Combine(pluginDirectory, ZipName));
    }

    private static void Check(byte[] bytes, string sha256)
    {
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The downloaded file does not match the checksum GitHub gives for it.");
    }

    /// <summary>The plugin's own files; its settings (.json, .cfg) and log belong to the player.</summary>
    private static bool Allowed(string name) =>
        name.StartsWith("UnifiedEmulatorSetup.", StringComparison.OrdinalIgnoreCase) || name.Equals("SDL3.dll", StringComparison.OrdinalIgnoreCase)
        || (name.StartsWith("art/", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        || (!name.Contains('/') && Path.GetExtension(name).ToLowerInvariant() is ".txt" or ".md");

    /// <summary>
    /// Swaps the plugin's files for the waiting version's and returns that version. All or nothing: a file that cannot
    /// be replaced (still in use) puts the others back and throws an IOException, with the update still waiting. A zip
    /// that is not a whole plugin throws InvalidDataException.
    /// </summary>
    public static string? Install(string pluginDirectory)
    {
        if (ReadWaiting(pluginDirectory) is not { } waiting)
            return null;
        var bytes = File.ReadAllBytes(Path.Combine(pluginDirectory, ZipName));
        Check(bytes, waiting.Sha256);
        using var zip = new ZipArchive(new MemoryStream(bytes));
        var files = new List<(string Target, ZipArchiveEntry Entry)>();
        var root = Path.GetFullPath(pluginDirectory) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/') || !name.StartsWith(Folder, StringComparison.Ordinal) || !Allowed(name[Folder.Length..]))
                continue;
            var target = Path.GetFullPath(Path.Combine(root, name[Folder.Length..]));
            if (target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                files.Add((target, entry));
        }
        if (Needed.FirstOrDefault(name => files.All(file => !file.Target.Equals(root + name, StringComparison.OrdinalIgnoreCase))) is { } missing)
            throw new InvalidDataException($"The update has no {missing}.");
        // An install cut short (power off) left its old files: put them back before starting again.
        foreach (var (target, _) in files)
            if (File.Exists(target + OldSuffix))
                File.Move(target + OldSuffix, target, overwrite: true);
        var done = new List<(string Target, bool Had)>();
        try
        {
            foreach (var (target, entry) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var had = File.Exists(target);
                if (had)
                    File.Move(target, target + OldSuffix);
                done.Add((target, had));
                entry.ExtractToFile(target);
            }
        }
        catch
        {
            foreach (var (target, had) in done)
            {
                File.Delete(target);
                if (had)
                    File.Move(target + OldSuffix, target);
            }
            throw;
        }
        Cancel(pluginDirectory);
        Clean(pluginDirectory);
        return waiting.Version;
    }

    /// <summary>Removes the old files of a finished update; those still in use go the next time.</summary>
    public static void Clean(string pluginDirectory)
    {
        if (Pending(pluginDirectory) is not null)
            return;
        foreach (var folder in new[] { pluginDirectory, Path.Combine(pluginDirectory, "art") }.Where(Directory.Exists))
            foreach (var old in Directory.GetFiles(folder, "*" + OldSuffix))
                try
                {
                    File.Delete(old);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
    }

    /// <summary>Release notes as plain text: no Markdown marks.</summary>
    public static string PlainNotes(string markdown) => string.Join(Environment.NewLine,
        markdown.Replace("\r\n", "\n").Trim().Split('\n').Select(line => line.TrimStart('#').Replace("**", "").Replace("`", ""))
            .Select(line => line.StartsWith("- ") ? "• " + line[2..] : line.TrimStart()));
}
