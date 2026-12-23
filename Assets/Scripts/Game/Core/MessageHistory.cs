using System;
using System.Collections.Generic;

/// <summary>How a message is coloured in the Messages tab.</summary>
public enum MessageKind { Plain, Good, Warning }

/// <summary>One line of the message history: what was said, when it was last said and how many times in a row.</summary>
public sealed class MessageEntry
{
    public string Text = "";
    /// <summary>A smaller second line (a sale's matters), or "".</summary>
    public string Detail = "";
    public MessageKind Kind;
    public DateTime At;
    public int Count = 1;
}

/// <summary>
/// The last messages the game showed (sales, deliveries, warnings), newest first, for F1's Messages tab (MessageLog fills it in). A message
/// repeated within RepeatSeconds is counted on its entry instead of taking another, so a repeating warning doesn't push everything else out.
/// </summary>
public sealed class MessageHistory
{
    public const int Capacity = 50;
    public const double RepeatSeconds = 8d;
    /// <summary>A standing warning is recorded again only after it was gone this long.</summary>
    public const double StandingRearmSeconds = 30d;

    struct Seen
    {
        public string Text;
        public DateTime At;
    }

    readonly List<MessageEntry> entries = new List<MessageEntry>();
    readonly Dictionary<string, Seen> standing = new Dictionary<string, Seen>();

    public IReadOnlyList<MessageEntry> Entries => entries;
    /// <summary>Goes up with every change, so a view knows when to redraw.</summary>
    public int Version { get; private set; }

    public void Add(string text, string detail, MessageKind kind, DateTime now)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (detail == null) detail = "";
        for (int i = 0; i < entries.Count; i++)
        {
            MessageEntry e = entries[i];
            if ((now - e.At).TotalSeconds > RepeatSeconds) break; // newest first: the rest are older still
            if (e.Text != text || e.Detail != detail) continue;
            e.Count++;
            e.At = now;
            e.Kind = kind;
            entries.RemoveAt(i);
            entries.Insert(0, e);
            Version++;
            return;
        }
        entries.Insert(0, new MessageEntry { Text = text, Detail = detail, Kind = kind, At = now });
        if (entries.Count > Capacity) entries.RemoveAt(entries.Count - 1);
        Version++;
    }

    /// <summary>
    /// A warning that stays up while something is wrong: call it as often as you like with the text showing now (null or "" for none). It is
    /// recorded when the text under this key changes, or comes back after being gone for StandingRearmSeconds.
    /// </summary>
    public void Standing(string key, string text, MessageKind kind, DateTime now)
    {
        if (string.IsNullOrEmpty(text)) return;
        bool known = standing.TryGetValue(key, out Seen seen) && seen.Text == text && (now - seen.At).TotalSeconds <= StandingRearmSeconds;
        standing[key] = new Seen { Text = text, At = now };
        if (!known) Add(text, "", kind, now);
    }

    public void Clear()
    {
        entries.Clear();
        standing.Clear();
        Version++;
    }

    static readonly string[] GoodStarts = { "sold ", "delivered ", "job complete", "transport drone sold" };
    static readonly string[] WarningWords =
    {
        "can't", "cannot", "couldn't", "won't", " no ", " not ", "too ", "shut down", "overheat", "lost", "full", " off:",
        "went out", "cancelled", "failed", "nothing ", "waiting for room",
    };

    /// <summary>The kind of a message whose source doesn't say, from its words.</summary>
    public static MessageKind Classify(string text)
    {
        if (string.IsNullOrEmpty(text)) return MessageKind.Plain;
        foreach (string start in GoodStarts)
            if (text.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return MessageKind.Good;
        string spaced = " " + text;
        foreach (string word in WarningWords)
            if (spaced.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return MessageKind.Warning;
        return MessageKind.Plain;
    }
}
