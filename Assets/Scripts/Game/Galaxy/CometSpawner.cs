using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps the comets in flight (CometRules has the rules; BODIES/design: user-approved 2026-12-20).
///
/// A comet is instanced, never tracked for good: in flight it is only data (a GalacticPosition and a velocity in doubles, moved along a
/// straight line every frame), spawned 5 to 8 km from the ship on a path that passes it 1 to 2 km away at 3 to 10 m/s, and forgotten once it
/// has passed. Within LiveEnter of the ship it becomes a real voxel body (made like the streamer's asteroids from the same prefab, at most
/// MaxLive at a time), a free Rigidbody with no gravity that carries its velocity; past LiveExit untouched, it goes back to data.
///
/// Touching it makes it permanent: once a voxel is edited (mined, cut, ground, charged), a clamp holds it, the tether latches it, or a ship
/// runs into it, it is no longer a comet. It gets a StreamedBody that is not registered, which the asteroid streamer adopts next frame
/// (RegisterPieces) as a play-made body with its own id, saved and streamed like any other, keeping its velocity. Its tails fade out over
/// CometRules.TouchFadeSeconds.
///
/// Floating origin: nothing here keeps a Unity position. Data comets are galactic doubles; a live one's position is read back from its
/// Rigidbody each frame (so the shift, which moves every root object, changes nothing). Spawning is held in the menu, while the hyperdrive
/// or warp is running (the ship passes too fast; the streamer holds its loads then too) and while the game is paused.
///
/// Made at run time by the asteroid streamer (CometSpawner.Ensure), so no scene needs changing. CometView draws the coma and tails and
/// CometMarkers the HUD markers, both from CometSpawner.All.
/// </summary>
[DisallowMultipleComponent]
public sealed class CometSpawner : MonoBehaviour
{
    /// <summary>One comet in flight.</summary>
    public sealed class Comet
    {
        public ulong Seed;
        public CometPlan Plan;
        /// <summary>Where it is now: integrated in doubles while data, read back from its body while live.</summary>
        public GalacticPosition Position;
        public Double3 Velocity;
        /// <summary>Seconds since it was made.</summary>
        public double Age;
        /// <summary>Seconds since it was touched, or -1.</summary>
        public double TouchedAge = -1.0;
        public bool Touched => TouchedAge >= 0.0;
        /// <summary>Its real body, or null while it is only data.</summary>
        public AsteroidBody Body;
        public Rigidbody Rb;
        public CometBodyTouch Contact;
        /// <summary>The nearest star, looked up about once a second (the tails point away from it).</summary>
        public Star Star;
        public float StarStamp = float.NegativeInfinity;
        public bool IsLive => Body != null;
        public double Visibility => CometRules.Visibility(Age, TouchedAge);
        public double Radius => Plan.Radius;
    }

    static readonly List<Comet> all = new List<Comet>();
    /// <summary>Every comet in flight (data or live), for the view and the markers. Not to be changed by callers.</summary>
    public static IReadOnlyList<Comet> All => all;
    public static CometSpawner Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { all.Clear(); Active = null; }

    public static CometSpawner Ensure(GameObject host) => host.TryGetComponent(out CometSpawner own) ? own : host.AddComponent<CometSpawner>();

    /// <summary>Seconds between looks at where the ship is (the weight of the place).</summary>
    const float PlaceSeconds = 0.5f;
    /// <summary>Seconds between looks for a comet's nearest star.</summary>
    const float StarSeconds = 1f;
    /// <summary>Longest step the comets are moved in one frame (a hitch must not throw them).</summary>
    const float MaxStep = 0.25f;

    Rng rng;
    long seed;
    ulong counter;
    /// <summary>Counts down in "weight 1" seconds: it runs at the place's weight, so a quiet place is slower (an interval of BaseIntervalSeconds / weight on average).</summary>
    double nextSpawnIn = -1.0;
    double weight = 1.0;
    CometPlace place = CometPlace.Empty;
    float placeStamp = float.NegativeInfinity;
    StarLayout layout;
    Func<Long3, Star> starInCell;
    bool paused;
    int lastMakeFrame = -100;
    Transform holder, container;
    CometView view;

    void OnEnable()
    {
        Active = this;
        view = gameObject.TryGetComponent(out CometView own) ? own : gameObject.AddComponent<CometView>();
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        ClearAll();
    }

    void OnDestroy()
    {
        ClearAll();
        if (view != null) Destroy(view);
        if (holder != null) Destroy(holder.gameObject);
        if (container != null) Destroy(container.gameObject);
    }

    // ------------------------------------------------------------------ debug

    /// <summary>
    /// Debug: starts one comet now, startDistance metres from the focus (default 3 km, so it is a live body within a few minutes), on a path
    /// whose closest approach is 1 to 2 km at 3 to 10 m/s. Returns false when there is no world running yet.
    /// </summary>
    public static bool SpawnNow(double distance = 3000.0)
    {
        CometSpawner s = Active;
        return s != null && s.SpawnComet(distance, true);
    }

    /// <summary>Debug: one line: comets in flight, how many are real bodies, when the next one starts and the weight of where the ship is.</summary>
    public static string Report()
    {
        CometSpawner s = Active;
        if (s == null) return "comets: no spawner (world not running)";
        int live = 0;
        foreach (Comet c in all) if (c.IsLive) live++;
        double eta = s.weight > 0.0 ? Math.Max(0.0, s.nextSpawnIn) / s.weight : double.PositiveInfinity;
        string next = s.paused ? "held" : s.nextSpawnIn < 0.0 ? "-" : eta.ToString("0") + " s";
        return $"comets: {all.Count} in flight, {live} live, next in {next}, weight here {s.weight:0.00} ({s.place})";
    }

    // ------------------------------------------------------------------ the loop

    void Update()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || !streamer.Initialised || streamer.Seed == 0)
        {
            if (all.Count > 0) ClearAll();
            return;
        }
        if (streamer.Seed != seed)
        {
            ClearAll();
            seed = streamer.Seed;
            rng = new Rng(SeedHash.Hash(seed, DateTime.UtcNow.Ticks, 0x434F4D));
            nextSpawnIn = CometRules.FirstInterval(ref rng); // the first one comes soon after loading
            counter = 0;
        }
        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        GalacticPosition focusAt = WorldOrigin.ToGalactic(focus.TryGetComponent(out Rigidbody focusBody) ? focusBody.position : focus.position);

        Ship ship = Pilot.Ship;
        bool travelling = ship != null && ((ship.Hyper != null && ship.Hyper.Running) || (ship.Warp != null && ship.Warp.Active));
        paused = ship == null || travelling || Time.timeScale <= 0f;
        float dt = Mathf.Min(Time.deltaTime, MaxStep);

        StarLayout stars = Envelopes.Stars;
        if (stars != layout) { layout = stars; starInCell = stars != null ? stars.InCell : null; placeStamp = float.NegativeInfinity; }
        if (stars != null && Time.unscaledTime - placeStamp >= PlaceSeconds)
        {
            placeStamp = Time.unscaledTime;
            place = stars.HasSystems ? CometRules.PlaceAt(stars.Seed, focusAt) : CometRules.PlaceAt(focusAt, starInCell);
            weight = CometRules.WeightOf(place);
        }

        Advance(dt, focusAt, streamer);
        if (stars != null && !paused) CountDown(dt, focusAt);
    }

    void Advance(float dt, GalacticPosition focusAt, AsteroidStreamer streamer)
    {
        int live = 0;
        foreach (Comet c in all) if (c.IsLive) live++;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            Comet c = all[i];
            c.Age += dt;
            if (c.Touched) c.TouchedAge += dt;

            if (c.IsLive)
            {
                if (c.Body == null || c.Rb == null) { Drop(c, i); continue; } // destroyed by something else
                c.Position = WorldOrigin.ToGalactic(c.Body.transform.position);
                c.Velocity = WorldOrigin.ToDouble3(c.Rb.linearVelocity);
                if (!c.Touched && IsTouched(c)) Touch(c);
            }
            else if (!c.Touched) c.Position = c.Position + c.Velocity * dt;
            else { Drop(c, i); continue; }

            if (c.Touched)
            {
                // Handed over: the streamer owns the body now. Only its tails fade, then it is no comet.
                if (c.TouchedAge >= CometRules.TouchFadeSeconds || c.Body == null) { c.Body = null; Drop(c, i); }
                continue;
            }

            Double3 relative = c.Position - focusAt;
            if (CometRules.Forget(relative, c.Velocity)) { if (c.IsLive) live--; DestroyBody(c); Drop(c, i); continue; }
            if (Time.unscaledTime - c.StarStamp >= StarSeconds) LookForStar(c);

            bool want = CometRules.ShouldBeLive(relative.Length, c.IsLive);
            if (want && !c.IsLive)
            {
                if (live < CometRules.MaxLive && MakeBody(c, streamer)) live++;
            }
            else if (!want && c.IsLive)
            {
                DestroyBody(c);
                live--;
            }
        }
    }

    void LookForStar(Comet c)
    {
        c.StarStamp = Time.unscaledTime;
        c.Star = layout?.Nearest(c.Position);
    }

    void CountDown(float dt, GalacticPosition focusAt)
    {
        nextSpawnIn -= dt * weight;
        if (nextSpawnIn > 0.0) return;
        nextSpawnIn = CometRules.NextInterval(1.0, ref rng);
        int flying = 0;
        foreach (Comet c in all) if (!c.Touched) flying++;
        if (flying < CometRules.MaxInFlight) SpawnComet(0.0, false);
    }

    /// <summary>Starts one comet: from the ship, a path of its own. The debug spawn (force) makes room when there are too many.</summary>
    bool SpawnComet(double startDistance, bool force)
    {
        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null || AsteroidStreamer.Active == null || !AsteroidStreamer.Active.Initialised) return false;
        if (force)
            while (all.Count >= CometRules.MaxInFlight)
            {
                Comet oldest = all[0];
                DestroyBody(oldest);
                all.RemoveAt(0);
            }
        GalacticPosition focusAt = WorldOrigin.ToGalactic(focus.TryGetComponent(out Rigidbody focusBody) ? focusBody.position : focus.position);
        counter++;
        ulong comet = SeedHash.Hash(seed == 0 ? 1 : seed, DateTime.UtcNow.Ticks, (long)counter);
        CometPlan plan = CometRules.Plan(comet, startDistance);
        var c = new Comet { Seed = comet, Plan = plan, Position = focusAt + plan.Offset, Velocity = plan.Velocity };
        LookForStar(c);
        all.Add(c);
        return true;
    }

    // ------------------------------------------------------------------ bodies

    void EnsureRoots(AsteroidStreamer streamer)
    {
        if (container != null && holder != null) return;
        holder = NewRoot("Comet Prototypes", streamer.gameObject.scene);
        holder.gameObject.SetActive(false);
        container = NewRoot("Comets", streamer.gameObject.scene);
    }

    static Transform NewRoot(string name, UnityEngine.SceneManagement.Scene scene)
    {
        var go = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
        return go.transform;
    }

    /// <summary>Makes the comet's voxel body (the same way the streamer makes an asteroid: from the spec, through the prefab). One a frame.</summary>
    bool MakeBody(Comet c, AsteroidStreamer streamer)
    {
        if (AsteroidStreamer.LoadsHeld || Time.frameCount == lastMakeFrame) return false;
        GameObject prefab = streamer.BodyPrefab;
        if (prefab == null || AsteroidPoly.Active == null) return false;
        EnsureRoots(streamer);

        BodySpec spec = c.Plan.Spec;
        GameObject go = Instantiate(prefab, holder);
        go.name = "Comet " + c.Seed.ToString("x");
        var shape = go.GetComponent<BodyShape>();
        var palette = go.GetComponent<AsteroidPalette>();
        var body = go.GetComponent<AsteroidBody>();
        if (shape == null || palette == null || body == null)
        {
            Debug.LogError("[Stardust] The streamed asteroid prefab needs an AsteroidBody, an AsteroidPalette and a BodyShape (comets use it too).");
            Destroy(go);
            return false;
        }
        shape.Configure(spec.radiusFraction, spec.lumpiness, spec.lumpFrequency, spec.detailLayers, spec.spacing);
        var matter = new Matter[spec.palette.Length];
        for (int i = 0; i < matter.Length; i++) matter[i] = (Matter)spec.palette[i];
        palette.Set(matter);
        palette.SetRichness(spec.richness);
        body.QuietStandIn = true;
        foreach (Fraktalia.VoxelGen.World.WorldGenerator world in go.GetComponentsInChildren<Fraktalia.VoxelGen.World.WorldGenerator>(true)) world.WorldSeed = spec.worldSeed;
        body.RefreshChunks();
        body.Chunks[0].RootSize = spec.bodySize;
        AsteroidPoly.Active.Prepare(body);

        Quat4 q = c.Plan.Rotation;
        go.transform.SetPositionAndRotation(WorldOrigin.ToUnity(c.Position), new Quaternion(q.X, q.Y, q.Z, q.W));
        body.SetStartMotion(WorldOrigin.ToVector3(c.Velocity), WorldOrigin.ToVector3(c.Plan.SpinDegrees));
        Rigidbody rb = go.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.useGravity = false;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
        }
        c.Contact = go.AddComponent<CometBodyTouch>();
        go.transform.SetParent(container, true); // wakes it up
        c.Body = body;
        c.Rb = rb;
        lastMakeFrame = Time.frameCount;
        return true;
    }

    /// <summary>Removes a comet's body that was never touched (it is only unloaded: nothing of it is kept).</summary>
    static void DestroyBody(Comet c)
    {
        if (c.Body != null) c.Body.Unload();
        c.Body = null;
        c.Rb = null;
        c.Contact = null;
    }

    /// <summary>Takes a comet out of the list (its body, if any, is left as it is).</summary>
    static void Drop(Comet c, int index)
    {
        all.RemoveAt(index);
    }

    /// <summary>
    /// Takes a comet nobody has touched out of the world for good (the engine site's tractor array has it now): false when it has been touched, or is no
    /// longer in flight. Not to be called from inside this class's own loop.
    /// </summary>
    public static bool Take(Comet c)
    {
        if (c == null || c.Touched || (c.IsLive && IsTouched(c)) || !all.Contains(c)) return false;
        DestroyBody(c);
        all.Remove(c);
        return true;
    }

    void ClearAll()
    {
        foreach (Comet c in all) if (!c.Touched) DestroyBody(c);
        all.Clear();
    }

    // ------------------------------------------------------------------ touching

    /// <summary>Whether anything has touched the body: an edit of its voxels, a clamp holding it, the tether latched on it, or a ship hitting it.</summary>
    static bool IsTouched(Comet c)
    {
        AsteroidBody body = c.Body;
        if (body.Edited || body.EditCount > 0) return true;
        if (c.Contact != null && c.Contact.Hit) return true;
        if (TractorGrip.Holds(body)) return true;
        IReadOnlyList<Ship> ships = Ship.All;
        for (int i = 0; i < ships.Count; i++)
        {
            Ship ship = ships[i];
            if (ship == null) continue;
            if (ship.Clamps != null && ship.Clamps.Holds(body)) return true;
            if (ship.Tether != null && ship.Tether.LatchedBody == body) return true;
        }
        return false;
    }

    /// <summary>The comet becomes an ordinary body: the streamer adopts it (an unregistered StreamedBody), keeping its velocity.</summary>
    static void Touch(Comet c)
    {
        c.TouchedAge = 0.0;
        AsteroidBody body = c.Body;
        if (body == null) return;
        if (!body.TryGetComponent(out StreamedBody streamed))
        {
            streamed = body.gameObject.AddComponent<StreamedBody>();
            GalacticPosition at = WorldOrigin.ToGalactic(body.transform.position);
            streamed.Set(new BodyId(at.Sector, -1), c.Plan.Spec, at, false);
            streamed.Registered = false; // RegisterPieces gives it its own id next frame
        }
        if (c.Contact != null) { Destroy(c.Contact); c.Contact = null; }
    }
}

/// <summary>Put on a comet's body: notes when a ship runs into it.</summary>
public sealed class CometBodyTouch : MonoBehaviour
{
    public bool Hit { get; private set; }

    void OnCollisionEnter(Collision collision)
    {
        Collider other = collision.collider;
        if (other != null && other.GetComponentInParent<Ship>() != null) Hit = true;
    }
}
