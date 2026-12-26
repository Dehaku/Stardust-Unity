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
| Console `[Stardust] Memory` (every minute while F3 is up; `WebShell`) | `heap` = the page's WebAssembly memory (never shrinks); `managed X of Y` = C# memory in use / reserved; `held` = the least in use that minute, so what is really kept once garbage is gone (only if `GCs` > 0: with no collection that minute it still includes garbage); `bodies N live`; `meshes`; `native` = Unity's own memory (voxels, meshes, textures). |
| Console `[Stardust] Growth` (same minute; `LeakWatch`) | Which lists, dictionaries and sets in game code grew the most, and the biggest, by entry count. Doesn't weigh bytes or arrays. |
| Console `[Stardust] Hitches` (every minute; `HitchLog`) | Frames of 50 ms or more, with tags saying what ran in them (see 1.1). |
| Console `[Stardust] Census` (F4 while F3 is up; `MemoryCensus`) | Managed bytes by owner ("Type.field": game statics, then Unity's and packages' statics, then every component's fields), and any destroyed Unity objects still held. Freezes the game while it walks: on demand only. Also runs by itself (with a "Memory is high" warning) when memory still in use after a collection passes 1.5 GB and 2.5 GB. |
| Console `[Stardust] Paced GC` (`GcPacer`, web builds) | A collection the game asked for: how long it took (on the web: the time of the frame it ran in, as it runs at the frame's end) and managed memory before and after (read the frame after). It runs once managed memory has grown 256 MB since the last collection, at a calm moment (menu open or ship nearly still), or at 512 MB anyway; at most every 15 s. Settings > General > Collect garbage early turns it off. |
| Console `[Stardust] Screen` (`ScreenWatch`) | Screen size, full screen, menus open, focus: logged when one changes. |
| Console `[Stardust] Threads` (at start; `ScreenWatch`) | Job worker threads. 0 in a web build means the server didn't send the isolation headers (see 3). |

To get a web build's console: open the browser's developer tools (F12), Console tab, then right-click > "Save all messages to file"
(Firefox) or "Save as..." (Chrome). Keep F3 up for a few minutes first so the minute lines are in it. Open F12 **before** the game loads:
with it closed Firefox keeps only about the newest 1,000 messages, so a long session's log is missing its start.
The page drops one harmless Unity warning that used to fill the log ("getFrequency() is not supported for compressed sound"; `loading.js`).

### 1.1 Hitch tags
`HitchLog.Tag("name")` marks the current frame. Tag any new work that can be slow, so a hitch names its cause. Tags in use include:
`GC`, `N physics steps` (catch-up steps after a slow frame), `bodies generating`, `collider cut`, `switch off body`, `lod change`,
`origin shift`, `save ships`, `memory line`, `memory census`, `paced GC`. `nothing tagged` means untagged work (or rendering).
The windows open in that frame are named after the rest, as `window: <name>` (`WindowFrame.AddOpenTags`; Operations is `window: Crafting`): they were open, not necessarily the cause.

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
  disallowed by X.o"). Check any new package with a web `.a` before a long build. (App UI's broke it once; it came with
  com.unity.ai.inference (Sentis), which nothing used and which was removed on 2026-12-23. Bringing Sentis back brings App UI back.)
- **Memory:** starts at 1024 MB, grows to at most 4096 MB. It never shrinks, and growing can fail late in a session (`abortOnCannotGrowMemory`).
- **Compression:** Gzip, no decompression fallback, so the server must send `Content-Encoding`.
- **Server:** `SS.py` in the build folder (double-click `Start Server.bat`) sends `Content-Encoding` plus `Cross-Origin-Opener-Policy:
  same-origin` and `Cross-Origin-Embedder-Policy: require-corp`. Without those two, threads are off and the build won't start. Any host needs
  them too (itch.io: the SharedArrayBuffer option). Open it at `http://localhost:8000` or https; a LAN address won't work.

How memory behaves there:
- The garbage collector runs on the main thread and stops the game. More garbage per frame means more and longer GC hitches.
- Reserved managed memory never goes back down: a burst of garbage leaves a bigger heap for the rest of the session.
- Audio clips are decoded by the browser into its own memory, outside the heap; long music is released after it plays (`BackgroundAudio`).
- **Most garbage is never freed there** (collector test, 2026-12-22): see Findings. A big temporary allocation costs memory for the rest of the
  session, so the rules below about garbage matter far more on the web than in the editor.
- A hidden or unfocused tab is throttled by the browser to about one frame a second: the minute lines then show many ~1 s hitches tagged
  `5 physics steps`. That is the browser, not the game.

### 3.1 The loading screen
What the web page shows from its first moment to the main menu (2026-12-25; the user wanted a real download counter and as many named stages as reasonable). `Assets/WebGLTemplates/Stardust/TemplateData/loading.js`.
- **It draws in a worker.** Starting the engine freezes the page for seconds in one go (3.4 s, then 0.9 s, on the user's PC), and nothing on a frozen page changes, a CSS animation at best. A worker with
  its own canvas goes on, and gets the page's messages during the freeze. Never move the text back to ordinary page elements.
- **Download:** the browser counts unpacked bytes, and Unity's loader guesses the unpacked size (data 116 MB for a real 92, code 22 for 54), so its own bar crawls and jumps. `Editor/WebBuildSizes.cs`
  writes both real sizes into `index.html` after each build. The code file goes past Unity's loader, so it is counted on a copy of the stream (no slower at 10 MB/s; about 1 s slower on a first visit from this same PC).
- **Stages** come from three places: lines the engine writes in the console (`STAGES`; one that reads differently after an engine upgrade is just not shown), calls counted on the way to the graphics card and
  the sound system (textures, models, sounds, shaders), and the game: `LoadingStage.Say("...")` right before the work, with its place on the bar in `LoadingProgress`. The main menu calls `LoadingStage.Ready()`; 20 s after the engine is up the screen goes anyway.
- When it closes it logs one line, `[Stardust] Start-up: 9.0 s. Downloading the game 6.3, ...`: the first thing to read about a slow start. It says nothing about time before the page's script runs.
- The page also checks for what the game can't run without (WebGL 2, a secure address, the two headers) and says so in place of the bar.
- **Into and out of a game** (2026-12-25, the user: the same style as the page's): `LoadingScreen.EnterGame` and `LeaveGame`, for New Game, Play, loading an autosave and Main menu. On the web the page's screen
  opens again (`stardustLoading.again`), because entering a game has frozen for up to 24.7 s; elsewhere, and on a page without one, the game draws a look-alike that only moves between frames. A step's place on
  the bar is in `LoadingProgress` (Core, tested), for both. It logs `[Stardust] Loading the game: 8.5 s. ...`.
  - It goes when the ships are in place and the nearest 6 rocks are built, after 4 s at most: the other rocks are drawn from afar meanwhile. Editor: a new game 7.2 s, 3.0 of them that wait; waiting for all 25 rocks took 6.7.
  - While it is up, `LoadingScreen.Showing` is true and the ship's keys are off (`ShipControls.LoadBlock`). A message shown for a few seconds at the start of a game must wait for it, as `Player.SayWarnings` does.
  - Leaving writes all the saves and changes the scene in one frame: nothing may change in the game in between.
- To try the page without a build: fill in the template's `{{{ }}}` by hand into the built `index.html`, and copy `TemplateData`.

## 4. Rules for code (performance)

- **No big managed garbage, ever (web).** On the web a managed block of about 1 MB or more is almost never freed once dropped, and
  everything it references stays with it (collector tests, 2026-12-22). Keep big arrays and lists alive and reuse them (Clear, not new); size
  a list once instead of letting it grow by doubling; put big buffers of numbers in NativeArray (freed by Dispose, outside the collector);
  split huge collections into pieces of 64 KB or less; and before dropping a big array or list of references, clear it (Array.Clear,
  List.Clear), so that if it stays it holds nothing else.
- **No garbage in per-frame or per-item code.** No LINQ, no closures that capture, no string building (`BodyId.Key` builds a new string
  every call: use `BodyId` itself as a key), no boxing (struct keys need `IEquatable<T>`). Reuse lists and clear them.
  `Enum.GetValues` makes an array and an object for every value each time: keep it in a `static readonly` (`PartType.Kinds` for parts), never
  in a property or a loop. A window region's `Sig` runs every frame, so it counts as per-frame code, and it must change only when something
  shown did (never with the clock): each change throws the rows away and builds them again.
- **Every cache has a limit.** A cache that grows with travel needs a cap or eviction. Before capping, check no caller depends on getting the
  same instance back.
- **Drop destroyed Unity objects from collections.** A destroyed object in a list or dictionary keeps its wrapper and everything it references
  alive. Remove it when the object is destroyed or its body unloads.
- **Heavy maths goes in Burst jobs** where it can: those run on worker threads in the web build now. Plain C# jobs run on the main thread there.
- **Don't give a frame to every job.** A `while (!handle.IsCompleted) yield` costs at least a frame per stage once jobs run on worker threads (the
  web build too, since 2026-12-21), however short the job. In Voxelica code wait with `StardustBudget.WaitFor(handle)`: it waits in place while
  the frame's voxel time (`FrameMs`, 5 ms for all bodies together) lasts, and only then gives up the frame.
- **Spread big work over frames** (bodies, colliders, saves) and tag it with `HitchLog.Tag`.
- **Check with numbers**, not by feel: a census or profiler capture before and after, and the minute lines in a web build.
- **Diagnostics never keep what they walk in a static.** A static that holds a visited set or a work stack makes the whole object graph
  reachable from statics; Unity's unused-asset sweep (leaving Play, loading scenes) then recurses through it and can crash the editor. It
  did once (2026-12-21, MemoryCensus after an exception). Release walk state in `finally`.
- **Never edit .cs files while the editor is in Play.** Stop Play first.
- **Long texts are dear.** TextMesh Pro keeps 1 to 1.3 KB for every character it has ever laid out (rich-text tags count too), hidden or not, and never gives it back. Make long lists as they scroll into view
  and destroy them on closing (`ChangelogPanel`). A window made with `Ui.MakeWindow` lets its text go 20 s after it closes (`TextMemory`); a big panel that isn't one can call `TextMemory.Closed` and `Opened` itself.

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

- **2026-12-23, new part models** (editor, the Nomad with one of every part, 69 parts, 3 rounds of 150 frames each way). Same number of pieces as the old
  boxes. Without Mesh LODs: 1.63 million triangles a frame against 0.48 million, 10.8 ms against 9.7. With them (`generateMeshLods` in the importer): 0.91
  million, 10.7 ms against 10.8, the same within noise. Not measured in a web build yet.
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
- **2026-12-21, threaded web build, about 36 minutes** (harvesting fleet, map, hyperdrive and warp travel): ran out of memory (OOM) at the
  4 GB limit. `held` climbed steadily, 8 MB to 418 MB in the first minutes, then about 1 GB by 20 minutes, then 2.3 GB over two minutes of
  long-range travel (BigBodyLayout naturals +8,343, AsteroidStreamer rocks +2,511, BodySet +22,000 when the map opened), and 2.8 GB at the
  end. A 5-second GC brought it back only to 2.4 GB: the memory is held, not just uncollected. GC pauses grew with the heap: 4, 5 and 15
  seconds. The F4 censuses were all taken in the first minutes (16 MB reachable of 500 MB in use, mostly loading garbage), so none shows
  what held the 2.4 GB. Hence the automatic census at 1.5 and 2.5 GB, and engine statics in the walk. Next session's census decides it:
  owners adding up to about `held` point at a cache to fix; a small total points at the collector keeping garbage (false pointers), and the
  fix is less garbage during travel, generation and the map.
- **2026-12-21, second OOM, about 50 minutes** (trade station, AFK a long while, then the map with a big scan range and a warp of
  300 km). Censuses throughout, including the automatic one at 1.5 GB: game, engine and package fields reach only 30-36 MB while 1.6-2.4
  GB stays in use. The minute lines show 0 GCs in most minutes: the collector runs rarely on a big heap and grows it instead, so `held` mostly
  measures garbage. Idle at a station it still rose 10-20 MB a minute. The crash came from the map: every 30 km of travel it re-swept every
  planet cell within 330 km (about 58,000 cells) from scratch, because its layout cache forgot everything past 4,000 cells; one minute of it
  took managed memory from 2.0 to 2.7 GB. Fixed: the map's own layout keeps 80,000 cells, no new sweep starts while the map centre moves
  faster than 2 km/s, and the new lists are sized like the last. The census now starts with a timed full collection and walks .NET's
  statics too; walking .NET's statics ("sys:") crashed the threaded web build at once (wasm "index out of bounds") and was taken out
  again: reflection over mscorlib's statics is unsafe there.
- **2026-12-21, third session (paced GC build), about 45 minutes**, map scans to 600 km, 13 harvest ships, then back to the main menu and the
  game again. **On the web `GC.Collect()` only asks**: the collection runs at the end of the frame (when the stack is empty), so a reading
  just after it shows nothing freed ("0 ms, 790 MB to 790 MB"); the census and Paced GC lines now read memory the frame after. Paced
  collections do free idle garbage (2382 to about 2126 MB once; idle made about 25 MB a minute with no collection of its own). But what
  stays after collections kept rising with each big event and never came down: 262, 534, 1398 (harvest started, bodies generating),
  1918 (a 330 km planet sweep), 2006, 2126, 2263 MB, while the census reached only 20-100 MB. Going back to the main menu and loading
  the game again freed nothing (about 2.6 GB in use after it, 19 MB reachable): so it is not held by the scene. Pauses grew to 1.4-5 s.
  Next: the same steps in the editor tell a web-only collector problem (false pointers in a 4 GB address space, fragmentation) from a
  holder the census can't see.
- **2026-12-21, the same steps in the editor** (Dev Saves, map at 600 km, six recentres of 45 km, closed, main menu, game again), in use
  after a full collection: 136 MB at the start, 237 MB with the map open (60k cells, 63k bodies, steady over every sweep), 157 MB closed,
  135 MB at the menu, 146 MB back in the game. Nothing is kept: the game's code doesn't hold the web's 2 GB; the web build's collector
  doesn't free it. The collector test (F5) frees all four shapes in the editor (0 MB left of each); the next web build's F5 says which
  shapes the web keeps, and so what to change (pointer-free data for big arrays, fewer big arrays grown by doubling, and so on).
  Also: the map's planet sweep now allocates far less (shared empty arrays, scratch buffers, no per-cell lists or comparers, rolls dropped
  once a cell has its result) and trims its 70,000-cell cache by distance instead of all at once; results are bit-identical (tested).
  The station layout keeps every station the map's 630 km look-ups found (127k objects, 12.6 MB after a few scans): a limit there is next.
- (The collector test that the findings below call F5 was removed on 2026-12-24: it had done its job, and F5 is the quicksave now. It is in git, `MemoryExperiment.cs` at 47b716f.)
- **2026-12-22, collector test (old 4-shape F5) in the web build, Firefox**, run three times in one session at 364, 1358 and 2012 MB in use:
  number arrays in 512 KB pieces 66, 91 and 94 of 96 MB not freed; small chained objects 95 of 96 (146 once); arrays of structs with a
  reference in 196 KB pieces **0 of 98 every time**; lists grown by doubling (arrays up to 48 MB) 285 of 288. The editor frees all of it.
  Later collections freed none of it (812.2 to 812.1 MB). So on the web almost every kind of garbage stays, except (so far) mid-size
  arrays of structs with references; each run left about 450 MB for good. The game's fields reached 17-37 MB the whole time.
  Same session: a 17 s frame (GC while saving ships) in the first minute; paced GCs of 0.8-2.3 s; an F4 census collection of 9.5 s at 2.7 GB
  that freed only 210 MB. A fourth F5 at 2.56 GB in use (heap 3.3 GB) ran out of memory (OOM; the "index out of bounds" errors after it
  are the shutdown). The F5 test now has 13 cases with weak handles and addresses (section 1) to tell apart: numbers read as pointers
  (alive pieces near 1.0-1.1 or 3.0-3.1 GB, more kept with live number data than with zeros), size (a pointer inside a piece keeps it),
  leftovers on thread stacks, and lasting or not. In the editor it frees everything (1 piece of about 13,000 followed stayed once).
- **2026-12-22, the 13-case collector test in the web build, six runs in one session** (at 0.4 to 2.1 GB in use, until OOM at 3 GB).
  Pieces still alive after a collection, per run:

  | Case | Runs 1-6 |
  |---|---|
  | 1. numbers, 256 KB pieces | 40, 0, 1, 8, 16, 14 of 128 |
  | 2. numbers, 1 KB | 0, 0, 24, 4, 0, **2049** of 4096 followed |
  | 3. numbers, 16 KB | 0, 0, 10, 6, 6, 14 of 2048 |
  | 4. numbers, 4 MB | **8 of 8 every time** |
  | 5. structs with a reference, 192 KB | 26, 0, 0, 2, 0, 0 of 171 |
  | 6-7. small objects, alone or chained | **all, every time** |
  | 8. array grown by doubling to 12 MB | 4-5 of 13 every time: the 1.5, 3, 6 and 12 MB ones, sometimes the 768 KB one |
  | 9-11. with live data of numbers / zeros / objects | 128, 0, 0, 3, 0, 0 / 54, 4, 6, 10, 0, 0 / 0 always |
  | 12-13. job stacks cleared / case 1 again | 0-1 / 0 always |

  What it shows:
  - **Size decides.** Blocks of about 1.5 MB or more were kept every time; 768 KB about half the time; 192-256 KB a few percent; 1-16 KB
    almost never. That fits stray values that point anywhere inside a block keeping it: the bigger the block, the likelier one lands in it.
  - **A kept block keeps everything it references.** The 700,000 small objects were all kept because their list's single 2.7 MB array of
    references was kept, chained or not. In run 6, exactly half of the 1 KB pieces stayed: the list's dropped 64 KB array, which held the
    first half of them, was kept.
  - **Not the cause:** numbers in live data (no steady effect), leftovers on job stacks (clearing them changed nothing), the reading (weak
    handles agree with the memory used), or a short hold (a collection 60 frames later freed nothing). The kept pieces were not gathered
    near the addresses floats and doubles read as (1.0-1.1 GB); they sat wherever they had been placed.
  - Since then the rule in section 4 says: no big managed garbage. Candidates in the game: lists and dictionaries that are made anew or grow
    past about 10,000 entries (the map's body layout and shown lists, BodySet, BigBodyLayout results, the station layout), mesh arrays
    read from Unity (`mesh.vertices` and the like), and save text and bytes.
  The same session: 16 s and 5 s frames (bodies generating, GC) in the first minute after loading; the F4 census collection took 1.0-3.2 s.
- **2026-12-22, cause found and fixed (`Assets/Scripts/Web/StardustGC.c`).** Unity's web collector counts a number that happens to point
  *anywhere inside* a block as a reference to it (`ALL_INTERIOR_POINTERS=1`). A 4 MB array has a million such addresses, a small object a few.
  - **Where the numbers come from:** on 32-bit the collector knows a class's reference fields only if the last one is within about the first
    120 bytes (30 words). Bigger classes, and structs like that in arrays, are read word by word, so seeds, hashes and the low half of
    doubles look like addresses all over the 4 GB. This corrects "Not the cause: numbers in live data" above: the F5 decoys were too small
    to be read that way.
  - **Why size decides:** the collector avoids putting blocks on addresses it has seen such numbers point to. A block bigger than the gaps
    between them can't avoid them, so it is placed on one anyway (`allchblk.c`; its warning is silenced in release builds).
  - **Proof:** a small WebAssembly program linked with the collector object from our own build (`Library/Bee/artifacts/WebGL/bdwgc`), run in
    Node. With 16,384 stray numbers (64 KB) held live it matches F5: 16 KB and 256 KB pieces 0 kept, 4 MB pieces 8 of 8, the 700,000
    small objects all kept, doubling 3-4 of 13; 249 MB left after three rounds. With no stray numbers: 0 MB. With interior pointers off and
    the same stray numbers: 0 MB, and 200,000 live objects checked intact.
  - **The fix:** `StardustGC.c` calls `GC_set_all_interior_pointers(0)` from a constructor function, before the collector starts. It should be
    safe on the web only, because collections there run with no C# on the stack: never enable the file for another platform. **Never make
    the call later on its own:** in the test that freed live memory and crashed (it needs `GC_register_displacement(0)` straight after).
    The console says at the start whether it is on ("Collector: ... (fix on)"). Check that line, and that the heap stays level over a long session, after every Unity upgrade.
  - **In the web build** (Chromium pane, a new game, about 6 minutes): F5 kept 0 pieces in all 13 cases, 20 MB in use before and 21 after.
    After three map scans at the longest range, in use fell from 132 to 57 MB; a second F5 kept 1 small object. The heap stayed at
    1024 MB. The old build's first F5: 376 MB before, 634 after. In Firefox with the user's
    real save F5 kept 0 in all 13 cases too, 29 MB in use before and 30 after. **Long session** (Firefox, main menu
    first, then a real save, about 65 minutes with 4 F5 runs): no OOM. `held` 72 MB once the save was loaded, 106 MB at the end (only 3 MB of
    that in the last 25 minutes), heap 1024 to 1281 MB, F5 kept 0 in every case. The old build was at 3042 MB after 14 minutes.
  - **Still slow in that session:** loading the save took one frame of 24.7 s that left about 290 MB of garbage, then frames of 6.6 and 3.4 s;
    one minute of long-range travel ran 140 collections (121 of its 135 frames over 50 ms); no F5 ran in it and one F4 did, so the cause isn't
    known, and the user felt nothing wrong. Settled play: about one collection a minute, 55-85 ms.
  - **Side effect:** with the setting off, blocks lose a spare byte of padding at the end, so code that reads past the end of an object now reads
    its neighbour instead of zeros. The F4 census did (a `Nullable<T>` field read with the wrong layout) and logged "Not implemented:
    Class::FromIl2CppType"; fixed 2026-12-22. If that line appears again, look for reflection using the wrong type for a value.
  - WebAssembly64 (maximum memory above 4096 MB) would also cure most of it, but Unity 6.6 can't combine it with multithreading, and Safari
    doesn't run it.
  - Each F5 run leaves 150-260 MB: six runs were about 1 GB of the 2.3 GB in use when this session ran out of memory.
- **2026-12-22, voxel bodies slow to appear since web multithreading.** Voxelica looked at each job once a frame: one frame or more per ore
  layer (one body at a time in the whole game) and per meshing stage of each batch of cells (one batch at a time in the whole game). Without
  threads the jobs were already done when it looked. Fixed with `StardustBudget` (end of `VoxelGenerator.cs`): it waits in place and starts the
  next batch while the frame's 5 ms last. Bodies on screen (`VoxelGenerator.Urgent`, set by HullBudgetController) get the hull lock before
  ones still loading, and world generation gets at most half the time.
  - Editor, Play capped at 40 fps, same scenes before and after: the laser scene's rock 13.8 s to 0.3 s; its cut half not whole after 13 s, then
    0.8 s; the ping scene's five rocks not one whole after 12 s, then all in 0.9 s. Game scene, budget 0 (the old way) against 5: median body
    4.29 s against 0.21 s, average frame 31 against 28 ms. Not measured in a web build yet.
  - **Found on the way:** a body removed while generating (a scene left, a rock unloaded) killed Voxelica's shared generation routine while it
    was still marked busy, so no body generated again that session (`ObjectDisposedException` in `WorldAlgorithmCluster.Finish`). `CleanUp` now
    lets go of it, and a routine that throws is replaced.
- **2026-12-22, web: one freeze of 16-25 s the first time a gas giant came into view** (at load, or on a ship switch that turned the camera to
  one: 17.3 s in the user's log). The web compiles a shader when it is first drawn and the frame waits. One line of `GasGiant.shader` kept
  Windows' shader compiler busy: `edge * edge * edge` in the band edges' warp. `pow(edge, 3)` is no cure, Unity turns it back into the
  product; `exp2(3 * log2(edge))` is. The web code Unity makes for it compiled in 22.0 s before and 1.5 s after (Chromium pane, GTX 980), and
  the picture is the same (1 pixel of 388,066 differs, by 1 of 255).
  - `GasGiantView.WarmUp` also draws the giant, haze, ring and fog shaders once in a game's first frame, too small to see, so what is left of the
    wait falls inside the loading. Checked in the editor only; not measured in a web build yet.
  - The other effect shaders timed the same way (fog, comets, suns, warp, goo, hologram, scan) took 0.02 to 0.84 s each. URP's own Lit shaders and
    the rock shaders were not in that test; in the 09:47 build the slowest of the rest were 2.2 s (probably asteroid ore) and 1.5 s (stand-in rock).
  - **To look for the next one:** a single frame of many seconds that happens once, when something is first seen, is likely a shader. Time the
    WebGL calls, then remove parts of the shader until the time drops.
- **2026-12-23, web start-up.** Not measured in a web build yet.
  - Far rocks (`StandInRock.shader`): `forcemaxcount:64`, the same as `InstancesPerCall`. Unity compiled the shader once per batch size it met (2, 32,
    448, 480: 0.17 to 1.2 s each); now there is one size, about 0.2 s. Keep the two numbers equal. The home field draws them in 19 calls instead of 8.
  - `ShaderWarmUp` draws the ore, warp bubble and Goo shaders in a game's first frame, as `GasGiantView.WarmUp` does. A warm-up only helps when the
    keywords (lights, shadows) are those of the real draw: checked at the web's quality level, the same as when the first rocks show.
  - The Unity splash is off (2.0 s a start) and Sentis is gone (about 1.4 MB of the download).
- **2026-12-22, laser splits of moons and planets.** Before and after, editor, 60 fps cap (moon: radius 35 m, 8 chunks; planet: radius 199 m, 1 chunk):
  - Freeze at the cut: moon 118-128 ms to 78-82, planet 130-145 to 52-55. Both halves drawn: moon 0.68-0.78 s to 0.30-0.32, planet 0.35-0.46 to 0.27.
    Cells rebuilt: moon 296 to 175, planet 256 to 128. How: Voxelica Stardust Edits.md 1.15 and 2.15.
  - Checked by rebuilding every cell from scratch after eight cuts on four bodies: no piece differed (vertices and normals; texture data too on four of the cuts).
  - A 10 ms budget instead of 5 was no faster. Left to try: pieces wholly on one side of the cut could be handed over instead of rebuilt.
  - Not measured in a web build yet.
- **2026-12-24, fine voxels where a tool digs, in small patches** (`LocalDetail`, VOXELICA.md 5a). Editor, 60 fps cap, three planets: 5.6 m voxels (0.70 m where
  fine), 15 m (0.47) and 38.5 m (0.60). The first version (2026-12-23) meshed a whole cell of 32^3 voxels for each bite and stopped at a quarter of the wide voxel.
  - Starter drill, small planet: 95% of frames under 22 ms, 0 of 686 over 33 ms (first version: 59 ms, 46 of 531). Medium 23 ms, 5 of 669. Large 23 ms, 0 of 808.
  - Grinder: 95% under 22 to 25 ms, at most 1 of 653 over 33 ms.
  - Splitting voxels: 1 to 27 ms, once for each new spot. A crater: 0.2 to 0.3 s until it is cut, 0.9 s until all is calm.
  - A charge: one frame of 180 to 300 ms, in managed code. A laser split with fine voxels: one frame of 73 to 300 ms, and once in about ten
    1.2 s (three repeats took 76 to 91; cause not found). Those are the next to bring down.
  - Not measured in a web build yet.
- **2026-12-24, a new game played for about two hours in the web build, then a belt flight** (user's log and panels): no crash, no errors, no leak of destroyed objects.
  - Heap 1024 to 1363 MB, 1510 after the belt (limit 4096). Managed memory held: 60 MB to 185-220.
  - Near home 16.9 ms average, 26 p99. In the belt 24.5 average, 51 p99, with 8,894 of 12,644 stand-ins drawn.
  - TextMesh Pro was the next thing to shrink (done, see 2026-12-25): `m_textInfo` 28 to 66 MB and `m_internalCharacterInfo` 0.7 to 17 MB, for 3,322 texts.
  - Longest frames: 2.4 and 2.1 s (physics steps and garbage collection, one beside an F4), 1.7 s (bodies generating). Repeated saves in a new game's first minute took 0.6 to 0.9 s; the player is now
    saved once a frame at most. Not measured in a web build since.
- **2026-12-25, on-screen text** (editor, a new game with every main window opened once): 68 MB before, 51 of it the F1 changelog, all kept until the game closed. Now 16 MB with the windows just closed,
  3.5 MB 20 s later. Opening them again is no slower. Not measured in a web build yet.
- **2026-12-25, picture effects** (`PictureEffects`; editor, 1920x1080, graphics card time added to a frame; without them 1.8 to 3.6 ms at PC quality, 0.8 to 1.2 with the web's renderer):
  - PC quality: glow 0.4 to 0.8 ms, fine shadows 0.4 to 1.2, bounced light 1.0 to 2.1, all three 1.9 to 3.7. The most is with a ship filling the screen.
  - The web's renderer: glow 0.4 to 0.5, fine shadows 0.4 to 1.1, bounced light 0.8 to 1.7, all three 1.5 to 2.7. The last two make it draw a depth image, which it otherwise doesn't.
  - Frame times didn't differ beyond the editor's own noise. Not measured in a web build yet: check speed there, and the build's size and time (Umbra adds shader variants).
- **2026-12-24, what an autosave costs** (editor): 3 ms a frame while copying. Its longest frame was 51 to 183 ms in an asteroid field, 63 to 259 beside a dug moon.
- **2026-12-25, garbage with windows open** (editor, 23 bodies, 6 ships; every window opened in turn): about 1 MB a second with nothing open, and with every window but one.
  - Operations > Cargo made 20 MB a second (700 KB a frame, 56,700 objects): `PartType.SlotCount` counted the part kinds afresh on every step of a loop that ran every frame. Now 0.7 MB a second, and
    the frame's game time with it open went from 26.6 to 8.6 ms. Its list is also no longer rebuilt every 3 s, only when the order changes.
  - Still dear, once each time: opening Operations > Parts (12 MB, 0.6 to 0.7 s), Fleet > Ships (0.65 s), the changelog (5 MB, 0.4 to 0.9 s), the map (5 to 8 MB), Settings > Controls (6.5 MB).
  - Not measured in a web build yet.
