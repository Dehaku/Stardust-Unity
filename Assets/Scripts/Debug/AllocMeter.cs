using Unity.Profiling;

/// <summary>
/// Debug tool: how many bytes of managed garbage a stretch of code makes, read from the profiler's "GC Allocated In Frame" counter before and
/// after it (so the Editor's own garbage in between does not count). Wrap a section with Begin and End(slot, start, name); read Report.
/// Off until On is set.
/// </summary>
public static class AllocMeter
{
    public const int Slots = 24;
    public static bool On;
    static ProfilerRecorder recorder;
    public static readonly long[] Total = new long[Slots], Worst = new long[Slots];
    public static readonly int[] Calls = new int[Slots], Heavy = new int[Slots];
    public static readonly string[] Names = new string[Slots];

    public static long Begin()
    {
        if (!On) return 0;
        if (!recorder.Valid) recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        return recorder.CurrentValue;
    }

    public static void End(int slot, long start, string name)
    {
        if (!On) return;
        long d = recorder.CurrentValue - start;
        if (d < 0) d = 0;
        Names[slot] = name;
        Calls[slot]++;
        Total[slot] += d;
        if (d > Worst[slot]) Worst[slot] = d;
        if (d > 20000) Heavy[slot]++;
    }

    public static void Clear()
    {
        System.Array.Clear(Total, 0, Slots); System.Array.Clear(Worst, 0, Slots); System.Array.Clear(Calls, 0, Slots); System.Array.Clear(Heavy, 0, Slots);
    }

    public static string Report()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Slots; i++)
            if (Calls[i] > 0) sb.Append(Names[i]).Append(": calls ").Append(Calls[i]).Append(", total ").Append(Total[i] / 1024).Append(" KB, per call ").Append((Total[i] / Calls[i])).Append(" B, worst ").Append(Worst[i] / 1024).Append(" KB, over 20 KB: ").Append(Heavy[i]).Append('\n');
        return sb.ToString();
    }
}
