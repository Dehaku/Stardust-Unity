using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The laser cuts a body holds part-way (LaserCut), kept on the body so they outlive the ship pulling away, running out of power or
/// overheating, and saved with it when the asteroid streamer unloads it (BodyRecord.Cuts). Every position in a cut is in the body's own space
/// (CLAUDE.md, Floating origin), so a shift, a spin or a drift changes nothing.
///
/// It also finishes cuts: once a cut has burned through its whole cross-section it splits the body along the plane with
/// AsteroidSplitter.Split, whether or not the ship is still aiming (the split is retried each physics step until the body is ready for it).
/// A copy of this component goes to the new half by Split's own script copying, so the finished cut is taken off the list first, and the
/// other cuts stay on both halves (a cut that no longer finds rock on a half drops itself when its section is next measured).
///
/// The cross-section of each cut (LaserSection) is measured from the voxels when it is first needed and again when it gets old, kept here
/// and not saved.
/// </summary>
[DisallowMultipleComponent]
public class LaserCutMemory : MonoBehaviour
{
    [SerializeField] List<LaserCut> cuts = new List<LaserCut>();

    /// <summary>A section kept for a cut, with the plane it was measured on and when.</summary>
    sealed class Measured
    {
        public LaserSection Section;
        public float Time;
        public bool Complete;
        public Vector3 Point, Normal;
    }

    readonly Dictionary<LaserCut, Measured> measured = new Dictionary<LaserCut, Measured>();
    float nextSplitTry;
    int splitTries;
    static readonly List<LaserCutMemory> all = new List<LaserCutMemory>();
    static int budgetFrame, budgetUsed;

    /// <summary>The seconds a measured cross-section is trusted before it is measured again (the voxels may have been ground or cut since).</summary>
    public const float MeasureLife = 3f;
    /// <summary>A body can't be split after this many tries (every physics step), and the cut is dropped.</summary>
    const int GiveUpTries = 200;

    /// <summary>Every enabled body that holds cuts or has held them.</summary>
    public static IReadOnlyList<LaserCutMemory> All => all;

    /// <summary>A cut burned all the way through and the body was split: the old body (which keeps the side the plane's normal points away from), its new half, a point on the plane and the plane's normal in the world, and the cross-section's area. Raised once, at the split; the positions are for use right away.</summary>
    public static event Action<AsteroidBody, AsteroidBody, Vector3, Vector3, float> CutThrough;
    /// <summary>A finished cut couldn't be made and was dropped (the body no longer has rock on the plane, or couldn't be split); the string says why.</summary>
    public static event Action<AsteroidBody, string> CutDropped;

    public AsteroidBody Body { get; private set; }
    public IReadOnlyList<LaserCut> Cuts => cuts;
    /// <summary>The body holds at least one cut.</summary>
    public bool Any => cuts.Count > 0;

    /// <summary>The body's memory, or null when it has none (yet).</summary>
    public static LaserCutMemory Of(AsteroidBody body) => body != null && body.TryGetComponent(out LaserCutMemory memory) ? memory : null;

    /// <summary>The body's memory, made when it has none.</summary>
    public static LaserCutMemory For(AsteroidBody body) => Of(body) ?? body.gameObject.AddComponent<LaserCutMemory>();

    /// <summary>Copies of the cuts that have made progress, for saving with the body; null when there are none.</summary>
    public static LaserCut[] Snapshot(AsteroidBody body)
    {
        LaserCutMemory memory = Of(body);
        if (memory == null) return null;
        var list = new List<LaserCut>();
        foreach (LaserCut cut in memory.cuts) if (cut.done > 0.01f) list.Add(cut.Clone());
        return list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>Puts back cuts that were saved with the body.</summary>
    public void Restore(LaserCut[] saved)
    {
        if (saved == null) return;
        foreach (LaserCut cut in saved)
        {
            if (cut == null || cuts.Count >= LaserCutting.MaxCutsPerBody) continue;
            cuts.Add(cut.Clone());
        }
    }

    void Awake() => Body = GetComponent<AsteroidBody>();
    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        all.Clear();
        CutThrough = null;
        CutDropped = null;
        budgetFrame = -1;
    }

    /// <summary>Starts a cut on the plane through Point with Normal (body space). Makes room first when the body already holds the most it can.</summary>
    public LaserCut Begin(Vector3 point, Vector3 normal)
    {
        if (cuts.Count >= LaserCutting.MaxCutsPerBody)
        {
            int drop = LaserCutting.LeastDone(cuts);
            if (drop >= 0) Remove(cuts[drop]);
        }
        var cut = new LaserCut(new Vec3(point.x, point.y, point.z), new Vec3(normal.x, normal.y, normal.z));
        cuts.Add(cut);
        return cut;
    }

    /// <summary>Where the cut is in the list, or -1 when it isn't there (it finished, or was dropped).</summary>
    public int IndexOf(LaserCut cut) => cuts.IndexOf(cut);

    public void Remove(LaserCut cut)
    {
        cuts.Remove(cut);
        measured.Remove(cut);
    }

    /// <summary>
    /// The cut's cross-section: measured now when there is none or it is old (and a measurement is allowed this frame, or Force), otherwise the
    /// last one, which may be a little stale. Null when it has never been measured. A cut found to have no rock left on its plane is removed.
    /// </summary>
    public LaserSection SectionOf(LaserCut cut, int maxCells, bool force = false)
    {
        measured.TryGetValue(cut, out Measured m);
        bool stale = m == null || Time.time - m.Time > (m.Complete ? MeasureLife : 0.1f) || m.Point != ToVector(cut.Point) || m.Normal != ToVector(cut.Normal);
        if (stale && (force || BudgetLeft()))
        {
            if (m == null) measured[cut] = m = new Measured();
            m.Point = ToVector(cut.Point);
            m.Normal = ToVector(cut.Normal);
            m.Section = LaserSampler.Sample(Body, m.Point, m.Normal, maxCells, out m.Complete);
            m.Time = Time.time;
            float scale = LaserSampler.AreaScale(Body);
            cut.needed = m.Section.Area * scale;
            if (cut.done > cut.needed) cut.done = cut.needed;
            if (m.Complete && cut.needed < LaserCutting.MinArea && cut.done < LaserCutting.MinArea) { Remove(cut); return null; }
        }
        return m?.Section;
    }

    /// <summary>Whether the cut's last measurement read every chunk the plane crosses (false: part of the body couldn't be read that frame, so the area may be short).</summary>
    public bool IsComplete(LaserCut cut) => measured.TryGetValue(cut, out Measured m) && m.Complete;

    /// <summary>Gives the cut a section that was measured on the same plane (the ship's aim measured it before the cut began).</summary>
    public void Adopt(LaserCut cut, LaserSection section, bool complete)
    {
        measured[cut] = new Measured { Section = section, Time = Time.time, Complete = complete, Point = ToVector(cut.Point), Normal = ToVector(cut.Normal) };
        cut.needed = section.Area * LaserSampler.AreaScale(Body);
        if (cut.done > cut.needed) cut.done = cut.needed;
    }

    /// <summary>Measuring is a few thousand voxel reads: at most this many per frame, spread over the cuts that are shown.</summary>
    static bool BudgetLeft()
    {
        if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; budgetUsed = 0; }
        return budgetUsed++ < 2;
    }

    static Vector3 ToVector(Vec3 v) => new Vector3(v.X, v.Y, v.Z);

    void FixedUpdate()
    {
        if (Body == null) return;
        for (int i = cuts.Count - 1; i >= 0; i--)
            if (cuts[i].IsThrough && Time.time >= nextSplitTry) { TrySplit(cuts[i]); break; }
    }

    void TrySplit(LaserCut cut)
    {
        nextSplitTry = Time.time + 0.1f;
        Transform t = Body.transform;
        Vector3 point = t.TransformPoint(ToVector(cut.Point));
        Vector3 normal = t.TransformDirection(ToVector(cut.Normal)).normalized;
        if (!Body.Settled) return;
        if (++splitTries > GiveUpTries) { Drop(cut, "The cut couldn't split the body."); return; }

        // The finished cut comes off the list first: Split copies this component to the new half.
        cuts.Remove(cut);
        float area = cut.needed;
        AsteroidBody half = AsteroidSplitter.Split(Body, point, normal);
        if (half == null)
        {
            cuts.Add(cut); // not ready yet (a hull batch is running), or the plane misses the body: tried again, and dropped when it misses
            if (splitTries % 10 != 5) return;
            LaserSection section = SectionOf(cut, 160, force: true);
            if (section == null || section.Area * LaserSampler.AreaScale(Body) < LaserCutting.MinArea) Drop(cut, "The cut found nothing left to split.");
            return;
        }
        splitTries = 0;
        measured.Remove(cut);
        Body.NoteEdited();
        DigSmoke.Cut(Body, point, normal, area);
        CutThrough?.Invoke(Body, half, point, normal, area);
    }

    void Drop(LaserCut cut, string why)
    {
        Remove(cut);
        splitTries = 0;
        CutDropped?.Invoke(Body, why);
    }
}
