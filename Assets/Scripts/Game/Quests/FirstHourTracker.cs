using System.Globalization;
using System.Text;
using UnityEngine;

/// <summary>
/// The First Hour's two tracker lines (the title with its progress, and the hint with the bound keys), kept between looks: they are rebuilt only when the
/// goal, its count or the key bindings change, so the strip's five looks a second make no garbage.
/// </summary>
public sealed class FirstHourTracker
{
    readonly StringBuilder sb = new StringBuilder(160);
    FirstHour lineFor;
    int step = -1;
    long countKey = long.MinValue;
    int bindingsFrame = int.MinValue;
    string lineOne, lineTwo;

    /// <summary>The two lines for the tracker, or false when the First Hour shows nothing (none, hidden or done).</summary>
    public bool Lines(FirstHour fh, EngineProject engine, string accentHex, string dimHex, out string first, out string second)
    {
        first = second = null;
        if (fh == null || fh.Hidden || fh.Done) return false;
        Goal g = fh.Current;
        long key = g.Kind == FirstHourGoal.SurveyCamp ? (long)FirstHourRunner.SurveyGiven(engine) : g.Counts ? (long)fh.Counted : 0L;
        bool newGoal = fh != lineFor || fh.Step != step;
        if (newGoal || key != countKey)
        {
            var facts = new FirstHourFacts { SurveyGiven = FirstHourRunner.SurveyGiven(engine) };
            string progress = fh.ProgressText(facts, CultureInfo.InvariantCulture);
            sb.Clear();
            sb.Append("<color=#").Append(accentHex).Append(">FIRST HOUR ").Append(fh.Step + 1).Append('/').Append(fh.Count).Append("</color>  <b>").Append(g.Title).Append("</b>");
            if (progress != null) sb.Append("  <color=#").Append(dimHex).Append('>').Append(progress).Append("</color>");
            lineOne = sb.ToString();
            countKey = key;
        }
        if (newGoal || bindingsFrame != KeyBindings.EndedFrame)
        {
            bindingsFrame = KeyBindings.EndedFrame;
            lineFor = fh;
            step = fh.Step;
            lineTwo = "<color=#" + dimHex + ">" + ExpandKeys(g.Hint) + "</color>";
        }
        first = lineOne;
        second = lineTwo;
        return true;
    }

    /// <summary>The key bound to an input action (Ship or Hud map) as the Keys page shows it, or the action's own name when it isn't known.</summary>
    public static string KeyOf(string action)
    {
        foreach (KeyRow row in KeyBindings.Rows)
            if (row.ActionName == action) { string d = row.Display; if (!string.IsNullOrEmpty(d)) return d; }
        return action;
    }

    /// <summary>The hint with each {Action} replaced by its bound key.</summary>
    public static string ExpandKeys(string hint)
    {
        if (string.IsNullOrEmpty(hint) || hint.IndexOf('{') < 0) return hint;
        var o = new StringBuilder(hint.Length + 16);
        int at = 0;
        while (at < hint.Length)
        {
            int open = hint.IndexOf('{', at);
            int close = open >= 0 ? hint.IndexOf('}', open) : -1;
            if (open < 0 || close < 0) { o.Append(hint, at, hint.Length - at); break; }
            o.Append(hint, at, open - at).Append("<b>[").Append(KeyOf(hint.Substring(open + 1, close - open - 1))).Append("]</b>");
            at = close + 1;
        }
        return o.ToString();
    }
}
