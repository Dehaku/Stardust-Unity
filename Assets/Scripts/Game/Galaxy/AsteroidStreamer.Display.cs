using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// The looks half of the streamer: the stand-in rocks (instanced, one batch per sector, rebuilt from galactic positions after the origin
/// shifts) and the F3 readout.
/// </summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>The stand-in mesh's average radius is a bit under 1; this scales a bounding radius to about the real body's size.</summary>
    const float StandInScale = 0.95f;
    /// <summary>Instances in one instanced draw call.</summary>
    const int InstancesPerCall = 1000;

    StandInSet standIns;
    static readonly Plane[] planes = new Plane[6];
    static readonly Dictionary<(int variant, ulong family), List<Matrix4x4>> groups = new Dictionary<(int, ulong), List<Matrix4x4>>();
    int standInsDrawn;
    int sectorsDrawn;

    // Frame times of the last frames (unscaled seconds), for the readout.
    readonly float[] frames = new float[240];
    int frameCount;
    float worstFrame;
    int slowFrames;
    GUIStyle style;
    string cachedReport = "";
    float reportAt = -1f;

    /// <summary>Asteroids that are stand-ins right now (known, not showing as a real body).</summary>
    public int StandInsKnown => Mathf.Max(0, rocks.Count - ReadyBodies);
    /// <summary>Stand-ins in the draw calls of the last frame (the ones in front of the camera).</summary>
    public int StandInsDrawn => standInsDrawn;

    void SampleFrame()
    {
        float dt = Time.unscaledDeltaTime;
        frames[frameCount++ % frames.Length] = dt;
        if (!initialised || frameCount < 120) return; // the first frames are the scene waking up
        worstFrame = Mathf.Max(worstFrame, dt);
        if (dt > 1f / 30f) slowFrames++;
    }

    /// <summary>Average, 99th-percentile and worst frame time of the last 240 frames, in milliseconds.</summary>
    public void FrameTimes(out float average, out float p99, out float worst)
    {
        int n = Mathf.Min(frameCount, frames.Length);
        average = p99 = worst = 0f;
        if (n == 0) return;
        var sorted = new float[n];
        Array.Copy(frames, sorted, n);
        Array.Sort(sorted);
        float sum = 0f;
        foreach (float f in sorted) sum += f;
        average = sum / n * 1000f;
        p99 = sorted[Mathf.Min(n - 1, (int)(n * 0.99f))] * 1000f;
        worst = sorted[n - 1] * 1000f;
    }

    /// <summary>Forgets the worst-frame and slow-frame counts (measuring a stretch of flight).</summary>
    public void ResetFrameStats()
    {
        worstFrame = 0f;
        slowFrames = 0;
        scanMsMax = spawnMsMax = unloadMsMax = drawMsMax = 0f;
    }

    // ------------------------------------------------------------------ stand-ins

    void DrawStandIns()
    {
        standInsDrawn = 0;
        sectorsDrawn = 0;
        if (!initialised) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        using var marker = DrawMarker.Auto();
        var clock = Stopwatch.StartNew();
        standIns ??= new StandInSet(standInMaterial);
        GeometryUtility.CalculateFrustumPlanes(cam, planes);

        foreach (Sector sector in sectors.Values)
        {
            if (!sector.Ready || sector.Rocks.Count == 0) continue;
            var bounds = new Bounds(WorldOrigin.ToUnity(GalacticPosition.CentreOf(sector.Key)), Vector3.one * (float)(GalacticPosition.SectorSize + 100.0));
            if (!GeometryUtility.TestPlanesAABB(planes, bounds)) continue;
            if (sector.Dirty || sector.BuiltVersion != originVersion) BuildBatches(sector);
            if (sector.Batches.Length == 0) continue;
            sectorsDrawn++;
            foreach (Batch batch in sector.Batches)
            {
                var parameters = new RenderParams(batch.Material)
                {
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds, layer = 0,
                };
                for (int start = 0; start < batch.Matrices.Length; start += InstancesPerCall)
                    Graphics.RenderMeshInstanced(parameters, batch.Mesh, 0, batch.Matrices, Mathf.Min(InstancesPerCall, batch.Matrices.Length - start), start);
                standInsDrawn += batch.Matrices.Length;
            }
        }
        DrawBigStandIns(cam);
        drawMs = (float)clock.Elapsed.TotalMilliseconds;
        workThisFrame += drawMs;
        drawMsMax = Mathf.Max(drawMsMax, drawMs);
    }

    /// <summary>Works out the sector's stand-in matrices from its rocks' galactic positions, grouped by rock shape and field.</summary>
    void BuildBatches(Sector sector)
    {
        sector.Dirty = false;
        sector.BuiltVersion = originVersion;
        foreach (List<Matrix4x4> list in groups.Values) list.Clear();
        var families = new Dictionary<(int, ulong), AsteroidFamily>();
        foreach (Rock rock in sector.Rocks)
        {
            if (rock.IsLive && rock.Ready) continue; // the real body is showing
            var key = (rock.Variant, rock.Family != null ? rock.Family.Id : 0UL);
            if (!groups.TryGetValue(key, out List<Matrix4x4> list)) groups[key] = list = new List<Matrix4x4>();
            families[key] = rock.Family;
            var rotation = new Quaternion(rock.Rotation.X, rock.Rotation.Y, rock.Rotation.Z, rock.Rotation.W);
            list.Add(Matrix4x4.TRS(WorldOrigin.ToUnity(rock.Position), rotation, Vector3.one * (rock.Radius * StandInScale)));
        }

        var batches = new List<Batch>();
        foreach (KeyValuePair<(int variant, ulong family), List<Matrix4x4>> group in groups)
        {
            if (group.Value.Count == 0) continue;
            batches.Add(new Batch
            {
                Mesh = standIns.MeshOf(group.Key.variant),
                Material = standIns.MaterialFor(families[group.Key]),
                Matrices = group.Value.ToArray(),
            });
        }
        sector.Batches = batches.ToArray();
    }

    // ------------------------------------------------------------------ readout

    void Readout()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f3Key.wasPressedThisFrame) { showReadout = !showReadout; DebugReadout.Visible = showReadout; }
    }

    /// <summary>The readout's text (also for scripted checks).</summary>
    public string Report()
    {
        var sb = new StringBuilder();
        if (!initialised) return "Asteroid streaming: waiting for the player and the first scene objects";
        GalacticPosition at = haveFocus ? focusAt : GalacticPosition.Zero;
        GalaxyField field = GalaxyLayout.FieldOfSector(seed, at.Sector);
        FrameTimes(out float avg, out float p99, out float worst);
        sb.AppendLine($"Galaxy seed {seed}");
        sb.AppendLine($"Sector {at.Sector}  at {at.Offset}");
        sb.AppendLine($"Origin sector {WorldOrigin.Origin.Sector}, {WorldOrigin.ShiftCount} shifts (last {WorldOrigin.LastShiftMs:0.0} ms)");
        sb.AppendLine(field != null ? $"In: {field.Family.Name}{(field.IsHome ? " (home field)" : "")}" : "In: empty space");
        sb.AppendLine($"Bodies: {live.Count} live ({ReadyBodies} showing), cap {LiveCap}");
        sb.AppendLine(WebShell.MemoryLine());
        sb.AppendLine($"Stand-ins: {StandInsDrawn} drawn of {StandInsKnown} in {sectors.Count} sectors ({sectorsDrawn} in view)");
        sb.AppendLine($"Moons and planets: {bigRocks.Count} known in {bigCells.Count} cells, {LiveBigBodies} live, {bigDrawn} drawn far; cells {bigMs:0.00} ms ({bigMsMax:0.0})");
        if (HomeParking.Active != null) sb.AppendLine($"Hand-placed: {HomeParking.Active.ParkedCount} parked of {HomeParking.Active.Tracked}, {HomeParking.Active.StandIns.Count} drawn far");
        sb.AppendLine($"Backlog: {PendingSectors} sectors, {loadQueue.Count} to load, {live.Count - ReadyBodies} generating");
        sb.AppendLine($"World: {records.RecordCount} changed, {records.ConsumedCount} used up{(records.Dirty ? " (unsaved)" : "")}");
        sb.AppendLine($"Made {spawnedTotal}, removed {unloadedTotal}, saved {savedTotal}, used up {consumedTotal}");
        sb.AppendLine($"Frame {avg:0.0} ms avg, {p99:0.0} p99, {worst:0.0} worst; {slowFrames} slow");
        if (HitchLog.LastLine.Length > 0) sb.AppendLine(HitchLog.LastLine);
        sb.Append($"Streamer ms: scan {scanMs:0.00} ({scanMsMax:0.0}), make {spawnMs:0.0} ({spawnMsMax:0.0}), remove {unloadMs:0.0} ({unloadMsMax:0.0}, destroy {destroyMsMax:0.0}), draw {drawMs:0.00} ({drawMsMax:0.0})");
        return sb.ToString();
    }

    void OnGUI()
    {
        if (!showReadout || !DebugReadout.Visible) return;
        style ??= new GUIStyle(GUI.skin.label) { fontSize = 12, richText = false, alignment = TextAnchor.UpperLeft };
        if (Time.unscaledTime >= reportAt) { cachedReport = Report(); reportAt = Time.unscaledTime + 0.2f; }
        var rect = new Rect(10f, 10f, 520f, 220f);
        GUI.Box(rect, GUIContent.none);
        GUI.Label(new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, rect.height - 8f), cachedReport, style);
    }
}
