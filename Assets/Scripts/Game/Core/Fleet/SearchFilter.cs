using System;
using System.Collections.Generic;

/// <summary>The search box of a dropdown: which names match what was typed.</summary>
public static class SearchFilter
{
    /// <summary>
    /// The indexes of the names that contain every word of the query (any case). Names that start with the first word come first;
    /// otherwise the order is kept. A blank query gives everything.
    /// </summary>
    public static List<int> Filter(IReadOnlyList<string> names, string query)
    {
        var all = new List<int>();
        string[] words = string.IsNullOrWhiteSpace(query) ? new string[0] : query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var starts = new List<int>();
        var rest = new List<int>();
        for (int i = 0; i < names.Count; i++)
        {
            string n = names[i] ?? "";
            bool ok = true;
            foreach (string w in words) if (n.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) { ok = false; break; }
            if (!ok) continue;
            all.Add(i);
            if (words.Length > 0 && n.StartsWith(words[0], StringComparison.OrdinalIgnoreCase)) starts.Add(i); else rest.Add(i);
        }
        if (words.Length == 0) return all;
        starts.AddRange(rest);
        return starts;
    }
}
