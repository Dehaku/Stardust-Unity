using System.Globalization;

/// <summary>How worried a strip readout looks.</summary>
public enum StripLevel { Ok, Warn, Bad }

/// <summary>The HUD strip's small decisions (colours by level, how many tracker lines fit, how a distance reads). Plain C#, tested in EditMode.</summary>
public static class HudStripRules
{
    /// <summary>The most tracker lines shown; more jobs than this say "+N more" on a last line.</summary>
    public const int MaxTrackerLines = 5;

    /// <summary>The hottest part: Warn from 60% of the way to its shutdown, Bad from 85%.</summary>
    public static StripLevel HeatLevel(float fraction) => fraction >= 0.85f ? StripLevel.Bad : fraction >= 0.6f ? StripLevel.Warn : StripLevel.Ok;

    /// <summary>
    /// Power: Bad when the batteries are nearly flat, or draining while under a quarter; Warn when the ship uses more than it makes
    /// (and the batteries still hold some); otherwise Ok. Net is made minus used in kW; Charge is 0 to 1.
    /// </summary>
    public static StripLevel PowerLevel(float net, float charge)
    {
        if (charge < 0.1f) return StripLevel.Bad;
        if (net < -0.5f) return charge < 0.25f ? StripLevel.Bad : StripLevel.Warn;
        return StripLevel.Ok;
    }

    /// <summary>Whether to warn of low power: 0 not, 1 low (draining and under a quarter), 2 nearly flat. Each step up warns once.</summary>
    public static int PowerWarning(float net, float charge) => charge < 0.05f ? 2 : charge < 0.25f && net < -0.5f ? 1 : 0;

    /// <summary>The warning kept from the last look: it steps up at once, and goes back to 0 only once the charge is well up again, so a wavering charge doesn't warn over and over.</summary>
    public static int PowerWarningAfter(int was, float net, float charge) => charge >= 0.3f ? 0 : System.Math.Max(was, PowerWarning(net, charge));

    /// <summary>How many of Total lines are drawn (at most Max).</summary>
    public static int TrackerShown(int total, int max = MaxTrackerLines) => total < 0 ? 0 : total > max ? max : total;

    /// <summary>The "+N more" line's count: what Total has over Max (0 when everything fits).</summary>
    public static int TrackerMore(int total, int max = MaxTrackerLines) => total > max ? total - max : 0;

    /// <summary>"371 m", or "1.2 km" from a kilometre.</summary>
    public static string Distance(double metres)
    {
        if (metres < 0.0) metres = 0.0;
        return metres >= 1000.0 ? (metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km" : metres.ToString("0", CultureInfo.InvariantCulture) + " m";
    }

    /// <summary>The widths (0 to 1) of the stacked hold bar's segments for amounts against a capacity; they never add up to more than 1.</summary>
    public static void HoldWidths(float[] amounts, int count, float capacity, float[] into)
    {
        float left = 1f;
        for (int i = 0; i < into.Length; i++)
        {
            float w = i < count && capacity > 0f && amounts[i] > 0f ? amounts[i] / capacity : 0f;
            if (w > left) w = left;
            into[i] = w;
            left -= w;
        }
    }

    /// <summary>The most segments the power bar draws; a ship with more batteries shows this many (each segment then stands for several batteries).</summary>
    public const int MaxBatterySegments = 12;

    /// <summary>How many segments the power bar has for this many batteries: one for none or one, else the count, at most Max.</summary>
    public static int BatterySegments(int batteries, int max = MaxBatterySegments) => batteries < 1 ? 1 : batteries > max ? max : batteries;

    /// <summary>How full segment Index (0 first) is, 0 to 1, when the whole bar holds this fraction (0 to 1) of its charge: segments fill in order.</summary>
    public static float SegmentFill(float fraction, int segments, int index)
    {
        if (segments < 1 || float.IsNaN(fraction)) return 0f;
        float f = fraction < 0f ? 0f : fraction > 1f ? 1f : fraction;
        float v = f * segments - index;
        return v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
