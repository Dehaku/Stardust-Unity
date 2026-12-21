# Stardust performance: methods and checks

How to measure frame time, hitches and memory in Stardust, what the numbers mean, and what we have learned. Read this before any
performance or memory work. AGENTS.md still applies; this file adds only the performance side. Add findings at the bottom.

The main target is the web build (WebGL). Its limits drive most rules here: one main thread for C#, a garbage collector that stops the game,
memory that never shrinks, and a browser that pauses the page when its tab is hidden.

## 1. What the game reports about itself

All of these work in the web build and in the editor. Most only run while the **F3 readout** is up, because measuring costs time.

| Where | What it says |
|---|---|
| F3 readout, `Frame` line | Frame time: average, p99, worst, and how many frames were slow. |
| F3 readout, `Memory` line | Managed memory in use of the amount reserved, and the web page's total memory. |
| Console `[Stardust] Memory` (every minute while F3 is up; `WebShell`) | `heap` = the page's WebAssembly memory (never shrinks); `managed X of Y` = C# memory in use / reserved; `held` = the least in use that minute, so what is really kept once garbage is gone; `bodies N live`; `meshes`; `native` = Unity's own memory (voxels, meshes, textures). |
| Console `[Stardust] Growth` (same minute; `LeakWatch`) | Which lists, dictionaries and sets in game code grew the most, and the biggest, by entry count. Doesn't weigh bytes or arrays. |
| Console `[Stardust] Hitches` (every minute; `HitchLog`) | Frames of 50 ms or more, with tags saying what ran in them (see 1.1). |
| Console `[Stardust] Census` (F4 while F3 is up; `MemoryCensus`) | Managed bytes by owner ("Type.field"), and any destroyed Unity objects still held. Freezes the game while it walks: on demand only. |
| Console `[Stardust] Screen` (`ScreenWatch`) | Screen size, full screen, menus open, focus: logged when one changes. |
| Console `[Stardust] Threads` (at start; `ScreenWatch`) | Job worker threads. 0 in a web build means the server didn't send the isolation headers (see 3). |

To get a web build's console: open the browser's developer tools (F12), Console tab, then right-click > "Save all messages to file"
(Firefox) or "Save as..." (Chrome). Keep F3 up for a few minutes first so the minute lines are in it.

### 1.1 Hitch tags
`HitchLog.Tag("name")` marks the current frame. Tag any new work that can be slow, so a hitch names its cause. Tags in use include:
`GC`, `N physics steps` (catch-up steps after a slow frame), `bodies generating`, `collider cut`, `switch off body`, `lod change`,
`origin shift`, `save ships`, `memory line`, `memory census`. `nothing tagged` means untagged work (or rendering).

A hitch of many seconds tagged `GC` is usually the tab being hidden: the browser pauses the page, and the first frame back counts the gap.

## 2. Measuring in the editor

Play-test on Dev Saves (AGENTS.md: `DevSaves.Use(true)`, `DevSaves.Reset()`, then `DevSaves.Use(false)` afterwards). Check no player build is
running first. The editor is faster than the web build and uses a different runtime (Mono, threads, no WebAssembly limits): use it to find
causes, then confirm in a web build.

- **Census:** in Play, `unity command script eval --file x.cs` with `return MemoryCensus.Run();`, or menu Stardust/Memory Census. Run it twice,
  minutes apart, in the same kind of session; an owner that grows between runs is the leak. Editor numbers include some editor-only objects.
- **Unity Profiler** (Window > Analysis > Profiler): the CPU module's GC Alloc column shows which calls make garbage each frame. Fix the ones
  that allocate every frame first. Deep Profile only for short captures.
- **Memory Profiler** (package `com.unity.memoryprofiler`, Window > Analysis > Memory Profiler): take a snapshot, play a few minutes, take
  another, and compare. It shows every managed object and native allocation by type, and who holds it. Snapshots go in `MemoryCaptures/`
  in the project folder (git-ignored).
- **A typical heavy session** to reproduce: a dense asteroid field, a Harvest or Fetch order running on two or three ships, laser cuts, and
  flying a few kilometres (origin shifts, bodies loading and unloading).

## 3. The web build

Settings (Player Settings > Web), as of 2026-12-21:
- **Enable Native C/C++ Multithreading: on.** Burst jobs, physics and Voxelica's meshing jobs use worker threads. C# threads and `Task.Run`
  still don't exist on the web; use `Background.Run`, which does the work at once there (so hand it over a little at a time).
- **WebAssembly 2023: on** (SIMD, native exceptions; needs a 2023 or newer browser).
- **Native web plugins (.a, .bc) must be built with atomics and bulk memory**, or the threaded link fails ("wasm-ld: --shared-memory is
  disallowed by X.o"). App UI's (a dependency of com.unity.ai.inference, editor-only here) is left out of builds by
  `Editor/AppUIPluginFilter.cs`. Check any new package with a web `.a` before a long build.
- **Memory:** starts at 1024 MB, grows to at most 4096 MB. It never shrinks, and growing can fail late in a session (`abortOnCannotGrowMemory`).
- **Compression:** Gzip, no decompression fallback, so the server must send `Content-Encoding`.
- **Server:** `SS.py` in the build folder (double-click `Start Server.bat`) sends `Content-Encoding` plus `Cross-Origin-Opener-Policy:
  same-origin` and `Cross-Origin-Embedder-Policy: require-corp`. Without those two, threads are off and the build won't start. Any host needs
  them too (itch.io: the SharedArrayBuffer option). Open it at `http://localhost:8000` or https; a LAN address won't work.

How memory behaves there:
- The garbage collector runs on the main thread and stops the game. More garbage per frame means more and longer GC hitches.
- Reserved managed memory never goes back down: a burst of garbage leaves a bigger heap for the rest of the session.
- Audio clips are decoded by the browser into its own memory, outside the heap; long music is released after it plays (`BackgroundAudio`).

## 4. Rules for code (performance)

- **No garbage in per-frame or per-item code.** No LINQ, no closures that capture, no string building (`BodyId.Key` builds a new string
  every call: use `BodyId` itself as a key), no boxing (struct keys need `IEquatable<T>`). Reuse lists and clear them.
- **Every cache has a limit.** A cache that grows with travel needs a cap or eviction. Before capping, check no caller depends on getting the
  same instance back.
- **Drop destroyed Unity objects from collections.** A destroyed object in a list or dictionary keeps its wrapper and everything it references
  alive. Remove it when the object is destroyed or its body unloads.
- **Heavy maths goes in Burst jobs** where it can: those run on worker threads in the web build now. Plain C# jobs run on the main thread there.
- **Spread big work over frames** (bodies, colliders, saves) and tag it with `HitchLog.Tag`.
- **Check with numbers**, not by feel: a census or profiler capture before and after, and the minute lines in a web build.
- **Diagnostics never keep what they walk in a static.** A static that holds a visited set or a work stack makes the whole object graph
  reachable from statics; Unity's unused-asset sweep (leaving Play, loading scenes) then recurses through it and can crash the editor. It
  did once (2026-12-21, MemoryCensus after an exception). Release walk state in `finally`.
- **Never edit .cs files while the editor is in Play.** Stop Play first.

## 5. Performance check, step by step

1. Check no player build is running (Editor.log). Turn on Dev Saves and reset.
2. Play a heavy session (section 2) for 5-10 minutes with F3 up.
3. Read the console: `Memory` (does `held` rise?), `Growth`, `Hitches` (which tags lead?).
4. Run the census twice, a few minutes apart, and compare the owners.
5. For frame-time work, capture the Profiler and sort by GC Alloc and by time.
6. Fix, then repeat 2-5 and compare. Run the EditMode tests.
7. List what can only be confirmed in a web build, for the user to check: the minute lines, the Threads line, and the hitch tags there.
8. Add what you found to the findings below.

## 6. Findings

- **2026-12-21, web build session (before fixes):** frame 26 ms average, p99 57 ms. Managed `held` rose from 25 MB to about 470 MB and kept
  rising (321 to 466 MB) while almost no bodies were loaded: something accumulates. Up to about 230 MB of garbage a minute on top. Page heap
  512 MB to 1391 MB. Hitches mostly `bodies generating`, `collider cut`, physics catch-up steps and `GC`.
  Fixes made: harvest and fetch searches no longer build a string per rock to check bans, and drop their scratch list of rocks after each
  search (it held unloaded bodies); caches that grew with travel got limits; destroyed objects in caches are dropped; web memory now starts
  at 1 GB; multithreading on.
- **2026-12-21, editor on Dev Saves** (five ships harvesting, the Nomad flying 60 m/s out and back for 8 minutes): game fields reach only
  about 5 MB of managed memory, before and after. With third-party components and destroyed components counted too: 21 MB, then 18 MB
  after flying (biggest: TextMeshPro text info 3 MB over ~980 texts, input system, UI style sheets). No owner grows. So the web session's
  470 MB is not reachable from game or UI fields in this kind of session. Next: a census in the web build (F4) during a long real session.
  If that is small too while `held` is large, the memory is garbage the web build's conservative collector can't free (false pointers,
  fragmentation): then the fix is making less garbage, especially big temporary arrays.
  Small real holds of destroyed objects to clean up: HyperPhysicsLook.near (63), BodyRaycast.body (21), WorldAlgorithm_AsteroidOre.shares
  (18), DrillWork.LastBody (15), HarvestRunner.sources (15).
  Memory Profiler snapshots of that run are in `MemoryCaptures/` (editor snapshots, about 1.9 GB each).
