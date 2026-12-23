using System;
using UnityEngine;

/// <summary>
/// The session's message history (MessageHistory), shown on F1's Messages tab. Whatever shows the player a short message records it here. It is
/// kept in memory only, stays through scene reloads of the same game and empties when another game (save profile) is played.
/// </summary>
public static class MessageLog
{
    static readonly MessageHistory history = new MessageHistory();
    static string game;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        history.Clear();
        game = null;
    }

    /// <summary>The messages of the game being played.</summary>
    public static MessageHistory History
    {
        get
        {
            if (game != null && game != Profiles.CurrentId) { history.Clear(); game = null; }
            return history;
        }
    }

    /// <summary>A message, its kind told from its words.</summary>
    public static void Add(string text) => Add(text, null, MessageHistory.Classify(text));

    public static void Add(string text, MessageKind kind) => Add(text, null, kind);

    public static void Add(string text, string detail, MessageKind kind)
    {
        if (string.IsNullOrEmpty(text)) return;
        Current().Add(text, detail, kind, DateTime.Now);
    }

    /// <summary>A warning that stays on screen: fine to call every frame (MessageHistory.Standing).</summary>
    public static void Standing(string key, string text, MessageKind kind)
    {
        if (string.IsNullOrEmpty(text)) return;
        Current().Standing(key, text, kind, DateTime.Now);
    }

    static MessageHistory Current()
    {
        MessageHistory h = History;
        game = Profiles.CurrentId;
        return h;
    }
}
