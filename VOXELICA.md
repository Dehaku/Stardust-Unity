---
name: voxelica
description: How to work on Stardust's voxel bodies (asteroids, moons, planets) and the Voxelica asset under them. Read before editing, cutting, splitting, generating, loading, meshing or reading voxels; before touching Assets/Fraktalia or Assets/Scripts/Asteroids; and when a body is slow to appear, freezes the game, shows cracks, seams or missing pieces, or counts the wrong Mass.
---

# Voxelica: working on voxel bodies

The working guide: how it fits together, the rules, recipes, how to measure and check, and what a symptom usually means. Two other files
hold the rest, so don't repeat them here:
- **Voxelica Stardust Edits.md** is the log: every change inside the asset (section 1, needed after an asset update) and every Voxelica
  behaviour our code leans on, with measurements (section 2). "Log 1.9" below means section 1.9 there. Read a section before changing its code.
- **PERFORMANCE.md** has the general measuring tools and the dated findings. Anything with a position also follows FLOATING-ORIGIN.md.

The vendor's manual is `Assets/Fraktalia/VoxelGenerator/Documentation/VoxelGenerator.pdf` (only in checkouts that have the asset).

## 1. Before you start
1. Is the file tracked? `git ls-files --error-unmatch <file>`. Most of `Assets/Fraktalia` is git-ignored, so an edit to an untracked file never
   reaches the repo. Prefer putting the change in a tracked file; a new one needs the user's OK and its own exception in `.gitignore`.
2. A tracked file must not need an edit that lives in an untracked one: that breaks a fresh clone.
3. Mark every change in the asset with `// Stardust edit: why`, and add a section to the log: file, change, why, how to check it.
4. Prefer a hook or a change in our own scripts to a change in the asset. Existing hooks: `ModularUniformVisualHull.BeforeCellApplied` and
   `AfterCellApplied`, `VoxelPiece.ColliderOverride` and `PieceDestroyed`, `ColliderBaker.MeshChanged` and `CollidersAssigned`.
5. Take "before" numbers and pictures first (section 6). Afterwards it is too late.

## 2. How it fits together

**A body** is an `AsteroidBody` (Rigidbody, Mass ledger) whose direct children are its **chunks**, one `VoxelGenerator` each, on a grid
(`ChunkHash`). A small asteroid is one chunk; a big body can be several, and never assume how many: go through `body.Chunks`.

**A chunk** holds one octree per **layer** (Voxelica says dimension), values 0-255:

| Layer | Holds |
|---|---|
| 0 | density. Above 128 (`AsteroidBody.SurfaceLevel`) is rock |
| 1 to N | the share of each palette slot (`AsteroidOres.Dimension`) |
| N + 1 | freshness: 0 weathered crust, 255 freshly cut (`BodyFresh`) |

**The hull** (`ModularUniformVisualHull`) meshes the chunk in `Cell_Subdivision`^3 **cells** of `width`^3 voxels, one mesh piece (`VoxelMeshes[i]`) per
cell, with `i = x + y*n + z*n*n`. Voxel size = `RootSize / (Cell_Subdivision * width)`; get it from `AsteroidPoly.VoxelSize(chunk)`.

**From an edit to the screen:**
1. `_SetVoxel...` only queues the change (`VoxelTreeDirty`). Queued changes to a layer are applied in the order they were queued.
2. `applyPendingTreeChanges`: a job per layer writes the trees (`IsUpdatingVoxelTree`).
3. `updateRegions`: the cells in the regions marked with `SetRegionsDirty` join the hull's queue (`HullsDirty`).
4. `updateHulls`: takes the **hull lock**, then meshes one batch of up to `NumCores` cells: read the grid, marching cubes, normals, materials.
5. `finishCalculation`: the meshes go on the pieces, then `ColliderBaker` cuts and bakes colliders in jobs.
6. A few idle steps later Voxelica builds every changed cell again (its "post process"), unless `SupressPostProcess` was set (its spelling).

**Shared by the whole game, so one stuck or greedy body holds up the others:**
- **The hull lock** (`ContainerStaticLibrary.AsyncLock`): one chunk meshes at a time, because all hulls share the same lists per core (log 1.4, 1.9).
- **World generation:** one body generates at a time, in one shared routine (log 1.6, 1.17).
- **The time budget** (`StardustBudget`, 5 ms a frame): shared by generation (at most half of it), edits and meshing (log 1.16).
- **Turns:** a chunk with `Urgent` set (on screen, not behind a stand-in) gets the lock before loading ones. `HullBudgetController` sets it, so a
  scene with bodies needs that component (the main menu once lacked it).

**Which script does what** (`Assets/Scripts/Asteroids`):

| Job | Script |
|---|---|
| Layout: voxel size, chunks, cells, dimensions | `AsteroidPoly`, per body `BodyShape` |
| Ores and palette | `AsteroidOres`, `AsteroidPalette`, `WorldAlgorithm_AsteroidOre` |
| Dig, add, cut away a side | `AsteroidCutter` |
| Split in two | `AsteroidSplitter`, then `SplitCollisionGuard` |
| Take out a vein or refill | `BodyExtract`, `BodyRefill`, `ChunkFiller` |
| Rays against rock | `BodyRaycast` |
| Links between chunks, detail levels, cracks between them | `BodyChunks`, `VoxelLod`, `ChunkSkirts` |
| Colliders | `ColliderBaker` |
| Hidden until whole | `BodyStandIn` |
| Finer voxels where a tool digs | `LocalDetail`, `FineCut` (section 5a) |
| Save and load voxels | `BodySaves` |
| Frames a rebuild may spread over | `HullBudgetController` |

## 3. Rules

**Reading and writing voxels**
- **Edit at `LocalDetail.DepthAt(chunk, local)`**, the depth the hull meshes at there (`AsteroidCutter.EditDepth(chunk)`, or deeper in fine rock).
  Finer doesn't show; coarser is blocky, and replaces everything under that node. That is also the fast way to clear or fill a big region: one entry at a coarse depth.
- **A value is drawn at its voxel's lower corner, not its centre** (log 2.10). Maths against the visible surface starts at the corner. Address the
  voxel by its centre when writing.
- **Work in whole inner coordinates** (0 to `NativeVoxelTree.INNERWIDTH`, 65,536 per chunk). `ConvertLocalToInner` rounds metres down: at some sizes
  three quarters of the width came out as 49151.99, one voxel off, and cracked the surface (log 1.14). For a cell use `CalculateInnerOffset`.
- **Read only when it is safe:** `BodyRaycast.Readable(chunk)`. A job may be writing the trees.
- **Clear every layer when removing rock for good** (`allLayers: true`), or ores and freshness stay in memory under empty space. Not right beside rock that
  stays: the new wall reads the ore of the voxels next to it, and shows hard-edged patches of bare rock where that was cleared.
- **Convert world positions to chunk-local before queueing or waiting:** bodies move, spin, and the origin shifts.

**After an edit**
- Mark what changed (`SetRegionsDirty`), then `AsteroidCutter.MarkForRecount(chunk)`, which also notes the body as edited so it gets saved. The
  grinder uses `RemoveMass` instead, as it knows what it took.
- Rebuild as little as possible: every touched cell is rebuilt whole. After a chunk link changes, rebuild only the border (`BodyChunks.RebuildBorder`).

- **A body held by clamps is kinematic**, so its Rigidbody's mass isn't kept up; the ship counts it live (`BodyWeld.Mass`). Whoever frees one calls
  `AsteroidBody.SyncRigidbody`, and code that makes a piece from a body calls `BodyWeld.FreePiece`, or the piece stays frozen to the ship.

**Waiting**
- **In Voxelica's routines, wait for a job with `StardustBudget.WaitFor(handle)`**, never a bare `while (!handle.IsCompleted) yield`: with worker threads
  that costs a frame per stage, and there are several stages for every batch.
- **Never `Complete()` straight after scheduling** when there is other work to start. Schedule all, `JobHandle.ScheduleBatchedJobs()`, then complete all.
- **An iterator that threw is dead.** Whatever steps a routine catches, logs, lets go of locks and starts a new routine; otherwise that body (or all of
  them) never updates again.
- **Whoever takes a shared lock or slot must let go in `CleanUp` too.** Bodies are removed halfway through everything.

**Editor**
- Pause edit-mode generation (Stardust/Pause Editor Generation, on by default). Don't change cell size in Play (log 2.5).
- Loading bodies from saves or generating them must give the same trees. If the layout of the layers changes, re-save (log 2.19).

## 4. Is it done? Three different questions

| Question | Test |
|---|---|
| Are the voxels final (safe to count, cut, copy)? | `body.Settled` |
| Is a chunk's mesh up to date? | `IsInitialized && !VoxelTreeDirty && !HullsDirty && !HullGeneratorsWorking` |
| Does the player see the whole body? | the mesh test on every chunk, and no `BodyStandIn` on the body |

- `Settled` says nothing about meshes. Voxelica's `IsIdle` is also true between two world generation passes, so it is not enough alone.
- Two things may still follow: the post process (section 2, step 6) and the recount (`body.Recounting`). A test should want about 20-30 calm frames in a row.
- `hull.BatchInFlight` means a batch is being calculated from the voxels as they were. Don't cut that chunk now: the old mesh lands after your cut.

## 5. Recipes

**Remove or add rock:** `AsteroidCutter.Cut(chunk, worldPoint, radius)` or `Add`. Every chunk it touches, freshness and the recount are handled.

**Cut one side away:** `AsteroidCutter.CutAway(body, point, normal, allLayers: true)` removes the side the normal points to.

**Split a body:** `AsteroidSplitter.Split(body, point, normal)`. Null means "not this frame" or "the plane missed": try again for a few seconds before
giving up. The original keeps the side away from the normal.

**Many edits at once:** collect them once, then queue them a layer at a time as one array. One call per voxel and layer was 13 times the calls.
```csharp
var batch = new NativeArray<NativeVoxelModificationData>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
// batch[i] = new NativeVoxelModificationData { X = centre.x, Y = centre.y, Z = centre.z, Depth = (byte)depth, ID = 0 }; // chunk-local centre
for (int layer = 0; layer < chunk.DimensionCount; layer++) chunk._SetVoxels(batch, layer);
batch.Dispose();
```

**Copy a chunk's voxels:** one `NativeVoxelConverter_V2` job per layer, all scheduled together, then hand each native list straight to `_SetVoxels`
(`AsteroidSplitter.ReadLayers`, `FillLayers`, `FreeLayers`). `VoxelSaveSystem.ConvertRaw_V2` reads layers one after another through managed arrays: 16 MB of
garbage on a planet. On the copy, switch off `WorldGenerator.GenerateOnStart` and `VoxelSaveSystem.LoadOnStart`, or it generates over the copied voxels.

**Skip the second rebuild:** set `chunk.SupressPostProcess = true` right after queueing a one-off edit (it lasts one round). Safe where the final voxels are
all queued already, checked for splits only. Check a new use with 6.3.

**Swap what is on screen without a flicker:** queue the fill and the cuts in the same frame, hide old pieces that are wholly gone, and take
the colliders off pieces that reach past the cut (`AsteroidSplitter.DropStalePieces`).

**Hide a piece:** `renderer.forceRenderingOff`, never `enabled = false`; Voxelica and `ColliderBaker` switch `enabled` themselves.

## 5a. Fine voxels where a tool digs (prototype, 2026-12-24)

The octree lets one voxel have children, so a big body can be fine in a few places. `LocalDetail.Prepare(body, world, radius)` splits the wide voxels a dig
reaches into voxels of 0.4 to 0.8 m, whatever the body's size: up to 6 halvings (`BodyResolution.FinestDug`, `MostHalvings`). Asteroids never change.
Each wide voxel that is split is left out of its hull cell's mesh, and **patches** draw it: cubes of 16^3 fine voxels with their own mesh and collider,
made only where the surface is. So a bite meshes one small patch, not the whole cell; that is what made half a metre affordable.

- **Before a dig:** call `Prepare`; if it returns false, don't dig this step, ask again. An additive edit queued with the split would be lost.
- **Sizes:** `LocalDetail.DigSpacing(body)` is the voxel width a dig will get. `FineCut.Sphere` cuts a smooth round hole; `PendingCrater.Cut` does it as soon as it can.
- **The ground must not move when it is split:** fine values are the distance to the triangles the wide voxels were drawn with (`ModularUniformVisualHull.WideVoxel`),
  not a blend of their corners, which was up to 3.7 m off. The first child keeps the wide voxel's own value, because wide cells beside it read that one.
- **Edges:** `ChunkSkirts` hangs a skirt from a patch's outer faces and from the hole in the wide mesh, and shortens it where there is no rock behind it.
- **Patch colliders are built round the patch's own middle** (`ColliderBaker.Request.origin`). Metre-wide pieces a kilometre from the chunk's corner made PhysX's
  hull builder fail ("convex hull init failed"), and once crashed the editor. A piece spans two fine voxels, so a flat one can lie over a narrow hole: a tool
  that touches it may have to look further for rock (`DrillWork.FarReach`).
- **Slices stay coarse** (the user, 2026-12-23), except through voxels already fine; `AsteroidSplitter` copies those to the new half (`LocalDetail.Copy`).
- **Set `SupressPostProcess`** with every dig in fine rock: meshing it twice was half the cost.
- **Mass:** splitting changes a body's count a little, either way, and `AdjustForDetail` puts that in the ledger at once.
- **Limits:** `LocalDetail.MaxPatches` for each body, 250 in a web build and 600 elsewhere. Past it, digs work in wide voxels. Fine chunks stay at LOD 0 within 300 m.
- **Saves:** the coarse body as always, then the fine voxels ("FIN2"); older builds ignore that part. The first version's "FINE" saves still load: `Upgrade` makes
  what nobody dug wide again and splits the rest further. Without that step an old save became 4,660 patches.
- **Not done:** Vein and Seam charges (`BodyExtract`), the Ooze beam, and craters from bodies that collide still dig in wide voxels. A charge freezes about 0.2 s
  when it goes off (`BodyRefill.Read`, `BlastCarve`, `ChunkFill`, all managed code). Not tried in a web build yet.

**Smoke** (the user, 2026-12-25: every digging tool has it): `DigSmoke` (`Tools/DigSmoke.cs`) is one shared particle system in the rock's own colour. A new digging tool calls
`DigSmoke.Puff` where it bites, with a rate through `DigSmoke.Due` so it doesn't depend on the frame rate; `DigSmoke.Cut` puffs along a cut. Blow it sideways or away from the
ship, or the hull hides it. Drill, laser, ship grinder and the Engine's ground grinder use it; the Mass cannon, charges and Ooze beam have their own older puffs.

## 6. Measuring and checking

Rules for the editor, Dev Saves and builds are in AGENTS.md. Run nothing else heavy meanwhile: a planet split measured 282 ms with the
test suite running beside it, and 55 ms alone. Repeat a timing before believing it.

### 6.1 A probe
A script for `unity command script eval --file probe.cs`, started in Play. It steps once a frame, writes to a log and stops itself; poll the log for
`END`. To try another `StardustBudget.FrameMs`, set it in the probe: it goes back to 5 when Play starts.
```csharp
string log = @"<scratch folder>\probe.log"; System.IO.File.WriteAllText(log, "");
System.Action<string> w = s => System.IO.File.AppendAllText(log, s + "\n");
UnityEngine.QualitySettings.vSyncCount = 0; UnityEngine.Application.targetFrameRate = 60; UnityEngine.Application.runInBackground = true;
int stage = 0, last = -1, calm = 0; float t0 = 0f; AsteroidBody body = null;
System.Func<AsteroidBody, bool> busy = b => { if (b == null) return false; foreach (var g in b.Chunks) if (g == null || !g.IsInitialized || g.VoxelTreeDirty || g.HullsDirty || g.HullGeneratorsWorking) return true; return false; };
UnityEditor.EditorApplication.CallbackFunction step = null;
step = () => {
  if (!UnityEditor.EditorApplication.isPlaying) { UnityEditor.EditorApplication.update -= step; return; }
  if (UnityEngine.Time.frameCount == last) return; last = UnityEngine.Time.frameCount; float now = UnityEngine.Time.realtimeSinceStartup;
  try {
    if (stage == 0) { UnityEngine.SceneManagement.SceneManager.LoadScene("Stardust"); t0 = now; stage = 1; }
    else if (stage == 1) { // beside the nearest planet, 180 m off its surface (false: a moon)
      if (Pilot.Ship == null || AsteroidStreamer.Active == null || AsteroidStreamer.Active.BigBodies == null || now - t0 < 5f) return;
      w(GalaxyDebug.JumpToBigBody(true, 180f)); t0 = now; stage = 2; }
    else if (stage == 2) { // until it is whole and calm
      foreach (var b in AsteroidBody.All) if (b != null && b.name.StartsWith("Planet")) body = b;
      bool whole = body != null && body.Settled && !busy(body) && !body.Recounting && !body.TryGetComponent(out BodyStandIn _);
      calm = whole ? calm + 1 : 0;
      if (calm > 30) { w("whole after " + (now - t0).ToString("0.0") + " s"); stage = 3; }
      else if (now - t0 > 20f) { w("never whole"); stage = 9; } }
    else if (stage == 3) { /* do the thing here, time it, then */ stage = 9; }
    else { w("END"); UnityEditor.EditorApplication.update -= step; }
  } catch (System.Exception e) { w("PROBE " + e + "\nEND"); UnityEditor.EditorApplication.update -= step; }
};
UnityEditor.EditorApplication.update += step; return "probe on";
```
Afterwards: stop Play, `DevSaves.Use(false)`, `Application.targetFrameRate = -1`, and check that the open scene isn't dirty.

### 6.2 What to time
- **The freeze:** the call itself (`AsteroidSplitter.LastSplitMs`) and the worst frame. By part: `ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name)`
  on the markers `Stardust.Split.*`, `Voxelica.WorldGen`, `Voxelica.ApplyEdits`, `Voxelica.Hull.Grid`, `.Surface`, `.PostProcess`, `Voxelica.HullFinish`.
- **What the player sees:** subscribe to `ModularUniformVisualHull.AfterCellApplied` and note the last time a cell's vertex count changed. That is
  "both halves drawn"; "all idle" comes later and nobody sees the difference.
- **Wasted work:** in the same hook, count applies per cell. Cells built twice with the same vertex count are the ones to get rid of.
- Cells built and vertices are exact and repeatable; milliseconds are not. Compare both.
- Numbers to beat are at the end of PERFORMANCE.md. The editor finds causes; only a web build proves the gain there.

### 6.3 Is the picture right?
- **Nothing stale or wrong:** when calm, note every piece's vertex count and sums of its vertices, normals and UVs; call `chunk.SetAllRegionsDirty()`
  on every chunk; wait until calm; compare. A difference means the shortcut left something out. Skip pieces whose `hull.CurrentLOD` changed.
  This is the check for any change to edits, splits or meshing.
- **The same mesh as before the change:** the same sums, old code against new, on the same body and cut.
- **Cracks:** neighbouring cells must have the same vertices on their shared face. Switch `VoxelLod` off, and for each detail level (`SetLOD(0..3)`) compare
  the vertices within 0.001 voxel of the face, allowing 0.02 voxel. Try several body sizes: rounding errors hit only some (17 of 211 voxel sizes).
- **Look at it:** `ScreenCapture.CaptureScreenshot` at 0.05, 0.3, 0.7, 1.5 and 3 s after the event, before and after the change, side by side. The planet crack
  was found this way, not by the numbers.
- **Mass:** before = both halves + the kerf slab (about 1-2%). More missing means layers or chunks were lost.
- Cut twice (a half again, at another angle), on a moon and a planet, and once while the body is still rebuilding.
- Force an origin shift (`WorldOrigin.ForceShift`) while it works, if positions are involved.

## 7. When something looks wrong

| Symptom | Look at |
|---|---|
| Bodies take seconds to appear, nothing is slow | a frame lost per job stage (`WaitFor`), or the hull lock held by another body; is there a `HullBudgetController`? |
| No body generates or meshes any more | an exception earlier in the console: the shared generation routine or the lock was not let go (log 1.9, 1.17) |
| One chunk never finishes | the same, or `VoxelTreeDirty` left set (log 1.8) |
| Thin crack at a fixed place, on some bodies only | rounding of inner coordinates (log 1.14) |
| Seams that flash while grinding | cells of one batch landing on different frames: the frame budget (log 2.4) |
| Flat walls inside a body, or gaps at chunk borders | chunk links missing (log 2.11), or levels of detail that differ (log 2.12) |
| A cut shows uncut rock for a while, halves shoved apart | a batch started before the cut (log 1.10, 1.11), stale colliders (log 2.15) |
| A crater's wall has square patches of bare rock | ore cleared beside rock that stays (section 3) |
| Digging in a fine cell stutters | `SupressPostProcess` not set, or a dig many times a second (`DrillWork.FineStepSeconds`) |
| Rock looks half a voxel off, tools miss | corner against centre (log 2.10) |
| "100% Basalt", Mass wrong until dug | counted before the ore layers were in (log 1.10a) |
| `InvalidOperationException` on `verticeArray` | two hulls on the shared lists (log 1.4, 1.9) |
| Loose pieces of a rock that is still loading | hide until whole: `BodyStandIn` (`QuietStandIn` for no placeholder) |
| Memory in the GBs | edit queue sizes (log 1.12), empty chunks not removed (log 2.15), reloads (log 2.9a) |
| PhysX hull errors or an editor crash in `QuickHull` | `ColliderBaker.MakeCookable` (log 2.13) |
| It all freezes in one frame | budget 0 on a big body, `Complete()` on the main thread, or colliders moved while on (log 2.15) |

## 8. Speeding it up: what worked, what didn't

**Worked:** waiting in place instead of a frame per job stage; urgent bodies first; reading layers side by side; batching edits by layer; skipping the second
rebuild; ending early for cells that are all rock or all space, and working out gradients only where there is a surface; spreading rebuilds only
where seams can't show (behind the stand-in).

**Didn't:** a time budget of 10 ms instead of 5 (no faster: the wait was elsewhere); a high frame budget per cell (30 made a split take tens of seconds,
as every chunk waits for the lock); Voxelica's Transvoxel module (unfinished by its author; we use skirts).

**Left to try**, biggest first:
1. After a split, hand pieces wholly on one side of the cut to the new half instead of rebuilding them.
2. Make hull pieces only for cells the surface passes through. Every cell gets a piece now, about 14 KB each.
3. Less memory per chunk (log 2.17).
4. Bake colliders only for pieces that something is near.

**Known, not fixed:** one half of a planet can be missing for a moment at about 0.3 s after a cut. Once, a moon's first frame after a cut had no ore
colours; it didn't happen again in two more runs, cause unknown. The split and crack changes (2026-12-22) have not been checked in a web build.

## 9. Keep this file useful
A new lesson goes in as a rule, a recipe or a symptom line, in one or two lines. Details of an edit go in the log, dated numbers in PERFORMANCE.md. Correct
what turns out wrong instead of adding below it.
