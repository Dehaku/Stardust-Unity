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

/// <summary>What is new in the changelog since a snapshot of it: by entry, and by line within each entry.</summary>
public sealed class ChangelogNews
{
    /// <summary>The whole version is new.</summary>
    public bool[] Versions;
    public bool[][] Lines;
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

    /// <summary>How many of the newest versions a snapshot remembers line by line: only those still gain lines.</summary>
    public const int RememberedVersions = 2;

    /// <summary>A line's hash (FNV-1a), the same on every run and platform (string.GetHashCode isn't).</summary>
    public static uint LineHash(string line)
    {
        uint hash = 2166136261u;
        for (int i = 0; i < line.Length; i++) hash = unchecked((hash ^ line[i]) * 16777619u);
        return hash;
    }

    /// <summary>What the player has now seen, to keep for NewSince: "version:hash,hash;version:hash" for the newest versions.</summary>
    public static string Snapshot(IReadOnlyList<ChangelogEntry> entries)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < entries.Count && i < RememberedVersions; i++)
        {
            if (i > 0) text.Append(';');
            text.Append(entries[i].Version).Append(':');
            for (int c = 0; c < entries[i].Changes.Count; c++)
            {
                if (c > 0) text.Append(',');
                text.Append(LineHash(entries[i].Changes[c]).ToString("x8", CultureInfo.InvariantCulture));
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// What wasn't there when the snapshot was taken: single lines of the versions it remembers, and every line of versions newer than them.
    /// With no snapshot (a first run) nothing is new.
    /// </summary>
    public static ChangelogNews NewSince(IReadOnlyList<ChangelogEntry> entries, string snapshot)
    {
        var news = new ChangelogNews { Versions = new bool[entries.Count], Lines = new bool[entries.Count][] };
        var seen = new Dictionary<string, HashSet<string>>();
        Version newest = null;
        foreach (string part in (snapshot ?? "").Split(';'))
        {
            int colon = part.IndexOf(':');
            if (colon <= 0) continue;
            string version = part.Substring(0, colon);
            seen[version] = new HashSet<string>(part.Substring(colon + 1).Split(','));
            if (Version.TryParse(version, out Version v) && (newest == null || v > newest)) newest = v;
        }
        for (int i = 0; i < entries.Count; i++)
        {
            ChangelogEntry e = entries[i];
            news.Lines[i] = new bool[e.Changes.Count];
            bool known = seen.TryGetValue(e.Version, out HashSet<string> lines);
            news.Versions[i] = !known && newest != null && Version.TryParse(e.Version, out Version v) && v > newest;
            for (int c = 0; c < e.Changes.Count; c++)
                news.Lines[i][c] = known ? !lines.Contains(LineHash(e.Changes[c]).ToString("x8", CultureInfo.InvariantCulture)) : news.Versions[i];
        }
        return news;
    }

    /// <summary>"2026-12-13" as "13 Dec 2026"; anything else as written.</summary>
    public static string DateLabel(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d)
            ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture)
            : date ?? "";
}
