# Sounds and the Noise Library

How the game's sounds are chosen, where they live, and how they are played. The rule itself ("sounds come from the Noise Library") is in
AGENTS.md; this is the detail. Read it before adding, changing or choosing a sound, music or ambience.

## The user's rules
- **Sounds come from owned asset packs first** (2026-12-21): "acquire 10 options… Find assets that match first, if you can't find enough,
  then you can make up the rest. Make this the default method for sounds." Never synthesize music or ambience ("don't synthesize one
  yourself").
- **The user listens and picks.** Candidates go into a Noise Library shelf, played the way the game plays them ("as if the situation was
  actually in play", e.g. the grinder changes with how deep it is in the body).
- **Every sound is 3D at its place** (2026-12-11 and 2026-12-20), the flown ship's included ("make all ships, including your own use 3d
  sounds"; "Make sure all sounds are 3d placed").
- **Each sound has its own volume, set in the project** (`Assets/Resources/SoundLevels.asset`; AGENTS.md).
- **Credit every pack used** on the main menu's About page (`MainMenu.Credits`).

## The Noise Library scene
- **Menu Stardust/Noise Library (build and open)** (`Editor/NoiseLibraryBuilder.cs`) builds `Assets/Scenes/NoiseLibrary.unity` from the
  shelves listed in the builder. Rebuild it after importing more candidates.
- **Candidates:**
  - imported clips go under `Assets/ThirdParty/NoiseLibrary/<library>/` (git-ignored; found by file name);
  - synthesized ones come from `ProceduralSounds.Library` and only make up the number;
  - each shelf can also list a **Reference** (what the game plays now) for comparison, and a **Silent** "no sound" choice.
- **In the scene** (`Game/Audio/NoiseLibrary.cs`, the shelves and their candidates in `NoiseLibraryBuilder`):
  - the libraries stand in a list on the left, by group (`NoiseShelf.Group`); a star marks one with a pick;
  - cycle the options with the arrows, repeat, and pick one per library;
  - most libraries share a player, chosen by `NoiseShelf.Stage` (`NoiseLibrary.Stages.cs`): Work (a loop that is used and let go, following how hard it works),
    Place (a one-shot at a distance), Alarm (everywhere, cut after a few seconds), Interface (everywhere) and Near (a loop you come close to). The grinder can
    run under any of them, to hear whether the sound carries. A new library needs a player of its own only when none of these fits;
  - music and ambient tracks loop, crossfading as you cycle, and have a scrub bar to skip around;
  - the gas giant shelf has a depth slider (louder and more muffled deeper);
  - the converter shelves have a power slider, 100 kW to 1 GW (louder and higher with more), and can sweep it on their own.
- **Picks** are written to `Assets/ThirdParty/NoiseLibrary/Picks.txt`: library, option number, label, source. Older picks for libraries
  since removed stay in the file. After the user picks, remove that shelf from the builder and wire the pick into the game.
- **Shelves now** (`NoiseShelfKind`, all in `NoiseLibraryBuilder.cs`): Music and AmbientSounds, second set (2026-12-25), picked and wired the same day; replace them with the next set asked for. The other kinds and
  their players are kept for when those sounds are chosen again. Add a new `NoiseShelfKind` at the end only: the scene and Picks.txt keep them.
- **The second set:** 12 music tracks (8 free ones from Wikimedia Commons, 4 from Industrial Sound FX) and 12 beds (Sci-Fi Game Sound Effects, Shadowy Sci-Fi / Cyberpunk Ambiences
  Lite). The CC BY tracks (Dreamstate Logic, Kevin MacLeod, KASCHADE) need the artist, the track and the licence on the About page.

## What was picked (Picks.txt)
| Sound | Pick | Source |
|---|---|---|
| Grinder loop | 11 Rolling earth | Magic Arsenal, earthloop.wav |
| Laser split (a body splitting) | 11 Blast on stone | Hovl Studio SFX, Explosion_hit_stone_1.wav |
| Scan ping | 8 Deep sonar, long tail | Synthesized (no close match in the packs) |
| Warp start / middle / end | 6 Warp engine surge / 10 Dark loop / 8 Warp engine winding down | FORGE3D Sci-Fi Effects / Magic Spell Sound Effects Vol 1 / FORGE3D |
| Beam split (the Ooze beam's own) | 6 Generator winding down | ithappy Industrial Sound FX |
| Grinder bite | 1 No bite (just the loop) | none |

- **Picked and wired 2026-12-25.** Names are in `GameSounds`; volumes in `SoundLevels`; labels and files in Picks.txt:

| Sound | Pick | Played by |
|---|---|---|
| OozeBeam, TractorBeam, Scoop, GrinderJam, MachineLoop | Bubbling boiler 2, Power barrier 2, Vacuum hose, Motor stalling, Machine room | `ShipWorkSounds`, at the part |
| FusionConverter, FissionConverter | Deep energy, Lightning | `ShipWorkSounds` (level and pitch follow power) |
| Anchor, PartBuilt | Press stamp, Ratchet wrench | `Juice` |
| CraftDone, PartLost, Overheat | Crafting an item, Blast on metal, Hot metal cooling | `ShipCrafting`, `ShipDamage`, `ShipHeat` |
| Dock (with DockHiss), Undock | Hatch and hydraulics, Spring release | `DockGroups` |
| DroneLaunch, DroneArrive | Engine fly-by (leaves with the drone), Landing on metal | `TransportDrones` |
| LowPower, WindowOpen, Bought, GoalDone | Short alarm, Industrial open, Purchase, Interface success | the HUD, `Juice.WindowOpened`, `Player`, `FirstHourRunner` |
| FlareWarning, FlareStrike, SunStage, EngineSection | Siren (cut after 7 s), Nuclear blast, Huge blast far off, Energy rising | `SunRunner`, `EngineRunner` |
| StationNear, CometPass | Sci-fi factory, Frost | `SpaceSounds`, by distance |
| GasGiant | Stormy wind, with Long thunder rumble "randomly sprinkled in" (the user) | `SpaceSounds`: louder and clearer deeper, about every 26 s, with lightning |

- **The comet is heard only within 500 m** (the user, 2026-12-25: "it shouldn't be heard that far out"). Comets pass 1-2 km off, so it is heard only by flying to one.
- **Other earlier choices:**
  - the cargo bay doors use Heavy_Steel_Door_Open_V1 and Heavy_SteelDoor_Close_V2, with the animation timed to the sound;
  - the Mining station's intake hums from the industrial pack;
  - the clamp clunk was redone twice ("too goofy");
  - builder drones beep softly and were made a little louder.

## How the game plays sounds
- **Picked clips** are copied to `Assets/ThirdParty/Resources/Audio/` (git-ignored). Examples: GrinderGrind, LaserSplit, LaserSplitTool,
  WarpStart/WarpLoop/WarpEnd, ClampLatch, ClampHiss, CrashMetal, CrashRock, CargoProcessing, plus `Ambience/` and `Music/`.
- **Loading:** `WorldSound`'s SoundBank loads them by Resources name (`"Audio/GrinderGrind"`). When a clip isn't there (a fresh clone),
  `ProceduralSounds.World` gives a synthesized stand-in, and music and ambience are silent.
- **One-shots:** `WorldSound.Play` plays them 3D at a place, from a small pool under a DontDestroyOnLoad root that the floating origin
  shifts.
- **Ship sounds:**
  - `ShipAudio` has the grinder loop (volume and pitch follow the harvest rate), thrusters (follow thrust; silent with no fuel or power),
    the tractor hum and reel, and the event one-shots;
  - `ShipSound` sets every ship source up the same way: 3D, full volume out to MinDistance (the chase camera is 10-30 m away), then a
    logarithmic fall-off;
  - **no Doppler**, because an origin shift moves the listener and the sources together.
- **Scan sounds:** `ScanSounds` plays a sonar ping where the wave starts and softer echoes at each answering body, at most MaxEchoes per
  scan. Each echo's place is kept galactic, or local to the body it follows.
- **Made in code:** `ProceduralSounds` makes the clamp clunks and the drone loop. They work in the menu vignettes and the web build with no
  asset.
- **Volume:** everything multiplies by `SoundLevels.Of(clip)` (WorldSound already does). Menu **Stardust/Sound Levels** adds every sound
  the game plays to the asset at volume 1.
- **On the web** the browser decodes clips in the background. Until it has, a clip's length reads 0 and the console warns ("Trying to get
  length of sound which is not loaded yet"). Use `SoundClips` for a clip's length, so a one-shot timed by it isn't cut.

## Background audio (`Game/Audio/BackgroundAudio.cs`)
- **The user's final choice** (2026-12-21, changed twice):
  - ambient beds always play, quietly, each crossfading into a random next one over its last 8 s;
  - a random music track fades in every 12 minutes (the interval is in Settings > General) and ducks the beds to 20%;
  - music and beds both go into a history list at the bottom of Settings > Audio, so the user can find a track's name.
- **Beds:** Sci-fi drones 6, 7, 9, 10 and 13, Crater and Mystery cave (Sci-Fi Game Sound Effects), and Hangar (Space Combat Kit).
- **Music:** Explore the World (Discovery & Exploration Music Batch); Midnight Shift, Calm Confidence, Factory Groove, Assembly Line Groove, Factory Floor Groove and Techno City
  (Industrial Sound FX); Zero Point (Dreamstate Logic), Living Voyage and Impact Lento (Kevin MacLeod), Ambient Truth (Komiku). The louder new ones are turned down to about -22 dBA in `SoundLevels`.
- **Adding a track:** put the clip at `Resources/Audio/Ambience/<Name>` or `Resources/Audio/Music/<Name>` and add a line to `Beds` or
  `MusicPool`.
- **Volumes:** Settings > Audio has the ambience volume (default 0.35) and the music volume.
- **Memory:** each bed or track's audio data is unloaded when it stops (`Release`), so long tracks don't stay in web memory.
