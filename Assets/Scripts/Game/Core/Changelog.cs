using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>One version in the changelog: its number, its date as written (yyyy-mm-dd) and its changes, one line each.</summary>
public sealed class ChangelogEntry
{
    public string Version = "";
    public string Date = "";
    public readonly List<string> Changes = new List<string>();
}

/// <summary>
/// The changelog shown on F1 (ChangelogPanel), read from Resources/Changelog.txt. A version starts with "# 0.11.0 | 2026-12-13"; each "- " line
/// under it is one change. Lines starting with "//" and blank lines are skipped, and so is a change line before the first version. Newest first,
/// as written.
/// </summary>
public static class Changelog
{
    public static List<ChangelogEntry> Parse(string text)
    {
        var entries = new List<ChangelogEntry>();
        if (string.IsNullOrEmpty(text)) return entries;
        ChangelogEntry current = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line[0] == '#')
            {
                current = new ChangelogEntry();
                string head = line.TrimStart('#').Trim();
                int bar = head.IndexOf('|');
                current.Version = (bar >= 0 ? head.Substring(0, bar) : head).Trim();
                current.Date = bar >= 0 ? head.Substring(bar + 1).Trim() : "";
                entries.Add(current);
            }
            else if (line[0] == '-' && current != null)
            {
                string change = line.Substring(1).Trim();
                if (change.Length > 0) current.Changes.Add(change);
            }
        }
        return entries;
    }

    /// <summary>"2026-12-13" as "13 Dec 2026"; anything else as written.</summary>
    public static string DateLabel(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d)
            ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture)
            : date ?? "";
}
