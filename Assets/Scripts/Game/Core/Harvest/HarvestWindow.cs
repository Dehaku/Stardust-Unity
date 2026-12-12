using System.Collections.Generic;

/// <summary>
/// What a ship harvested lately (drill, grinder, collected chips), for the HUD's harvest strip: every amount is kept for Seconds and then drops out,
/// so the strip shows what came in over the last few seconds and goes away that long after the harvest stops. Times are the caller's clock (seconds).
/// </summary>
public sealed class HarvestWindow
{
    /// <summary>How long an amount counts, in seconds.</summary>
    public const float Seconds = 3f;

    readonly List<(float time, Matter matter, float amount)> entries = new List<(float, Matter, float)>();

    /// <summary>When the last amount came in (negative infinity before any).</summary>
    public float LastAt { get; private set; } = float.NegativeInfinity;

    /// <summary>Amounts in the window now.</summary>
    public int Count => entries.Count;

    /// <summary>Adds an amount harvested at Time. Nothing (or less) is ignored.</summary>
    public void Add(float time, Matter matter, float amount)
    {
        if (!(amount > 0f)) return;
        entries.Add((time, matter, amount));
        if (time > LastAt) LastAt = time;
    }

    /// <summary>Drops the amounts older than Seconds at Now.</summary>
    public void Prune(float now)
    {
        int keep = 0;
        for (int i = 0; i < entries.Count; i++) if (now - entries[i].time < Seconds) entries[keep++] = entries[i];
        entries.RemoveRange(keep, entries.Count - keep);
    }

    /// <summary>Adds this window's amounts at Now (after Prune) to Totals, per kind of matter.</summary>
    public void AddTotals(float now, Dictionary<Matter, float> totals)
    {
        Prune(now);
        foreach (var e in entries)
        {
            totals.TryGetValue(e.matter, out float sum);
            totals[e.matter] = sum + e.amount;
        }
    }

    /// <summary>Totals sorted for showing: the biggest first, the same kind order on a tie.</summary>
    public static void Sorted(Dictionary<Matter, float> totals, List<KeyValuePair<Matter, float>> into)
    {
        into.Clear();
        into.AddRange(totals);
        into.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
    }

    /// <summary>How visible the strip is, 0 to 1: full while amounts are coming in, fading out over the last Fade seconds before the last one drops out.</summary>
    public static float Visibility(float now, float lastAt, float fade = 0.5f)
    {
        float left = Seconds - (now - lastAt);
        if (left <= 0f) return 0f;
        return left >= fade ? 1f : left / fade;
    }
}
