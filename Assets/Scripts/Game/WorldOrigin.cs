using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The floating origin (see CLAUDE.md, Floating origin). Unity positions are metres from Origin, a GalacticPosition. When the focus (the
/// player's ship, or the main camera when there is none) gets more than FloatingOrigin.ShiftDistance from the origin along any axis, the origin
/// moves to the centre of the focus's sector, and at the start of the next physics step (the first FixedUpdate) everything in Unity moves by the
/// same delta. Shifting there, where rendering and physics agree on where interpolated bodies are, keeps the ship from hitching:
///  1. every root object of every loaded scene, DontDestroyOnLoad included (screen-space canvases stay where they are, also those under a root);
///  2. the particles of world-space particle systems, and the points of trail renderers and world-space line renderers;
///  3. Physics.SyncTransforms, so physics sees the new positions at once; interpolated rigidbodies are teleported so they don't streak;
///  4. Shifted(delta) is raised: anything holding a world position adds delta to it.
/// It installs itself before the first scene loads, so every scene has one.
/// </summary>
[DefaultExecutionOrder(-10000)]
public class WorldOrigin : MonoBehaviour
{
    /// <summary>The galactic position at Unity's (0,0,0).</summary>
    public static GalacticPosition Origin { get; private set; } = GalacticPosition.Zero;

    /// <summary>Raised right after a shift with the amount added to every Unity position (new = old + delta).</summary>
    public static event Action<Vector3> Shifted;

    /// <summary>Move the origin automatically as the focus travels. Off for tests that need fixed coordinates (the precision test).</summary>
    public static bool AutoShift = true;

    /// <summary>What the origin follows. Null means the player's ship, or the main camera when there is no ship.</summary>
    public static Transform Focus;

    public static int ShiftCount { get; private set; }
    /// <summary>Main-thread milliseconds the last shift took.</summary>
    public static float LastShiftMs { get; private set; }
    /// <summary>Unity's frame count when the last shift happened.</summary>
    public static int LastShiftFrame { get; private set; } = -1;

    static readonly List<GameObject> roots = new List<GameObject>();
    static ParticleSystem.Particle[] particles = new ParticleSystem.Particle[256];
    static WorldOrigin instance;
    static GalacticPosition? pending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Origin = GalacticPosition.Zero;
        Shifted = null;
        AutoShift = true;
        Focus = null;
        ShiftCount = 0;
        LastShiftMs = 0f;
        LastShiftFrame = -1;
        instance = null;
        pending = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("World Origin");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<WorldOrigin>();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>
    /// A scene is laid out round galactic zero, so a newly loaded one starts there, whatever place the last game was left at (its stations would stand
    /// beside that place otherwise). This comes before every Start, so before the game asks for the origin to be where its ship is.
    /// </summary>
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        Origin = GalacticPosition.Zero;
        pending = null;
    }

    /// <summary>A galactic position's place in Unity.</summary>
    public static Vector3 ToUnity(GalacticPosition position) => ToVector3(position - Origin);

    /// <summary>The galactic position of a place in Unity.</summary>
    public static GalacticPosition ToGalactic(Vector3 unity) => Origin + ToDouble3(unity);

    public static Vector3 ToVector3(Double3 d) => new Vector3((float)d.X, (float)d.Y, (float)d.Z);
    public static Double3 ToDouble3(Vector3 v) => new Double3(v.x, v.y, v.z);

    /// <summary>The transform the origin follows right now (see Focus), or null.</summary>
    public static Transform CurrentFocus
    {
        get
        {
            if (Focus != null) return Focus;
            if (Pilot.Ship != null) return Pilot.Ship.transform;
            Camera cam = Camera.main;
            return cam != null ? cam.transform : null;
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.WorldOrigin.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (pending is GalacticPosition requested)
        {
            pending = null;
            Apply(requested);
            return;
        }
        if (!AutoShift) return;
        Transform focus = CurrentFocus;
        if (focus == null) return;
        Vector3 at = focus.TryGetComponent(out Rigidbody body) ? body.position : focus.position;
        if (FloatingOrigin.ShouldShift(ToDouble3(at))) Apply(FloatingOrigin.NewOrigin(ToGalactic(at)));
    }

    /// <summary>
    /// For testing a system against a shift (CLAUDE.md, rule 10): moves the origin by this many metres at the next physics step, so everything in Unity moves
    /// by minus that. The origin is then off its sector centre until the next automatic shift puts it back; keep the move under about 1 km so the
    /// focus stays inside the shift distance. Call it while the system is busy (beams locked, drones flying, effects playing).
    /// </summary>
    public static void ForceShift(Vector3 originMove) => MoveOrigin((pending ?? Origin) + ToDouble3(originMove));

    /// <summary>
    /// Moves the origin to a galactic position, and everything in Unity with it, at the start of the next physics step (within one fixed time
    /// step). Use it for jumps such as the warp drive, and to place the origin when a game loads.
    /// </summary>
    public static void MoveOrigin(GalacticPosition newOrigin) => pending = newOrigin;

    static void Apply(GalacticPosition newOrigin)
    {
        Vector3 delta = ToVector3(FloatingOrigin.Delta(Origin, newOrigin));
        Origin = newOrigin;
        if (delta == Vector3.zero) return;
        Stopwatch watch = Stopwatch.StartNew();

        // Interpolated bodies: teleporting (setting Rigidbody.position) instead of only moving the transform keeps the interpolation
        // from sliding the body across the gap over the next frames.
        Rigidbody[] bodies = FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude);
        var teleport = new List<(Rigidbody body, Vector3 position)>();
        foreach (Rigidbody body in bodies)
            if (body.interpolation != RigidbodyInterpolation.None) teleport.Add((body, body.position + delta));

        FindNestedCanvases();
        for (int s = 0; s < SceneManager.sceneCount; s++) MoveRoots(SceneManager.GetSceneAt(s), delta);
        if (instance != null) MoveRoots(instance.gameObject.scene, delta); // DontDestroyOnLoad
        foreach (var (canvas, position) in nestedCanvases) canvas.position = position;
        nestedCanvases.Clear();

        foreach (var (body, position) in teleport)
        {
            body.position = position;
            body.transform.position = position;
        }

        ShiftEffects(delta);
        Physics.SyncTransforms();

        ShiftCount++;
        LastShiftFrame = Time.frameCount;
        HitchLog.Tag("origin shift");
        // One that throws must not leave the ones after it at their old places.
        if (Shifted != null)
            foreach (Delegate each in Shifted.GetInvocationList())
            {
                try { ((Action<Vector3>)each)(delta); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        LastShiftMs = (float)watch.Elapsed.TotalMilliseconds;
    }

    static readonly List<(Transform canvas, Vector3 position)> nestedCanvases = new List<(Transform, Vector3)>();

    /// <summary>
    /// The screen-space canvases that hang under a moved root (every window's does), and where they are. Unity puts such a canvas back only when it next
    /// draws, so without this a window placed in the shift's own frame measured itself against a canvas kilometres away and stayed off the screen: a game
    /// loaded far from home had no menus, and a window open out of sight kept the tools from firing.
    /// </summary>
    static void FindNestedCanvases()
    {
        nestedCanvases.Clear();
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            Transform parent = canvas.transform.parent;
            if (parent == null || canvas.renderMode == RenderMode.WorldSpace || parent.GetComponentInParent<Canvas>(true) != null) continue;
            nestedCanvases.Add((canvas.transform, canvas.transform.position));
        }
    }

    static void MoveRoots(Scene scene, Vector3 delta)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        scene.GetRootGameObjects(roots);
        foreach (GameObject root in roots)
        {
            // A screen-space canvas is laid out by its camera or the screen, not by its position.
            if (root.TryGetComponent(out Canvas canvas) && canvas.renderMode != RenderMode.WorldSpace) continue;
            root.transform.position += delta;
        }
        roots.Clear();
    }

    static void ShiftEffects(Vector3 delta)
    {
        foreach (ParticleSystem ps in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
        {
            if (ps.main.simulationSpace != ParticleSystemSimulationSpace.World) continue;
            int count = ps.particleCount;
            if (count == 0) continue;
            if (particles.Length < count) particles = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(count)];
            count = ps.GetParticles(particles, count);
            for (int i = 0; i < count; i++) particles[i].position += delta;
            ps.SetParticles(particles, count);
        }

        foreach (TrailRenderer trail in FindObjectsByType<TrailRenderer>(FindObjectsInactive.Exclude))
        {
            int count = trail.positionCount;
            if (count == 0) continue;
            var points = new Vector3[count]; // exact size: SetPositions takes the whole array
            count = trail.GetPositions(points);
            for (int i = 0; i < count; i++) points[i] += delta;
            trail.SetPositions(points);
        }

        foreach (LineRenderer line in FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude))
        {
            if (!line.useWorldSpace) continue;
            int count = line.positionCount;
            if (count == 0) continue;
            var points = new Vector3[count];
            count = line.GetPositions(points);
            for (int i = 0; i < count; i++) points[i] += delta;
            line.SetPositions(points);
        }
    }
}
