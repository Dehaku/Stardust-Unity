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
/// a hull is rebuilding, and falls back toward the minimum while they're fast enough. Moving bodies
/// (asteroids) have small cells that rebuild quickly anyway, so their share is capped separately.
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
    [SerializeField, Range(0f, 100f)] float startBudget = 10f;
    [SerializeField, Range(0, 100)] int minBudget = 0;
    [SerializeField, Range(0, 100)] int maxBudget = 30;
    [Tooltip("Budget gained per second while frames are too slow.")]
    [SerializeField, Range(0.1f, 50f)] float raiseRate = 4f;
    [Tooltip("Budget shed per second while frames are fast enough.")]
    [SerializeField, Range(0.1f, 50f)] float lowerRate = 2f;
    [Tooltip("Only raise the budget while a hull is rebuilding. A slow frame with nothing rebuilding isn't something the budget can fix.")]
    [SerializeField] bool raiseOnlyWhileRebuilding = true;
    [Tooltip("Most budget a moving body (an asteroid) gets. Their cells are small and rebuild fast, so spreading gains little and the seams show most. Static bodies (the planet) get the full budget.")]
    [SerializeField, Range(0, 100)] int movingBodyMax = 0;

    [Header("Readout")]
    [SerializeField] bool showOnScreen = true;
    [SerializeField] float budget;
    [SerializeField] float smoothedFrameRate;
    [SerializeField] int hullsRebuilding;

    struct Entry { public ModularUniformVisualHull hull; public VoxelGenerator generator; public bool moving; }
    readonly List<Entry> entries = new List<Entry>();
    float smoothedFrameTime, refreshTimer;
    GUIStyle style;

    public float Budget => budget;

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
            BodyShape shape = hull.GetComponentInParent<BodyShape>();
            entries.Add(new Entry { hull = hull, generator = generator, moving = shape == null || !shape.IsStatic });
        }
    }

    void Update()
    {
        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer <= 0f) { refreshTimer = 1f; Refresh(); }

        // Smoothed frame time, so one slow frame doesn't swing the budget.
        float dt = Time.unscaledDeltaTime;
        smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, dt, 1f - Mathf.Exp(-dt / smoothing));
        smoothedFrameRate = 1f / Mathf.Max(smoothedFrameTime, 1e-5f);

        hullsRebuilding = 0;
        foreach (Entry e in entries)
            if (e.generator != null && e.generator.HullGeneratorsWorking) hullsRebuilding++;

        // Rise below the dead zone; ease back down whenever the target is met, so the budget keeps
        // looking for the smallest value that holds the frame rate (fewer seams); hold in between.
        if (smoothedFrameRate < targetFrameRate * (1f - tolerance) && (!raiseOnlyWhileRebuilding || hullsRebuilding > 0))
            budget += raiseRate * dt;
        else if (smoothedFrameRate >= targetFrameRate)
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
            int wanted = e.moving ? moving : full;
            if (e.hull.frameBudgetPerCell != wanted) e.hull.frameBudgetPerCell = wanted;
        }
    }

    void OnGUI()
    {
        if (!showOnScreen) return;
        style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.LowerRight, richText = true };
        string text = $"<color=#9AA0AA>Hull budget</color> {budget:0.0}  <color=#9AA0AA>({Mathf.Min(Mathf.RoundToInt(budget), movingBodyMax)} on asteroids)</color>   " +
                      $"{smoothedFrameRate:0} fps <color=#9AA0AA>/ {targetFrameRate:0}</color>   " +
                      $"<color=#9AA0AA>rebuilding</color> {hullsRebuilding}";
        GUI.Label(new Rect(Screen.width - 610, Screen.height - 28, 600, 22), text, style);
    }
}
