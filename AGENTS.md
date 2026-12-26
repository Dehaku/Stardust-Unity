# Stardust (Unity): notes for every AI agent

Shared instructions for any AI coding agent working in this repo (Claude Code, Codex, others). Codex reads this file itself, and
CLAUDE.md imports it. Put project knowledge here, not in one tool's private memory, so every agent works from the same notes. Keep it
short: write rules and decisions, not history.

Space sandbox built on Voxelica. Engine: Unity 6 (6000.6.10f1), URP. The main target is WebGL; desktop is also supported.

## Repos and source of truth
- This repo is **Dehaku/Stardust-Unity** and it is **public**. The working branch is `main` (since 2026-12-22). Make a separate
  branch only for risky or experimental work, and bring it into `main` once it works. All sessions share this folder, so switching branches
  switches it for every one of them.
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
- **What `.gitignore` keeps out** (besides Unity's own: Library, Temp, Logs, UserSettings, `*.csproj`, `*.sln`, `*.log`, `*.unitypackage`):
  - store packs, licensed per seat and not redistributable in this public repo: `Assets/ThirdParty/` (where imported files go),
    `Assets/Kamgam/`, `Assets/Artificer/`, `Assets/Feel/`, `Assets/AssetInventory/`, `Assets/Fraktalia/` (Voxelica), `Assets/MultiTexture_URP/`, `Assets/ModularSpaceFighterPBR/`,
    `Assets/Plugins/`, `Assets/StreamingAssets/` (Voxelica's data) and `Assets/Shaders/GalaxySkyboxControlled.shadergraph` (a copy of SineVFX's);
  - `/Unused/` (pack content moved out of Assets), `Assets/_Recovery/`, `/DevSaves/`, and `/Data/` (Burst output a web build leaves).
  A new store pack's folder goes into `.gitignore` before anything from it is staged.
- Store assets must not be committed.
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
- Settings and HUD preferences live in PlayerPrefs, which Dev Saves doesn't move. Put back anything a test changed there. In code use `Prefs`, never `PlayerPrefs` (2026-12-25): a web build keeps
  them in a file in its fixed save folder, so a new upload doesn't lose them. Never rename that folder (`WebSaveHome`, SAVES.md).
- **Statics outlive a game** (2026-12-24): `ResetStatics` methods run once per app start, not when the player leaves for the main menu and opens another
  save. A static that holds one game's state must also be cleared in `SceneFlow.ForgetLastGame`. Pressing Play in the editor hides the mistake: test by leaving
  to the menu and entering a game again, in one Play.
- A save file that can't be read is kept (`.broken`) and its `.bak` used; one bad ship, rock or handler must not stop the others. Keep both rules in new save code, and write files only through `SafeFile` (SAVES.md).
- Play dirties three materials (`PartHeatGlow`, `PartPaintCold`, `PartPaintHot` in `Assets/Prefabs/Stardust/Materials`): `git checkout` them
  after a test unless you meant to change them.
- Scripted new-game tests: after leaving a game for the main menu, wait about 15 s before creating or selecting a profile; the old game is
  still saving, and its files land in the new profile (it then loads as an old save, with no First Hour).

## Unity editor, tests and builds
- Pure logic lives in the `Stardust.Core` assembly (`Assets/Scripts/Game/Core`, no UnityEngine) and is covered by EditMode tests in
  `Assets/Tests/EditMode`. New rules go there with tests where possible.
- The Unity Pipeline CLI drives the open editor from the project folder: `unity command <group> <name>` (run `unity command` for the list).
  - `unity command test run --mode EditMode` runs the tests;
  - `unity command console get --level error` reads errors;
  - `unity command editor.playmode start` starts Play;
  - `unity command script eval --file x.cs` runs C# in the editor. Use `--file`; inline `--code` loses quotes when sent from PowerShell.
- After a crash Unity opens with a "Scene Backup Detected" dialog: agents may click Keep Backups (the user, 2026-12-23). It goes to `Assets/_Recovery`.
- A dirty open scene makes Unity show a "Scene(s) Have Been Modified" dialog that blocks every command; agents may answer it themselves (the user, 2026-12-25). Save scenes often
  (`unity command scene save`). Menu Stardust/Pause Editor Generation (on by default) stops edit-mode generation from dirtying scenes.
- Scripted key presses in Play need a virtual keyboard: `InputSystem.AddDevice<Keyboard>()`, then `QueueStateEvent`, then remove it.
- Never make player builds (WebGL or any other platform) unless the user directly asks in that message: a web build takes over an hour.
  When something can only be checked in a build, give the user a list of what to test in it instead.
- How to build when asked: from `unity command script eval`, schedule `BuildPipeline.BuildPlayer` with `EditorApplication.delayCall` (so the
  eval returns at once) and have it write its result to a file. Release, Gzip, output `C:/Projects/Stardust-Build`
  (the editor's WebGL build location). Scenes: every enabled one in `EditorBuildSettings.scenes`, in order (MainMenu first, then Stardust);
  never name them by hand, since a build of Stardust alone has no main menu (2026-12-22). A running build shows `bee_backend` lines at the end of Editor.log.
- The web page comes from `Assets/WebGLTemplates/Stardust/index.html`: it stops the browser acting on F1-F10 (F5 used to reload the page).
  The `.jslib` stops Ctrl shortcuts. A quick page fix can be tried on the built `index.html` without a rebuild.
  Its loading screen (`TemplateData/loading.js`): PERFORMANCE.md 3.1. New work that takes a while at start-up or when a game loads says so with `LoadingStage.Say`.
- The web build is multithreaded: whatever serves it must send `Cross-Origin-Opener-Policy: same-origin` and
  `Cross-Origin-Embedder-Policy: require-corp` (the local server `SS.py` in the build folder does). C# threads still don't exist there.
- In `.jslib` code every pointer from C# (and from `_malloc`) is unsigned: write `ptr >>> 0` before using it. The web heap goes up to 4 GB,
  and a pointer past 2 GB arrives negative (a save export once downloaded the wrong bytes that way).
- **Performance and memory work: read PERFORMANCE.md first.** It has the in-game diagnostics (F3, the console's minute lines, the F4 memory
  census), how to measure in the editor, the web build's settings and limits, the code rules, and past findings.
- **Main menu vignettes** (the scripted scenes behind the menu): read VIGNETTES.md before changing one, adding one, or changing a tool, ship
  or sound one uses. It has what the user asked for, how they work (real parts moved by script, no saves, staged within 1 km), and the
  editor tools.
- **Before changing an area, read its notes** (what the user asked for and decided, how it is built, tools and known gaps):
  - voxel bodies (asteroids, moons, planets: digging, cutting, splitting, generating, meshing) and the Voxelica asset: VOXELICA.md, a working
    guide with rules, recipes, checks and symptoms. The record of our edits to the asset is `Voxelica Stardust Edits.md`;
  - ship part models: PARTSTYLE.md, the "open-works industrial" style every part is to have, and each part's fixed points;
  - sounds, music, ambience and the Noise Library: NOISELIBRARY.md;
  - the region map (M), its sweeps, warp button and memory: MAP.md;
  - the fleet, orders, docking, Transport drones and the Ship catalog: FLEET.md;
  - the main menu, the Operations window, settings, the HUD, part panels and build mode's catalog: MENUS.md;
  - Quest stations: jobs, standing, blueprints and their window: QUESTSTATIONS.md;
  - saves, autosaves, quicksaves, and anything that writes or reads a file: SAVES.md;
  - putting the web build on itch.io (page settings, fixes and tests before an upload): ITCH.md.
- **LESSONS.md** has general traps already paid for (Play-test scripts, Unity and .NET oddities, reading a player's log): read it before your first Play test.
- **Store assets: read ASSETINVENTORY.md.** Owned packs are searched, downloaded and imported with Asset Inventory's commands
  (`unity command global asset_inventory_*`, dry run first, then `--dry_run=false --confirmation_token <token>`). Say what will be
  downloaded or imported, and how, before doing it. Clicking Unity's "Missing signature" popup (Reimport Anyway) for the user's own
  packages is fine (the user, 2026-12-22).

- Hand-written lit shaders need `#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS` and `#pragma multi_compile _ _CLUSTER_LIGHT_LOOP`
  (URP runs Forward+); without them the star doesn't light the object.

## Design decisions (from the user)
- **All ships simulate** (since 2026-12-10): there is one ship type, and every part runs on every ship (power, heat, grinders, drills,
  clamps, crafting). Piloting moves controls and camera; it copies nothing. Each battery has its own charge and each storage bay its own
  materials; docking arms connect power and storage. Design new ship features for every ship, never player-only.
- **Every window can be dragged** (2026-12-23): make it with `Ui.MakeWindow(rect, "Unique name", titleHeight[, minSize])`; the name keys its saved place, so never
  rename one. Code that places a window itself uses `HudArranger.SetHome`.
- **Only Quest stations sell blueprints** (2026-12-23, `BlueprintStock`); Trade stations never. Standing, earned by jobs, opens the better ones: QUESTSTATIONS.md. The Cargo station is shown as **Mining Station** (`StationNames`);
  code, saves and scenes keep "Cargo".
- **A tool must always pay out** (2026-12-23): a planet's voxels are 25 m wide (156,250 Mass each), more than a tool's budget or a hold. Pay such rock out as it
  is worked and remove the voxel later (`DrillRules.PaidInParts`, `OozeRules.PaidInParts`); a little free matter is better than none.
- **Part crafting:** parts are made by the Factory part and are cargo in a ship's storage. Blueprints cost 10x the part's price at that tier,
  and a tier's blueprint unlocks the lower tiers. Recipes follow PARTS.md in the design repo. Moovium is in the game (a Fabricator makes it; moons and planets hold it). New games start
  with the Hull blueprint up to T3. Buying finished parts never needs a blueprint.
- **Prices** (2026-12-22): each step of making (material, then part) is 1.2x its inputs, a rare material 10x more; stations sell at 1x and buy at 0.8x. A part's price is worked out from its
  recipe and Mass (`Economy.PartPrice`): never type one in. The Towing tether is made of ordinary matter so it stays cheap, not PARTS.md's Moovium.
- **Glow, fine shadows and bounced light** (2026-12-25, `PictureEffects`): every such effect has its own on/off setting, and the web build starts with all three on: `GraphicsOptimizer` switches them off when the first two minutes of play run below 30 fps. Read MENUS.md, "Picture effects", before adding a camera, a sun or another effect.
- **Game feel** (2026-12-25: "juice up the game with the Feel asset"): everything that bounces, kicks the camera or glows round the screen (no confetti: the user) goes through
  `Juice` (`Assets/Scripts/Game/Juice`), never straight to Feel (only `JuiceRig` and `JuiceCamera` use it) or to the camera. Say what happened (`Juice.Docked`), and keep the three settings working. MENUS.md, "Game feel".
- **Solar systems** (2026-12-24, `SolarSystem`, `SolarSystems`): one star to a 390 km cell, with planets, moons round planets and giants, an asteroid belt and gas giants, all in one plane and none
  of it moving; loose asteroid fields everywhere else. Only for galaxies made since then: their seed is marked (`SolarSystems.Uses(seed)`) and an older save keeps its galaxy exactly, so
  both ways must keep working. Ask the layouts (`StarLayout`, `GasGiantLayout`, `BigBodyLayout.Around`), never loop cells yourself. Two tests pin what each kind of seed makes: if one fails, saves would change.
- **Comets** (2026-12-20): passing visitors, not tracked: data (galactic position and velocity) until near, never saved unless a ship touches
  one (mines, clamps, tows or hits it); then it becomes a normal saved body. They start 5-8 km out, pass within 1-2 km at 3-10 m/s, and are
  commonest near stars and at system edges, rarer in empty space. Ice, Ammonia, Carbon, rare Cryonite. Tails point away from the star.
- **Gas giants** (2026-12-20): scooped, never mined; no surface, no crush damage. Their atmosphere drags ships and its banded winds push
  them; a soft floor stops a dive. Hydrogen giants give natural Helium-3; Ice giants give Ammonia, Water ice and Cryonite.
- **Organic Goo stays warp-only**: never in comets, gas giants or any generated body.
- **Sounds come from the Noise Library** (2026-12-20): for a new or changed sound, first search the owned packs (Asset Inventory) and import
  about 10 candidates under `Assets/ThirdParty/NoiseLibrary/<library>/`; synthesize only to make up the number (ProceduralSounds.Library).
  Add them to `NoiseLibraryBuilder` (menu Stardust/Noise Library), played the way the game plays them, and let the user listen and pick
  (their picks land in `Assets/ThirdParty/NoiseLibrary/Picks.txt`). Then wire the pick into the game and credit its pack. Details and
  past picks: NOISELIBRARY.md.
- **Each sound has its own volume, set in the project** (2026-12-21): `Assets/Resources/SoundLevels.asset` (menu Stardust/Sound Levels adds
  every sound the game plays). Anything that plays a clip multiplies by `SoundLevels.Of(clip)`; `WorldSound.Play` already does.
- **The grinder is fed, not flown** (2026-12-21): it bites (no melting), its drum spins up, and a body held still by clamps or a tractor grinds at
  full rate (loose or sliding: 20%, with a HUD warning). Anchoring is part of the grinder (its panel, no separate part): 2x rate, heavy drag (not a fixed spot), no
  flying; set from any docked ship, it holds the whole group (2026-12-25). Clamp ships feed it with the Fetch asteroids order. Cargo has weight.
- **What the three docked ships are for** (2026-12-22): the **Tug** moves ships, not bodies: it is the big engine (and the hyperdrive) for the docked group,
  strong enough to push the heavy grinder and all it has processed. The **Clamp** ship moves bodies: it goes out, takes small ones and brings them to the
  **Grinder**. New games have two Clamp ships, one on each side of the grinder (2026-12-24). Never write a goal, hint, order or note that sends the Tug after rocks.
- **Debug options show only with Creative mode on** (2026-12-25), in every build and the editor: the sun's buttons, the Ship catalog's "spawn it built". What one leaves switched on goes back to normal with Creative off.
- **Builder drones build parts piece by piece** (2026-12-25), with the Artificer asset: PARTSTYLE.md, "Built piece by piece".
- **Build mode doesn't slow the ship** (2026-12-22): it keeps its drift and spin while you build. Only flight assist, when it is on, brakes it.
- **New-game starts and The First Hour** (2026-12-22): three starts on the New Game page (Standard, the default; (Almost) Nothing; Fleet), and a goal list for games started that way (older saves have none). **Read FIRSTHOUR.md** before changing a goal, a start, or anything a goal watches.
  Its hints, glows and marks come from `FirstHourGuide`; name a control for it with `GuideTag.Set` (2026-12-24). Goals ask what happened, never who is flown (except goal 2, taking the controls of a Clamp ship: the user). Waypoints stay off until a goal needs them.
- **Fusion and Fission converters** (2026-12-23): element-to-element recipes in their own table (`Conversions`), outside normal crafting. Only a converter
  runs one, and only the one picked on its panel: never add them to `Recipes`, and never let orders, stock rules, other machines, prices or the
  Celestial Engine read them. Speed follows power (1 GW is full speed at tier 1, 10 MW is 1%), and they never empty the batteries
  (`PowerNetwork.DrawUpTo`). They are not the Fission and Fusion generators. Models: `Blender/converter_parts.py`.
- **Finer voxels where you dig** (prototype, 2026-12-24, `LocalDetail`): drills, grinders, Mass cannon craters and charges split a moon's or planet's voxels to 0.4-0.8 m,
  whatever its size, only where they touch. Slices stay coarse except through spots already fine. New digging tools call `LocalDetail.Prepare` first: VOXELICA.md section 5a.
- **Tractor beam** (2026-12-23, `PartKind.TractorProjector`, `TractorGrip`, rules in `TractorRules`): grips bodies and ships and pushes **only the target**;
  this ship never feels it. The Towing tether stays as the cheap cable. F grips or lets go, holding F steers the target with the flight keys, R twice feeds it
  to a grinder in the docked group. Its panel's lathe switch turns the rock slowly while it is eaten. The speed readout on the target must show even
  mm/s. Anything that asks "is this body held" must ask `TractorGrip.Holds` too. For later only: a marked queue, self-feeding, throw and catch.
- **The grinder's pay** (2026-12-23): in total never less than the rock it took off a body (`Grinder.MeltZone`, `unpaid`), or a turning rock loses a fifth.
- **Omni-thrusters** (2026-12-22): every one has 1/6 of the push of the normal thruster of its kind (`PartDef.OmniShare`; power, fuel and heat too) and needs no clear line
  to space. The Moovium thruster and Moovium omni-thruster come only from the Celestial Engine (`PartDef.EngineUnlock`); stations never sell them.
- **The endgame is the Celestial Engine** (2026-12-21): "Our star is dying"; the home planet is flown to a new star. **Read ENDGAME.md** for what is decided, built and only proposed, and the megaprojects.
- **The sun dies by play time** (2026-12-24): one stage an hour, a neutron star at hour 6, no game over, flares on every ship, no fleet order to hide. Debug buttons: Settings > General, in Creative mode. Never keep a `Star` without
  watching `StarLayout.Version`: the home one changes. Details: ENDGAME.md, "The dying sun".
- **Background audio** (2026-12-21, `BackgroundAudio`): in a game, ambient beds (`Resources/Audio/Ambience`) always play quietly, each crossfading into a random
  next one over its last 8 s; a random music track (`Resources/Audio/Music`) plays every 12 minutes (Settings > General) and ducks the beds. Settings > Audio has both volumes and the history.

## Positions: the floating origin
**Before writing or changing anything with a position, read FLOATING-ORIGIN.md.** That covers movement, physics, targets, effects,
cameras, saves, generation, and anything far away. The core rules, so nothing slips meanwhile:
- Unity coordinates are not where things are: Unity's origin moves (`WorldOrigin`). The truth is `GalacticPosition`. Save and generate
  from that, never from a Unity world position.
- A Unity world position kept across frames must handle `WorldOrigin.Shifted`, or be stored local to its ship or body.
- Never get a velocity or a distance moved from world positions across frames; never feed a Unity position into noise or seeds.
- Test new systems with a forced shift (`WorldOrigin.ForceShift`).
