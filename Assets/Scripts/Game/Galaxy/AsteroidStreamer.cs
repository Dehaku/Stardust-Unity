using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

/// <summary>
/// Streams the generated galaxy around the player (see AsteroidGenerator for how it is made). The focus is WorldOrigin.CurrentFocus.
///  - Sectors (2 km cubes, the generator's cells) within View Radius are generated on worker threads, a few at a time.
///  - Every asteroid in them is drawn as a cheap instanced low-poly rock (the stand-in) until it is close.
///  - An asteroid within Load Radius of the focus (to its surface) becomes a real Voxelica body, a few a frame within a time budget, nearest
///    first. Its stand-in is drawn until the body is generated and meshed, so nothing pops in.
///  - A real body further than Unload Radius is removed. If the player changed it (ground, split, moved or towed) it is saved first and comes
///    back as it was; an untouched one is simply generated again. A body used up for good (ground to nothing, sold, delivered) is never made again.
/// Positions are GalacticPositions throughout; Unity positions are worked out at the moment they are used, so a shift of the floating origin
/// changes nothing here except the stand-ins' matrices (rebuilt from the galactic positions).
///
/// The galaxy seed is made once per new game and lives in the player's save (PlayerState.GalaxySeed). What changed lives in the world file
/// (WorldStore). F3 shows the readout.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed partial class AsteroidStreamer : MonoBehaviour
{
    [Header("Bodies")]
    [Tooltip("The body to copy for every real asteroid: the Stardust builder makes it (Stardust/Add Asteroid Streaming).")]
    [SerializeField] GameObject bodyPrefab;
    [Tooltip("The material distant stand-in rocks and planets are copied from: URP Lit with GPU instancing on. A build needs it to keep the shader's instanced variant; without one, stand-ins only draw in the editor.")]
    [SerializeField] Material standInMaterial;

    [Header("Distances (metres)")]
    [Tooltip("An asteroid becomes a real body when the focus is this close to its surface.")]
    [SerializeField, Range(100f, 800f)] float loadRadius = 200f;
    [Tooltip("A real body is removed when the focus is further than this from its surface. Keep it well above Load Radius so a body at the edge doesn't flicker.")]
    [SerializeField, Range(120f, 1000f)] float unloadRadius = 270f;
    [Tooltip("Stand-ins are drawn, and sectors generated, out to this distance.")]
    [SerializeField, Range(1000f, 8000f)] float viewRadius = 4000f;

    [Header("Moons and planets")]
    [Tooltip("A moon or planet becomes a real body when the focus is this close to its surface. Nothing physical should be live much beyond about 3 km (the physics bubble), so keep this and Big Unload Radius under that.")]
    [SerializeField, Range(500f, 3000f)] float bigLoadRadius = 2000f;
    [Tooltip("A real moon or planet is removed when the focus is further than this from its surface.")]
    [SerializeField, Range(600f, 4000f)] float bigUnloadRadius = 3000f;
    [Tooltip("Moons and planets are known (for markers and distant stand-ins) in this many field cells each way around the focus's cell: 2 is a 5x5x5 block, 70 km across.")]
    [SerializeField, Range(1, 3)] int bigSearchCells = 2;

    [Header("Budgets")]
    [Tooltip("Most real bodies made in one frame.")]
    [SerializeField, Range(1, 8)] int maxLoadsPerFrame = 1;
    [Tooltip("Main-thread milliseconds one frame may spend making real bodies (one is always made if any is due).")]
    [SerializeField, Range(0.5f, 20f)] float loadBudgetMs = 4f;
    [Tooltip("The most real bodies at once. Past this nothing more loads until one is removed.")]
    [SerializeField, Range(4, 400)] int maxLiveBodies = 120;
    [Tooltip("The most real bodies at once in a web build, which has far less memory (each body holds voxels, meshes and colliders).")]
    [SerializeField, Range(4, 400)] int webMaxLiveBodies = 25;
    [Tooltip("The most bodies generating or meshing at once. A body's voxels and meshes are made over several frames; starting few at a time keeps the frame time steady.")]
    [SerializeField, Range(1, 16)] int maxGenerating = 3;
    [Tooltip("Sectors generated at the same time, on worker threads.")]
    [SerializeField, Range(1, 8)] int maxGenerationTasks = 3;

    [Header("Readout")]
    [Tooltip("Not used: the readout is on when the game starts (DebugReadout), and F3 toggles it.")]
    [SerializeField] bool showReadout;

    const float ScanInterval = 0.1f;
    /// <summary>Metres a body must have moved from where it was generated before it counts as changed.</summary>
    const double MovedMetres = 0.5;
    const float MovingSpeed = 0.05f;
    /// <summary>Frames a new body must have been alive, and ready, before its stand-in goes.</summary>
    const int ReadyFrames = 3;

    static readonly Unity.Profiling.ProfilerMarker ScanMarker = new Unity.Profiling.ProfilerMarker("Stardust.Streamer.Scan");
    static readonly Unity.Profiling.ProfilerMarker SpawnMarker = new Unity.Profiling.ProfilerMarker("Stardust.Streamer.Spawn");
    static readonly Unity.Profiling.ProfilerMarker UnloadMarker = new Unity.Profiling.ProfilerMarker("Stardust.Streamer.Unload");
    static readonly Unity.Profiling.ProfilerMarker DrawMarker = new Unity.Profiling.ProfilerMarker("Stardust.Streamer.Draw");

    /// <summary>One asteroid the streamer knows about: a stand-in until it is loaded, then a body.</summary>
    sealed class Rock
    {
        public BodyId Id;
        public GalacticPosition Position;
        public Quat4 Rotation;
        public Double3 Velocity, AngularVelocity;
        /// <summary>How the generator made it, when it is still as generated (no record).</summary>
        public GeneratedAsteroid Source;
        public bool HasSource;
        /// <summary>The saved state it comes back from, or null.</summary>
        public BodyRecord Record;
        public float Radius;
        /// <summary>A moon or planet (not in any sector's list: the streamer's big-body half keeps these, see AsteroidStreamer.Bodies.cs).</summary>
        public bool Big;
        /// <summary>The radius of a sphere of its Mass, in metres: what its stand-in is drawn at.</summary>
        public float MeanRadius;
        public AsteroidFamily Family;
        /// <summary>Source's makeup, worked out once for scans (null until a scan or WarmScan needs it).</summary>
        public AsteroidMakeup ScanMakeup;
        public int Variant;
        public Sector Sector;

        /// <summary>A real body exists for it (Live and Body are set).</summary>
        public bool IsLive;
        public StreamedBody Live;
        public AsteroidBody Body;
        public BodySaves.BodyLoad Load;
        /// <summary>Its voxels being saved a chunk a frame (see Retire), or null.</summary>
        public BodySaves.Saver Saver;
        public int SpawnFrame;
        public int ReadyCount;
        /// <summary>The body is generated and meshed and shows itself, so the stand-in is not drawn.</summary>
        public bool Ready;
        /// <summary>When the body was first due to be removed but couldn't be saved yet (unscaled time), or -1.</summary>
        public float WaitingSince = -1f;

        /// <summary>The stand-in's colour (linear rgb, see StandInLook), worked out once from what the body is made of.</summary>
        public Vector4 StandColour;
        public bool HasStandColour;
        /// <summary>It has been drawn as a stand-in (a rock that was real from the start has nothing to fade out).</summary>
        public bool StandSeen;
        /// <summary>How visible the stand-in is: 1 while the body is not showing, falling to 0 over StandInFadeSeconds once it does (dithered out).</summary>
        public float StandAlpha = 1f;
        /// <summary>Being faded out (in the streamer's fading list).</summary>
        public bool Fading;
        /// <summary>The batch and place in it where its stand-in was last built, or null when it is not in one.</summary>
        public Batch Chunk;
        public int ChunkIndex;
    }

    /// <summary>One 2 km cube of the galaxy: its asteroids and the stand-in batches drawn for them.</summary>
    sealed class Sector
    {
        public Long3 Key;
        public Task<GeneratedAsteroid[]> Task;
        public bool Ready;
        public readonly List<Rock> Rocks = new List<Rock>();
        public int LiveCount;
        public Batch[] Batches = Array.Empty<Batch>();
        public int BuiltVersion = -1;
        public bool Dirty = true;
        public double Distance;
    }

    /// <summary>Up to Display's InstancesPerCall stand-ins of one rock shape, drawn in one instanced call with their own colours.</summary>
    sealed class Batch
    {
        public Mesh Mesh;
        public Matrix4x4[] Matrices;
        public int Count;
        /// <summary>One per instance: rgb colour, a visibility. Always InstancesPerCall long (a property block's array can't grow).</summary>
        public Vector4[] Colours;
        public MaterialPropertyBlock Block;
        public bool BlockDirty;
    }

    PlayerState state;
    WorldStore store;
    WorldRecords records;
    AsteroidGenerator generator;
    long seed;
    bool initialised;
    Transform holder, container;
    GalacticPosition focusAt;
    bool haveFocus;
    float nextScan;

    readonly Dictionary<Long3, Sector> sectors = new Dictionary<Long3, Sector>();
    readonly Dictionary<BodyId, Rock> rocks = new Dictionary<BodyId, Rock>();
    readonly List<Sector> waiting = new List<Sector>();
    readonly List<Rock> loadQueue = new List<Rock>();
    readonly List<(Rock rock, double gap)> due = new List<(Rock, double)>();
    readonly List<Rock> unloadQueue = new List<Rock>();
    readonly List<Rock> live = new List<Rock>();
    readonly List<Long3> dropped = new List<Long3>();
    int originVersion;

    // Measured, for the readout and for tuning.
    float scanMs, scanMsMax, spawnMs, spawnMsMax, unloadMs, unloadMsMax, drawMs, drawMsMax;
    int spawnedTotal, unloadedTotal, savedTotal, consumedTotal;
    int madeThisFrame, removedThisFrame;
    float destroyMsMax;
    /// <summary>Bodies made but not yet generated, meshed and showing.</summary>
    int generating;
    float workThisFrame;

    /// <summary>Main-thread milliseconds the streamer itself used in the last frame (scan, making and removing bodies, drawing stand-ins).</summary>
    public float FrameWorkMs { get; private set; }
    /// <summary>Bodies made and removed in the last frame.</summary>
    public int FrameMade { get; private set; }
    public int FrameRemoved { get; private set; }

    /// <summary>The streamer in the scene (null before it wakes).</summary>
    public static AsteroidStreamer Active { get; private set; }

    public long Seed => seed;
    public bool Initialised => initialised;
    /// <summary>Real bodies that exist (loading, generating or ready).</summary>
    public int LiveBodies => live.Count;
    /// <summary>Real bodies that are generated, meshed and showing.</summary>
    public int ReadyBodies { get { int n = 0; foreach (Rock r in live) if (r.Ready) n++; return n; } }
    /// <summary>Asteroids drawn as stand-ins this frame (in loaded sectors, not yet real).</summary>
    public int StandIns { get; private set; }
    /// <summary>Work waiting: sectors still being generated, bodies due to load, and bodies still generating or meshing.</summary>
    public int Backlog => PendingSectors + loadQueue.Count + (live.Count - ReadyBodies);
    public int PendingSectors { get { int n = 0; foreach (Sector s in sectors.Values) if (!s.Ready) n++; return n; } }
    /// <summary>The frame of the last look at what is near (Scan).</summary>
    public int ScanFrame { get; private set; } = -1;

    /// <summary>How much of what is right round the player is there (AroundPlayer).</summary>
    public struct Around
    {
        public int Sectors, SectorsReady, Bodies, BodiesReady;
        public bool Settled => SectorsReady >= Sectors && BodiesReady >= Bodies;
    }

    /// <summary>The sectors that can hold a rock within the load radius of the player, and the first few bodies made real there (the nearest come first): what a loading screen waits for.</summary>
    public Around AroundPlayer(int most)
    {
        var a = new Around();
        double near = loadRadius + GalaxyRules.MaxBoundingRadius;
        foreach (Sector s in sectors.Values)
        {
            if (s.Distance > near) continue;
            a.Sectors++;
            if (s.Ready) a.SectorsReady++;
        }
        a.Bodies = live.Count;
        a.BodiesReady = ReadyBodies;
        int room = LoadsHeld ? 0 : LiveCap - live.Count;
        foreach (Rock rock in loadQueue)
        {
            if (room <= 0) break;
            if (!rock.Big && (rock.Position - focusAt).Length - rock.Radius >= loadRadius) continue; // near a harvesting ship, not the player
            a.Bodies++;
            room--;
        }
        a.Bodies = Math.Min(a.Bodies, most);
        a.BodiesReady = Math.Min(a.BodiesReady, a.Bodies);
        return a;
    }

    public int LoadedSectors => sectors.Count;
    public int KnownAsteroids => rocks.Count;
    public WorldRecords Records => records;
    public float LoadRadius => loadRadius;
    /// <summary>The prefab bodies are made from (CometSpawner makes its comets from it too).</summary>
    public GameObject BodyPrefab => bodyPrefab;
    public float UnloadRadius => unloadRadius;
    public float ViewRadius => viewRadius;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    void Awake()
    {
        useGUILayout = false; // its OnGUI uses no GUILayout; with layout on, IMGUI made garbage for it every frame even with the readout hidden
        Active = this;
        holder = NewRoot("Streamed Asteroid Prototypes");
        holder.gameObject.SetActive(false);
        container = NewRoot("Streamed Asteroids");
    }

    Transform NewRoot(string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        return go.transform;
    }

    void OnEnable()
    {
        WorldOrigin.Shifted += OnShifted;
        StreamedBody.Gone += OnBodyGone;
        WebShell.PageHidden += SaveAll;
    }

    void OnDisable()
    {
        WorldOrigin.Shifted -= OnShifted;
        StreamedBody.Gone -= OnBodyGone;
        WebShell.PageHidden -= SaveAll;
    }

    void OnDestroy()
    {
        if (Active == this) Active = null;
        standIns?.Dispose();
        if (holder != null) Destroy(holder.gameObject);
        if (container != null) Destroy(container.gameObject);
    }

    /// <summary>The origin moved: Unity positions changed, so the stand-in matrices are built again (from the galactic positions).</summary>
    void OnShifted(Vector3 delta) => originVersion++;

    // ------------------------------------------------------------------ the loop

    void Update()
    {
        UpdateReadout();
        FrameWorkMs = workThisFrame;
        FrameMade = madeThisFrame;
        FrameRemoved = removedThisFrame;
        workThisFrame = 0f;
        madeThisFrame = removedThisFrame = 0;
        SampleFrame();
        Readout();
        if (!initialised && !TryInitialise()) return;
        if (state.GalaxySeed != seed) { ResetWorld(); return; }

        Transform focus = WorldOrigin.CurrentFocus;
        haveFocus = focus != null;
        if (!haveFocus) return;
        focusAt = WorldOrigin.ToGalactic(focus.TryGetComponent(out Rigidbody body) ? body.position : focus.position);

        RegisterPieces();
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + ScanInterval;
            Scan();
        }
        PollSectors();
        PollBodies();
        if (generating > 0) HitchLog.Tag("bodies generating");
        DestroyRetired();
        Unload();
        Spawn();
        SaveWorldWhenDue();
    }

    void LateUpdate() => DrawStandIns();

    bool TryInitialise()
    {
        Player ship = Player.Active;
        if (ship == null || ship.State == null || bodyPrefab == null || AsteroidPoly.Active == null) return false;
        state = ship.State;
        store = new WorldStore();
        bool newGalaxy = state.GalaxySeed == 0;
        LoadingStage.Say(newGalaxy ? "Making a new galaxy" : "Opening the galaxy");
        if (newGalaxy)
        {
            // A new game: a new galaxy. Whatever world the last game left is another galaxy's.
            state.GalaxySeed = NewSeed();
            store.DeleteAll();
            Debug.Log($"[Stardust] New galaxy: seed {state.GalaxySeed}.");
            ship.Save(); // keep the seed even if the game stops before the next save
        }
        seed = state.GalaxySeed;
        generator = new AsteroidGenerator(seed);
        bigLayout = new BigBodyLayout(seed);
        records = store.Load(seed);
        if (newGalaxy) PlaceFirstRock();
        HomeParking.Ensure(gameObject); // the hand-placed bodies parked while the ship is far from them
        SunRunner.Ensure(gameObject); // ages the home star
        SunView.Ensure(gameObject); // draws the stars and steers the sun light
        GasGiantView.Ensure(gameObject); // draws the gas giants (and their weather)
        ShaderWarmUp.Ensure(gameObject, bodyPrefab); // compiles the shaders met later (ore, warp bubble, Goo) while still loading
        BodyLighting.Ensure(gameObject); // sky rim and gas-giant fill for the voxel bodies
        BeltView.Ensure(gameObject); // draws the solar system's asteroid belts from afar
        MapScreen.Ensure(gameObject); // the region map (M)
        StationStreamer.Ensure(gameObject); // the generated stations
        EngineRunner.Ensure(gameObject); // the Celestial Engine's site on the home planet
        PlanetLaser.Ensure(gameObject); // its laser, at work on a body
        CometSpawner.Ensure(gameObject); // the comets passing by (transient, instanced)
        initialised = true;
        return true;
    }

    /// <summary>A new First Hour game gets its first rock (FirstRock): a body of this world like any other, that the First Hour's marker finds by its id.</summary>
    void PlaceFirstRock()
    {
        if (state.FirstHour == null) return;
        BodyRecord rock = FirstRock.Make(generator, records.NewId);
        if (rock == null) { Debug.Log("[Stardust] No room for the First Hour's rock: its marker uses the nearest one."); return; }
        records.Put(rock);
        state.FirstHour.Rock = rock.Id.Key;
    }

    static long NewSeed()
    {
        return SolarSystems.NewSeed(BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0));
    }

    /// <summary>The seed changed under us (a new game, or another save was loaded): every body and stand-in goes, and the world starts again.</summary>
    void ResetWorld()
    {
        foreach (Rock rock in live)
            if (rock.Live != null) { rock.Live.Unloading = true; Destroy(rock.Live.gameObject); }
        live.Clear();
        DestroyAllRetired();
        loadQueue.Clear();
        unloadQueue.Clear();
        rocks.Clear();
        sectors.Clear();
        waiting.Clear();
        ClearBigBodies();
        initialised = false;
        if (state.GalaxySeed == 0 && store != null) store.DeleteAll();
    }

    // ------------------------------------------------------------------ sectors

    /// <summary>A harvesting vessel (an extra focus) is within this many metres of the sector.</summary>
    bool NearExtraFocus(Long3 sector, double within)
    {
        for (int i = 0; i < focusScratch.Count; i++) if (DistanceToSector(focusScratch[i], sector) <= within) return true;
        return false;
    }

    static double DistanceToSector(GalacticPosition focus, Long3 sector)
    {
        Long3 d = sector - focus.Sector;
        double dx = Math.Max(0.0, Math.Abs(d.X * GalacticPosition.SectorSize - focus.Offset.X) - GalacticPosition.HalfSector);
        double dy = Math.Max(0.0, Math.Abs(d.Y * GalacticPosition.SectorSize - focus.Offset.Y) - GalacticPosition.HalfSector);
        double dz = Math.Max(0.0, Math.Abs(d.Z * GalacticPosition.SectorSize - focus.Offset.Z) - GalacticPosition.HalfSector);
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>Keeps the set of loaded sectors right, and works out which asteroids to load and which bodies to remove.</summary>
    void Scan()
    {
        using var marker = ScanMarker.Auto();
        ScanFrame = Time.frameCount;
        var clock = Stopwatch.StartNew();

        ScanBigBodies();
        CollectExtraFoci();

        // Sectors in view: new ones are queued (nearest first), ones well past it are dropped unless a body is alive in them.
        int reach = (int)Math.Ceiling(viewRadius / GalacticPosition.SectorSize) + 1;
        Long3 centre = focusAt.Sector;
        for (int z = -reach; z <= reach; z++)
            for (int y = -reach; y <= reach; y++)
                for (int x = -reach; x <= reach; x++)
                {
                    var key = new Long3(centre.X + x, centre.Y + y, centre.Z + z);
                    if (sectors.ContainsKey(key)) continue;
                    double distance = DistanceToSector(focusAt, key);
                    if (distance > viewRadius) continue;
                    var sector = new Sector { Key = key, Distance = distance };
                    sectors[key] = sector;
                    if (GalaxyLayout.FieldOfSector(seed, key) == null) FinishSector(sector, Array.Empty<GeneratedAsteroid>()); // a void: nothing to make
                    else waiting.Add(sector);
                }
        waiting.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        dropped.Clear();
        foreach (Sector sector in sectors.Values)
        {
            sector.Distance = DistanceToSector(focusAt, sector.Key);
            if (sector.Distance > viewRadius + GalacticPosition.SectorSize * 0.5 && sector.LiveCount == 0) dropped.Add(sector.Key);
        }
        foreach (Long3 key in dropped) DropSector(sectors[key]);

        // Which asteroids to load: those whose surface is within the load radius, nearest first.
        due.Clear();
        double nearest = loadRadius + GalaxyRules.MaxBoundingRadius;
        foreach (Sector sector in sectors.Values)
        {
            if (!sector.Ready || (sector.Distance > nearest && !NearExtraFocus(sector.Key, nearest))) continue;
            foreach (Rock rock in sector.Rocks)
            {
                if (rock.IsLive) continue;
                double gap = (rock.Position - focusAt).Length - rock.Radius;
                if (gap < loadRadius) due.Add((rock, gap));
                else if (focusScratch.Count > 0 && InBubble(rock.Position, rock.Radius))
                {
                    // Near a harvesting vessel: loaded after everything near the player (the player's focus keeps priority).
                    double extra = GapToExtraFoci(rock.Position, rock.Radius);
                    if (extra < loadRadius) due.Add((rock, 1e6 + extra));
                }
            }
        }
        // A harvesting vessel's target loads too (only that rock), after everything near the player, while it is inside the physics bubble.
        foreach (BodyId id in targetScratch)
            if (rocks.TryGetValue(id, out Rock wanted) && !wanted.Big && !wanted.IsLive && InBubble(wanted.Position, wanted.Radius) && !due.Exists(d => d.rock == wanted))
                due.Add((wanted, 2e6));
        CollectBigDue();
        due.Sort((a, b) => a.gap.CompareTo(b.gap));
        loadQueue.Clear();
        foreach ((Rock rock, double gap) in due) loadQueue.Add(rock);

        // Which bodies to remove: those whose surface is beyond the unload radius.
        unloadQueue.Clear();
        foreach (Rock rock in live)
        {
            if (rock.Body == null) continue;
            Transform t = rock.Body.transform;
            double gap = (WorldOrigin.ToGalactic(t.position) - focusAt).Length - rock.Radius;
            if (gap > (rock.Big ? bigUnloadRadius : unloadRadius) && !Pinned(rock) && (rock.Big || (GapToExtraFoci(WorldOrigin.ToGalactic(t.position), rock.Radius) > unloadRadius && !targetScratch.Contains(rock.Id)))) unloadQueue.Add(rock);
        }
        MakeRoomAtCap();

        scanMs = (float)clock.Elapsed.TotalMilliseconds;
        workThisFrame += scanMs;
        scanMsMax = Mathf.Max(scanMsMax, scanMs);
    }

    /// <summary>A body somebody is holding (a tractor beam, a clamp, a cargo bay) stays however far it is.</summary>
    bool Pinned(Rock rock)
    {
        AsteroidBody body = rock.Body;
        if (body.transform.parent != container) return true;
        if (BodyWeld.IsHeld(body) || TractorGrip.Holds(body)) return true;
        foreach (Ship ship in Ship.All) if (ship != null && ship.Tether != null && ship.Tether.LatchedBody == body) return true;
        return false;
    }

    void PollSectors()
    {
        int running = 0;
        foreach (Sector sector in sectors.Values) if (sector.Task != null && !sector.Ready) running++;

        // Finished ones become rocks.
        foreach (Sector sector in sectors.Values)
        {
            if (sector.Ready || sector.Task == null || !sector.Task.IsCompleted) continue;
            if (sector.Task.IsFaulted)
            {
                Debug.LogError($"[Stardust] Generating sector {sector.Key} failed: {sector.Task.Exception.GetBaseException().Message}");
                FinishSector(sector, Array.Empty<GeneratedAsteroid>());
            }
            else FinishSector(sector, sector.Task.Result);
            running--;
        }

        // Start more, nearest first.
        for (int i = 0; i < waiting.Count && running < maxGenerationTasks; )
        {
            Sector sector = waiting[i];
            if (sector.Ready || !sectors.ContainsKey(sector.Key) || sectors[sector.Key] != sector) { waiting.RemoveAt(i); continue; }
            if (sector.Task != null) { waiting.RemoveAt(i); continue; }
            Long3 key = sector.Key;
            AsteroidGenerator g = generator;
            sector.Task = Background.Run(() => g.Generate(key));
            waiting.RemoveAt(i);
            running++;
            // Without threads (a web build) the sector was generated just now, on this frame: one a frame (about 10 ms each).
            if (!Background.HasThreads) break;
        }
    }

    /// <summary>The sector's asteroids are known: those not replaced by a record or used up become rocks, and so do the records that are in it now.</summary>
    void FinishSector(Sector sector, GeneratedAsteroid[] asteroids)
    {
        sector.Ready = true;
        sector.Dirty = true;
        foreach (GeneratedAsteroid a in asteroids)
        {
            if (records.Replaced(a.Id) || rocks.ContainsKey(a.Id)) continue;
            AddRock(sector, MakeRock(a));
        }
        IReadOnlyList<BodyId> recorded = records.InSector(sector.Key);
        for (int i = 0; i < recorded.Count; i++)
        {
            BodyId id = recorded[i];
            if (rocks.ContainsKey(id)) continue;
            if (BigBodyLayout.IsBigId(id)) continue; // a moon or planet: the big-body half of the streamer has it
            BodyRecord record = records.Get(id);
            if (record?.Spec == null) continue;
            AddRock(sector, MakeRock(record));
        }
    }

    void DropSector(Sector sector)
    {
        foreach (Rock rock in sector.Rocks) rocks.Remove(rock.Id);
        sector.Rocks.Clear();
        sectors.Remove(sector.Key);
    }

    void AddRock(Sector sector, Rock rock)
    {
        rock.Sector = sector;
        sector.Rocks.Add(rock);
        sector.Dirty = true;
        rocks[rock.Id] = rock;
    }

    void RemoveRock(Rock rock)
    {
        rocks.Remove(rock.Id);
        if (rock.Sector != null)
        {
            rock.Sector.Rocks.Remove(rock);
            rock.Sector.Dirty = true;
            if (rock.IsLive) rock.Sector.LiveCount--;
        }
        if (rock.IsLive) { live.Remove(rock); rock.IsLive = false; }
        loadQueue.Remove(rock);
        unloadQueue.Remove(rock);
        if (rock.Big) bigRocks.Remove(rock);
        rock.Sector = null;
    }

    Rock MakeRock(GeneratedAsteroid a) => new Rock
    {
        Id = a.Id, Position = a.Position, Rotation = a.Rotation, Source = a, HasSource = true,
        Radius = a.BoundingRadius, Family = a.Family, Variant = VariantOf(a.Id),
    };

    Rock MakeRock(BodyRecord record) => new Rock
    {
        Id = record.Id, Position = record.Position, Rotation = record.Rotation, Velocity = record.Velocity, AngularVelocity = record.AngularVelocity,
        Record = record, Radius = record.Spec.BoundingRadius, Family = GalaxyLayout.FieldOfSector(seed, record.Id.Sector)?.Family, Variant = VariantOf(record.Id),
    };

    public int VariantOf(BodyId id) => (int)(SeedHash.Hash(seed, id.Sector.X, id.Sector.Y, id.Sector.Z, id.Index) % StandInSet.Variants);

    /// <summary>The rock moved to another sector (a record was kept for it where it ended up).</summary>
    void Rehome(Rock rock)
    {
        if (rock.Big) return; // moons and planets are not kept in sectors
        Sector old = rock.Sector;
        if (old != null && old.Key == rock.Position.Sector) return;
        if (old != null)
        {
            old.Rocks.Remove(rock);
            old.Dirty = true;
            if (rock.IsLive) old.LiveCount--;
        }
        rock.Sector = null;
        if (sectors.TryGetValue(rock.Position.Sector, out Sector next) && next.Ready)
        {
            next.Rocks.Add(rock);
            next.Dirty = true;
            if (rock.IsLive) next.LiveCount++;
            rock.Sector = next;
        }
        else if (!rock.IsLive) rocks.Remove(rock.Id); // the sector it is in isn't loaded: it is made from its record when that one is
    }

    // ------------------------------------------------------------------ bodies

    /// <summary>The most real bodies at once: lower in a web build (webMaxLiveBodies), which has far less memory.</summary>
    public int LiveCap => Application.platform == RuntimePlatform.WebGLPlayer ? Mathf.Min(maxLiveBodies, webMaxLiveBodies) : maxLiveBodies;

    /// <summary>
    /// At the cap, a body due to load that is nearer than the farthest live one takes its place: that one is removed (saved first if it changed,
    /// as any unload). So the cap never keeps a rock right ahead of the ship a stand-in while one far behind stays real. Moons, planets, held
    /// bodies and bodies near a harvesting vessel are never removed for this. One per scan.
    /// </summary>
    void MakeRoomAtCap()
    {
        if (loadQueue.Count == 0 || live.Count - unloadQueue.Count < LiveCap) return;
        Rock wanted = loadQueue[0];
        if (wanted.Big) return;
        double wantedGap = (wanted.Position - focusAt).Length - wanted.Radius;
        if (wantedGap >= 1e6) return; // only the player's own nearby rocks push others out
        Rock farthest = null;
        double farthestGap = wantedGap + 40.0;
        foreach (Rock rock in live)
        {
            if (rock.Big || rock.Body == null || unloadQueue.Contains(rock) || Pinned(rock)) continue;
            GalacticPosition at = WorldOrigin.ToGalactic(rock.Body.transform.position);
            double gap = (at - focusAt).Length - rock.Radius;
            if (gap <= farthestGap || GapToExtraFoci(at, rock.Radius) < unloadRadius) continue;
            farthest = rock;
            farthestGap = gap;
        }
        if (farthest != null) unloadQueue.Add(farthest);
    }

    static bool BodySettled(AsteroidBody body)
    {
        foreach (Fraktalia.VoxelGen.VoxelGenerator g in body.Chunks)
            if (g == null || !g.isActiveAndEnabled) continue;
            else if (AsteroidBody.WorldPending(g) || !g.IsIdle || g.HullsDirty || g.Locked) return false;
        return body.Chunks.Count > 0;
    }

    /// <summary>Makes the due bodies, nearest first, within the frame's budget. Not while the hyperdrive runs (LoadsHeld).</summary>
    // Making a body costs a long frame the frame after (Voxelica sets up its voxels and 64 hull pieces in Start), and removing one costs a long
    // frame at the end of the frame it is removed (all of that torn down). Two of those in one frame, or one right after another, made the
    // worst hitches flying through a field, so body work is spaced: one making or removal at a time, a few frames apart. A bulk removal
    // (BulkRemoval or more queued, say after a hyperdrive drop) isn't held back.
    const int SpawnGapFrames = 4, RemoveAfterSpawnFrames = 2, SpawnAfterRemoveFrames = 2, BulkRemoval = 8;
    int lastSpawnFrame = -100, lastRemoveFrame = -100;
    /// <summary>Spaces body work as above (on); off makes and removes as before, for measuring. Not saved.</summary>
    public static bool SpaceBodyWork = true;

    void Spawn()
    {
        if (loadQueue.Count == 0 || LoadsHeld) return;
        int frame = Time.frameCount;
        if (SpaceBodyWork && (frame - lastSpawnFrame < SpawnGapFrames || frame - lastRemoveFrame < SpawnAfterRemoveFrames)) return;
        using var marker = SpawnMarker.Auto();
        var clock = Stopwatch.StartNew();
        int made = 0;
        while (loadQueue.Count > 0 && made < maxLoadsPerFrame && live.Count < LiveCap && generating < maxGenerating)
        {
            if (made > 0 && clock.Elapsed.TotalMilliseconds >= loadBudgetMs) break;
            Rock rock = loadQueue[0];
            loadQueue.RemoveAt(0);
            if (rock.IsLive || records.IsConsumed(rock.Id) || !rocks.ContainsKey(rock.Id)) continue;
            bool spawned;
            try { spawned = SpawnBody(rock); }
            catch (Exception e)
            {
                // Left out from now on: tried again it would fail again, and with it all loading and saving.
                Debug.LogException(e);
                Debug.LogWarning($"[Stardust] {rock.Id.Key} couldn't be made; it is left out.");
                for (int i = holder.childCount - 1; i >= 0; i--) Destroy(holder.GetChild(i).gameObject);
                if (!rock.IsLive) { RemoveRock(rock); continue; }
                spawned = true;
            }
            if (!spawned) continue;
            made++;
            generating++;
            lastSpawnFrame = frame;
            if (SpaceBodyWork) break; // one a frame (see SpawnGapFrames)
        }
        if (made == 0) return;
        spawnMs = (float)clock.Elapsed.TotalMilliseconds;
        workThisFrame += spawnMs;
        spawnMsMax = Mathf.Max(spawnMsMax, spawnMs);
        spawnedTotal += made;
        madeThisFrame += made;
    }

    bool SpawnBody(Rock rock)
    {
        BodyRecord record = rock.Record;
        BodySpec spec = record != null ? record.Spec : rock.Source.ToSpec();
        if (spec == null || !spec.Usable) throw new InvalidOperationException("its saved shape is damaged"); // Spawn leaves it out; its record is kept
        GalacticPosition at = rock.Position;

        HitchLog.Tag(rock.Big ? "make moon/planet" : "make asteroid");
        GameObject go = Instantiate(bodyPrefab, holder);
        go.name = (rock.Big ? BigBodyLayout.KindOf(spec.mass).ToString() : "Asteroid") + " " + rock.Id.Key;
        var shape = go.GetComponent<BodyShape>();
        var palette = go.GetComponent<AsteroidPalette>();
        var body = go.GetComponent<AsteroidBody>();
        if (shape == null || palette == null || body == null)
        {
            Debug.LogError("[Stardust] The streamed asteroid prefab needs an AsteroidBody, an AsteroidPalette and a BodyShape. Run Stardust/Add Asteroid Streaming.");
            Destroy(go);
            enabled = false;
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

        Quaternion rotation = new Quaternion(rock.Rotation.X, rock.Rotation.Y, rock.Rotation.Z, rock.Rotation.W);
        go.transform.SetPositionAndRotation(WorldOrigin.ToUnity(at), rotation);
        Vector3 velocity = WorldOrigin.ToVector3(rock.Velocity);
        Vector3 spin;
        if (record != null) spin = WorldOrigin.ToVector3(rock.AngularVelocity) * Mathf.Rad2Deg;
        else spin = WorldOrigin.ToVector3(rock.Source.Spin);
        body.SetStartMotion(velocity, spin);

        var streamed = go.AddComponent<StreamedBody>();
        GalacticPosition generatedAt = rock.HasSource ? rock.Source.Position : at;
        streamed.Set(rock.Id, spec, generatedAt, record != null);

        BodySaves.BodyLoad load = null;
        if (record != null && record.HasVoxels)
        {
            load = BodySaves.BeginLoad(body, store.VoxelPath(record));
            if (load == null) Debug.LogWarning($"[Stardust] {rock.Id.Key}'s saved voxels are missing; it is generated again from its seed.");
        }

        go.transform.SetParent(container, true); // wakes it up
        rock.IsLive = true;
        rock.Live = streamed;
        rock.Body = body;
        rock.Load = load;
        rock.SpawnFrame = Time.frameCount;
        rock.ReadyCount = 0;
        rock.Ready = false;
        live.Add(rock);
        if (rock.Sector != null) { rock.Sector.LiveCount++; rock.Sector.Dirty = true; }
        PerfTrace.Note($"spawn {go.name}");
        return true;
    }

    /// <summary>Tells when a body is generated, meshed and showing (its stand-in then goes), and finishes saved loads.</summary>
    void PollBodies()
    {
        generating = 0;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            Rock rock = live[i];
            if (rock.Body == null)
            {
                // Destroyed behind our back: OnBodyGone has dealt with it if it was used up.
                live.RemoveAt(i);
                if (rock.Sector != null) { rock.Sector.LiveCount--; rock.Sector.Dirty = true; }
                rock.IsLive = false; rock.Live = null; rock.Body = null; rock.Ready = false;
                continue;
            }
            rock.Load?.Poll();
            if (rock.Ready) continue;
            generating++;
            bool settled = Time.frameCount > rock.SpawnFrame + 2 && (rock.Load == null || rock.Load.IsDone)
                           && !rock.Body.TryGetComponent(out BodyStandIn _) && BodySettled(rock.Body);
            rock.ReadyCount = settled ? rock.ReadyCount + 1 : 0;
            if (rock.ReadyCount >= ReadyFrames)
            {
                rock.Ready = true;
                PerfTrace.Note($"ready {rock.Body.name}");
                HitchLog.Tag("body ready");
                if (rock.Sector != null) rock.Sector.Dirty = true;
            }
        }
    }
}
