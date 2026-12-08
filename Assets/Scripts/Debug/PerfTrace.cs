using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Debug log for finding what makes a frame slow (not part of the game). While On, the collider baker, the level-of-detail pass and the
/// asteroid streamer note what they did and how long it took, with the frame it happened in. Switch it on and read Dump from a script eval
/// (PerfTrace.On = true; ... PerfTrace.Dump()); PerfScenario does both around a run. Off, a note costs one bool test.
/// </summary>
public static class PerfTrace
{
    /// <summary>Whether notes are kept.</summary>
    public static bool On;
    const int Keep = 4000;
    static readonly List<string> lines = new List<string>();

    /// <summary>Keeps a note with the time and frame it was made in (only while On).</summary>
    public static void Note(string text)
    {
        if (!On) return;
        if (lines.Count >= Keep) lines.RemoveAt(0);
        lines.Add($"{Time.unscaledTime:0.00} f{Time.frameCount} {text}");
    }

    public static void Clear() => lines.Clear();

    /// <summary>The newest Max notes made at or after time From (unscaled seconds), oldest first.</summary>
    public static string Dump(float from = 0f, int max = 200)
    {
        var sb = new StringBuilder();
        int start = lines.Count;
        for (int i = lines.Count - 1; i >= 0 && lines.Count - i <= max; i--)
        {
            string line = lines[i];
            if (float.TryParse(line.Substring(0, line.IndexOf(' ')), out float t) && t < from) break;
            start = i;
        }
        for (int i = start; i < lines.Count; i++) sb.AppendLine(lines[i]);
        return sb.ToString();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { On = false; lines.Clear(); }
}
