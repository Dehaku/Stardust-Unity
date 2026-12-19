using System;
using System.Collections.Generic;

/// <summary>
/// The hold drawer's grid of squares: each square is a fixed Mass (10, or more for a big hold so there are never more than MaxCells of them), filled in
/// order by matter, the one held most first, then whatever else takes room (parts), then empty squares. Plain logic, no scene.
/// </summary>
public static class HoldGrid
{
    /// <summary>A square nothing fills.</summary>
    public const int Empty = -1;
    /// <summary>A square of Mass that is not matter (parts in the hold).</summary>
    public const int Other = -2;
    public const int MaxCells = 100;
    public const float MinUnit = 10f;

    static readonly float[] Steps = { 1f, 2f, 2.5f, 5f };

    /// <summary>Mass of one square: the smallest of 10, 20, 25, 50, 100, 200, ... that gives a hold of this Capacity at most MaxCells squares.</summary>
    public static float UnitFor(float capacity)
    {
        if (!(capacity > 0f)) return MinUnit;
        for (float scale = MinUnit; scale < 1e12f; scale *= 10f)
            foreach (float step in Steps)
            {
                float unit = scale * step;
                if (Math.Ceiling(capacity / unit - 1e-4) <= MaxCells) return unit;
            }
        return capacity / MaxCells;
    }

    /// <summary>How many squares a hold of this Capacity has (0 for none).</summary>
    public static int CellCount(float capacity, float unit)
    {
        if (!(capacity > 0f) || !(unit > 0f)) return 0;
        return Math.Min(MaxCells, Math.Max(1, (int)Math.Ceiling(capacity / unit - 1e-4)));
    }

    /// <summary>
    /// Fills Cells (one entry per square, Matter index, Other or Empty) from the amounts held per matter (the first Count entries) and the Mass of
    /// other things; the largest amount first, ties in Matter order. Squares are given by running totals, so the filled ones always add up to the
    /// total held (rounded to a square).
    /// </summary>
    public static void Layout(IList<float> amounts, int count, float other, float unit, int[] cells)
    {
        for (int i = 0; i < cells.Length; i++) cells[i] = Empty;
        if (!(unit > 0f)) return;
        var order = new List<int>(count);
        for (int i = 0; i < count && i < amounts.Count; i++) if (amounts[i] > 0f) order.Add(i);
        order.Sort((a, b) => { int c = amounts[b].CompareTo(amounts[a]); return c != 0 ? c : a.CompareTo(b); });
        float running = 0f;
        int cursor = 0;
        foreach (int m in order)
        {
            running += amounts[m];
            cursor = Fill(cells, cursor, running, unit, m);
        }
        if (other > 0f) Fill(cells, cursor, running + other, unit, Other);
    }

    static int Fill(int[] cells, int cursor, float running, float unit, int what)
    {
        int end = Math.Min(cells.Length, (int)Math.Round(running / unit, MidpointRounding.AwayFromZero));
        for (int i = cursor; i < end; i++) cells[i] = what;
        return Math.Max(cursor, end);
    }
}
