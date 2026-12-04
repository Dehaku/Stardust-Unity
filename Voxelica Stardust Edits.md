# Voxelica Stardust Edits

Changes we've made to the Voxelica asset (`Assets/Fraktalia`), and the Voxelica behaviours our own
code works around. When the asset is updated, re-apply section 1, then check that everything in
section 2 still holds.

Every in-asset edit is marked with a `// Stardust edit:` comment, so you can find them all with a search for
`Stardust edit` under `Assets/Fraktalia`.

Asset version: Voxelica V2, imported 2026-11-01.

---

## 1. Edits inside the asset (re-apply after an update)

### 1.1 Skip convex colliders that PhysX can't build

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/Visualisation/VoxelPiece.cs`, method `EnableCollision`,
plus a new static helper `IsFlat` beside it.

**Why:**
- **The errors:** PhysX can't build a convex hull from a mesh that's a sliver (fewer than 4 triangles) or flat. For each one it logs `QuickHullConvexHullLib::findSimplex: Simplex input points appers to be coplanar` and `Failed to create Convex Mesh`.
- **When they happen:** hull cells that hold only a tiny bit of rock, or only the flat face left by the F cross-section cut.
- **Why it's safe to skip them:** the game kept running and the neighbouring cells still collide, so a flat or sliver piece just gets no collider instead of an error.
- **Non-convex bodies are unaffected:** the planet's colliders follow the exact mesh, so the check only applies when the collider is convex.

**Change:** before assigning the mesh to the MeshCollider, skip it when the collider is convex and the mesh is
a sliver or flat:

```csharp
public void EnableCollision(bool enable)
{
    // Stardust edit: PhysX can't build a convex hull from slivers (under 4 triangles, or flat) and logs an error for each one.
    // Flat pieces at any angle happen where a straight cut runs through a hull cell; the neighbouring cells still collide.
    bool convexSliver = meshcollider.convex &&
        (voxelMesh.vertexCount < 12 || Mathf.Min(voxelMesh.bounds.extents.x, Mathf.Min(voxelMesh.bounds.extents.y, voxelMesh.bounds.extents.z)) < 0.01f || IsFlat(voxelMesh));
    if (enable && !convexSliver && voxelMesh.bounds.extents.sqrMagnitude > 0.01 && voxelMesh.vertexCount > 0)
    {
        meshcollider.sharedMesh = voxelMesh;
    }
    else
    {
        meshcollider.sharedMesh = null;
    }
}

static readonly System.Collections.Generic.List<Vector3> flatTestVertices = new System.Collections.Generic.List<Vector3>();

// Stardust edit: true when every vertex lies within a centimetre of one plane, whatever its angle.
static bool IsFlat(Mesh mesh)
{
    mesh.GetVertices(flatTestVertices);
    int count = flatTestVertices.Count;
    if (count < 4) return true;
    Vector3 a = flatTestVertices[0], b = a, c = a;
    float best = 0f;
    for (int i = 1; i < count; i++) { float d = (flatTestVertices[i] - a).sqrMagnitude; if (d > best) { best = d; b = flatTestVertices[i]; } }
    Vector3 ab = b - a;
    best = 0f;
    for (int i = 1; i < count; i++) { float d = Vector3.Cross(ab, flatTestVertices[i] - a).sqrMagnitude; if (d > best) { best = d; c = flatTestVertices[i]; } }
    Vector3 normal = Vector3.Cross(ab, c - a);
    if (normal.sqrMagnitude < 1e-10f) return true; // all on a line
    normal.Normalize();
    for (int i = 0; i < count; i++) if (Mathf.Abs(Vector3.Dot(flatTestVertices[i] - a, normal)) > 0.01f) return false;
    return true;
}
```

In the original, the `if` only checked `enable`, the bounds size and `vertexCount > 0`.

**Check after re-applying:** press F on a few asteroids in play mode. The console should show no PhysX convex hull errors.

### 1.2 Don't auto-load worlds while entering Play mode

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/WorldGenerator/WorldGenerator.cs`, method `EditorUpdate`
(inside `#if UNITY_EDITOR`).

**Why:**
- **The cause:** when Play is pressed, Unity cleans the generators up before the domain reload. The World Generator's edit-mode auto-load could then run once more in that gap and allocate native memory.
- **The symptom:** the reload reported that memory as leaked.

**Change:** one early return, added straight after the existing `if (Application.isPlaying) return;`:

```csharp
if (Application.isPlaying) return;
// Stardust edit: once Play is pressed the generators have already been cleaned up for the domain reload;
// auto-loading again here allocates native memory that the reload then reports as leaked.
if (EditorApplication.isPlayingOrWillChangePlaymode) return;
```

**Check after re-applying:** enter and exit Play mode a few times. No new native-leak warnings should appear.
The single "Leak Detected: 1 individual allocation" warning from the scratch memory is a known, separate one we decided to leave.

### 1.3 Multi Texture V2: run the material job in parallel and don't block on it

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/Visualisation/Consolidated/SurfaceModifier/SurfaceModifier_MultiTexture_V2.cs`

**Why:**
- **The cause:** `beginCalculationasync` scheduled one single-threaded job per cell (an `IJob` looping over every vertex), then called `Complete()` straight away. The main thread sat waiting for it every batch, even with a frame budget.
- **The symptom:** about 6 ms per frame of main-thread waiting while the planet was being ground.

**Changes** (all marked `// Stardust edit`):
1. **Finish, don't skip.** At the top of the per-core loop, `handles[coreindex].Complete();` replaces `if (!handles[coreindex].IsCompleted) continue;`. A skipped cell could keep stale or cleared material shares.
2. **Size the UV lists before scheduling**, after the job fields are set:
   ```csharp
   int count = data.verticeArray.Length;
   if (!DontClear) { data.uv3Array.Clear(); data.uv4Array.Clear(); data.uv5Array.Clear(); }
   if (data.uv3Array.Length < count) data.uv3Array.Resize(count, NativeArrayOptions.ClearMemory);
   if (data.uv4Array.Length < count) data.uv4Array.Resize(count, NativeArrayOptions.ClearMemory);
   if (data.uv5Array.Length < count) data.uv5Array.Resize(count, NativeArrayOptions.ClearMemory);
   handles[coreindex] = jobs[coreindex].Schedule(count, 128);
   ```
3. **Wait like the Normals module does**, yielding while the hull's frame budget allows:
   ```csharp
   for (int i = 0; i < HullGenerator.activeCores; i++)
   {
       while (!handles[i].IsCompleted)
       {
           if (HullGenerator.synchronitylevel <= 0) break;
           yield return new YieldInstruction();
       }
       handles[i].Complete();
   }
   ```
4. **The job is now `IJobParallelFor`** (`HullGenerationResult_MultiTexture_V2Job`). `Execute(int i)` starts from `uv3Array[i]` / `uv4Array[i]` / `uv5Array[i]`, sets the components from the layer peeks exactly as the old loop body did, and writes them back by index. It no longer calls `Add` or `Clear`; the lists need `[NativeDisableParallelForRestriction]`.

**Measured** (grinding the planet, budget 20): PlayerLoop 15.8–16.7 ms → 14.0–15.4 ms, worst job-wait 20–23 ms → 9–20 ms. With budget 0 it's 18.8–22 ms (worst 36–47 ms), against 41 ms before any of this.

**Check after re-applying:** grind an asteroid and the planet. Ore colours should match what they were, with no console errors.

### 1.4 Marching Cubes and Normals: finish the previous job before scheduling a new one

**Files:**
- `.../Consolidated/SurfaceAlgorithms/Module_MarchingCubes_CPU.cs`, `beginCalculationasync`: `jobhandles[coreindex].Complete();` right after the `GenerateGeometry` check.
- `.../Consolidated/SurfaceModifier/SurfaceModifier_Normals.cs`, `beginCalculationasync`: `handles[coreindex].Complete();` before the job fields are set.

**Why:**
- **The cause:** with a frame budget above 0, a rebuild pauses between frames while its jobs still run. If `VoxelGenerator.CleanUp` → `finishRoutines` restarts the hull in that gap (e.g. a regeneration), the new rebuild schedules over arrays the old job still writes.
- **The symptom:** `InvalidOperationException: The previously scheduled job Module_MarchingCubes_CPU_Calculation writes to the ... verticeArray`, from `VoxelGenerator.EditorUpdate`.
- `Complete()` on an already-finished handle costs nothing, so this only waits in that case.
- **Marching Cubes also needs a cross-hull wait.** Its lists (`VertexList` etc.) come from `ContainerStaticLibrary` keyed only by core index, so **every hull's core N shares them**. `ContainerStaticLibrary.AsyncLock` normally makes hulls take turns, but leaving Play runs `CleanUp` → `finishRoutines` for each generator without it. An asteroid's core 0 then scheduled over the planet's budget-paused core 0 job (same exception, stack through `ContainerStaticLibrary_JobCleaner.EditorApplication_playModeStateChanged`). Fix, all marked `// Stardust edit` in `Module_MarchingCubes_CPU.cs`:
  ```csharp
  static JobHandle[] sharedCoreHandles = new JobHandle[0];   // field: last job on each shared core, any hull
  ...
  jobhandles[coreindex].Complete();
  if (coreindex < sharedCoreHandles.Length) sharedCoreHandles[coreindex].Complete();
  ...
  jobhandles[coreindex] = calculators_v2[coreindex].Schedule();
  if (coreindex >= sharedCoreHandles.Length) System.Array.Resize(ref sharedCoreHandles, coreindex + 1);
  sharedCoreHandles[coreindex] = jobhandles[coreindex];
  ```
  Tested: grinding the planet (budget 30, rebuild in progress) and leaving Play, no exception.
- **Side effect of the same lock:** while the planet's rebuild is spread over frames it holds `AsyncLock`, so asteroids' rebuilds wait for it.

**Check after re-applying:** regenerate a body (Asteroid Poly) while its hull is still rebuilding, and enter Play. No `InvalidOperationException`.

### Not ours

`Assets/Fraktalia/VoxelGenerator/Scripts/Internal/VoxelTree/NativeVoxelTree.cs.orig` and
`NativeVoxelReservoir.cs.orig` came with the asset. They contain the vendor's own merge-conflict markers (`HEAD` /
`Voxelica-V2`) and aren't compiled. Nothing needs re-applying from them.

---

## 2. Voxelica behaviours our code depends on or works around (re-check after an update)

These aren't edits to the asset. They're places where our scripts (`Assets/Scripts/Asteroids`) rely on how
Voxelica works today. If an update changes any of these, the matching script may need adjusting.

### 2.1 World passes over 10 million voxels are skipped unless "Ignore Warnings" is on

- **Where in Voxelica:** `WorldAlgorithmCluster.IsSafe` skips a cluster whose `TargetDepth` has 10,000,000 voxels or more (depth 8 and up) unless `IgnoreWarnings` is set. Nothing is logged.
- **Our workaround:** `AsteroidPoly.ConfigureLayers` sets `cluster.IgnoreWarnings` whenever a cluster's voxel count is at that limit or above. That's the planet's density pass, at depth 8 = 16.7 M voxels.
- **Symptom if it breaks:** the planet generates empty (no mesh, density 0 everywhere).

### 2.2 Worlds with "Ignore Warnings" don't Generate On Start

- **Where in Voxelica:** `WorldGenerator.Start` only generates if `IsSafe()`, which returns false when any cluster has `IgnoreWarnings`.
- **Our workaround:** `AsteroidBody.Start` calls `world.InitializeGeneratorAndApplyWorld()` itself in that case, checking the same save-system conditions.
- **Symptom if it breaks:** the planet is missing in Play mode, or generates twice if a Voxelica update starts generating these itself.

### 2.3 Shrinking a generator's dimension count breaks GenerateBlock

- **Where in Voxelica:** `VoxelGenerator.GenerateBlock` resizes its job arrays to the new `DimensionCount` before cleaning up the old data. With fewer dimensions than before, the cleanup throws `IndexOutOfRangeException` (`VoxelGenerator.cs`, `updateVoxelTrees`) and the body is left uninitialized.
- **Our workaround:** `AsteroidPoly.Regenerate` calls `CleanUp()` with the old count first.
- **Symptom if it breaks:** that exception when a palette loses a slot, and the body vanishes.

### 2.4 Hull rebuilds finish in one frame unless Frame Budget Per Cell is above 0

- **Where in Voxelica:** with `ModularUniformVisualHull.frameBudgetPerCell = 0` (the default), every batch of rebuilt cells (meshing, normals, material blending) is forced to finish inside one frame.
- **The catch:** above 0, neighbouring cells finish on different frames, so see-through seams flash along cell borders while a body is being ground.
- **Our workaround:**
  - `AsteroidPoly` sets every body's hull to its **Hull Frame Budget** (20) in edit mode.
  - In play, the **Hull Budget Controller** GameObject (`HullBudgetController.cs`) takes over. It averages the frame rate (Smoothing), raises the budget slowly while a hull is rebuilding and frames are below the target's dead zone, and eases it back toward Min Budget while the target is met. Moving bodies (asteroids) are capped at **Moving Body Max** (0 = no seams), so only the planet spreads its rebuilds.
- **Seams happen even at budget 0:** a hull rebuilds at most `NumCores` cells per batch (4 on our bodies), one batch every few frames. A grinder step on an asteroid dirties ~32 of its 64 cells, so a step takes ~25–30 frames to land and cells briefly disagree. Tested: Num Cores 64 on an asteroid removed this entirely (median frame unchanged, p95 +3.5 ms); not applied.
- **Cosmetic cover (applied):** `Assets/Shaders/AsteroidOre.shader` draws both sides (`Cull Off`, `_Cull = 0` for Lit's depth/shadow passes). Back faces render as the same matter, dark and unlit (**Back Face Tint** on the material), so a gap shows dark rock instead of the skybox. Our shader, not Voxelica's, but it exists because of this behaviour.
- **Relies on:** `frameBudgetPerCell` being read at the start of each batch (it becomes `synchronitylevel`), and `VoxelGenerator.HullGeneratorsWorking`.
- **Measured effect while grinding the planet:** PlayerLoop dropped from 41 ms average (127 ms worst script update) to about 16 ms, together with the smaller cells in 2.5.

### 2.5 Edit cost scales with hull cell size

Every edit rebuilds every hull cell it touches, whole. Big cells make grinding and cutting stall.
- **Asteroids:** use Asteroid Poly's cell settings.
- **The planet:** its **Body Shape** overrides them with 32-voxel cells.

Hull cell size can't be changed during Play: `ModularUniformVisualHull.Rebuild` throws `IndexOutOfRangeException` there. Change it in edit mode.

### 2.6 Multi Texture V2 blocked the main thread (now edited, see 1.3)

- Moved to section 1.3. If an update rewrites this module, check whether it still calls `Complete()` straight after scheduling before re-applying.

### 2.7 Copying a body in the editor shares its meshes

- **Where in Voxelica:** `Object.Instantiate` of a body copies its `VoxelPiece` objects pointing at the original's meshes. `VoxelPiece.OnDestroy` destroys `voxelMesh`, so cleaning up the copy destroys the original's meshes.
- **Our workaround:** none in code. When copying a body, set each copied piece's `voxelMesh`, `MeshFilter.sharedMesh` and `MeshCollider.sharedMesh` to null and delete the copied pieces before the copy is enabled; the hull rebuilds them.
- **Symptom:** `MissingReferenceException` from hull coroutines and the original body's hull stuck.

### 2.8 One generator can't queue more than 25,165,824 voxel changes per dimension

- **Where in Voxelica:** `VoxelGenerator.MAXVOXELMODIFY`. `_SetVoxels_Inner` refuses a batch that would push a dimension's pending list past it and logs "Voxel Modification Cap exceeded!".
- **Why it matters to us:** the planet's shape pass writes 16,777,216 changes (depth 8). If a second generation is queued before Voxelica applies the first, the second is refused.
- **Seen:** once, on editor start-up (2026-12-04), from `WorldGenerator.processWorldGeneration` → `WorldAlgorithmCluster.Finish`. The planet still generated correctly (5,298,774 visible voxels, as usual), so the refused copy was a duplicate. Couldn't reproduce. If it shows up again with a missing or empty planet, look at what triggers generation twice at load (Asteroid Poly's first apply is the likely second caller).

### 2.9 Starting Play rebuilds the planet from scratch

- **Cost (editor):** generating the world adds ~8–10 s to entering Play. Then Voxelica writes the trees (`UpdateVoxelTree_Job`, two frames of ~0.4–0.5 s), and the first full hull and collider build costs a couple of 0.5–0.7 s frames about 4 s in.
- **Status:** not changed. Options if it matters: save the planet with Voxelica's save system and load it instead of generating, or hide the first seconds behind a loading screen.
- `AsteroidBody`'s own full count used to add one 0.5–0.7 s frame here; it's now spread over frames (Count Budget Ms).

### 2.10 Values our scripts read from Voxelica

- **Voxel trees:**
  - `NativeVoxelTree._PeekVoxelId_InnerCoordinate` and `NativeVoxelTree.ConvertLocalToInner` are used inside our Burst job (`AsteroidBody.CompositionCountJob`).
  - `_SetVoxel`, `_SetVoxelAdditive` and `SetRegionsDirty` are used by the grinder and the cutter.
- **Coarse-node edits:** `_SetVoxel` at a coarse depth replaces that node's whole subtree. `NativeVoxelNode.SetVoxel` calls `DestroyChildrenIgnoreID`, and the hierarchical cross-section in `AsteroidCutter.CutAway` depends on it.
- **Hull fields:** `ModularUniformVisualHull.width` is voxels per cell and `Cell_Subdivision` is cells per axis. `AsteroidCutter.EditDepth` multiplies them.
- **Material layers:** `SurfaceModifier_MultiTexture_V2` writes layers 1–4 to UV3 (`TEXCOORD2`), 5–8 to UV4 and 9–12 to UV5. It skips a layer whose dimension is `>= Data.Length`. `Assets/Shaders/AsteroidOre.shader` reads those channels.
- **Memory reservoirs:** `NativeVoxelReservoir.PreserverReservoir` (true) keeps freed octree memory pooled. The profiler's reserved memory grows with each edit-mode regeneration while live memory stays flat; restarting the editor clears it.
