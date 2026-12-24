# Voxelica Stardust Edits

Changes we've made to the Voxelica asset (`Assets/Fraktalia`), and the Voxelica behaviours our own
code works around. When the asset is updated, re-apply section 1, then check that everything in
section 2 still holds.

Every in-asset edit is marked with a `// Stardust edit:` comment, so you can find them all with a search for
`Stardust edit` under `Assets/Fraktalia`.

The edited scripts themselves are in the repo (see the exception in `.gitignore`); the rest of the asset
is not. On a fresh clone, import Voxelica from the Package Manager, then restore our versions with
`git checkout -- Assets/Fraktalia`. After a Voxelica update, merge the new vendor files with these by
hand rather than overwriting either side, and add any new edited file to the `.gitignore` exception.

How to work on voxel bodies (rules, recipes, measuring, symptoms) is in VOXELICA.md; this file is the record it points to.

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

### 1.5 Hooks for colliders and chunk skirts

Small static hooks our scripts plug into, so Voxelica itself only calls out and stays otherwise unchanged.

**`.../Visualisation/VoxelPiece.cs`:**
```csharp
// Stardust edit: lets the game take over collider building ... Return true when handled. Null = Voxelica's own behaviour.
public static System.Func<VoxelPiece, bool, bool> ColliderOverride;
// Stardust edit: told when a piece goes, so whoever took over its colliders can free what it made.
public static System.Action<VoxelPiece> PieceDestroyed;
```
- First line of `EnableCollision`: `if (ColliderOverride != null && ColliderOverride(this, enable)) return; // Stardust edit`
- First line of `OnDestroy`: `PieceDestroyed?.Invoke(this); // Stardust edit`
- Used by `ColliderBaker` (see 2.11). With the hook set, the sliver check from 1.1 no longer runs (the baker has its own); 1.1 is kept for when the hook is null.

**`.../Consolidated/ModularUniformVisualHull.cs`:**
```csharp
public static System.Action<ModularUniformVisualHull, int, NativeMeshData> BeforeCellApplied;
public static System.Action<ModularUniformVisualHull, int, NativeMeshData> AfterCellApplied;
```
- In `finishCalculation`, per cell: `BeforeCellApplied?.Invoke(this, cellIndex, data);` just before `piece.Clear()`, and `AfterCellApplied?.Invoke(this, cellIndex, data);` after `OnVoxelPieceUpdated`.
- Used by `ChunkSkirts` (see 2.12): it appends skirt triangles to the cell's `NativeMeshData` in Before and truncates the lists back in After.

**Check after re-applying:** in Play, the Collider Baker object's readout shows colliders baked, and an asteroid still collides with the grinder.

### 1.6 World generation: don't stall the main thread in Play

**File:** `.../WorldGenerator/WorldGenerator.cs`.

**Why:**
- **Cause 1:** `processWorldGeneration` waits for each pass's job with `while (!handle.IsCompleted) { skips++; if (skips < 3) yield return null; }`. After 3 waits per generator it spins on the main thread until the job is done.
- **Cause 2:** there's one shared routine (`CurrentWorkingRoutine`, static), and **every** generator's `Update` advances it through `UpdateRoutines`. With 76 generators (the planet's 64 chunks plus the asteroids) it took 76 steps a frame, so the whole planet generated inside one frame.
- **Symptom:** a 7–9 s first frame in Play (`VoxelGenerator.Update`, self time).

**Changes** (all marked `// Stardust edit`):
1. Both job waits: `JobHandle.ScheduleBatchedJobs();` after `skips++`, and the condition becomes `if (skips < 3 || Application.isPlaying)`, so in Play it always yields. Edit mode is unchanged.
2. `UpdateRoutines` gets a shared per-frame budget in Play:
   ```csharp
   public static float PlayModeBudgetMs = 4f;
   static int budgetFrame = -1;
   static double budgetUsedMs;
   // at the top of UpdateRoutines, in Play: reset the total on a new frame; return (after updating Works) once it's used up.
   // around the MoveNext: add the elapsed Stopwatch time to budgetUsedMs.
   ```

**Check after re-applying:** enter Play and look at the first frames in the Profiler; no `VoxelGenerator.Update` frame of seconds.

### 1.7 Profiler markers

Markers only, no behaviour change, all `// Stardust edit`:
- `VoxelGenerator.Update`: `Voxelica.WorldGen` around `worldgenerator.UpdateRoutines()`, `Voxelica.TreesAndHulls` around `UpdateVoxelTreeRoutine.MoveNext()`.
- `ModularUniformVisualHull.CalculateHullAsync`: `Voxelica.HullFinish` around `finishCalculation()`.
- `ModularUniformVisualHull.CalculateHullAsync`: `Voxelica.Hull.Grid`, `Voxelica.Hull.Surface` and `Voxelica.Hull.PostProcess` around each stage's `function.MoveNext()`.
- `VoxelGenerator`: `Voxelica.ApplyEdits` around `apply.MoveNext()` (queued voxel edits being written into the tree), both in the tree loop and in `updateHulls` after the lock wait.
- Our own scripts mark their Update, LateUpdate, FixedUpdate and OnGUI as `Stardust.<Script>.<Method>`, and the split's phases as `Stardust.Split.*`.

Our own scripts add `Stardust.ColliderCut`, `Stardust.ColliderAssign`, `Stardust.Skirts`, `Stardust.ChunkLinks` and `Stardust.BodySaves.Load`.

What these and our other debug additions cost: see 2.21.

### 1.8 `CleanUp` clears the "voxel tree dirty" flag

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/VoxelGenerator.cs`, method `CleanUp`, after `IsInitialized = false;`:
```csharp
// Stardust edit: the data and its pending edits are gone, so nothing is dirty any more. ...
VoxelTreeDirty = false;
```

**Why:**
- **The cause:** `CleanUp` frees the data but left `VoxelTreeDirty` as it was. A generator cleaned up in the middle of an update (a script reload or a Play entry while bodies are still generating) stayed "dirty" for good. `WorldGenerator.Generate` refuses a dirty generator, and the flag is a private field, so Unity carries it across editor reloads.
- **The symptom:** chunks that never come back (40 of the planet's 64 once), and the edit-mode auto-load doesn't retry (`hasloaded` is carried over too).
- **Our side:** `BodyChunks` (edit mode, every 0.25 s) generates any body chunk left uninitialized.

**Check after re-applying:** with the planet still generating, force a script reload; every chunk should come back.

### 1.9 The hull lock remembers its holder; a dead update routine restarts

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/VoxelGenerator.cs`, all marked `// Stardust edit`:
- A static `asyncLockOwner` and `ReleaseAsyncLock()` (only the holder, or anyone if the holder is gone, clears `ContainerStaticLibrary.AsyncLock`), just above `updateHulls`.
- In `updateHulls`:
  - the wait is `while (AsyncLock && IsInitialized && asyncLockOwner != null && asyncLockOwner != this)`;
  - after it, `if (!IsInitialized) { yield return null; yield break; }`;
  - `asyncLockOwner = this;` after taking the lock;
  - `ReleaseAsyncLock();` in place of `ContainerStaticLibrary.AsyncLock = false;`.
- In `Update`, `UpdateVoxelTreeRoutine.MoveNext()` is wrapped in `try`/`catch`. On an exception it logs it, releases the lock if held, clears `IsUpdatingVoxelTree` and starts `updateVoxelTrees()` afresh.

**Why:**
- **Shared lists:** every hull's Marching Cubes job on core N writes the same lists (see 1.4), so hulls must calculate one generator at a time. `ContainerStaticLibrary.AsyncLock` is how Voxelica does that, but it's a plain flag.
- **The race:** `CleanUp` (e.g. the splitter removing an empty piece, or a body removed when empty) runs the generator's routine to the end with `IsInitialized` false. That skipped the wait, took the lock, calculated, and cleared the lock while another generator was still mid-calculation. A third generator then started on the same lists. The first generator read a list still being written (`InvalidOperationException ... Module_MarchingCubes_CPU_Calculation.verticeArray`, from `beginCalculationasync` line ~128), and its routine died.
- **The symptom:** after the exception, that chunk stayed "hull working" for good: never finished meshing, and its body never settled. Seen when slicing a piece of the planet into smaller and smaller slices (2026-12-04).
- **The safety net:** without the restart, any exception in a generator's update routine freezes that generator forever (an iterator doesn't resume after throwing).

**Check after re-applying:** cut thin slabs off a planet piece in quick succession, including cuts that leave empty pieces. There should be no `InvalidOperationException`, and within ~20 s no generator should stay busy.

### 1.10 Edits that arrive while a generator waits for the hull lock are applied before its batch

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/VoxelGenerator.cs`, all marked `// Stardust edit`:
- The block of `updateVoxelTrees` that applies the queued voxel changes (schedule `UpdateVoxelTree_Job` per layer, wait, `NodesChanged`, clear the results, `VoxelTreeDirty = false`, `updateRegions()`) is moved, unchanged, into a new `IEnumerator applyPendingTreeChanges()`. `updateVoxelTrees` steps it where the block was.
- In `updateHulls`, the lock wait is inside a loop: once the lock is free, if `VoxelTreeDirty` and it hasn't done so yet for this batch, it steps `applyPendingTreeChanges()` and waits for the lock again. At most once per batch.

**Why:**
- **The gap:** each pass of `updateVoxelTrees` applies queued edits, then calls `updateHulls`, which waits for the global hull lock (1.9). With many chunks rebuilding, a chunk spends most of its time in that wait. An edit queued meanwhile (`_SetVoxel` only queues) wasn't applied before the batch, so the batch meshed the old voxels. The edit's regions were marked afterwards, so those cells went to the back of the queue.
- **The symptom:** a split made while the other half was still rebuilding showed the cut chunks uncut, as if the rock were duplicated into itself, for as long as the queue took (tens of seconds). Their colliders overlapped the other half by up to 1.5 m, and PhysX shoved the halves apart at metres per second once the split guard ended (2026-12-04).
- **Once per batch** so constant edits (grinding) can't hold a chunk's batch back forever; those wait at most one batch, as before.

**Check after re-applying:** split the planet, then split one half again while it's still rebuilding. Within ~20 s no collider of one piece should overlap another (and the pieces stay asleep).

### 1.10a The dirty flag stays on while changes are still queued (2026-12-22)

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/VoxelGenerator.cs`, at the end of `applyPendingTreeChanges()`, after `updateRegions();`:
```csharp
VoxelTreeDirty = AnyTreeWork();
```

**Why:**
- **The cause:** the method hands the queued changes to jobs, waits for them (over frames), then set `VoxelTreeDirty = false`. World generation queues one layer at a time, so later layers often arrived during that wait. They stayed queued, but the flag said there was nothing to do.
- **The symptom:** `AsteroidBody.Settled` was true too early, so the body was counted before its ore layers were in the trees. Rock with no shares counts as slot 0, so the Sensor Array read "100% Basalt" (or whatever the bulk rock is) until the body was mined and counted again. In a test on 2026-12-22, 11 of 23 live bodies had a wrong count.
- **After `updateRegions()`**, not before: that method does nothing while the flag is on, and steady edits would then hold the remeshing back.

**Check after re-applying:** in Play, compare each live body's `SlotMass` with a fresh `CountNow()`; they should agree.

### 1.11 `ModularUniformVisualHull.BatchInFlight`

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/Visualisation/Consolidated/ModularUniformVisualHull.cs`, above `IsWorking()`:
```csharp
public bool BatchInFlight => isWorking; // Stardust edit
```
**Why:** `IsWorking()` is also true while cells are only queued. `AsteroidSplitter` needs to know whether a batch is being calculated right now. Such a batch started from the voxels before the cut and would land after it, so the splitter waits (a few frames) before cutting a chunk that has one.

### 1.12 Edit queues rest at 64 entries, not 10,000

**Files:**
- `Assets/Fraktalia/VoxelGenerator/Scripts/VoxelGenerator.cs`: new `public const int EDITBUFFERCAPACITY = 64;` next to `MINCAPACITY`, and the four `updatevoxeltree.result_*.Capacity = MINCAPACITY` lines in `updateVoxelTrees` use it.
- `Assets/Fraktalia/VoxelGenerator/Scripts/Internal/VoxelTree/Jobs/NativeVoxelSetter.cs`: every `VoxelGenerator.MINCAPACITY` (8, in `Prepare` and the four `Execute*`) is now `VoxelGenerator.EDITBUFFERCAPACITY`.

**Why:** with Memory Optimized on, each dimension's 12 edit queues are cut back to `MINCAPACITY` (10,000, rounded up to 16,384) after every use, so they never go below it. With 13 dimensions (rock and 12 ore layers), that is about 72 MB of empty queues per chunk, whatever the chunk holds: 4.6 GB for the 64-chunk planet, and another ~2.5 GB for each split, which copies up to 32 chunks. The voxels themselves were about 0.5 MB per dimension. The queues only grow through `Add`/`AddRange`, which resize as needed, so a small resting size is safe. `MINCAPACITY` still sets the node pool's floor (`NativeVoxelReservoir.ResetGarbage`).

### 1.13 A cleaned-up hull skips finishing its batch

**File:** `Assets/Fraktalia/VoxelGenerator/Scripts/Visualisation/Consolidated/ModularUniformVisualHull.cs`, at the top of `finishCalculation()`:
```csharp
if (!isInitialized || nativeMeshData.Count == 0 || VoxelMeshes == null || VoxelMeshes.Count == 0) { activeCores = 0; return; } // Stardust edit
```
and in its loop, a cell whose index is past `nativeMeshData` or `VoxelMeshes` is skipped (`continue`).
**Why:** the streamer switches a body off (`SetActive(false)`) a few frames before destroying it, to spread the cost (2026-12-19). A hull's `OnDisable` runs `cleanup`, whose `cleanUpCalculation` steps the generator's shared update routine to finish work in flight. That can finish a batch of a hull that was already cleaned up, which then indexed its cleared `nativeMeshData` or `VoxelMeshes` and threw `ArgumentOutOfRangeException`. A cleaned-up hull has nothing to apply, so it now stops there.

### 1.14 A hull cell's place is worked out in whole numbers (2026-12-22)

**Files:** `.../Visualisation/Consolidated/ModularUniformVisualHull.cs` (`CalculateUniformGrid`) and `.../SurfaceAlgorithms/Module_MarchingCubes_CPU.cs`:
```csharp
int innerVoxelSize = NativeVoxelTree.INNERWIDTH / (Cell_Subdivision * lodwidth); // Stardust edit
offset.x = NativeVoxelTree.CalculateInnerOffset(cellIndex % Cell_Subdivision, Cell_Subdivision); // and y, z
```
**Why:** Voxelica got both from metres (`ConvertLocalToInner`), which rounds down. At some root sizes 3/4 of the width came out as 49151.99, so the last row of cells was read one voxel off: a crack along its edge, 7 m wide on a planet with 7.1 m voxels. 17 of 211 voxel sizes tried have it (0.9, 1.35, 1.8, 2.7, 3.6 m...).

**Check after re-applying:** the edge vertices of neighbouring cells match at every detail level (planet `3_-1_1_16777216`: 1,777 of 5,651 didn't before, all do now).

### 1.15 Marching cubes skips what has no surface (2026-12-22)

**File:** `.../SurfaceAlgorithms/Module_MarchingCubes_CPU.cs`: `NoSurface()` ends the job at once for a cell that is all rock or all space, and `FillCorners` reads only the 8 corner values; `FillCube` (which also works out gradients) runs only for cubes with a surface. The meshes are the same.

### 1.16 Waiting in place within a time budget; bodies on screen go first (2026-12-22)

**Files:** `VoxelGenerator.cs` (`StardustBudget` at the end of the file, `Update`, `MoreToDoNow`, `Urgent`, `UrgentOneWaiting`, the lock wait in `updateHulls`, the job wait in `applyPendingTreeChanges`); the job waits in `ModularUniformVisualHull.cs`, `Module_MarchingCubes_CPU.cs`, `SurfaceModifier_Normals.cs`, `SurfaceModifier_MultiTexture_V2.cs` and `WorldGenerator.cs`.

**Why:** Voxelica looks at each job once a frame, so with worker threads (the web build has them since 2026-12-21) every stage of every batch cost a whole frame, while the jobs take a fraction of a millisecond.

**Change:**
- `StardustBudget.WaitFor(handle)` waits in place while the frame's voxel time lasts (`FrameMs`, 5 ms for all generators together), then gives up the frame. World generation may use half of it (`BeginWorld`). Outside Play there is no time, so everything steps once a frame as before.
- `Update` goes on to the routine's next step while there is time and `MoreToDoNow()`.
- A generator with `Urgent` set (on screen, by `HullBudgetController`) gets the hull lock (1.9) before others; those step aside for at most 30 frames.

**Check after re-applying:** the main menu's laser scene: its rock is whole in about 0.3 s, and its cut half in about 0.8 s (PERFORMANCE.md).

### 1.17 World generation lets go when its body is removed or it throws (2026-12-22)

**File:** `.../WorldGenerator/WorldGenerator.cs`: `ReleaseWork()`, the `try`/`catch` in `UpdateRoutines`, and the block in `CleanUp` after `currentHandle.Complete()`.

**Why:** one shared routine generates every body. A body removed halfway (its scene left, a rock unloaded) left the routine writing into freed trees. It threw `ObjectDisposedException` in `WorldAlgorithmCluster.Finish` while still marked busy, so no body generated again that session.

**Check after re-applying:** leave a scene while its bodies generate; the next scene's bodies must still appear.

**Also (2026-12-24):** a generator that failed or was still queued when it was let go is unlocked again, or its body stayed locked for good.

### 1.18 Smaller edits

- **A chunk being cleaned up queues no meshing** (`VoxelGenerator.updateRegions`, 2026-12-24): `CleanUp` runs the update routine to its end, which handed the last
  edits to hulls already cleaned. Those made new patches on an object being switched off and then read past `WorkInformations` (`IndexOutOfRangeException`; a web build
  doesn't check array bounds for us). Check after re-applying: dig a moon and leave for the main menu at once, several times.
- **`ContainerStaticLibrary.OnBeforeCleanUp` is unsubscribed** in `VoxelGenerator.CleanUp`, and before subscribing (2026-12-24): the event kept every chunk ever made in memory.
- **Idle generators do nothing** (`VoxelGenerator.updateVoxelTrees`): with no edits, regions or dirty hulls it skips its two inner routines, which made garbage for every loaded body every frame. `StardustYield.Wait` is one shared object for the routines to yield, for the same reason.
- **`MathUtilities.Bools2Int` with five flags** (`Assets/Fraktalia/0_Core/CoreScripts/Math/MathUtilities.cs`), without the `params` array the hulls' checksum made every frame. **This file is not tracked in the repo:** a fresh clone compiles and works without the edit, but makes that garbage again.
- **Freshness** (`SurfaceModifier_MultiTexture_V2.FreshnessDimension`): the body's freshness layer (`BodyFresh`) goes to UV channel 5's y.

### 1.19 Patches: small pieces of a hull meshed finer than the rest (2026-12-24)

**Files:** `ModularUniformVisualHull.cs` (`Covered`, `CoveredWidth`, `CoveredLevels`, `Patches`, `StaleCells`, `AddPatch`, `ResetPatches`, `QueuePatches`, `SkipAt`, `MarkSkipped`, `PatchGridJob`, `WideVoxel`, `PatchSurface`, `CalculateUniformGrid`), `Module_MarchingCubes_CPU.cs` (each cell's own size, start and border; `SkipAt`), `VoxelPiece.cs` (`Detail`), `SurfaceModifier_MultiTexture_V2.cs` (`Blend`, `Layer`, `WideVoxel`).

**Why:** a tool's dig on a moon or planet needs far smaller voxels than the rest of the body (`LocalDetail`, VOXELICA.md section 5a). The hull had one width for every cell.

**Change:**
- `Covered` is a mask of the wide voxels that are split. The wide cells skip them (`SkipAt`), and patches draw them: extra cells, numbered from `CellCount`, of 16^3 fine voxels each. Null, the normal case, changes nothing.
- `WideVoxel` gives a point's distance to the triangles marching cubes drew in a wide voxel. `LocalDetail` fills the fine voxels from it, and a patch's border reads it past the split voxels, so the two meshes meet.
- The ore layers of patches, and of every body with voxels of 0.79 m or wider, are blended from the eight nearest voxels (`Blend`), so colours don't change at a patch's edge.

**Check after re-applying:** near a planet, fire a small charge or drill: the hole is round and smooth, the ground round it doesn't move and shows no gaps, its ores blend, and bodies with no digs keep their shape.

### Not ours

`Assets/Fraktalia/VoxelGenerator/Scripts/Internal/VoxelTree/NativeVoxelTree.cs.orig` and
`NativeVoxelReservoir.cs.orig` came with the asset. They contain the vendor's own merge-conflict markers (`HEAD` /
`Voxelica-V2`) and aren't compiled. Nothing needs re-applying from them.

---

## 2. Voxelica behaviours our code depends on or works around (re-check after an update)

These aren't edits to the asset. They're places where our scripts (`Assets/Scripts/Asteroids`) rely on how
Voxelica works today. If an update changes any of these, the matching script may need adjusting.

**Names:** on 2026-12-05 the 128 m chunked planet was renamed **Moon**, and the 1280 m stress-test planet ("Planet XL") became a body in the scene called **Planet**. Entries written before then that say "the planet" mean the Moon.

### 2.1 World passes over 10 million voxels are skipped unless "Ignore Warnings" is on

- **Where in Voxelica:** `WorldAlgorithmCluster.IsSafe` skips a cluster whose `TargetDepth` has 10,000,000 voxels or more (depth 8 and up) unless `IgnoreWarnings` is set. Nothing is logged.
- **Our workaround:** `AsteroidPoly.ConfigureLayers` sets `cluster.IgnoreWarnings` whenever a cluster's voxel count is at that limit or above.
- **Now rarely needed:** bodies are split into chunks of at most **Max Chunk Voxels** (64 by default, 262,144 voxels per pass), so no pass reaches the limit. It only matters if Max Chunk Voxels is raised to 256.
- **Symptom if it breaks:** a body generates empty (no mesh, density 0 everywhere).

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
- **The cap is also a speed limit:** Voxelica meshes one generator at a time (1.9), so a batch spread over N frames holds every other chunk back for N frames. At Max Budget 30, a planet split took tens of seconds to rebuild and the queue sometimes grew. Max Budget is now **4** (Start Budget 2): rebuilds finish several times faster, with bigger single-frame spikes (up to ~0.7 s while the planet generates).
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
- **Why it matters to us:** when the planet was one generator, its shape pass wrote 16,777,216 changes (depth 8). If a second generation was queued before Voxelica applied the first, the second was refused. Chunked bodies (2.11) keep each chunk's pass far below the cap, so this shouldn't come back unless a single generator gets that big again.
- **Seen:** once, on editor start-up (2026-12-04), from `WorldGenerator.processWorldGeneration` → `WorldAlgorithmCluster.Finish`. The planet still generated correctly (5,298,774 visible voxels, as usual), so the refused copy was a duplicate. Couldn't reproduce. If it shows up again with a missing or empty planet, look at what triggers generation twice at load (Asteroid Poly's first apply is the likely second caller).

### 2.9 Starting Play rebuilds every body from scratch

- **Cost (editor, chunked planet, measured 2026-12-04):**
  - The first frame is ~6.7 s, mostly the editor entering Play (`EditorLoop`, ~4.7 s, editor only) plus `WorldGenerator.Start` → `GenerateBlock` for 76 generators (~0.8 s, 960,000 small allocations).
  - The planet is generated, meshed and counted ~13 s in, with frames of 100–250 ms along the way (tree updates, hull finishes, collider assignment).
  - Before 1.6 and the ore-threshold cache (`AsteroidOres.Quantile`), it was one 7–9 s frame and the planet took 22 s.
- **Now (2026-12-05):** bodies load from saves instead (2.19); what's left of the start-up time is in 2.20.
- `AsteroidBody`'s own full count is spread over frames (Count Budget Ms).

### 2.9a Voxelica frees its memory only on reloads it notices (editor)

- **Where in Voxelica:** generators free their native memory (voxel trees, hull buffers, pooled tree nodes in `NativeVoxelReservoir`) when Play mode changes, when a scene opens or closes, and from `VoxelGenerator.EditorUpdate` when it sees `EditorApplication.isCompiling`.
- **The catch:** a reload it doesn't see (a forced or synchronous recompile, e.g. one started from a script or the command line, or `EditorUtility.RequestScriptReload`) skips all of it. Every body's memory leaks: 5.66 GB per reload with the chunked planet.
- **What happened:** on 2026-12-04 a series of such recompiles took the editor to ~34 GB of committed memory on a 16 GB machine. Windows reported low virtual memory, Unity crashed in `UpdateVoxelTree_Job.Prepare` (an allocation failing), and other apps went down with it.
- **Our workaround:** `VoxelicaReloadGuard.cs` runs Voxelica's own cleanup (`CleanUp` on every generator and procedural modifier, then `VoxelGenerator.CleanUpStatics`) on `AssemblyReloadEvents.beforeAssemblyReload`. Tested: three forced reloads in a row, memory flat (~7.4 GB allocated) and every body regenerated.
- **Footprint:** all bodies together hold ~5.7 GB in the editor, 5.5 GB of it the planet (64 chunks x 13 layers, ~86 MB a chunk). Most of that isn't voxel data but per-generator buffers. Worth slimming before planets get bigger.

### 2.10 Values our scripts read from Voxelica

- **Voxel trees:**
  - `NativeVoxelTree._PeekVoxelId_InnerCoordinate` and `NativeVoxelTree.ConvertLocalToInner` are used inside our Burst job (`AsteroidBody.CompositionCountJob`).
  - `_SetVoxel`, `_SetVoxelAdditive` and `SetRegionsDirty` are used by the grinder and the cutter.
- **Coarse-node edits:** `_SetVoxel` at a coarse depth replaces that node's whole subtree. `NativeVoxelNode.SetVoxel` calls `DestroyChildrenIgnoreID`, and the hierarchical cross-section in `AsteroidCutter.CutAway` depends on it.
- **Where a voxel is drawn:** the hull (`NativeCreateUniformGrid_V3` plus `Module_MarchingCubes_CPU`) places voxel *i*'s value at
  *i* × voxel size, the voxel's **lower corner**, not its centre. The visible surface (and so the colliders) is half a voxel
  toward −x/−y/−z from where centre-based maths puts the rock. The grinder, `AsteroidCutter.CutAway` and the body count
  measure from the corner for that reason. Edits still address a voxel through its centre, which lies inside the voxel.
  At 0.5 m spacing the error was 0.25 m and went unnoticed; at 2 m it made the grinder mine rock that looked out of reach.
- **Hull fields:** `ModularUniformVisualHull.width` is voxels per cell and `Cell_Subdivision` is cells per axis. `AsteroidCutter.EditDepth` multiplies them.
- **Material layers:** `SurfaceModifier_MultiTexture_V2` writes layers 1–4 to UV3 (`TEXCOORD2`), 5–8 to UV4 and 9–12 to UV5. It skips a layer whose dimension is `>= Data.Length`. `Assets/Shaders/AsteroidOre.shader` reads those channels.
- **Splitting (`AsteroidSplitter`):**
  - `VoxelSaveSystem.ConvertRaw_V2` reads every data layer out of a live body, and `VoxelSaveSystem.ApplyRawVoxelData` (the `RawVoxelData_V2` overload) fills another generator from it. These are the same calls Voxelica uses to copy data when you duplicate a generator in the editor (`VoxelGenerator.OnDuplicate`).
  - The fill and the two cuts are queued in the same frame. This depends on `_SetVoxels(byte[], ...)` and `_SetVoxel` both adding to the same `changedata_set` list, which `UpdateVoxelTree_Job` applies in order. If that changes, the copy could show the whole body for a moment, or a cut could be overwritten by the copied data.
  - The copy's `WorldGenerator.GenerateOnStart` and `VoxelSaveSystem.LoadOnStart` are switched off, or it would regenerate over the copied data.
- **Memory reservoirs:** `NativeVoxelReservoir.PreserverReservoir` (true) keeps freed octree memory pooled. The profiler's reserved memory grows with each edit-mode regeneration while live memory stays flat; restarting the editor clears it.

### 2.11 Chunked bodies (AsteroidBody, BodyChunks, AsteroidPoly)

Every body is a root object (Rigidbody, AsteroidBody, palette) with one or more Voxelica generators as direct children on a grid. Asteroids have one chunk; the planet has 4 x 4 x 4 chunks of 32 m.
- **Grid position:** each chunk's `ChunkHash` is its grid cell and its local position is `hash * RootSize - BodySize / 2`. World passes rely on Voxelica placing them by `ChunkHash` with `scale = RootSize` (`WorldGenerator.processWorldGeneration`). For `WorldAlgorithm_PerlinNoise_Planet` that means `Center = hash * RootSize + Center * scale`, and Radius, Amplitude, Frequency and Falloff scale by `scale`. `AsteroidPoly.ConfigureLayers` scales the body-wide values by chunks per axis so every chunk samples the same shape. `WorldAlgorithm_AsteroidOre` gets the chunk's offset itself (`BodyChunks.ChunkOrigin`).
- **Neighbour links:** `VoxelGenerator.SetNeighbor(id, other)` with `id = 13 + x + 3y + 9z`. The hull reads voxels past the chunk's edge through these links (`NativeVoxelTree` neighbour pointers); without them every chunk closes its surface at its own borders (flat walls inside the planet, seams outside).
  - `SetNeighbor` does nothing if the other chunk isn't initialized, and only sets the data pointers when both are. `CleanUp` / regeneration drops all links both ways (`RemoveAllNeighbors`).
  - `Neighbours[]` is serialized with the scene, so it says nothing about whether the pointers behind it are set. `BodyChunks.MaintainLinks` keeps its own record (which data each side had when linked) and relinks when that changes, then rebuilds the chunk.
  - Kept up every frame by each body's `Update` in Play, and from `EditorApplication.update` (every 0.25 s) in edit mode.
- **Symptom if it breaks:** visible seams and flat walls along chunk borders; interior chunks with ~140,000 vertices instead of a few hundred.
- **Splitting:** whole chunks on the far side move to the new body; only chunks the plane crosses are copied and cut. A moving chunk keeps its links to chunks moving with it and drops only those to chunks left behind (`BodyChunks.DetachFrom`).
- **What a link change rebuilds:** only the cells along that face, edge or corner, on both sides (`BodyChunks.RebuildBorder`). A fresh chunk (new data) still rebuilds whole. Before, a split unlinked every moving chunk from everything, so almost every chunk of both halves rebuilt in full. That was most of the "rebuilding never catches up" queue.

### 2.12 Level of detail and skirts (VoxelLod, ChunkSkirts)

- `VoxelGenerator.SetLOD` → the hull meshes every 2^LOD-th voxel at its next update (`ModularUniformVisualHull.UpdateLOD` → full rebuild; `LODSize` = width, width/2, ... down to 2). Voxel data is untouched.
- Voxelica's own crack fix (`Module_Transvoxel`) is marked unfinished by its author and isn't used. `ChunkSkirts` instead adds a skirt along each mesh edge that lies on a linked chunk border, through the hooks in 1.5. `AsteroidOre.shader` lights a back face whose normal faces the camera as surface, so skirts shade like the rock around them.
- The **Voxel LOD** object in the scene runs it (Full Detail Distance, Max LOD; grinders count as viewers).
- **Why the planet rarely looks any different:** it's 128 m across (4 chunks of 32 m), and Full Detail Distance (150 m) is measured to each chunk's nearest point. From anywhere near it, every chunk is within 150 m of a viewer, and the grinder parked by it is a viewer too. A chunk only changes LOD when it's rebuilt, and that waits its turn in the hull queue. To see it, lower Full Detail Distance (e.g. 20–30) or fly the camera a few hundred metres away with the grinder elsewhere, and watch the triangles in a wireframe view. The readout (`chunksPerLod`) shows how many chunks are at each level.

### 2.13 Colliders built off the main thread (ColliderBaker)

- Through `VoxelPiece.ColliderOverride` (1.5), each piece's mesh is cut into convex pieces about **Collider Cell Voxels** wide (Asteroid Poly, default 4 = 2 m), baked with `Physics.BakeMesh` in a job, then assigned to MeshColliders on a child object "Collider pieces" a frame or two later. Assigning a mesh baked with the same cooking options reuses the cooked data.
- Small convex pieces are what let every body be a moving Rigidbody without filling in the holes the grinder digs.
- Relies on `EnableCollision` being called after every mesh change (from `finishCalculation`) and on `VoxelPiece.timeOfLastChange`.
- In edit mode bodies get no colliders at all.
- **Pieces PhysX can't build (`ColliderBaker.MakeCookable`).** Cuts leave nearly flat patches (part of a flat cut face in a cell), thin slivers between close cuts, and near-duplicate points. PhysX's QuickHull logs errors on these ("convex hull does not have vertex-to-face info", "Failed to create Convex Mesh"), and on some inputs **crashes the editor** (`local::QuickHull::addPointToHull`, hit by a test on 2026-12-04). Before baking, a piece's points are therefore:
  - merged when closer than 1% of a collider cell;
  - dropped when the piece is smaller than a fifth of a voxel;
  - thickened to half a voxel where the piece is thinner than that. A surface patch is thickened inward, against its triangles' facing; a needle is thickened both ways.
  
  So a flat cut face now gets a collider half a voxel deep; before, it got none. Tested on 8,000+ random flat, needle, speck and near-duplicate point sets: PhysX accepted every one that passed, with no errors.

  **2026-12-24:** the merge compared rounded grid cells, so two points either side of a cell border stayed as close as 0.0001 of a cell, thickening could make new near-duplicates, and
  points that aren't numbers passed. Of 40,000 random sets a third went to PhysX with such points: the likely cause of the editor crash of 2026-12-23. Points are now merged by real distance
  (`WeldNear`), before and after thickening, sets with NaN or huge points are refused, and every request is centred on its own middle. 80,000 sets baked with no PhysX error.
- **Pieces PhysX still refuses** (rare: one piece in a whole session of generating and splitting the planet, 2026-12-04) are not degenerate. The one caught was 12 well-spread points, 1.46 m across and 0.24 m thick, at about 22 m from the mesh origin on grid-aligned values. The same points moved anywhere else (even 32 m out), or nudged by 1 mm, cook fine, so it's the exact float values, not something MakeCookable can foresee. They say so only by logging an error on the cooking thread. Each worker notes which mesh it's cooking; an error logged meanwhile marks it (`Application.logMessageReceivedThreaded`). Marked meshes are left out instead of being put on a collider, which would cook them again on the main thread and log the errors again. `ColliderBaker.FailedBakes` counts them; `FailedSamples` keeps the vertices of the last 16, to work out what MakeCookable missed.
- **Sleep:** changing a body's colliders wakes it and restarts PhysX's countdown to sleep. A body rebuilding changes some every frame, so it never got to sleep, and an awake body costs PhysX time for every one of its pieces every step. Measured: ~0.45 µs per piece per step whether moving or not, so ~9–12 ms per step for two planet halves (~19,000 pieces), against ~0.5 ms asleep. After assigning, the baker puts a body back to sleep if it was asleep, or slow enough that PhysX would sleep it anyway (kinetic energy per unit mass under `sleepThreshold`).
- **Proximity: pieces are only on where something could touch them** (2026-12-05). Every collider change on an awake body costs PhysX time in proportion to how many pieces that body has on. Grinding the planet (13,874 pieces, woken by the tractor) cost 46 ms of `Physics.Simulate` plus 22 ms of fetch a frame. Now, in `FixedUpdate`, each body keeps only the pieces near something else switched on:
  - Anything with a Rigidbody that isn't a body (found every 0.5 s; `ColliderBaker.Track` adds one at once, used for projectiles). It reaches as far as the box of its colliders, plus the grinder's `WorkBounds` (harvest zone, feed reach and the space behind the face).
  - Other bodies, piece against piece, where their boxes come close.

  Each box is swept along the relative velocity for **Lookahead** (0.5 s) and grown by **Margin** (3 m). A piece switches on as soon as a box reaches it, and off after **Linger** (1 s) with nothing near. Measured in the grinder scene: 35–140 of 14,427 pieces on; grinding the planet with the tractor on gives `Physics.Simulate` 0.1 ms and 88 fps.
  - **How it stays cheap.** Piece boxes are kept in their chunk's own space and only change when a piece is rebuilt; a rebuilt piece just grows its chunk's box. Each step only chunk boxes go to world space. Whatever is near is tested body box first, then chunk box, then piece box, in the chunk's space. Each step only looks at the pieces that are near something or have colliders on (the active list); the counts are kept as pieces change. Cost: ~0.25 ms a frame with the 10x planet in the scene, 0.007 ms of it on pieces.
  - **The halves of a split are skipped while their `SplitCollisionGuard` lives** (`SplitCollisionGuard.Guarding`): along the cut they ignore each other anyway. Splitting the 10x planet switched on 7,400 pieces along its kilometre-wide cut, and cost 77 ms a frame in proximity and 27 ms in physics while it rebuilt; skipped, 3.3 ms and 0.8 ms. Once the guard goes (halves 3 m apart, drift over), proximity treats them like any two bodies.
  - Tested: projectiles (25 m/s) hit bodies that had no pieces on; the grinder pushes asteroids with no pieces on; one asteroid knocks another; a split's halves part normally.
  - A piece switched back on goes through `CollidersAssigned` again, so `SplitCollisionGuard` re-ignores it against the other half.
  - Disabled colliders keep their mesh, so switching one back on doesn't re-cook it.
  - A body that was asleep is put back to sleep after its pieces are switched.
  - **Static colliders (no Rigidbody) are not sources.** A body drifting into scenery would pass through it. Give scenery a kinematic Rigidbody, or add it to the sources, if that's ever needed.
  - The **Proximity** checkbox on the baker turns it off (every piece on, as before). The readout shows `collidersOn` / `collidersAll` and `proximityMs`.
- **Tools find bodies by their voxels (`BodyRaycast`)**, since most pieces are off. A ray steps half a voxel at a time through each chunk it crosses. It reads density the way the hull does: each value sits at its voxel's lower corner (2.10), blended trilinearly, with neighbouring chunks read across borders. It refines the crossing of the surface level (128) and takes the normal from the density gradient. Non-body colliders (the grinder) are still found with `Physics.Raycast`. A chunk whose voxel tree is being written (`IsUpdatingVoxelTree`) can't be read that frame, so its switched-on pieces answer instead.
  - Checked against the rendered mesh on 461 rays at the 0.5 m asteroids: median difference 0.00 m, and 75% within 0.07 m. The colliders were further off: median 0.14 m short, a quarter more than 0.39 m short, because convex pieces bridge dents.
  - On the 2 m planet the voxel and collider hits agree within 0.11 m.
  - Cost: ~0.06 ms a ray (a collider ray is ~0.005 ms), fine for tools at one ray a frame.
  - Used by the debug mining laser, dig/add, hitscan, the cross-section cut and the split laser.

### 2.14 Every body is dynamic

- The planet is a non-kinematic Rigidbody like the asteroids (no gravity). Mass, centre of mass and inertia come from the voxel count (`AsteroidBody`), set explicitly on the Rigidbody, so PhysX doesn't derive them from the thousands of collider pieces.
- Edit mode briefly logged "Dynamic actor with illegal collision shapes" while the planet switched over from non-convex colliders; it stops once the body regenerates.
- **Before the first count** a body has the scene's placeholder mass (the planet's is 6,000) while its colliders appear chunk by chunk. Whatever they land on shoved it like a light body, and the velocity stayed when the real mass arrived: the planet drifted off at 3.4 m/s. Until its first count, `AsteroidBody.FixedUpdate` holds a body at its start motion. It only writes the velocity when something has changed it (and never while asleep): writing it wakes the body, and an awake generating planet cost 4–8 ms per physics step.
- **Placeholder mass properties until the first count** (`AsteroidBody.UsePlaceholderMassProperties`, from `Start`): centre of mass at the body's centre, inertia of a solid ball its size. Left automatic, PhysX worked them out again over every collider piece each time one was added (~13,000 while the planet generates). That was 130–180 ms a frame, and with slow frames physics ran 14–16 steps a frame: 3–4 fps for the first ~15 s. Each time the centre of mass moved, the body also jumped to keep it in place, 6–7 m over the planet's generation, with its velocity reading zero. Now ~2 ms a frame, 12–45 fps while generating, and the planet doesn't move.
- **`Settled` waits for world generation** (`AsteroidBody.WorldPending`: `WorldGenerator.workStack` not empty, or Generate On Start not run yet). Between world passes nothing on the generator itself is dirty, so the planet used to be counted halfway through generating (4.9 or 5.9 million kg depending on timing, against 6.56 million).
- **Broadphase:** Project Settings > Physics is set to Automatic Box Pruning (was Sweep and Prune). It helps a little with tens of thousands of moving pieces (~9.0 → 8.6 ms per step); the big win is sleep (2.13).

### 2.15 Splitting a chunked body

- Whole chunks move to the new body by `SetParent`. PhysX then moves every live collider piece from one body to the other, one at a time (`Physics.HandleColliderHierarchyChanges`, ~1 s for 16 planet chunks). `AsteroidSplitter` switches the chunk's colliders off for the move and back on after: ~0.45 s.
- The copied chunk takes the original's local pose under the new root. `Instantiate(chunk, holder)` keeps the local position relative to the holder, which put the copy in the wrong place and made the cuts (placed in world space) clear it entirely.
- `SplitCollisionGuard` only compares pieces near the cut, sorted into a grid, once per frame (not per physics step; slow frames run many).
- Bodies use **Continuous Speculative** collision detection (`AsteroidBody.Start`, `AsteroidPoly`): Continuous Dynamic cost ~14 ms per physics step in CCD work with ~13,500 pieces.
- **Measured (planet, 2026-12-04):** split 0.72–0.85 s on the main thread, both halves rebuilt and counted ~2–6 s later with 100–900 ms frames meanwhile. Mass after = before minus the kerf slab (0.7%). Asteroids: ~20 ms, mass exact with kerf 0.
- **The new body's Rigidbody gets fixed mass properties** (the original's centre of mass and inertia, until it's counted). Left automatic, PhysX worked them out again over every collider piece each time one was added; moving 50 planet chunks took 16 s. Now ~0.1–0.35 s.
- **Stale pieces:** a cut chunk keeps its old meshes and colliders until its cells are rebuilt. At the split, pieces reaching past the cut lose their colliders (`ColliderBaker.DropColliders`) and pieces wholly past it are hidden until rebuilt.
- **No cut during a hull batch:** `Split` returns null (try again next frame) while a chunk it would cut has a batch in progress (1.11). See also 1.10.
- **Kerf:** at least two voxels (`AsteroidSplitter.MinKerfVoxels`). With one, the halves' surfaces (and pieces thickened by MakeCookable) could touch by 0.1–0.2 m, and PhysX pushed them apart once the guard ended. That woke them for good.
- **Push:** one impulse shared by mass. The halves part at 2 × separation speed, and the lighter one takes more of it. Mass is guessed from the chunks on each side (a crossed chunk counts half), since the halves aren't counted yet. For bodies of several chunks, `SplitCollisionGuard` takes the push back off over 3 s once both halves are counted and they've drifted 1/8 of the body's size apart, so they can sleep. An awake planet half costs ~5 ms per physics step. (Before: the push fell with the square of the size past 32 m, so a planet half got ~0.03 m/s and barely moved.)
- **Empty chunks are removed:** after a split, each half's next count notes the chunks with no visible rock, and `AsteroidBody.RemoveEmptyChunks` removes them once the body's hulls are idle. Each chunk costs memory whatever it holds (see 1.12), and the next split would copy it again. Neighbours are unlinked without a rebuild (`BodyChunks.Forget`): a hull with Closed Hull reads a missing neighbour as empty, which it was.
- **`SplitCollisionGuard` lasts until the halves are 3 m apart** (`ClearDistance`, measured along the cut's normal between the bodies' roots, in the original's space). Before, it ended on a timer, and two cut faces a kerf apart, each made of thousands of small convex pieces, caught on each other at the slightest nudge. Big halves barely move apart on their own (see Push), so they usually keep ignoring each other near the cut until something moves them. Pushed back into each other near the cut, they pass through. Once neither half is rebuilding, it refreshes the ignored pairs every 0.5 s instead of every frame. Roots, not centres of mass: each half's centre of mass jumps to its own middle when it's counted, which ended the first version of this after a few seconds.
- **The guard only looks at changed colliders.** It checked every piece near the cut against the other half every frame while either half rebuilt, and ignored the same pairs again each time: 64 ms per frame with three guards, the biggest cost after a split. Now it does one full pass at the split (only chunks near the plane), then only the pieces `ColliderBaker` hands new colliders (`ColliderBaker.CollidersAssigned`), each against a grid of the other half's pieces near the cut.
- **Measured after these (planet cut in two, then a half cut again 12 s later, 2026-12-04):** splits 0.6–2 s; all three pieces asleep throughout; physics 0.3–1.2 ms per step; 15 → 46 fps over 30 s while rebuilding; no overlapping colliders; no errors. Mass 6,555,491 → 6,417,614: the two 1 m kerf slabs, 2.1%.

- **Faster splits (2026-12-22):** the crossed chunk's layers are read side by side in jobs and handed to the copy without managed arrays (`ReadLayers`, `FillLayers`); the cut queues its edits a layer at a time; and the halves skip Voxelica's repeat rebuilds (`SupressPostProcess`), which gave the same meshes. Numbers in PERFORMANCE.md.

### 2.16 A stand-in while a body generates (BodyStandIn)

- **For now it's a plain light blue sphere** of the body's base radius (planet-pass radius plus the surface offset), slightly emissive, URP Lit, so it's obvious the body is still generating. `BodyStandIn.DetailedShape = true` switches back to the low-detail copy described below.
- **What:** `AsteroidBody.Start` adds `BodyStandIn`. On its first LateUpdate, if any chunk isn't generated and meshed yet, it builds a low-detail copy of the body (an icosphere: 10,242 vertices for chunked bodies, 2,562 otherwise).
  - **Shape:** pushed out to the surface by the same noise as Voxelica's planet pass on dimension 0. Read from the first chunk's `WorldAlgorithm_PerlinNoise_Planet`: radius, amplitude and frequency scaled by Root Size, octaves, lacunarity, gain, Normalized, and the falloff to the surface level.
  - **Colour:** from the same `OreField` as world generation, written as slot shares into UV2–4.
  - **Look:** it uses the hull's own material and the palette's `_SlotMatter` values, so it renders like the real body without the fine detail. Built in one Burst job: ~14 ms for all 14 bodies at Play start.
- **Hiding the real pieces:** `ModularUniformVisualHull.AfterCellApplied` (1.5) sets `forceRenderingOff` on each new piece of a body behind a stand-in. When every chunk has been ready for 3 frames in a row, all pieces are shown at once and the stand-in goes; the timeout is 90 s.
- **Ready means:** no queued world generation (`WorldGenerator.workStack`, public), `IsIdle`, not `HullsDirty`, not `Locked`.
- **Skipped for:**
  - split halves (`AsteroidBody.NoStandIn`, set by the splitter);
  - bodies loaded from a save;
  - bodies without the planet pass;
  - bodies already meshed (e.g. spawner copies of generated prototypes).
- **Measured (2026-12-04):** at Play start, the planet showed at ~19 s with the light blue sphere. Earlier the same day, every body sat behind its stand-in until ~26–30 s. That's how long Voxelica's hull meshing really takes: one generator at a time, behind the planet; a small asteroid's first piece appears at ~22 s. Before, this showed as chunks and asteroids popping in one by one.

### 2.17 Big bodies: the 10x planet stress test (2026-12-05)

This was measured with `StressPlanetSpawner`, which made **Planet XL** (now **Planet**) when Play started: a copy of the planet (now the Moon), ten times as wide (1280 m volume, ~1075 m of rock, 6.6 billion mass), 300 m beyond the grinder. Since 2026-12-05 the Planet is an ordinary body in the scene at 10 m voxels (8 chunks of 640 m, 4,096 hull cells), loaded from its save (2.19), and the spawner is gone. Spawning one body at Play needed `AsteroidPoly.ApplyTo(body)`, which lays out and regenerates one body (`ApplyNow` regenerates them all). Measured on a 16 GB, 8-core machine with a GTX 1060:

- **At 2.5 m voxels it doesn't fit.** That's 512 voxels across: 512 chunks of 160 m, 134 million voxels. Laying out the chunks froze the game for 49 s. While all 512 hulls were being built, memory passed 8 GB above the scene's before one mesh was done; it was stopped there. Placed in the scene, it generated in edit mode and the editor reached 13.5 GB with the machine swapping. Memory goes by chunk (~8 MB each, 13 layers) and by hull cell (~14 KB each). A hull makes every cell's piece, surface or not: 262,144 with 8-voxel cells.
- **At 5 m voxels it does**: 64 chunks of 320 m, 32,768 hull cells (3,570 with surface), ~35,000 collider pieces. Ready ~55 s after Play, with one 7 s freeze when the chunks are laid out; +0.9 GB (peak +1.8 GB).
- **Idle:** 50–52 fps; proximity 0.25 ms; 8 of ~50,000 collider pieces on.
- **Grinding it with the tractor on:** 61 fps, `Physics.Simulate` 0.2 ms. (At the time, voxels wider than the harvest zone left harvesting to the nearest-voxel fallback; fixed, see 2.18.)
- **Tools:** a projectile from 150 m hits; a 10 m dig rebuilds in one frame (72 ms). A voxel raycast from 2 km takes ~0.9 ms (worst 2 ms), as it steps through every 320 m chunk it crosses. Its hits land a median 2 m behind the colliders', which are 5 m convex pieces that bulge past the surface.
- **Splitting it through the middle:** the split call freezes the game for 3.3–5.7 s (16 chunks moved, 32 cut; about half of it is `FillCopy`, writing the copied voxels into the new chunks). The halves then rebuild for ~14 s at ~15 fps, mostly Voxelica's hull rebuild and the composition count. Physics stays under 1 ms, and memory rises by ~0.45 GB.
- **Costs that scaled with piece count, now fixed:**
  - `AsteroidPalette` pushed its slot table to every renderer every frame (33 ms with this planet). It now colours a piece once, when the piece first gets a mesh (`ColliderBaker.MeshChanged`), and every piece again only when the slots change.
  - `AsteroidPoly`'s triangle readout walked every piece every frame (19 ms). It's now once a second in Play.
  - Empty hull pieces kept their renderers on, and Unity updates every enabled renderer's bounds whenever its body moves (11.6 ms while the tractor nudged the planet; now 2.4 ms). `ColliderBaker`'s hook (1.5) switches a piece's renderer off while its mesh is empty. It relies on `EnableCollision` running after every mesh change, so `AsteroidPoly` keeps `NoDistanceCollision` off.
  - Proximity: see 2.13.
- **Still to do for bigger or finer bodies:**
  - Make hull pieces only for cells the surface passes through. That's a Voxelica change in `ModularUniformVisualHull`.
  - Cut the per-chunk memory, or give a body bigger chunks.
  - Move the split's `FillCopy` and the chunk layout off the main thread.
  - Bake colliders only for pieces proximity wants, instead of all of them.

### 2.18 Harvesting follows the drawn surface (Grinder, 2026-12-05)

With the Planet (then Planet XL) at 10 m voxels, a tier-1 grinder (zone 5 × 5 × 2 m) pressed fully into the rock harvested 11.8 Mass/s of the expected 62.5, in lumps of ~79 Mass a few times a minute, and its readout showed 1 voxel in the zone. The cause is how the hull draws rock (2.10): the surface is the trilinear blend of the eight voxel corners around a point. Near the surface, the rock you see is mostly blended from voxels at or below the surface level (128); one zone measured had densities 145 and 114. The grinder took Mass only from each voxel's density above 128, in cells overlapping the zone (shares from 27 sample points), so there was next to nothing to take, and each density unit it did take was 79 Mass.

`Grinder.MeltZone` now works from the blended density:

- It samples the zone (and the 0.5 m strip behind it) on a grid about one voxel apart, with at least 6 × 6 × 5 points and at most 32 per axis. At that spacing the blend weights add up the same for every voxel, so all of them melt evenly.
- **Melting:** each point melts its volume's worth of density at the full rate from its eight corners, split by the blend weights. It melts corners below the surface level too, so the hull keeps shrinking smoothly.
- **Mass:** a point gives its volume's worth of Mass if its blended density is above the surface level. The ore mix is blended the same way. Mass is a float, so it arrives smoothly.
- **Chunk borders:** each chunk melts only its own corners and reads its neighbours' for the blend. A neighbour being written by a Voxelica job reads as unknown, and the point is skipped for that step. A point's Mass goes to the chunk whose cell holds it, so nothing counts twice.
- **Fallback:** it now runs only for a body with no rock showing anywhere in the zone during the last 0.5 s, and it is decided per body rather than per chunk. When a chunk across a border ran it on its own, it took ~8% extra. Its Mass is counted from the unrounded melt, so it no longer comes in whole density units.
- **Readout:** the grinder panel shows "N% rock · M voxels". N is the share of the zone where rock shows.

Measured at tier 1 (full-zone rate 62.5 Mass/s), with the zone held still:

| Voxels | Zone buried (face 3 m in) | Face 1–1.2 m in | Just touching |
|---|---|---|---|
| 10 m (Planet) | 100% of full, including at the corner where 4 chunks meet (was 19%, 3 lumps in 20 s) | 42–50% | fallback ~6% |
| 5 m (640 m test planet, 8 chunks) | 101% at a chunk border | 27% | fallback 12% |
| 2 m (Moon) | 96–102% | 30% | fallback 6% |
| 0.5 m (Asteroid B) | 85% (the zone is partly outside this small asteroid) | 4–14% | |

In every case the rate followed the rock fill. A step (every 0.2 s, all chunks near the zone) costs 0.2–0.6 ms; the worst was 2 ms, at 0.5 m voxels.

This depends on the hull's corner placement and trilinear blend (2.10) staying as they are. `BodyRaycast` reads density the same way.

### 2.19 Body saves: bodies load instead of generating (BodySaves, 2026-12-05)

`BodySaves` ("Body Saves" in the grinder scene) stores every body's voxels on disk. In Play, bodies load from those files instead of running their world generators.

- **Files:** `Assets/StreamingAssets/Body Saves/<scene>/<parent path - body name>.bytes`, one per `AsteroidBody`, nested bodies included. Names that repeat get " (2)", " (3)" in hierarchy order. The grinder scene's 14 bodies take 3.1 MB: Moon ~1.5 MB, Planet ~1.46 MB, the rest 7–92 KB.
- **Format:**
  - An uncompressed header: "SDBS", version, the body's fingerprint, when it was saved, and its count (slot masses, visible mass and voxels, centre of mass, inertia).
  - Then the chunks, deflate-compressed. Per layer (dimension) the file keeps the most common value as a baseline, plus the octree blocks that differ from it, as (x, y, z, depth, id).
  - Loading writes the baseline as one depth-0 entry that fills the whole tree, then the blocks, all with `_SetVoxels_Inner`.
- **Fingerprint (editor only):** a hash of everything that shapes the voxels: the body's scale, its `BodyShape` and `AsteroidPalette`, each chunk's layout, and the JSON of its `WorldGenerator`, `WorldAlgorithm` and `WorldAlgorithmCluster` components. Instance IDs and Voxelica's transient `Works` field are stripped from the JSON, or a body would look changed while it regenerates. A save whose fingerprint doesn't match is stale. In the editor a stale body generates as before, with a warning naming the reason. Builds don't check the fingerprint, so re-save before building.
- **Saving:** in edit mode, a second after any change to the scene, stale bodies are saved again. A body still generating is retried until it's done, for up to two minutes. "Stardust/Save Bodies Now" (or the component's menu) saves them all.
  - Saving when Play is pressed doesn't work: Voxelica frees every generator when the Play mode changes, before any other handler runs, so there's nothing left to read.
- **Loading (Play):** in `Awake` (execution order -1000), each body with a valid save gets `GenerateOnStart` off on its world generators and `LoadOnStart` off on its save systems. It takes its count straight from the header, so its mass and inertia are right from the first frame. The files are decoded on worker threads and applied in `Start`/`Update`. A file that fails to apply logs an error and the body generates instead.
- **Voxelica parts it relies on:** `_SetVoxels_Inner` and `_PeekVoxelId_InnerCoordinate` with `NativeVoxelTree.INNERWIDTH` (65,536) coordinates; `SubdivisionPower` 2 for the octree packing (other values are saved voxel by voxel, much larger); `GenerateBlock`, `CleanUp`, `SetAllRegionsDirty`, `InitializeGeneratorAndApplyWorld`; the flags `IsInitialized`, `VoxelTreeDirty`, `Locked`, `WorldGenerator.GenerateOnStart` and `VoxelSaveSystem.LoadOnStart`. If an update changes the tree's coordinates or how `_SetVoxels_Inner` orders its entries, re-save and compare (the loaded trees hashed the same as the generated ones on 2026-12-05).

### 2.20 What Play start costs now (editor, 2026-12-05)

Measured in the grinder scene: Planet (1280 m, 10 m voxels, 8 chunks, 4,096 hull cells), Moon (64 chunks) and 12 asteroids, on the 16 GB, 8-core machine.

| | Every body counted | Every body meshed (after the scene loaded) | First frame |
|---|---|---|---|
| With saves (2.19) | at the first frame | 15.0–21.3 s | 1.5–1.8 s (applying all saves: 0.77–0.91 s) |
| Without | 13–24 s | 17.4–28.7 s | |

- **Before the scene even loads: 12–15 s of domain reload.** Unity reloads every script when Play is pressed ("Enter Play Mode Options" are off). Domain Reload Profiling showed 11.4–13.7 s: `BeginReloadAssembly` ~2.9 s, `FinalizeReload` ~8.4 s (`[InitializeOnLoad]` ~1.9 s, `[InitializeOnLoadMethod]` ~1.3 s, restoring the scene's objects ~2.1 s). Turning the reload off would save most of it. Every static in our scripts and in Voxelica (`ContainerStaticLibrary.AsyncLock`, the tree reservoir, pools) would then need resetting on Play start, and Voxelica isn't written for that.
- **After the scene loads, it's hull meshing.** One generator meshes at a time (the shared `AsyncLock`), a few cells per batch (about one per core), and every cell is meshed whether the surface crosses it or not. About 80% of the Planet's cells have no surface. Even Asteroid A takes ~11 s, because it waits for the others. Both fixes are Voxelica edits: skip cells with no surface, or mesh in bigger batches (or several generators at once) while starting.

### 2.21 Debug and profiling additions, and what they cost

For keeping track while Voxelica is updated. Nothing here changes behaviour.

- **Profiler markers** (1.7, and ~40 `Stardust.*` markers in our scripts): `ProfilerMarker.Begin`/`End` are compiled out of release builds, and cost tens of nanoseconds in the editor and development builds when the Profiler isn't recording. The hull markers wrap batch stages, not cells. Fine to keep.
- **On-screen panels** (`OnGUI`): `AsteroidPlayerTools`, `AsteroidSpawner`, `DebugMiningLaser`, `GrinderPilot` and `HullBudgetController`. Any component with an `OnGUI` method makes Unity run IMGUI for it at least twice a frame, even if it returns at once: roughly 0.05–0.2 ms each, with a little garbage. `DebugMiningLaser` builds its text on every GUI event. For a shipped build, move these to the game's UI or leave the components out.
- **Scans on a timer:** these cause a small spike every so often, not a cost every frame. They grow with the number of bodies and hull pieces.
  - `AsteroidPoly` walks every hull piece of every body once a second for its triangle readout. That's the one that cost 19 ms a frame before it was throttled (2.17), so it may still be a once-a-second hitch with the Planet. It's a readout only.
  - `HullBudgetController` lists every hull once a second (`FindObjectsByType`, plus `GetComponentInParent` per hull).
  - `DebugMiningLaser` counts bodies once a second.
  - `ColliderBaker` looks for new rigidbodies every 0.5 s.
  - `VoxelLod` finds grinders and bodies at each LOD check.
- **Log lines:** only on events (a body removed, a save report, the laser), never every frame.
- **`BodySaves`:** in Play its `Update` returns at once after the start-up report. In edit mode, the auto-save hashes every body's settings a second after each scene change.
- **AFPSCounter** (third-party FPS counter in the scene): light, but it threw NullReferenceExceptions after scripts were recompiled during Play.
