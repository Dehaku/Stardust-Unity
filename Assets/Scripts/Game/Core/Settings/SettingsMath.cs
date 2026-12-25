using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// The numbers and words of the settings menu, without the menu (pure, tested in EditMode): slider ranges and steps, how a value reads, how an action's
/// name reads as a label, and which key rows share a key.
/// </summary>
public static class SettingsMath
{
    /// <summary>Render scale, as a fraction of the window: 50 % up, to 100 % in a web build (the browser's canvas is already the cost) and 200 % elsewhere.</summary>
    public const float RenderScaleMin = 0.5f, RenderScaleStep = 0.05f;
    public static float RenderScaleMax(bool web) => web ? 1f : 2f;

    /// <summary>The glow's strength, as a multiple of the game's own (Settings > Graphics).</summary>
    public const float GlowMin = 0f, GlowMax = 2f, GlowStep = 0.05f;

    /// <summary>The mouse and camera sensitivities, as a multiple of the game's own feel.</summary>
    public const float SensitivityMin = 0.25f, SensitivityMax = 3f, SensitivityStep = 0.05f, SensitivityDefault = 1f;

    /// <summary>The master volume, 0 to 100.</summary>
    public const float VolumeMin = 0f, VolumeMax = 100f, VolumeStep = 1f;

    /// <summary>The nearest step of Step from Min, inside Min and Max (a step of 0 only clamps).</summary>
    public static float Snap(float value, float min, float max, float step)
    {
        if (max < min) max = min;
        if (step > 0f) value = min + (float)Math.Round((value - min) / step) * step;
        if (value < min) value = min;
        if (value > max) value = max;
        // 0.05 steps leave 0.30000001: round the noise off.
        return (float)Math.Round(value, 4);
    }

    /// <summary>A fraction as a percentage ("85%"); a value already out of a hundred (the volume) with Whole.</summary>
    public static string Percent(float fraction, bool whole = false) =>
        ((whole ? fraction : fraction * 100f)).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>An action's name as a label: "BuildMode" is "Build mode", "Tool1" is "Tool 1".</summary>
    public static string Humanise(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var sb = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (i > 0)
            {
                char p = name[i - 1];
                bool word = (char.IsUpper(c) && char.IsLower(p)) || (char.IsDigit(c) && char.IsLetter(p));
                if (word) sb.Append(' ');
                sb.Append(word && char.IsUpper(c) ? char.ToLowerInvariant(c) : c);
            }
            else sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>The label of a composite's part: the action's words and the part's, "Move" and "up" as "Move forward"; the 1D axis parts as "Roll -" and "Roll +".</summary>
    public static string PartLabel(string action, string part)
    {
        string a = Humanise(action);
        switch (part)
        {
            case "up": return a + " forward";
            case "down": return a + " back";
            case "left": return a + " left";
            case "right": return a + " right";
            case "negative": return a + " -";
            case "positive": return a + " +";
            default: return string.IsNullOrEmpty(part) ? a : a + " " + part;
        }
    }

    /// <summary>
    /// Which of Paths (the effective paths of the key rows) are the same key as the one at Index, other than that row: the rows to warn about. An empty path or
    /// one that matches any key (a composite's spare part) is nobody's.
    /// </summary>
    public static List<int> SameKey(IList<string> paths, int index)
    {
        var found = new List<int>();
        if (paths == null || index < 0 || index >= paths.Count) return found;
        string mine = paths[index];
        if (string.IsNullOrEmpty(mine) || mine.Contains("anyKey")) return found;
        for (int i = 0; i < paths.Count; i++)
            if (i != index && string.Equals(paths[i], mine, StringComparison.OrdinalIgnoreCase)) found.Add(i);
        return found;
    }
}
