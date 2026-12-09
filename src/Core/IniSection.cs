using System.Text.RegularExpressions;

namespace UnifiedEmulatorSetup.Core;

internal static class IniSection
{
    private const string EntryPattern = @"(?m)^[\t ]*(?<key>[^#;=\r\n][^=\r\n]*)=(?<value>[^\r\n]*)(?:\r?\n|$)";

    internal static string Merge(string contents, string section, IReadOnlyDictionary<string, string> bindings,
        bool createSection = true, Func<string, string, string>? combine = null, bool usePreamble = false)
    {
        return Edit(contents, section, (sectionData, newline) =>
        {
            var combinedValues = combine is null ? null : new Dictionary<string, string>(bindings, StringComparer.OrdinalIgnoreCase);
            var remaining = Regex.Replace(sectionData, EntryPattern, match =>
            {
                var key = match.Groups["key"].Value.Trim();
                if (!bindings.TryGetValue(key, out var value))
                    return match.Value;
                if (combinedValues is not null)
                    combinedValues[key] = combine!(match.Groups["value"].Value, value);
                return "";
            });
            return AppendLines(remaining, newline, combinedValues ?? bindings);
        }, createSection, usePreamble);
    }

    /// <summary>
    /// Keys that hold several values as repeated lines (PCSX2's bindings): every line of these keys goes, except the
    /// values <paramref name="keep"/> wants, and each key is written once per value, kept values first.
    /// </summary>
    internal static string MergeLists(string contents, string section, IReadOnlyList<(string Key, IReadOnlyList<string> Values)> entries,
        Func<string, bool>? keep = null)
    {
        var names = new HashSet<string>(entries.Select(entry => entry.Key), StringComparer.OrdinalIgnoreCase);
        return Edit(contents, section, (sectionData, newline) =>
        {
            var kept = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var remaining = Regex.Replace(sectionData, EntryPattern, match =>
            {
                var key = match.Groups["key"].Value.Trim();
                if (!names.Contains(key))
                    return match.Value;
                var value = match.Groups["value"].Value.Trim();
                if (keep is not null && value.Length > 0 && keep(value))
                    (kept.TryGetValue(key, out var list) ? list : kept[key] = []).Add(value);
                return "";
            });
            var separator = remaining.Length == 0 || remaining.EndsWith('\n') ? "" : newline;
            var lines = entries.SelectMany(entry => (kept.GetValueOrDefault(entry.Key) ?? []).Concat(entry.Values)
                .Distinct(StringComparer.OrdinalIgnoreCase).DefaultIfEmpty("").Select(value => $"{entry.Key} = {value}{newline}"));
            return remaining + separator + string.Concat(lines);
        });
    }

    internal static string AppendBindings(string contents, string section, IReadOnlyDictionary<string, string> bindings)
    {
        return Edit(contents, section, (sectionData, newline) =>
        {
            var missing = new Dictionary<string, string>(bindings, StringComparer.OrdinalIgnoreCase);
            foreach (Match entry in Regex.Matches(sectionData, EntryPattern))
            {
                var key = entry.Groups["key"].Value.Trim();
                if (missing.TryGetValue(key, out var value) && entry.Groups["value"].Value.Trim() == value)
                    missing.Remove(key);
            }
            return missing.Count == 0 ? sectionData : AppendLines(sectionData, newline, missing);
        });
    }

    private static string AppendLines(string sectionData, string newline, IReadOnlyDictionary<string, string> bindings)
    {
        var separator = sectionData.Length == 0 || sectionData.EndsWith('\n') ? "" : newline;
        return sectionData + separator + string.Concat(bindings.Select(binding => $"{binding.Key} = {binding.Value}{newline}"));
    }

    private static string Edit(string contents, string section, Func<string, string, string> edit,
        bool createSection = true, bool usePreamble = false)
    {
        var newline = contents.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var sections = Regex.Matches(contents, @"(?m)^[\t ]*\[(?<name>[^\]\r\n]+)\][\t ]*(?:[#;][^\r\n]*)?(?=\r?$)");
        var owned = Enumerable.Range(0, sections.Count).Where(index =>
            string.Equals(sections[index].Groups["name"].Value.Trim(), section, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (owned.Length > 1)
            throw new InvalidDataException($"More than one [{section}] section exists.");

        if (owned.Length == 0)
        {
            if (!createSection)
                return contents;
            if (usePreamble)
            {
                var preambleEnd = sections.Count == 0 ? contents.Length : sections[0].Index;
                return edit(contents[..preambleEnd], newline) + contents[preambleEnd..];
            }

            var separator = contents.Length == 0 || contents.EndsWith('\n') ? "" : newline;
            return contents + separator + $"[{section}]" + newline + edit("", newline);
        }

        var port = owned[0];
        var headerEnd = sections[port].Index + sections[port].Length;
        var dataStart = contents.IndexOf('\n', headerEnd);
        dataStart = dataStart < 0 ? contents.Length : dataStart + 1;
        var end = port + 1 == sections.Count ? contents.Length : sections[port + 1].Index;
        var headerBreak = dataStart == headerEnd ? newline : "";
        return contents[..dataStart] + headerBreak + edit(contents[dataStart..end], newline) + contents[end..];
    }
}
