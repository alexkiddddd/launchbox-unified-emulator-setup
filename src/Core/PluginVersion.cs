using System.Reflection;

namespace UnifiedEmulatorSetup.Core;

/// <summary>The plugin's version as people read it: "1.2.0-dev (9bc5e96)", the commit it was built from in brackets.</summary>
public static class PluginVersion
{
    public static string Current =>
        Describe(typeof(PluginVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>"1.2.0-dev+9bc5e96…" (the SDK adds the commit) as "1.2.0-dev (9bc5e96)"; unknown when there is none.</summary>
    public static string Describe(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational))
            return "?";
        var plus = informational.IndexOf('+');
        if (plus < 0)
            return informational;
        var commit = informational[(plus + 1)..];
        return $"{informational[..plus]} ({commit[..Math.Min(7, commit.Length)]})";
    }
}
