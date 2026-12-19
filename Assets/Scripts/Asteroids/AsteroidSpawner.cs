using System.Collections.Generic;
using Fraktalia.VoxelGen.Visualisation;
using Fraktalia.VoxelGen.World;
using UnityEngine;

/// <summary>
/// Stress test for the voxel generators: spawns Per Wave new asteroids every Interval seconds, at random
/// points within Radius of the centre, until Max Alive is reached.
///
/// Each asteroid is a copy of a template (by default, every moving asteroid in the scene when play starts)
/// with its own world seed, so it gets a new shape and new ore veins, and optionally a new palette. Copies
/// are taken from clean, inactive prototypes made at start, so it doesn't matter if a template is ground
/// away later. A prototype's hull pieces are removed: copied pieces would share the template's meshes
/// (see "Voxelica Stardust Edits.md", 2.7), and the hull builds its own.
/// </summary>
public class AsteroidSpawner : MonoBehaviour
{
    [Header("Waves")]
    [Tooltip("Start spawning when play starts. Otherwise use the component's context menu (Spawn Wave Now) or set Spawning.")]
    [SerializeField] bool spawning = true;
    [Tooltip("Asteroids per wave.")]
    [SerializeField, Range(1, 100)] int perWave = 5;
    [Tooltip("Seconds between waves.")]
    [SerializeField, Range(0.1f, 120f)] float interval = 5f;
    [Tooltip("Stop spawning while this many spawned asteroids exist. 0 = no limit.")]
    [SerializeField, Range(0, 2000)] int maxAlive = 100;

    [Header("Placement")]
    [Tooltip("Centre of the spawn sphere. Empty = this object.")]
    [SerializeField] Transform centre;
    [Tooltip("Asteroids appear at random points within this distance of the centre.")]
    [SerializeField, Range(1f, 2000f)] float radius = 80f;
    [Tooltip("Minimum gap between a new asteroid's centre and other bodies. A point that's too close is skipped.")]
    [SerializeField, Range(0f, 100f)] float minSpacing = 10f;

    [Header("Bodies")]
    [Tooltip("Asteroids to copy. Empty = every single-chunk body (every asteroid, not the planet) in the scene when play starts.")]
    [SerializeField] List<AsteroidBody> templates = new List<AsteroidBody>();
    [Tooltip("Give each copy a new random palette (same number of slots as its template).")]
    [SerializeField] bool randomPalette = true;
    [Tooltip("Random drift speed range, in units per second.")]
    [SerializeField] Vector2 speed = new Vector2(0f, 1.5f);
    [Tooltip("Random spin range, in degrees per second (per axis).")]
    [SerializeField] Vector2 spin = new Vector2(0f, 6f);
    [Tooltip("Seed for placement, palettes and shapes. 0 = different every run.")]
    [SerializeField] int seed;

    [Header("Readout")]
    [SerializeField] bool showOnScreen = false;
    [SerializeField] int alive;
    [SerializeField] int spawnedTotal;
    [Tooltip("Main-thread time of the last wave's spawn frame (copying and enabling). Generation happens over the frames after.")]
    [SerializeField] float lastWaveMs;
    [SerializeField] int skippedPoints;

    readonly List<GameObject> prototypes = new List<GameObject>();
    readonly List<AsteroidBody> spawned = new List<AsteroidBody>();
    readonly List<Vector3> occupied = new List<Vector3>();
    Transform holder, container;
    System.Random random;
    float timer;
    GUIStyle style;

    public bool Spawning { get => spawning; set => spawning = value; }
    public int Alive => alive;

    void Start()
    {
        random = new System.Random(seed != 0 ? seed : System.Environment.TickCount);

        // Prototypes live under an inactive holder, so nothing on them ever wakes up.
        holder = new GameObject("Asteroid Spawner Prototypes").transform;
        holder.gameObject.SetActive(false);
        container = new GameObject("Spawned Asteroids").transform;

        var sources = new List<AsteroidBody>(templates);
        if (sources.Count == 0)
            foreach (AsteroidBody body in FindObjectsByType<AsteroidBody>())
            {
                // Asteroids only: single-chunk bodies (a planet is many chunks).
                if (body.ChunksPerAxis <= 1) sources.Add(body);
            }
        foreach (AsteroidBody source in sources)
            if (source != null) prototypes.Add(MakePrototype(source));

        timer = 0f; // first wave straight away
    }

    GameObject MakePrototype(AsteroidBody source)
    {
        GameObject copy = Instantiate(source.gameObject, holder);
        copy.name = source.name;
        foreach (VoxelPiece piece in copy.GetComponentsInChildren<VoxelPiece>(true))
        {
            // Drop the references first: the meshes belong to the template.
            if (piece.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            if (piece.TryGetComponent(out MeshCollider collider)) collider.sharedMesh = null;
            piece.voxelMesh = null;
            DestroyImmediate(piece.gameObject);
        }
        return copy;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Spawner.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        spawned.RemoveAll(b => b == null); // ground away or removed
        alive = spawned.Count;

        if (!spawning || prototypes.Count == 0) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = interval;
        SpawnWave();
    }

    [ContextMenu("Spawn Wave Now")]
    public void SpawnWave()
    {
        if (!Application.isPlaying || prototypes.Count == 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        occupied.Clear();
        foreach (AsteroidBody body in spawned) if (body != null) occupied.Add(body.transform.position);
        Vector3 origin = centre != null ? centre.position : transform.position;

        int count = maxAlive > 0 ? Mathf.Min(perWave, maxAlive - spawned.Count) : perWave;
        for (int i = 0; i < count; i++)
        {
            if (!TryFindPoint(origin, out Vector3 position)) { skippedPoints++; continue; }
            occupied.Add(position);
            spawned.Add(Spawn(prototypes[random.Next(prototypes.Count)], position));
        }

        alive = spawned.Count;
        lastWaveMs = (float)clock.Elapsed.TotalMilliseconds;
    }

    bool TryFindPoint(Vector3 origin, out Vector3 position)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            position = origin + RandomInSphere() * radius;
            if (minSpacing <= 0f) return true;
            bool clear = !Physics.CheckSphere(position, minSpacing * 0.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int j = 0; clear && j < occupied.Count; j++)
                if ((occupied[j] - position).sqrMagnitude < minSpacing * minSpacing) clear = false;
            if (clear) return true;
        }
        position = default;
        return false;
    }

    AsteroidBody Spawn(GameObject prototype, Vector3 position)
    {
        spawnedTotal++;
        // Copied while inside the inactive holder, set up, then moved out, which wakes it up.
        GameObject copy = Instantiate(prototype, holder);
        copy.name = $"Spawned {spawnedTotal:000} ({prototype.name})";
        copy.transform.SetPositionAndRotation(position, Random3() );

        string worldSeed = $"spawn-{spawnedTotal}-{random.Next()}";
        foreach (WorldGenerator world in copy.GetComponentsInChildren<WorldGenerator>(true)) world.WorldSeed = worldSeed;

        if (randomPalette && copy.TryGetComponent(out AsteroidPalette palette))
        {
            // Same slot count as the template: its voxel dimensions and ore passes are set up for that many.
            int slots = palette.Count;
            for (int tries = 0; tries < 50; tries++)
            {
                palette.Randomize(random);
                if (palette.Count == slots) break;
            }
            if (palette.Count != slots) palette.Set(prototype.GetComponent<AsteroidPalette>().Slots);
        }

        AsteroidBody body = copy.GetComponent<AsteroidBody>();
        Vector3 velocity = RandomInSphere().normalized * Mathf.Lerp(speed.x, speed.y, (float)random.NextDouble());
        Vector3 spinDegrees = new Vector3(Signed(), Signed(), Signed()) * Mathf.Lerp(spin.x, spin.y, (float)random.NextDouble());
        body.SetStartMotion(velocity, spinDegrees);

        copy.transform.SetParent(container, true);
        return body;
    }

    [ContextMenu("Clear Spawned")]
    public void ClearSpawned()
    {
        foreach (AsteroidBody body in spawned) if (body != null) Destroy(body.gameObject);
        spawned.Clear();
        alive = 0;
    }

    Vector3 RandomInSphere()
    {
        while (true)
        {
            var v = new Vector3(Signed(), Signed(), Signed());
            if (v.sqrMagnitude <= 1f) return v;
        }
    }

    Quaternion Random3() => Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f);
    float Signed() => (float)random.NextDouble() * 2f - 1f;

    void OnDestroy()
    {
        if (holder != null) Destroy(holder.gameObject);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(centre != null ? centre.position : transform.position, radius);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileOnGUI = new Unity.Profiling.ProfilerMarker("Stardust.Spawner.OnGUI");
    void OnGUI()
    {
        if (!DebugReadout.Visible || !showOnScreen) return;
        using var profileOnGUI = ProfileOnGUI.Auto();
        style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.LowerRight, richText = true };
        string state = spawning ? (maxAlive > 0 && alive >= maxAlive ? "at max" : $"next in {Mathf.Max(0f, timer):0.0}s") : "paused";
        string text = $"<color=#9AA0AA>Spawned asteroids</color> {alive}{(maxAlive > 0 ? $"/{maxAlive}" : "")}  " +
                      $"<color=#9AA0AA>total</color> {spawnedTotal}  <color=#9AA0AA>last wave</color> {lastWaveMs:0.0} ms  <color=#9AA0AA>{state}</color>";
        GUI.Label(new Rect(Screen.width - 610, Screen.height - 48, 600, 22), text, style);
    }
}
