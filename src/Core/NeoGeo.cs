namespace UnifiedEmulatorSetup.Core;

/// <summary>
/// Neo Geo games in FBNeo. Its Modern layout, made for six-button games on an arcade stick, puts their A and B one above
/// the other, so with the switch on for every game these keep the normal buttons: A B below, C D above.
/// </summary>
public static class NeoGeo
{
    /// <summary>The names of FBNeo's Neo Geo sets (from its d_neogeo.cpp), one a line.</summary>
    private static readonly Lazy<IReadOnlySet<string>> Sets = new(() =>
    {
        using var stream = typeof(NeoGeo).Assembly.GetManifestResourceStream("neogeo-sets.txt")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    });

    /// <summary>By LaunchBox's platform (AES, MVS, CD; not the Pocket), or by the romset in any other, such as Arcade.</summary>
    public static bool IsGame(string? platform, string? contentPath) =>
        platform is not null && platform.Contains("neo geo", StringComparison.OrdinalIgnoreCase)
            && !platform.Contains("pocket", StringComparison.OrdinalIgnoreCase)
        || !string.IsNullOrWhiteSpace(contentPath) && Sets.Value.Contains(Path.GetFileNameWithoutExtension(contentPath));
}
