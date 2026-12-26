using System.Collections.Generic;
using Fraktalia.VoxelGen;
using UnityEngine;

/// <summary>
/// Looks after the things placed by hand in the scene (the home asteroid cluster, the moon and the planet next to it, the stations) while the
/// ship is far from them. The floating origin moves them with every shift, so after a long trip they sit tens or hundreds of kilometres from
/// Unity's origin, where a float position is metres off and physics must not run (CLAUDE.md, rules 1 and 7). So:
///  - A hand-placed body (any AsteroidBody the streamer did not make) that is further than ParkGap from the focus is parked: its galactic
///    position is kept, it stops simulating (the Rigidbody asleep and out of collisions, the body's and its chunks' updates off, its pieces'
///    renderers off) and it is moved to a fixed place near Unity's origin, so nothing physical or drawn sits at a far float coordinate. It
///    is brought back at its exact galactic position, with its velocity, when the focus comes within UnparkGap. A big one (a moon, a planet)
///    is still drawn from its galactic position as a stand-in by the streamer (AsteroidStreamer.Bodies.cs), so it can be seen and steered
///    by. It is only parked once it is settled (every chunk generated, nothing waiting to be applied), and the Voxelica generators are
///    only switched off, never deactivated (deactivating a hull throws its pieces away: rebuilding a planet's took 700 ms), so no edit
///    is lost and nothing has to be rebuilt when it comes back.
///  - A station stays active (the HUD markers and the dock check use it), but its position is set from its galactic position after every
///    origin shift, instead of letting it be carried by float additions that lose a metre or more each time at 100 km.
/// The streamer puts this on its own object, so no scene needs changing (it adds one when it starts).
/// </summary>
[DisallowMultipleComponent]
public sealed class HomeParking : MonoBehaviour
{
    /// <summary>A body whose surface is further than this from the focus is parked.</summary>
    public const double ParkGap = 3500.0;
    /// <summary>A parked body is brought back when its surface is closer than this (the streamer makes its own bodies at 2 km).</summary>
    public const double UnparkGap = 2500.0;
    /// <summary>Seconds between looks.</summary>
    const float Interval = 0.25f;
    /// <summary>A parked body at least this big (radius, metres) is drawn from far away.</summary>
    public const float StandInMinRadius = 20f;
    /// <summary>A body's or station's galactic position is read from where it stands only while it is within this of Unity's origin (where a float is exact enough).</summary>
    const float AnchorRange = 8000f;
    /// <summary>Where a parked body waits in Unity: well clear of the ship (the origin follows it), inside the range a float is exact in.</summary>
    static readonly Vector3 ParkSpot = new Vector3(0f, -20000f, 0f);

    /// <summary>A parked body: where it is for good (galactic) and what it is, for the far draw.</summary>
    public sealed class ParkedBody
    {
        public AsteroidBody Body;
        public Rigidbody Rigid;
        public GalacticPosition At;
        public Quaternion Rotation;
        public Vector3 Velocity, Spin;
        public float Radius;
        public bool Planet;
        public bool Parked;
        public bool Collided;
        /// <summary>Where the body was the last time it was seen near Unity's origin (so its float position was exact), as a galactic position.</summary>
        public GalacticPosition Anchor;
        public bool HaveAnchor;
        public VoxelGenerator[] Chunks;
        public Renderer[] Shown;
    }

    sealed class StationAnchor { public GalacticPosition At; public bool Known; }

    public static HomeParking Active { get; private set; }

    /// <summary>The parked bodies big enough to draw from far away (see StandInMinRadius).</summary>
    public IReadOnlyList<ParkedBody> StandIns => standIns;
    public int ParkedCount => parked.Count;
    /// <summary>The parked bodies (the hyperdrive's mass lock keeps clear of them: AsteroidStreamer.LockZones).</summary>
    public IReadOnlyList<ParkedBody> Parked => parked;
    public int Tracked => entries.Count;
    /// <summary>Times a body was parked / brought back (for the readout and tests).</summary>
    public int ParkedTotal, UnparkedTotal;
    public float LastTickMs { get; private set; }

    readonly Dictionary<AsteroidBody, ParkedBody> entries = new Dictionary<AsteroidBody, ParkedBody>();
    readonly Dictionary<Station, StationAnchor> stations = new Dictionary<Station, StationAnchor>();
    readonly List<ParkedBody> standIns = new List<ParkedBody>();
    readonly List<AsteroidBody> scratch = new List<AsteroidBody>();
    readonly List<ParkedBody> parked = new List<ParkedBody>();
    readonly List<AsteroidBody> gone = new List<AsteroidBody>();
    readonly List<Renderer> shownScratch = new List<Renderer>();
    float nextLook;

    static readonly Unity.Profiling.ProfilerMarker Marker = new Unity.Profiling.ProfilerMarker("Stardust.HomeParking");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => Active = null;

    /// <summary>Puts a HomeParking on the object if it has none.</summary>
    public static HomeParking Ensure(GameObject host) => host.TryGetComponent(out HomeParking own) ? own : host.AddComponent<HomeParking>();

    void OnEnable()
    {
        Active = this;
        WorldOrigin.Shifted += OnShifted;
    }

    void OnDisable()
    {
        WorldOrigin.Shifted -= OnShifted;
        if (Active == this) Active = null;
        // Never leave a body deactivated with nobody to bring it back (unless the scene is going away anyway).
        if (Application.isPlaying && gameObject.scene.isLoaded)
            foreach (ParkedBody p in parked) if (p.Body != null) Bring(p);
        parked.Clear();
        standIns.Clear();
    }

    void Update()
    {
        if (Time.unscaledTime < nextLook) return;
        nextLook = Time.unscaledTime + Interval;
        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        using var marker = Marker.Auto();
        float started = Time.realtimeSinceStartup;
        GalacticPosition focusAt = WorldOrigin.ToGalactic(focus.TryGetComponent(out Rigidbody fb) ? fb.position : focus.position);
        LookAtBodies(focusAt);
        LookAtStations();
        LastTickMs = (Time.realtimeSinceStartup - started) * 1000f;
    }

    // ------------------------------------------------------------------ bodies

    void LookAtBodies(GalacticPosition focusAt)
    {
        // Bodies that are active and ours: park the far ones (the position they are parked at is read then, while it is still near).
        scratch.Clear();
        foreach (AsteroidBody body in AsteroidBody.All) scratch.Add(body);
        foreach (AsteroidBody body in scratch)
        {
            if (body == null || body.TryGetComponent(out StreamedBody _)) continue;
            if (!entries.TryGetValue(body, out ParkedBody entry))
            {
                entry = new ParkedBody { Body = body, Rigid = body.GetComponent<Rigidbody>() };
                entries[body] = entry;
            }
            Vector3 position = entry.Rigid != null ? entry.Rigid.position : body.transform.position;
            GalacticPosition here = WorldOrigin.ToGalactic(position);
            // Where it is for good: from its float position while that is exact, from the last time it was (the origin can jump a long way
            // between two looks, and what a float then says is metres off).
            if (position.sqrMagnitude < AnchorRange * AnchorRange) { entry.Anchor = here; entry.HaveAnchor = true; }
            else if (entry.HaveAnchor) here = entry.Anchor;
            entry.Radius = (float)BodyResolution.RadiusOfMass(body.VisibleMass);
            double gap = (here - focusAt).Length - entry.Radius;
            if (gap > ParkGap && CanPark(body)) Park(entry, here);
        }

        // Parked bodies: bring back the ones the focus has come near (not while the drive holds loads), forget the ones that are gone.
        for (int i = parked.Count - 1; i >= 0; i--)
        {
            ParkedBody p = parked[i];
            if (p.Body == null) { parked.RemoveAt(i); standIns.Remove(p); continue; }
            if (AsteroidStreamer.LoadsHeld) continue;
            double gap = (p.At - focusAt).Length - p.Radius;
            if (gap < UnparkGap) { parked.RemoveAt(i); Bring(p); }
        }

        gone.Clear();
        foreach (KeyValuePair<AsteroidBody, ParkedBody> pair in entries) if (pair.Key == null) gone.Add(pair.Key);
        foreach (AsteroidBody key in gone) entries.Remove(key);
    }

    static bool CanPark(AsteroidBody body)
    {
        if (!body.isActiveAndEnabled || body.VisibleMass <= 0f) return false;
        if (!body.Settled || body.Recounting) return false;
        if (BodyStandIn.IsHiding(body.transform)) return false;
        return true;
    }

    void Park(ParkedBody p, GalacticPosition at)
    {
        p.At = at;
        p.Parked = true;
        p.Planet = p.Body.VisibleMass >= BigBodyLayout.PlanetMinMass;
        Rigidbody rb = p.Rigid;
        p.Rotation = (rb != null ? rb.rotation : p.Body.transform.rotation).normalized;

        // The renderers that were showing go off (and come back as they were); the chunks and the body stop updating.
        shownScratch.Clear();
        foreach (Renderer r in p.Body.GetComponentsInChildren<Renderer>(false)) if (r.enabled) { r.enabled = false; shownScratch.Add(r); }
        p.Shown = shownScratch.ToArray();
        shownScratch.Clear();
        var chunks = new List<VoxelGenerator>(p.Body.Chunks);
        foreach (VoxelGenerator g in chunks) if (g != null) g.enabled = false;
        p.Chunks = chunks.ToArray();
        p.Body.enabled = false;

        if (rb != null)
        {
            p.Collided = rb.detectCollisions;
            if (!rb.isKinematic) { p.Velocity = rb.linearVelocity; p.Spin = rb.angularVelocity; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            rb.detectCollisions = false;
            if (!rb.isKinematic) rb.Sleep();
        }
        PutAway(p);
        parked.Add(p);
        if (p.Radius >= StandInMinRadius) standIns.Add(p);
        ParkedTotal++;
        PerfTrace.Note($"park {p.Body.name} r {p.Radius:0}");
    }

    /// <summary>Puts a parked body back at its galactic position, as it was.</summary>
    void Bring(ParkedBody p)
    {
        p.Parked = false;
        standIns.Remove(p);
        if (p.Body == null) return;
        Transform t = p.Body.transform;
        Vector3 position = WorldOrigin.ToUnity(p.At);
        t.SetPositionAndRotation(position, p.Rotation);
        Rigidbody rb = p.Rigid;
        if (rb != null)
        {
            rb.position = position;
            rb.rotation = p.Rotation;
            rb.detectCollisions = p.Collided;
        }
        Physics.SyncTransforms();
        foreach (VoxelGenerator g in p.Chunks) if (g != null) g.enabled = true;
        p.Body.enabled = true;
        foreach (Renderer r in p.Shown) if (r != null) r.enabled = true;
        if (rb != null && !rb.isKinematic) { rb.linearVelocity = p.Velocity; rb.angularVelocity = p.Spin; }
        p.Chunks = null;
        p.Shown = null;
        UnparkedTotal++;
        PerfTrace.Note($"unpark {p.Body.name}");
    }

    // ------------------------------------------------------------------ stations, and the shift

    void LookAtStations()
    {
        foreach (Station station in Station.All)
        {
            if (station == null) continue;
            if (!stations.TryGetValue(station, out StationAnchor anchor)) stations[station] = anchor = new StationAnchor();
            Vector3 p = station.transform.position;
            if (p.sqrMagnitude < AnchorRange * AnchorRange) { anchor.At = WorldOrigin.ToGalactic(p); anchor.Known = true; }
        }
    }

    /// <summary>Moves a parked body to its waiting place (the origin shift carries it off again, so this runs after every shift).</summary>
    void PutAway(ParkedBody p)
    {
        if (p.Body == null) return;
        p.Body.transform.position = ParkSpot;
        if (p.Rigid != null) p.Rigid.position = ParkSpot;
    }

    /// <summary>
    /// The origin moved. A station is put at its galactic position again (a float carried through many shifts drifts by up to a few metres
    /// each at 100 km, tens at 1,000 km, and a station that was far when it was last rounded would come back off by that much), and the
    /// parked bodies go back to their waiting place.
    /// </summary>
    void OnShifted(Vector3 delta)
    {
        foreach (KeyValuePair<Station, StationAnchor> pair in stations)
        {
            Station station = pair.Key;
            if (station == null || !pair.Value.Known) continue;
            Vector3 exact = WorldOrigin.ToUnity(pair.Value.At);
            station.transform.position = exact;
            if (station.TryGetComponent(out Rigidbody rb)) rb.position = exact;
        }
        foreach (ParkedBody p in parked) PutAway(p);
    }

    /// <summary>The readout, for scripted checks.</summary>
    public string Report()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Far parking: ").Append(parked.Count).Append(" parked of ").Append(entries.Count).Append(" hand-placed bodies (").Append(ParkedTotal).Append(" parked, ").Append(UnparkedTotal).Append(" brought back in all), ").Append(standIns.Count).Append(" drawn far, look ").Append(LastTickMs.ToString("0.00")).Append(" ms");
        foreach (ParkedBody p in parked) if (p.Body != null) sb.Append("\n  ").Append(p.Body.name).Append(" at ").Append(p.At).Append(" r ").Append(p.Radius.ToString("0"));
        return sb.ToString();
    }
}
