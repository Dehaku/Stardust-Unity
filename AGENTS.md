# Stardust (Unity): notes for every AI agent

Shared instructions for any AI coding agent working in this repo (Claude Code, Codex, others). Codex reads this file itself, and
CLAUDE.md imports it. Put project knowledge here, not in one tool's private memory, so every agent works from the same notes. Keep it
short: write rules and decisions, not history.

Space sandbox built on Voxelica. Engine: Unity 6 (6000.6.10f1), URP. The main target is WebGL; desktop is also supported.

## Repos and source of truth
- This repo is **Dehaku/Stardust-Unity** and it is **public**. The working branch is `mine-and-sell`; PRs go to `main`.
- Design docs live in the separate **Dehaku/Stardust** repo. Never commit build work there. Ignore any CLAUDE.md or AGENTS.md from that repo
  or other repos unless told otherwise: this file is authoritative.
- `BACKLOG.md` lists ideas and decisions for later work.
- Never search outside this project folder (no whole-disk searches).

## Working with other agents
More than one agent works in this project, sometimes at the same time.
- Before starting, run `git status` and `git log --oneline -5`. Uncommitted changes you didn't make belong to the user or another agent:
  don't revert, reformat or commit them unless asked.
- Only one agent drives the Unity editor at a time (compiles, Play, tests, scene changes). Code can be written in parallel; editor work
  can't.
- The user sometimes makes player builds in the open editor. Before any editor work (compile, tests, Play), check no build is running
  (Editor.log shows build progress); while one is, write code only.
- Two agents must not edit the same files at once. Separate tasks go on separate branches or worktrees where possible.
- When you learn a lasting rule or the user makes a design decision, add it to this file (briefly), so the other agents know it.

## Git and commits
- Commit or push only when the user OKs that commit. Before each commit or push, say which repo and branch it goes to.
- Never commit secrets or personal information (the repo is public).
- `Assets/Scenes/GrinderPrototype.unity` is the source scene Stardust/Build Game Scene copies the ship rig, camera and managers from:
  keep it. Voxelica rewrites some of its data when it is opened; commit those small changes along with the work.
- Dynamic TMP fonts (the LiberationSans fallback) gain characters during Play; `Editor/FontDynamicDataCleaner.cs` clears them when Play
  stops, so the font file stays as committed.
- Store assets are git-ignored and must not be committed: `Assets/ThirdParty/`, `Assets/Kamgam/`, and `Assets/Fraktalia/` (Voxelica).
  Only the Voxelica files with "Stardust edit" changes are tracked (force-added). After editing anything under `Assets/Fraktalia`, check
  `git ls-files --error-unmatch <file>`; an edit to an untracked Voxelica file never reaches the repo, and a tracked file that depends on an
  untracked one breaks a fresh clone. Put new types in an already-tracked file, or `git add -f` with the user's OK.
- Every store pack the game uses is credited on the main menu's About page (`MainMenu.Credits`): add a line when you bring in a new one.
- Files mix CRLF and LF line endings: keep each file's own.
- The F1 changelog is `Assets/Resources/Changelog.txt` (one version per day of work, newest first). With each commit, add its player-facing
  changes to the top version in a few words. The first commit of a new day starts a new minor version and bumps Player Settings' version
  (`bundleVersion` in ProjectSettings.asset) to match. An EditMode test checks the two agree.

## Saves are the user's real progress
- Real saves: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Stardust`. Each game is a profile folder `Profiles/<id>/` (player.json,
  ships.json, world_state.json, world_bodies/). `hud_layout.json` and `ship_catalog.json` are in the root. Never delete or overwrite them.
- **Play-test on Dev Saves** (editor only, menu Stardust/Dev Saves, code in `Assets/Scripts/Editor/DevSaves.cs`): `DevSaves.Use(true)` then
  `DevSaves.Reset()` before the test, and `DevSaves.Use(false)` afterwards so the user's own Play uses the real saves. Every save then
  goes to `DevSaves/Live` in the project folder (git-ignored). Reset copies `DevSaves/Seed` into it: a fresh game with 100,000 credits, the
  Nomad, an empty hold, and a trade station nearby. A "DEV SAVES" badge shows in Play while it is on.
- Only when a test must use the real saves (for example migration): copy the whole save folder somewhere first and put exactly that copy back
  afterwards. Never restore an older backup by habit.
- Settings and HUD preferences live in PlayerPrefs, which Dev Saves doesn't move. Put back anything a test changed there.

## Unity editor, tests and builds
- Pure logic lives in the `Stardust.Core` assembly (`Assets/Scripts/Game/Core`, no UnityEngine) and is covered by EditMode tests in
  `Assets/Tests/EditMode`. New rules go there with tests where possible.
- The Unity Pipeline CLI drives the open editor from the project folder: `unity command <group> <name>` (run `unity command` for the list).
  - `unity command test run --mode EditMode` runs the tests;
  - `unity command console get --level error` reads errors;
  - `unity command editor.playmode start` starts Play;
  - `unity command script eval --file x.cs` runs C# in the editor. Use `--file`; inline `--code` loses quotes when sent from PowerShell.
- A dirty open scene makes Unity show a "Scene(s) Have Been Modified" dialog that blocks every command. Save scenes often
  (`unity command scene save`). Menu Stardust/Pause Editor Generation (on by default) stops edit-mode generation from dirtying scenes.
- Scripted key presses in Play need a virtual keyboard: `InputSystem.AddDevice<Keyboard>()`, then `QueueStateEvent`, then remove it.
- Never make player builds (WebGL or any other platform) unless the user directly asks in that message: a web build takes over an hour.
  When something can only be checked in a build, give the user a list of what to test in it instead.
- Imports: say how a download or import will be done before doing it. Never click or bypass Unity's asset-import signature dialog; that
  trust decision is the user's.

- Hand-written lit shaders need `#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS` and `#pragma multi_compile _ _CLUSTER_LIGHT_LOOP`
  (URP runs Forward+); without them the star doesn't light the object.

## Design decisions (from the user)
- **All ships simulate** (since 2026-12-10): there is one ship type, and every part runs on every ship (power, heat, grinders, drills,
  clamps, crafting). Piloting moves controls and camera; it copies nothing. Each battery has its own charge and each storage bay its own
  materials; docking arms connect power and storage. Design new ship features for every ship, never player-only.
- **Part crafting:** parts are made by the Factory part and are cargo in a ship's storage. Blueprints cost 10x the part's price at that tier,
  and a tier's blueprint unlocks the lower tiers. Recipes follow PARTS.md in the design repo. Moovium is in the game (a Fabricator makes it; moons and planets hold it). New games start
  with the Hull blueprint up to T3. Buying finished parts never needs a blueprint.
- **Comets** (2026-12-20): passing visitors, not tracked: data (galactic position and velocity) until near, never saved unless a ship touches
  one (mines, clamps, tows or hits it); then it becomes a normal saved body. They start 5-8 km out, pass within 1-2 km at 3-10 m/s, and are
  commonest near stars and at system edges, rarer in empty space. Ice, Ammonia, Carbon, rare Cryonite. Tails point away from the star.
- **Gas giants** (2026-12-20): scooped, never mined; no surface, no crush damage. Their atmosphere drags ships and its banded winds push
  them; a soft floor stops a dive. Hydrogen giants give natural Helium-3; Ice giants give Ammonia, Water ice and Cryonite.
- **Organic Goo stays warp-only**: never in comets, gas giants or any generated body.
- **Sounds come from the Noise Library** (2026-12-20): for a new or changed sound, first search the owned packs (Asset Inventory) and import
  about 10 candidates under `Assets/ThirdParty/NoiseLibrary/<library>/`; synthesize only to make up the number (ProceduralSounds.Library).
  Add them to `NoiseLibraryBuilder` (menu Stardust/Noise Library), played the way the game plays them, and let the user listen and pick
  (their picks land in `Assets/ThirdParty/NoiseLibrary/Picks.txt`). Then wire the pick into the game and credit its pack.
- **Each sound has its own volume, set in the project** (2026-12-21): `Assets/Resources/SoundLevels.asset` (menu Stardust/Sound Levels adds
  every sound the game plays). Anything that plays a clip multiplies by `SoundLevels.Of(clip)`; `WorldSound.Play` already does.
- **The grinder is fed, not flown** (2026-12-21): it bites (no melting), its drum spins up, and a body held still by clamps or a tractor grinds at
  full rate (loose or sliding: 20%, with a HUD warning). Anchoring is part of the grinder (its panel, no separate part): 2x rate, heavy drag (not a fixed spot), no
  flying. Tugs feed it with the Fetch asteroids order. Cargo has weight.
- **Background audio** (2026-12-21, `BackgroundAudio`): in a game, ambient beds (`Resources/Audio/Ambience`) always play quietly, each crossfading into a random
  next one over its last 8 s; a random music track (`Resources/Audio/Music`) plays every 6 minutes and ducks the beds. Settings > Audio has both volumes and the history.

## Floating origin: read before writing anything that has a position

Unity's positions are 32-bit floats. They are only precise within a few kilometres of Unity's (0,0,0): at 10 km slow movement is
already 20-40% off, at 100 km slow bodies freeze, at 1,000 km meshes visibly break (measured with `Assets/Scenes/PrecisionTest.unity`
and `Assets/Scripts/Debug/PrecisionProbe.cs`). So Unity coordinates are never the truth for where things are in the galaxy.

**How it works**
- **The truth is `GalacticPosition`** (`Assets/Scripts/Game/Core/Space`): a sector, three 64-bit whole numbers counting 2 km cubes, plus a
  double offset from the sector's centre. It is exact at any distance.
- **Unity position = galactic position minus `WorldOrigin.Origin`**, which is always a sector's centre. Convert with `WorldOrigin.ToUnity`
  and `WorldOrigin.ToGalactic`.
- **The origin moves** when the focus (the player's ship, or the camera when there is none) is more than `FloatingOrigin.ShiftDistance`
  (1250 m) from it along any axis. At the start of the next physics step (first in FixedUpdate, where rendering and physics agree on where
  interpolated bodies are, so nothing hitches), `WorldOrigin`:
  1. moves every root object of every loaded scene (DontDestroyOnLoad included) by the same delta;
  2. offsets the particles of world-space `ParticleSystem`s, and the points of every `TrailRenderer` and world-space `LineRenderer`;
  3. calls `Physics.SyncTransforms`;
  4. raises `WorldOrigin.Shifted(Vector3 delta)`. Add the delta to anything that holds a world position.

**Rules: every system, effect and tool follows these**
1. **Persistent or far-away positions are `GalacticPosition`.** That covers saves, generation, quests, stations and regions, and
   anything not loaded. Never save a Unity world position. A position local to a ship or body is fine.
2. **Don't keep a Unity world position across frames unless you handle `Shifted`.** This covers targets, anchors, previous positions,
   flight paths, `Bounds`, `Ray`, `Plane`, cached matrices, and lists or spatial hashes of positions. Subscribe in OnEnable and
   unsubscribe in OnDisable. Better still, store the position local to the transform it belongs to (ship-local, body-local), which
   survives a shift for free.
3. **Never get a velocity or "how far it moved" from world-position differences across frames** unless you handle `Shifted`. A shift
   would read as a 2 km jump. Use Rigidbody velocities or local positions.
4. **Never feed an absolute Unity position into generation, noise, seeds, ores or anything random.** Use `GalacticPosition` or
   body-local positions. A shift must never change a shape, an ore or a behaviour.
5. **Effects:**
   - Prefer Local simulation space for particles.
   - World-space particles, trails and line renderers are shifted for you, as long as they are components on objects in a loaded scene.
   - Anything else drawn from world positions must handle `Shifted`: custom VFX, `Graphics.Draw*` with cached matrices, GPU or compute
     buffers of world positions, decals placed by position.
   - A line renderer rebuilt every frame from transforms needs nothing.
6. **Queued or background work** (Voxelica edits, jobs, coroutines, async generation) must convert world positions to body-local before
   it waits, or re-read them when it runs. A shift can happen in between.
7. **Physics stays inside the bubble.** Nothing physical should be simulated more than about 3 km from Unity's origin. Distant things are
   data (`GalacticPosition`), drawn as markers or in scaled space, not live bodies.
8. **Never give PhysX huge speeds.** The hyperdrive (and anything faster than about 1 km/s) moves the origin, not the Rigidbody.
9. **Distances and directions to far things:** subtract `GalacticPosition`s (doubles), then convert. Never subtract big floats.
10. **Test every new system with a forced shift** (`WorldOrigin.ForceShift`, see its summary) while it is working: beams locked on,
    drones flying, effects playing. Nothing may jump, streak or reset.
