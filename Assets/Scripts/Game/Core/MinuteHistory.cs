using System;

/// <summary>
/// What a store held over the last minute, noted once a second, and from it what came in and what went out of each matter: the rises and the falls between
/// notes. The Cargo page and the planet vault use it. Nothing is made anew once it is full. Plain C#.
/// </summary>
public sealed class MinuteHistory
{
    const int Seconds = 60;
    readonly int width;
    readonly double[][] rows = new double[Seconds + 1][];
    int count, head;

    /// <summary>Width: how many things are noted (the matters).</summary>
    public MinuteHistory(int width) { this.width = width; }

    /// <summary>Forgets it all (another store is looked at).</summary>
    public void Clear() { count = head = 0; }

    /// <summary>The next note: fill all of it in. Call once a second.</summary>
    public double[] Next()
    {
        double[] row = rows[head] ??= new double[width];
        head = (head + 1) % rows.Length;
        count = Math.Min(count + 1, rows.Length);
        return row;
    }

    /// <summary>What came in and what went out over the last minute, of one thing or of all of them (-1). Less than a minute of notes is scaled up to one.</summary>
    public void LastMinute(int index, out double gained, out double used)
    {
        gained = used = 0.0;
        for (int k = 1; k < count; k++)
        {
            double[] a = rows[(head - count + k - 1 + rows.Length * 2) % rows.Length], b = rows[(head - count + k + rows.Length * 2) % rows.Length];
            for (int i = index < 0 ? 0 : index; i < (index < 0 ? width : index + 1); i++)
            {
                double d = b[i] - a[i];
                if (d > 0.0) gained += d; else used -= d;
            }
        }
        if (count > 2 && count - 1 < Seconds) { double f = Seconds / (double)(count - 1); gained *= f; used *= f; }
    }
}
