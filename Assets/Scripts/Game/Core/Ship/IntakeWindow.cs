using System;

/// <summary>
/// A rolling record of what was gathered over the last minute, by matter: 60 one-second buckets in a ring, so recording is a few array writes and
/// nothing is allocated after the constructor. Time is whatever clock the caller keeps (seconds). Runtime only, never saved. Plain C#, tested in
/// EditMode; ShipScoops fills it and shows it on the Scoop's panel.
/// </summary>
public sealed class IntakeWindow
{
    /// <summary>How many seconds the window covers.</summary>
    public const int Seconds = 60;

    readonly int kinds;
    readonly float[] amounts;
    readonly long[] stamp = new long[Seconds];
    double first = double.NaN;

    public IntakeWindow(int matterCount)
    {
        kinds = matterCount;
        amounts = new float[Seconds * matterCount];
        for (int i = 0; i < Seconds; i++) stamp[i] = long.MinValue;
    }

    /// <summary>Records that this much of a matter went into the hold at this time.</summary>
    public void Add(int matter, float amount, double now)
    {
        if (matter < 0 || matter >= kinds || amount <= 0f) return;
        if (double.IsNaN(first)) first = now;
        long sec = (long)Math.Floor(now);
        int b = (int)(((sec % Seconds) + Seconds) % Seconds);
        if (stamp[b] != sec)
        {
            Array.Clear(amounts, b * kinds, kinds);
            stamp[b] = sec;
        }
        amounts[b * kinds + matter] += amount;
    }

    /// <summary>How much of a matter was gathered in the last minute (the current second included).</summary>
    public float Total(int matter, double now)
    {
        if (matter < 0 || matter >= kinds) return 0f;
        long sec = (long)Math.Floor(now);
        float sum = 0f;
        for (int b = 0; b < Seconds; b++)
        {
            long s = stamp[b];
            if (s > sec - Seconds && s <= sec) sum += amounts[b * kinds + matter];
        }
        return sum;
    }

    /// <summary>The average a second over the window: the minute's total over 60 s, or over the time since the first intake while that is shorter (at least 1 s).</summary>
    public float PerSecond(int matter, double now)
    {
        double span = double.IsNaN(first) ? Seconds : Math.Min(Seconds, Math.Max(1.0, now - first));
        return (float)(Total(matter, now) / span);
    }

    /// <summary>True if anything was gathered in the last minute.</summary>
    public bool Any(double now)
    {
        for (int m = 0; m < kinds; m++) if (Total(m, now) > 0f) return true;
        return false;
    }

    /// <summary>A number that changes when the set of matters gathered in the last minute changes (bit per matter, folded), for rebuilding a list.</summary>
    public int Signature(double now)
    {
        int h = 17;
        for (int m = 0; m < kinds; m++) if (Total(m, now) > 0f) h = h * 31 + m + 1;
        return h;
    }

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        Array.Clear(amounts, 0, amounts.Length);
        for (int i = 0; i < Seconds; i++) stamp[i] = long.MinValue;
        first = double.NaN;
    }
}
