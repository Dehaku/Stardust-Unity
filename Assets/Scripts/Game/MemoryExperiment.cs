using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

/// <summary>
/// F5 while the F3 readout is up: a test of the garbage collector itself. In the web build nearly all garbage stays in use after
/// collections (the game's fields reach 20-40 MB of 2.5 GB), while the editor frees the same garbage fully. Each case below makes 32 MB of
/// one kind of garbage, drops it, lets a collection run, and reports which pieces stayed: by weak handles (are they really still alive, or
/// does the memory reading just not drop?), with each piece's address (where in the heap do the kept ones sit?) and the drop in memory in use.
/// The cases tell apart the possible causes:
///  - size: numbers in pieces of 1 KB, 16 KB, 256 KB and 4 MB, and an array grown by doubling (bigger pieces are bigger targets for stray
///    pointers when a pointer anywhere inside a piece keeps it);
///  - kind: arrays of plain numbers (the collector never looks inside these), arrays of structs with a reference, small objects on their own
///    and chained (one stray pointer keeps the whole chain);
///  - numbers in live data: the same garbage made while 32 MB of live structs full of numbers is kept, then the same structs holding zeros,
///    then live objects full of numbers (numbers that read as addresses near the garbage keep it, if the collector reads that data as
///    possible pointers);
///  - leftovers on thread stacks: the same garbage with the job threads' stacks overwritten with zeros before the collection;
///  - order: the first case runs again last;
///  - lasting or not: after all cases, 60 frames and another collection, then each case's pieces are counted again.
/// Numbers in memory can look like addresses: on the web every address is below 4 GB, and the top half of a double or float of everyday
/// size reads as an address near 1.0-1.1 GB (positive) or 3.0-3.1 GB (negative). The address lists say whether the kept pieces sit there.
/// About 500 MB is made in all. What the web keeps stays for the rest of the session, so run it on a freshly loaded page (it refuses when
/// the web heap is past 3 GB). Logs "[Stardust] Collector test ..." lines.
/// </summary>
public sealed class MemoryExperiment : MonoBehaviour
{
    const int CaseMB = 32;
    const int BandMB = 64;       // address lists group pieces in bands this wide
    const int MaxTracked = 4096; // weak handles per case; when there are more pieces, every n-th is followed

    sealed class Small { public double A, B; public float C; public Small Next; }
    struct Mixed { public double X, Y, Z, Mass; public ulong Seed; public object Ref; }

    sealed class Case
    {
        public string Name;
        public readonly GCHandle[] Handles = new GCHandle[MaxTracked];
        public readonly uint[] Address = new uint[MaxTracked]; // a number array: the collector never reads it as pointers
        public readonly int[] Bytes = new int[MaxTracked];
        public int Tracked, Pieces, Every = 1;
        public long MadeBytes, NotFreed, KeptBytes;
        public int Kept;
    }

    static bool running;
    object kept;  // the garbage of the case under test, dropped before the collection
    object decoy; // live data kept through a case's collection
    Case current;
    readonly List<Case> cases = new List<Case>();
    System.Random rng;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("Memory experiment");
        DontDestroyOnLoad(go);
        go.AddComponent<MemoryExperiment>();
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (running || keyboard == null || !DebugReadout.Visible || !keyboard.f5Key.wasPressedThisFrame) return;
        Begin();
    }

    /// <summary>Starts the test (also for scripts). False while one is running, or when the web heap has too little room left.</summary>
    public static bool Begin()
    {
        if (running) return false;
        var me = FindAnyObjectByType<MemoryExperiment>();
        if (me == null) return false;
        int heap = WebShell.HeapMB;
        if (heap > 3072)
        {
            Debug.LogWarning("[Stardust] Collector test: not run, the web heap is already " + heap +
                             " MB and the test needs about 500 MB of room under the 4 GB limit. Run it on a freshly loaded page.");
            return false;
        }
        me.StartCoroutine(me.Run());
        return true;
    }

    IEnumerator Run()
    {
        running = true;
        HitchLog.Tag("collector test");
        rng = new System.Random(12345);
        cases.Clear();
        int gcStart = GC.CollectionCount(0);
        int heapStart = WebShell.HeapMB;
        Debug.Log($"[Stardust] Collector test: started, {CaseMB} MB per case, 13 cases (the game stutters for a while). " +
                  $"In use {MB(Used())}, web heap {heapStart} MB.");
        yield return Collect();
        long start = Used();

        yield return RunCase("numbers in 256 KB pieces", 0, () => MakeNumbers(256 << 10));
        yield return RunCase("numbers in 1 KB pieces", 0, () => MakeNumbers(1 << 10));
        yield return RunCase("numbers in 16 KB pieces", 0, () => MakeNumbers(16 << 10));
        yield return RunCase("numbers in 4 MB pieces", 0, () => MakeNumbers(4 << 20));
        yield return RunCase("structs with a reference, 192 KB pieces", 0, MakeStructs);
        yield return RunCase("small objects, separate", 0, () => MakeObjects(false));
        yield return RunCase("small objects, chained", 0, () => MakeObjects(true));
        yield return RunCase("array grown by doubling to 16 MB", 0, MakeGrowing);
        yield return RunCase("numbers in 256 KB pieces, live structs full of numbers", 1, () => MakeNumbers(256 << 10));
        yield return RunCase("numbers in 256 KB pieces, live structs of zeros", 2, () => MakeNumbers(256 << 10));
        yield return RunCase("numbers in 256 KB pieces, live objects full of numbers", 3, () => MakeNumbers(256 << 10));
        yield return RunCase("numbers in 256 KB pieces, job stacks cleared", 4, () => MakeNumbers(256 << 10));
        yield return RunCase("numbers in 256 KB pieces, again", 0, () => MakeNumbers(256 << 10));

        // Lasting or not: does a later collection free what the first one kept?
        for (int i = 0; i < 60; i++) yield return null;
        yield return Collect();
        var later = new StringBuilder();
        for (int n = 0; n < cases.Count; n++)
        {
            Case c = cases[n];
            int alive = 0;
            for (int i = 0; i < c.Tracked; i++) if (c.Handles[i].Target != null) alive++;
            if (later.Length > 0) later.Append("; ");
            later.Append(n + 1).Append(": ").Append(alive).Append(" (was ").Append(c.Kept).Append(")");
        }
        Debug.Log("[Stardust] Collector test, after 60 frames and another collection, pieces still alive per case: " + later);

        foreach (Case c in cases)
            for (int i = 0; i < c.Tracked; i++) c.Handles[i].Free();
        Debug.Log($"[Stardust] Collector test: done. In use {MB(start)} before, {MB(Used())} after; web heap {heapStart} to " +
                  $"{WebShell.HeapMB} MB; {GC.CollectionCount(0) - gcStart} collections ran.");
        cases.Clear();
        running = false;
    }

    /// <param name="decoyKind">0 none, 1 live structs of numbers, 2 live structs of zeros, 3 live objects of numbers, 4 clear job stacks.</param>
    IEnumerator RunCase(string name, int decoyKind, Action make)
    {
        var c = new Case { Name = name };
        cases.Add(c);
        if (decoyKind >= 1 && decoyKind <= 3) MakeDecoy(decoyKind);
        yield return Collect();
        int gcBefore = GC.CollectionCount(0);
        long before = Used();
        current = c;
        try { make(); }
        catch (Exception e) { Debug.LogWarning("[Stardust] Collector test: " + name + " failed: " + e.Message); }
        current = null;
        c.MadeBytes = Used() - before;
        kept = null;
        yield return null; // nothing of it left on the stack
        if (decoyKind == 4) ClearJobStacks();
        yield return Collect();
        c.NotFreed = Used() - before;
        decoy = null;
        for (int i = 0; i < c.Tracked; i++)
            if (c.Handles[i].Target != null) { c.Kept++; c.KeptBytes += c.Bytes[i]; }
        Report(c, GC.CollectionCount(0) - gcBefore);
    }

    /// <summary>Counts a piece and follows every n-th: a weak handle (it doesn't keep the piece) and its address.</summary>
    void Track(object piece, int bytes)
    {
        Case c = current;
        int n = c.Pieces++;
        if (n % c.Every != 0 || c.Tracked >= MaxTracked) return;
        c.Handles[c.Tracked] = GCHandle.Alloc(piece, GCHandleType.Weak);
        c.Address[c.Tracked] = AddressOf(piece);
        c.Bytes[c.Tracked] = bytes * c.Every; // stands for the pieces between
        c.Tracked++;
    }

    /// <summary>The object's address in memory (this collector never moves objects). Unsigned: past 2 GB a signed one reads negative.</summary>
    static uint AddressOf(object o)
    {
        IntPtr p = UnsafeUtility.As<object, IntPtr>(ref o);
        return IntPtr.Size == 4 ? (uint)p.ToInt32() : (uint)(p.ToInt64() & 0xFFFFFFFF);
    }

    void MakeNumbers(int pieceBytes)
    {
        long total = (long)CaseMB << 20;
        current.Every = (int)Math.Max(1, total / pieceBytes / MaxTracked);
        int length = pieceBytes / 8;
        var list = new List<double[]>();
        for (long b = 0; b < total; b += pieceBytes)
        {
            var a = new double[length];
            for (int i = 0; i < a.Length; i++) a[i] = Typical(rng);
            list.Add(a);
            Track(a, pieceBytes);
        }
        kept = list;
    }

    void MakeStructs()
    {
        const int length = 4096; // 48 bytes each: 192 KB
        var target = new object();
        var list = new List<Mixed[]>();
        for (long b = 0; b < (long)CaseMB << 20; b += length * 48L)
        {
            var a = new Mixed[length];
            for (int i = 0; i < a.Length; i++) a[i] = NewMixed(target, true);
            list.Add(a);
            Track(a, length * 48);
        }
        kept = list;
    }

    void MakeObjects(bool chained)
    {
        long count = ((long)CaseMB << 20) / 48;
        current.Every = (int)Math.Max(1, count / MaxTracked);
        var list = new List<Small>((int)count);
        Small last = null;
        for (long n = 0; n < count; n++)
        {
            var s = new Small { A = Typical(rng), B = Typical(rng), C = (float)Typical(rng), Next = chained ? last : null };
            list.Add(s);
            last = s;
            Track(s, 48);
        }
        kept = list;
    }

    /// <summary>Like a List growing: each full array is copied into one twice its size and dropped.</summary>
    void MakeGrowing()
    {
        var target = new object();
        var array = new Mixed[64];
        int count = 0;
        const long finalBytes = 16L << 20;
        while (true)
        {
            if (count == array.Length)
            {
                if ((long)array.Length * 2 * 48 > finalBytes) break;
                var bigger = new Mixed[array.Length * 2];
                Array.Copy(array, bigger, count);
                Track(array, array.Length * 48);
                array = bigger;
            }
            array[count++] = NewMixed(target, true);
        }
        Track(array, array.Length * 48);
        kept = array;
    }

    void MakeDecoy(int kind)
    {
        var target = new object();
        long bytes = (long)CaseMB << 20;
        if (kind == 3)
        {
            var objects = new List<Small>((int)(bytes / 48));
            for (long b = 0; b < bytes; b += 48)
                objects.Add(new Small { A = Typical(rng), B = Typical(rng), C = (float)Typical(rng) });
            decoy = objects;
            return;
        }
        var arrays = new List<Mixed[]>();
        for (long b = 0; b < bytes; b += 4096 * 48L)
        {
            var a = new Mixed[4096];
            for (int i = 0; i < a.Length; i++) a[i] = NewMixed(target, kind == 1);
            arrays.Add(a);
        }
        decoy = arrays;
    }

    Mixed NewMixed(object target, bool numbers) => numbers
        ? new Mixed { X = Typical(rng), Y = Typical(rng), Z = Typical(rng), Mass = Typical(rng) * 1e6, Seed = (ulong)rng.Next() * 2654435761UL, Ref = target }
        : new Mixed { Ref = target };

    /// <summary>Numbers like the game's: metres, km, masses, both signs.</summary>
    static double Typical(System.Random rng) => (rng.NextDouble() - 0.3) * Math.Pow(10.0, rng.Next(0, 9));

    void Report(Case c, int collections)
    {
        var line = new StringBuilder();
        line.Append("[Stardust] Collector test case ").Append(cases.Count).Append(": ").Append(c.Name).Append(": made ")
            .Append(MB(c.MadeBytes)).Append(" in ").Append(c.Pieces).Append(" pieces; ").Append(c.Kept).Append(" of ")
            .Append(c.Tracked).Append(c.Every > 1 ? " followed" : "").Append(" pieces still alive (about ")
            .Append(MB(c.KeptBytes)).Append("); in use after the collection: ").Append(MB(Math.Max(0, c.NotFreed)))
            .Append(" more than before (").Append(collections).Append(" collections).");
        Bands(line, c, true);
        Bands(line, c, false);
        Debug.Log(line.ToString());
    }

    /// <summary>Appends where the alive (or freed) pieces sat: pieces per 64 MB address band, "1024:12" for 1024-1088 MB.</summary>
    static void Bands(StringBuilder line, Case c, bool alive)
    {
        var counts = new SortedDictionary<int, int>();
        for (int i = 0; i < c.Tracked; i++)
        {
            if ((c.Handles[i].Target != null) != alive) continue;
            int band = (int)(c.Address[i] >> 20) / BandMB * BandMB;
            counts.TryGetValue(band, out int n);
            counts[band] = n + 1;
        }
        line.Append(alive ? " Alive at MB: " : " Freed at MB: ");
        if (counts.Count == 0) { line.Append("none."); return; }
        bool first = true;
        foreach (var kv in counts)
        {
            if (!first) line.Append(' ');
            line.Append(kv.Key).Append(':').Append(kv.Value);
            first = false;
        }
        line.Append('.');
    }

    /// <summary>Overwrites with zeros the part of each job thread's stack the jobs reach (and the main thread's), so values left there
    /// from earlier work can't look like pointers.</summary>
    static void ClearJobStacks()
    {
        var sums = new NativeArray<int>(256, Allocator.TempJob);
        new ClearStackJob { Sums = sums }.Schedule(sums.Length, 1).Complete();
        sums.Dispose();
    }

    [BurstCompile]
    struct ClearStackJob : IJobParallelFor
    {
        public NativeArray<int> Sums;
        public void Execute(int index) => Sums[index] = Clear(32); // 32 x 4 KB of zeros
        static int Clear(int depth)
        {
            var zeros = new FixedList4096Bytes<int>();
            for (int i = 0; i < zeros.Capacity; i++) zeros.Add(0);
            int below = depth > 1 ? Clear(depth - 1) : 0;
            return zeros[depth % zeros.Length] + below; // read it, so the zeros are really written
        }
    }

    /// <summary>Asks for a full collection and waits until it has run (the web runs it at the end of the frame), then a frame more.</summary>
    static IEnumerator Collect()
    {
        int count = GC.CollectionCount(0);
        GC.Collect();
        for (int i = 0; i < 10 && GC.CollectionCount(0) == count; i++) yield return null;
        yield return null;
    }

    static long Used() => UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
    static string MB(long bytes) => (bytes >> 20) + " MB";
}
