using System.Collections.Generic;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>
/// Adjusts Voxelica's hull Frame Budget Per Cell during play to hold a frame rate.
///
/// The budget is how many frames a hull rebuild may spread over. 0 finishes each rebuild inside one
/// frame: edits appear in one piece, but a big body (the planet) stalls the game while it rebuilds.
/// A higher budget keeps the frame rate up, but neighbouring cells update on different frames, so
/// see-through seams flash along cell borders while a body is being ground.
///
/// So the budget follows the frame rate, slowly: it rises while frames are slower than the target and
/// hull rebuilding is a real part of why (Voxelica's hull work, measured, takes at least Min Hull Share of
/// the frame), and falls back toward the minimum otherwise. Small bodies (single-chunk asteroids) have
/// small cells that rebuild quickly anyway, so their share is capped separately.
///
/// The hull share matters: frames can be slow for other reasons (physics after a split, say), and a bigger
/// budget can't help those. It only makes every rebuild take longer, which once kept split halves showing
/// their old, uncut meshes (and colliding with them) for minutes.
/// </summary>
public class HullBudgetController : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Frame rate to hold. At or above it the budget eases back toward Min Budget; below the dead zone it rises.")]
    [SerializeField, Range(20f, 240f)] float targetFrameRate = 60f;
    [Tooltip("Dead zone below the target, as a fraction of it (0.1 at 60 fps = 54-60 fps). Inside it the budget holds still.")]
    [SerializeField, Range(0f, 0.5f)] float tolerance = 0.1f;
    [Tooltip("Seconds the frame time is averaged over before it's compared with the target. Longer is calmer but slower to react.")]
    [SerializeField, Range(0.1f, 10f)] float smoothing = 1f;

    [Header("Budget")]
    [Tooltip("Budget when play starts.")]
    [SerializeField, Range(0f, 100f)] float startBudget = 2f;
    [SerializeField, Range(0, 100)] int minBudget = 0;
    [Tooltip("Most frames one batch of cells may be spread over. Voxelica meshes one chunk at a time, so this also caps rebuild speed: at 30, a planet split took tens of seconds to rebuild; at 4, several times faster, with somewhat bigger single-frame spikes.")]
    [SerializeField, Range(0, 100)] int maxBudget = 4;
    [Tooltip("Budget gained per second while frames are too slow.")]
    [SerializeField, Range(0.1f, 50f)] float raiseRate = 4f;
    [Tooltip("Budget shed per second while frames are fast enough.")]
    [SerializeField, Range(0.1f, 50f)] float lowerRate = 2f;
    [Tooltip("Only raise the budget while a hull is rebuilding. A slow frame with nothing rebuilding isn't something the budget can fix.")]
    [SerializeField] bool raiseOnlyWhileRebuilding = true;
    [Tooltip("Only raise the budget when Voxelica's hull work takes at least this fraction of the frame. Below it the frames are slow for some other reason, and the budget eases back down instead (so rebuilds finish sooner).")]
    [SerializeField, Range(0f, 1f)] float minHullShare = 0.2f;
    [Tooltip("Most budget a small body (a single-chunk asteroid) gets. Their cells are small and rebuild fast, so spreading gains little and the seams show most. Bodies of several chunks (the planet) get the full budget.")]
    [SerializeField, Range(0, 100)] int movingBodyMax = 0;
    [Tooltip("Frames a batch of cells may spread over on a body that is still behind its stand-in (generating and meshing for the first time). Nothing of it shows yet, so seams don't matter and a slow rebuild costs nothing; but with a small budget the main thread stands waiting for the work on other threads, which for a moon or a planet is 50 to 100 ms in one frame.")]
    [SerializeField, Range(0, 100)] int loadingBudget = 24;

    [Header("Readout")]
    [SerializeField] bool showOnScreen = false;
    [SerializeField] float budget;
    [SerializeField] float smoothedFrameRate;
    [SerializeField] int hullsRebuilding;
    [Tooltip("Main-thread milliseconds per frame in Voxelica's tree and hull updates (smoothed).")]
    [SerializeField] float hullMs;

    Unity.Profiling.ProfilerRecorder hullRecorder;

    struct Entry { public ModularUniformVisualHull hull; public VoxelGenerator generator; public bool moving; public BodyStandIn standIn; }
    readonly List<Entry> entries = new List<Entry>();
    float smoothedFrameTime, refreshTimer;
    GUIStyle style;

    public float Budget => budget;
    static HullBudgetController active;

    void OnEnable()
    {
        useGUILayout = false; // its OnGUI uses no GUILayout; with layout on, IMGUI made garbage for it every frame even with the readout hidden
        active = this;
        hullRecorder = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "Voxelica.TreesAndHulls");
    }

    void OnDisable()
    {
        if (active == this) active = null;
        hullRecorder.Dispose();
    }

    /// <summary>A body has just been made (AsteroidBody.Start): its hulls get the loading budget at once, not at the next refresh, so even their first cells are spread over frames.</summary>
    public static void Adopt(AsteroidBody body)
    {
        if (active == null || body == null) return;
        active.Refresh();
        active.Apply();
    }

    void Start()
    {
        budget = Mathf.Clamp(startBudget, minBudget, maxBudget);
        smoothedFrameTime = 1f / targetFrameRate;
        Refresh();
        Apply();
    }

    void OnValidate()
    {
        if (maxBudget < minBudget) maxBudget = minBudget;
    }

    // Bodies come and go (generated, ground away), so the hull list is refreshed now and then.
    void Refresh()
    {
        entries.Clear();
        foreach (ModularUniformVisualHull hull in FindObjectsByType<ModularUniformVisualHull>())
        {
            VoxelGenerator generator = hull.GetComponentInParent<VoxelGenerator>();
            AsteroidBody body = hull.GetComponentInParent<AsteroidBody>();
            entries.Add(new Entry { hull = hull, generator = generator, moving = body == null || body.ChunksPerAxis <= 1, standIn = body != null ? body.GetComponent<BodyStandIn>() : null });
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.HullBudget.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer <= 0f) { refreshTimer = 1f; Refresh(); }

        // Smoothed frame time, so one slow frame doesn't swing the budget.
        float dt = Time.unscaledDeltaTime;
        smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, dt, 1f - Mathf.Exp(-dt / smoothing));
        smoothedFrameRate = 1f / Mathf.Max(smoothedFrameTime, 1e-5f);

        hullsRebuilding = 0;
        foreach (Entry e in entries)
            if (e.generator != null && e.generator.HullGeneratorsWorking) hullsRebuilding++;

        // Voxelica's hull work this frame (the marker is a Stardust edit in VoxelGenerator.Update).
        // Waiting for a job inside the marker isn't work a bigger budget would spread.
        float hullNow = hullRecorder.Valid ? Mathf.Max(0f, hullRecorder.LastValue * 1e-6f - StardustBudget.HullWaitMs) : 0f;
        hullMs = Mathf.Lerp(hullMs, hullNow, 1f - Mathf.Exp(-dt / smoothing));
        float hullShare = hullMs / Mathf.Max(smoothedFrameTime * 1000f, 1e-3f);
        bool hullsMatter = !hullRecorder.Valid || hullShare >= minHullShare;

        // Rise below the dead zone when the hulls are a real part of the frame; ease back down whenever the
        // target is met or the hulls aren't what's slow, so the budget keeps looking for the smallest value that
        // holds the frame rate (fewer seams, quicker rebuilds); hold in between.
        bool slow = smoothedFrameRate < targetFrameRate * (1f - tolerance);
        if (slow && hullsMatter && (!raiseOnlyWhileRebuilding || hullsRebuilding > 0))
            budget += raiseRate * dt;
        else if (smoothedFrameRate >= targetFrameRate || !hullsMatter)
            budget -= lowerRate * dt;
        budget = Mathf.Clamp(budget, minBudget, maxBudget);

        Apply();
    }

    // Voxelica reads the budget when it starts each batch of cells, so a change applies from the next batch.
    void Apply()
    {
        int full = Mathf.RoundToInt(budget);
        int moving = Mathf.Min(full, movingBodyMax);
        foreach (Entry e in entries)
        {
            if (e.hull == null) continue;
            int wanted = e.standIn != null ? loadingBudget : e.moving ? moving : full; // a destroyed stand-in reads as null: the body is showing
            if (e.hull.frameBudgetPerCell != wanted) e.hull.frameBudgetPerCell = wanted;
            if (e.generator != null) e.generator.Urgent = e.standIn == null; // on screen: its hulls go before those of bodies still loading
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileOnGUI = new Unity.Profiling.ProfilerMarker("Stardust.HullBudget.OnGUI");
    void OnGUI()
    {
        if (!DebugReadout.Visible || !showOnScreen) return;
        using var profileOnGUI = ProfileOnGUI.Auto();
        style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.LowerRight, richText = true };
        string text = $"<color=#9AA0AA>Hull budget</color> {budget:0.0}  <color=#9AA0AA>({Mathf.Min(Mathf.RoundToInt(budget), movingBodyMax)} on asteroids)</color>   " +
                      $"{smoothedFrameRate:0} fps <color=#9AA0AA>/ {targetFrameRate:0}</color>   " +
                      $"<color=#9AA0AA>rebuilding</color> {hullsRebuilding}  <color=#9AA0AA>hulls</color> {hullMs:0.0} ms";
        GUI.Label(new Rect(Screen.width - 610, Screen.height - 28, 600, 22), text, style);
    }
}
