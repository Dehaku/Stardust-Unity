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
    /// <summary>Instances in one instanced draw call: the same as forcemaxcount in StandInRock.shader (a sector holds about 50 rocks in 4 shapes, the
    /// densest a few hundred, so it adds few calls; a bigger number makes the web's shader compile slower).</summary>
    const int InstancesPerCall = 64;
    /// <summary>How long a stand-in takes to dither out once its real body shows.</summary>
    const float StandInFadeSeconds = 0.5f;
    /// <summary>Most rocks whose colour is worked out in one batch build (the rest use their field's colour until the next frame's rebuild).</summary>
    const int ColoursPerBuild = 300;

    StandInSet standIns;
    static readonly Plane[] planes = new Plane[6];
    static readonly List<Matrix4x4>[] groupMatrices = NewLists<Matrix4x4>();
    static readonly List<Vector4>[] groupColours = NewLists<Vector4>();
    static readonly List<Rock>[] groupRocks = NewLists<Rock>();
    /// <summary>Batches no sector uses any more, with their arrays (InstancesPerCall long; a call draws Count of them) and property block.</summary>
    readonly Stack<Batch> batchPool = new Stack<Batch>();
    readonly List<Batch> batchScratch = new List<Batch>();
    readonly List<Rock> fading = new List<Rock>();
    readonly Dictionary<ulong, Vector4> familyColours = new Dictionary<ulong, Vector4>();
    int standInsDrawn;
    int sectorsDrawn;

    static List<T>[] NewLists<T>()
    {
        var lists = new List<T>[StandInSet.Variants];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<T>();
        return lists;
    }

    // Frame times of the last frames (unscaled seconds), for the readout.
    readonly float[] frames = new float[240];
    int frameCount;
    float worstFrame;
    int slowFrames;
    Canvas readoutCanvas;
    TMPro.TMP_Text readoutText;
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
        long clockStart = Stopwatch.GetTimestamp();
        standIns ??= new StandInSet(standInMaterial);
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        StepFades();
        Material material = standIns.Rock;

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
                if (batch.BlockDirty) { batch.Block.SetVectorArray(StandInSet.ColourId, batch.Colours); batch.BlockDirty = false; }
                var parameters = new RenderParams(material)
                {
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds, layer = 0, matProps = batch.Block,
                };
                Graphics.RenderMeshInstanced(parameters, batch.Mesh, 0, batch.Matrices, batch.Count);
                standInsDrawn += batch.Count;
            }
        }
        DrawBigStandIns(cam);
        drawMs = (float)((Stopwatch.GetTimestamp() - clockStart) * 1000.0 / Stopwatch.Frequency);
        workThisFrame += drawMs;
        drawMsMax = Mathf.Max(drawMsMax, drawMs);
    }

    /// <summary>
    /// Works out the sector's stand-in matrices (from its rocks' galactic positions) and colours, grouped by rock shape and split into calls.
    /// A rock whose real body is showing is left out, unless it is still fading out (see StepFades).
    /// </summary>
    void BuildBatches(Sector sector)
    {
        sector.Dirty = false;
        sector.BuiltVersion = originVersion;
        foreach (Batch old in sector.Batches) batchPool.Push(old); // its arrays and block are used again (no garbage on a rebuild)
        foreach (Rock rock in sector.Rocks) rock.Chunk = null;
        for (int v = 0; v < StandInSet.Variants; v++) { groupMatrices[v].Clear(); groupColours[v].Clear(); groupRocks[v].Clear(); }

        int budget = ColoursPerBuild;
        bool deferred = false;
        foreach (Rock rock in sector.Rocks)
        {
            if (rock.IsLive && rock.Ready) // the real body is showing: its stand-in only stays while it dithers out
            {
                if (!rock.StandSeen || rock.StandAlpha <= 0f) continue;
                if (!rock.Fading) { rock.Fading = true; fading.Add(rock); }
            }
            else { rock.StandAlpha = 1f; rock.StandSeen = true; }

            Vector4 colour = StandColourOf(rock, ref budget);
            if (!rock.HasStandColour) deferred = true;
            colour.w = rock.StandAlpha;
            var rotation = new Quaternion(rock.Rotation.X, rock.Rotation.Y, rock.Rotation.Z, rock.Rotation.W);
            int variant = rock.Variant;
            groupMatrices[variant].Add(Matrix4x4.TRS(WorldOrigin.ToUnity(rock.Position), rotation, Vector3.one * (rock.Radius * StandInScale)));
            groupColours[variant].Add(colour);
            groupRocks[variant].Add(rock);
        }
        if (deferred) sector.Dirty = true; // some colours are a field's average for now: build again next frame with the rest of the budget

        List<Batch> batches = batchScratch;
        batches.Clear();
        for (int v = 0; v < StandInSet.Variants; v++)
        {
            int total = groupMatrices[v].Count;
            for (int start = 0; start < total; start += InstancesPerCall)
            {
                int count = Mathf.Min(InstancesPerCall, total - start);
                Batch batch = batchPool.Count > 0 ? batchPool.Pop()
                    : new Batch { Matrices = new Matrix4x4[InstancesPerCall], Colours = new Vector4[InstancesPerCall], Block = new MaterialPropertyBlock() };
                batch.Mesh = standIns.MeshOf(v);
                batch.Count = count;
                batch.BlockDirty = false;
                groupMatrices[v].CopyTo(start, batch.Matrices, 0, count);
                groupColours[v].CopyTo(start, batch.Colours, 0, count);
                batch.Block.SetVectorArray(StandInSet.ColourId, batch.Colours);
                for (int i = 0; i < count; i++)
                {
                    Rock rock = groupRocks[v][start + i];
                    rock.Chunk = batch;
                    rock.ChunkIndex = i;
                }
                batches.Add(batch);
            }
        }
        if (sector.Batches.Length == batches.Count) batches.CopyTo(sector.Batches);
        else sector.Batches = batches.ToArray();
    }

    /// <summary>
    /// Fades the stand-ins of rocks whose real body is showing out over StandInFadeSeconds (dithered by the shader), by writing the instance's
    /// visibility into its batch's colour array: no rebuild, no allocation. The body is fully solid underneath, so the two overlap briefly.
    /// A rock whose body went away again snaps back to a solid stand-in.
    /// </summary>
    void StepFades()
    {
        if (fading.Count == 0) return;
        float step = Time.unscaledDeltaTime / StandInFadeSeconds;
        for (int i = fading.Count - 1; i >= 0; i--)
        {
            Rock rock = fading[i];
            bool done = false;
            if (rock.Sector == null) done = true; // removed
            else if (!(rock.IsLive && rock.Ready)) { rock.StandAlpha = 1f; rock.Sector.Dirty = true; done = true; }
            else
            {
                rock.StandAlpha = Mathf.Max(0f, rock.StandAlpha - step);
                if (rock.StandAlpha <= 0f) { rock.Sector.Dirty = true; done = true; } // the rebuild leaves it out
            }
            Batch chunk = rock.Chunk;
            if (chunk != null && rock.ChunkIndex < chunk.Count)
            {
                chunk.Colours[rock.ChunkIndex].w = rock.StandAlpha;
                chunk.BlockDirty = true;
            }
            if (done) { rock.Fading = false; fading.RemoveAt(i); }
        }
    }

    /// <summary>How visible a big (moon or planet) stand-in is this frame: solid unless its body shows, then dithered out over StandInFadeSeconds.</summary>
    static float BigStandAlpha(Rock rock, float step)
    {
        if (!(rock.IsLive && rock.Ready)) { rock.StandSeen = true; return rock.StandAlpha = 1f; }
        if (!rock.StandSeen) return 0f;
        return rock.StandAlpha = Mathf.Max(0f, rock.StandAlpha - step);
    }

    /// <summary>
    /// The colour a rock's stand-in is drawn in (linear rgb), from what its body will be made of (its saved spec, or the generator's makeup).
    /// Worked out once and kept. With no budget left it answers with the field's average instead and leaves HasStandColour false, so the caller builds again.
    /// </summary>
    Vector4 StandColourOf(Rock rock, ref int budget)
    {
        if (rock.HasStandColour) return rock.StandColour;
        if (budget <= 0) return FamilyStandColour(rock.Family);
        budget--;
        float r, g, b;
        BodySpec spec = rock.Record?.Spec;
        if (spec != null && spec.palette != null && spec.palette.Length > 0) StandInLook.Colour(spec.palette, spec.richness, out r, out g, out b);
        else if (rock.HasSource && rock.Source.Family != null) StandInLook.Colour(rock.Source.Makeup(), out r, out g, out b);
        else { rock.StandColour = rock.Family != null ? FamilyStandColour(rock.Family) : StandInSet.NeutralColour; rock.HasStandColour = true; return rock.StandColour; }
        rock.StandColour = new Vector4(r, g, b, 1f);
        rock.HasStandColour = true;
        return rock.StandColour;
    }

    Vector4 FamilyStandColour(AsteroidFamily family)
    {
        if (family == null) return StandInSet.NeutralColour;
        if (familyColours.TryGetValue(family.Id, out Vector4 known)) return known;
        StandInLook.Colour(family, out float r, out float g, out float b);
        return familyColours[family.Id] = new Vector4(r, g, b, 1f);
    }

    // ------------------------------------------------------------------ readout

    void Readout()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f3Key.wasPressedThisFrame) { DebugReadout.Visible = !DebugReadout.Visible; showReadout = DebugReadout.Visible; }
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

    /// <summary>The F3 readout, drawn by a canvas label that is only rebuilt when its text changes (five times a second). IMGUI drew it
    /// before and made about 10 KB of garbage every frame, which the web build's slow GC turned into hitches.</summary>
    void UpdateReadout()
    {
        bool show = DebugReadout.Visible;
        if (readoutCanvas == null)
        {
            if (!show) return;
            var go = new GameObject("F3 Readout");
            go.transform.SetParent(transform, false);
            readoutCanvas = go.AddComponent<Canvas>();
            readoutCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            readoutCanvas.sortingOrder = 200;
            var root = (RectTransform)go.transform;
            RectTransform box = Ui.Node("Box", root);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0f, 1f);
            box.anchoredPosition = new Vector2(10f, -10f);
            box.sizeDelta = new Vector2(520f, 220f);
            Ui.Flat(box, new Color(0f, 0f, 0f, 0.55f));
            readoutText = Ui.Label(box, "", 12f, Color.white, UiWeight.Medium, TMPro.TextAlignmentOptions.TopLeft);
            readoutText.richText = false;
            readoutText.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            readoutText.overflowMode = TMPro.TextOverflowModes.Truncate;
            readoutText.rectTransform.anchorMin = Vector2.zero;
            readoutText.rectTransform.anchorMax = Vector2.one;
            readoutText.rectTransform.offsetMin = new Vector2(8f, 4f);
            readoutText.rectTransform.offsetMax = new Vector2(-8f, -4f);
        }
        if (readoutCanvas.gameObject.activeSelf != show) readoutCanvas.gameObject.SetActive(show);
        if (!show) return;
        if (Time.unscaledTime < reportAt) return;
        reportAt = Time.unscaledTime + 0.2f;
        string report = Report();
        if (report != cachedReport) { cachedReport = report; readoutText.text = report; }
    }
}
