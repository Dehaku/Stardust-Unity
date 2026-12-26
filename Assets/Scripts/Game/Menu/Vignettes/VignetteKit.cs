using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a vignette makes things with, and cleans up with: real ships (the Ship prefab, bound to a record of their own and no fleet) and real
/// voxel bodies (the StreamedAsteroid prefab, made the way the asteroid streamer makes them, but with no streamer, no saves and no galaxy behind
/// them). One kit serves one vignette: Destroy All removes everything it made. Nothing here reads or writes a save file or a setting.
/// </summary>
public sealed class VignetteKit
{
    static int nextShipId = 90001;
    /// <summary>The roots of the scenes that exist now (the one playing and the one waiting).</summary>
    static readonly HashSet<Transform> roots = new HashSet<Transform>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => roots.Clear();

    readonly GameObject shipPrefab, asteroidPrefab;
    readonly Transform root, holder;
    readonly List<ShowShip> ships = new List<ShowShip>();
    readonly List<AsteroidBody> bodies = new List<AsteroidBody>();
    readonly List<GameObject> extras = new List<GameObject>();
    int bodyCount;
    readonly Vector3 stage;

    /// <summary>The scene the kit's objects live under (all of them; destroying it removes them).</summary>
    public Transform Root => root;
    public IReadOnlyList<ShowShip> Ships => ships;
    public IReadOnlyList<AsteroidBody> Bodies => bodies;

    /// <summary>Makes a kit. Name is for the hierarchy.</summary>
    public VignetteKit(string name, Vector3 stage, GameObject shipPrefab, GameObject asteroidPrefab)
    {
        this.stage = stage;
        this.shipPrefab = shipPrefab;
        this.asteroidPrefab = asteroidPrefab;
        root = new GameObject("Vignette " + name).transform;
        roots.Add(root);
        holder = new GameObject("Vignette " + name + " (inactive)").transform;
        holder.SetParent(root, false);
        holder.gameObject.SetActive(false);
        EnsurePoly();
        EnsureHullBudget();
    }

    /// <summary>The body maker needs the scene's Asteroid Poly (it lays out a body's chunks); a menu scene without one gets a default one.</summary>
    static void EnsurePoly()
    {
        if (AsteroidPoly.Active != null) return;
        AsteroidPoly found = Object.FindFirstObjectByType<AsteroidPoly>(FindObjectsInactive.Include);
        if (found == null) found = new GameObject("Asteroid poly (menu)").AddComponent<AsteroidPoly>();
        else found.gameObject.SetActive(true);
    }

    /// <summary>
    /// The game scene has a Hull Budget Controller; the menu had none, so every body kept its prefab's budget and spread each batch of cells over up
    /// to 20 frames, a freshly cut half included.
    /// </summary>
    static void EnsureHullBudget()
    {
        if (Object.FindAnyObjectByType<HullBudgetController>() == null) new GameObject("Hull budget (menu)").AddComponent<HullBudgetController>();
    }

    /// <summary>Makes a ship of a design at a pose (in the scene). The ship is bound to a record of its own, with the starter propellant, and its power and heat run as in the game.</summary>
    public ShowShip SpawnShip(ShipDesign design, string name, Vector3 position, Quaternion rotation, bool kinematic = true)
    {
        GameObject go = Object.Instantiate(shipPrefab, position, rotation, root);
        Ship ship = go.GetComponent<Ship>();
        var record = new VesselRecord(nextShipId++, name, design);
        PlayerState.GiveStarterMatter(record.SoloBays());
        ship.Bind(record, null);
        ship.Place(position, rotation, Vector3.zero);
        ShowShip show = ShowShip.Wrap(ship);
        show.SetKinematic(kinematic);
        ships.Add(show);
        return show;
    }

    /// <summary>
    /// Makes a voxel body from a spec the way the asteroid streamer does (configured while inactive, then woken). Kinematic bodies stay where they
    /// are; others move with the velocity and spin (degrees a second) given. It generates over the next frames: Bodies Ready says when it is whole.
    /// </summary>
    public AsteroidBody SpawnBody(BodySpec spec, string name, Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 spinDegrees, bool kinematic)
    {
        GameObject go = Object.Instantiate(asteroidPrefab, holder);
        go.name = name;
        var shape = go.GetComponent<BodyShape>();
        var palette = go.GetComponent<AsteroidPalette>();
        var body = go.GetComponent<AsteroidBody>();
        if (shape == null || palette == null || body == null)
        {
            Debug.LogError("[Stardust] The menu vignettes need the StreamedAsteroid prefab (an AsteroidBody, an AsteroidPalette and a BodyShape).");
            Object.Destroy(go);
            return null;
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
        go.transform.SetPositionAndRotation(position, rotation);
        body.SetStartMotion(velocity, spinDegrees);
        Rigidbody rb = go.GetComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = kinematic;
        go.transform.SetParent(root, true); // wakes it up
        bodies.Add(body);
        bodyCount++;
        return body;
    }

    /// <summary>Every body is generated, meshed and has its Mass counted (a clamp or a cut waits for that).</summary>
    public bool BodiesReady(bool needCounted)
    {
        foreach (AsteroidBody b in bodies)
        {
            if (b == null) continue;
            if (!b.Settled || b.TryGetComponent(out BodyStandIn _)) return false;
            if (needCounted && !b.HasComposition) return false;
        }
        return true;
    }

    /// <summary>Keeps an object (an effect, a light) so Destroy All removes it with the rest.</summary>
    public T Track<T>(T made) where T : Object
    {
        if (made is GameObject go) extras.Add(go);
        else if (made is Component c) extras.Add(c.gameObject);
        return made;
    }

    // ---- hiding the scene until it plays
    // The next vignette is made while the current one is on screen, on a stage a few hundred metres away: with a wide field of view the camera can
    // see it. So until it is launched every renderer of it is kept from drawing (Hide Until Launch, every frame, because bodies keep making
    // new chunk renderers as they generate) and its lights are switched off; Reveal undoes exactly that. Renderers get forceRenderingOff, not
    // enabled = false: Voxelica and the collider baker switch hull pieces on and off themselves (detail levels, empty pieces), and turning a piece
    // back on that one of them had turned off in the meantime drew two detail levels at once (a cap sticking out of the moon). Nothing is moved,
    // so floating origin and physics are unaffected.
    readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    readonly List<Light> hiddenLights = new List<Light>();
    static readonly List<Renderer> scratchRenderers = new List<Renderer>();
    static readonly List<Light> scratchLights = new List<Light>();

    /// <summary>Keeps every renderer the kit has made so far from drawing and switches its lights off (call every frame until Reveal).</summary>
    public void HideUntilLaunch()
    {
        if (root != null) HideUnder(root.gameObject);
        foreach (GameObject g in extras) if (g != null) HideUnder(g);
    }

    void HideUnder(GameObject go)
    {
        go.GetComponentsInChildren(false, scratchRenderers);
        foreach (Renderer r in scratchRenderers)
            if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; hiddenRenderers.Add(r); }
        go.GetComponentsInChildren(false, scratchLights);
        foreach (Light l in scratchLights)
            if (l != null && l.enabled) { l.enabled = false; hiddenLights.Add(l); }
        scratchRenderers.Clear();
        scratchLights.Clear();
    }

    /// <summary>Switches back on what Hide Until Launch switched off: the scene is now what the camera sees.</summary>
    public void Reveal()
    {
        foreach (Renderer r in hiddenRenderers)
        {
            if (r == null) continue;
            // A body still generating (the wait ran out) stays hidden until it is whole: its stand-in shows it then. Shown now, it would be a
            // few loose pieces of rock.
            AsteroidBody body = r.GetComponentInParent<AsteroidBody>(true);
            if (body == null || !BodyStandIn.IsHiding(body.transform)) r.forceRenderingOff = false;
        }
        foreach (Light l in hiddenLights) if (l != null) l.enabled = true;
        hiddenRenderers.Clear();
        hiddenLights.Clear();
    }

    /// <summary>Removes everything the kit made: clamps let go first, then the ships, bodies and effects.</summary>
    public void DestroyAll()
    {
        foreach (ShowShip s in ships)
            if (s != null && s.Ship != null && s.Ship.Clamps != null) s.Ship.Clamps.ReleaseEveryClamp();
        foreach (GameObject g in extras) if (g != null) Object.Destroy(g);
        extras.Clear();
        ships.Clear();
        bodies.Clear();
        roots.Remove(root);
        if (root != null) Object.Destroy(root.gameObject);
        SweepLeftovers();
    }

    /// <summary>
    /// What the scene made on its own while it played (broken-off ship pieces, sparks, chips) lives at the scene's root, not under the kit: removed
    /// by place, within the stage's own space. The next scene is waiting by now and its stage is little further than that: what is its own is left alone
    /// (its rocks were taken, and it played without them).
    /// </summary>
    void SweepLeftovers()
    {
        const float reach = 250f;
        foreach (LooseBody b in Object.FindObjectsByType<LooseBody>(FindObjectsSortMode.None)) Sweep(b.gameObject, reach);
        foreach (BurstEffect b in Object.FindObjectsByType<BurstEffect>(FindObjectsSortMode.None)) Sweep(b.gameObject, reach);
        foreach (ChipBody b in Object.FindObjectsByType<ChipBody>(FindObjectsSortMode.None)) Sweep(b.gameObject, reach);
        foreach (AsteroidBody b in Object.FindObjectsByType<AsteroidBody>(FindObjectsSortMode.None)) Sweep(b.gameObject, reach);
    }

    void Sweep(GameObject go, float reach)
    {
        if (go == null || roots.Contains(go.transform.root)) return;
        if ((go.transform.position - stage).sqrMagnitude < reach * reach) Object.Destroy(go);
    }
}
