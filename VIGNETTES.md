# Main menu vignettes

The main menu's background: short scripted scenes that show off what the game can do. They play one after another behind the menu, each
15 seconds, with a fade through black between them and a caption at the bottom of the screen. Then the list starts again. Read this before
changing a vignette, adding one, or touching the code they borrow from the game (ships, bodies, tools, sounds).

## What the user asked for
- 2026-12-19: scripted scenes of 15 s behind the menu.
  - Three ships docking at 5 s and jumping away on the hyperdrive at about 10 s.
  - A ship clamping an asteroid at 5 s, spinning with it, and letting go at 10 s so it flies away.
  - A laser slicer splitting an asteroid after 5 s.
  - A ship flying into a moon and breaking apart.
  - "A bunch of little mechanical displays" of what the game does.
- The camera is **set by each vignette and never moved by the player** ("so we can frame it however we want").
- The menu buttons are on the left. The "Stardust" title floats at the top, made with the sun's textures (`MenuTitle`).
- 2026-12-20 fixes, all done:
  - The next scene's ships and bodies must not be seen appearing while the current one plays.
  - The grinder scene must really grind the rock (it went through too fast).
  - The scan scene got a second body flying by.
  - The moon had to generate faster.
- 2026-12-25: the grinder scene was remade. A grinder flying itself into a rock is not how the game works: it is parked and fed by Clamp ships.
  - A Charge launcher scene was added, blasting a gold vein out of a rock.
  - The clamp makes a metallic clunk on grab and release.
  - Thruster, grinder and hyperdrive sounds play in the vignettes, all as 3D sounds the same way the laser does.
  - Builder drones make a techy sound.
  - The Ooze beam glides along the vein instead of snapping between positions, but works the same way underneath.
  - The title's letters were reworked toward a reference image the user gave; it now glows like a star.

## The vignettes (play order)
| # | Class | Caption | What happens |
|---|---|---|---|
| 1 | `DockVignette` | Dock ships into fleets | Two Skiffs meet a Hauler's docking arms at 5 s (`DockRules.Offset`); the Hyperdrive spools from 8 s and the group jumps at 10 s (streaks, a wider view, the drive's glow; moved along a set path, not by physics). |
| 2 | `ClampVignette` | Clamp, spin and throw asteroids | Real MooringClamps and weld take a rock at about 5 s; the ship spins in place, faster and faster; at 10 s `ReleaseEveryClamp`, and the rock flies off at the speed of the point it was held at. |
| 3 | `LaserVignette` | Slice asteroids with a laser | The real Laser cutter (power and heat as in the game) cuts across the rock; at 5-6 s the real splitter parts it into two bodies. |
| 4 | `MoonVignette` | Crash into moons | A Hauler hits a 15 m moon at about 9 m/s at 6.5 s; the game's own collision damage breaks it, and if it stays mostly whole the scene breaks off the parts nearest the impact (`ShipAssembly.DestroyPart`). |
| 5 | `GrinderVignette` | Grind asteroids into cargo | The starting ships at work: Grinder 1 parked and anchored, Clamp 2 holding a 500 Mass rock in its real clamps and pushing it into the mouth at about 0.25 m/s until little is left; Clamp 1 flies in behind with the next rock. |
| 6 | `BuilderVignette` | Builder drones build ships | Parts are placed as scaffolds with `ShipAssembly.Place` (the build mode's call); the real drones fill them in. |
| 7 | `ScanVignette` | Scan for ore | A Sensor array pulse at 3 s and again at 9 s; the two gold rocks answer with green pulses; a body flies by. |
| 8 | `ChargeVignette` | Blast gold veins loose with charges | The real Charge launcher fires at a gold vein painted into the rock's ore layers; the charge sticks, beeps down its 10 s fuse, and `VeinBlast` cuts the vein free. |

## How it works
- **Where the code is:**
  - `Game/Menu/MenuVignettes.cs` plays them;
  - `Game/Menu/Vignettes/` has one class per vignette, plus `Vignette` (the base), `VignetteKit`, `ShowShip`, `HyperStreaks` and
    `MenuCameraRig`;
  - `Core/Menu/` holds the plain C# parts, with EditMode tests in `MenuVignetteTests`:
    - `ShowShips`: the vignettes' ship designs;
    - `GrinderScene`: the grinder scene's numbers (poses, speeds, times, camera);
    - `ShowBodies`: body recipes made from a Mass, with the galaxy's own layout rules;
    - `VignetteTimeline`: the fades and the order.
- **A vignette:**
  - `Prepare` makes its things, ahead of time;
  - `Begin` starts it;
  - `Tick(t)` runs every frame, with t from 0 to 15 s;
  - `End` destroys everything it made;
  - `Shots` gives its camera keyframes, in its own stage's space.
- **Real parts, scripted moves.** Ships are the real Ship prefab and bodies are real voxel bodies (StreamedAsteroid). The tools are the real
  ones: clamps, laser, grinder, drones, sensor array and charges. The script only moves things and calls the tools' own code, so a change to
  a tool changes its vignette too. When a tool changes, check its vignette still plays.
- **Nothing touches saves or settings.** There is no player, fleet or streamer in the menu scene. `VignetteKit` makes ships with a record of
  their own and no fleet, and bodies with no streamer or save behind them. It destroys all of them when the vignette ends.
- **Floating origin:** each vignette has its own stage on a ring 350 m round Unity's origin, and its action stays within about 150 m of the
  stage. Everything is within 1 km, and automatic origin shifts are held off while the vignettes run, so the origin never moves.
- **No pop-in:** the next vignette is made while the current one plays, a few hundred metres away, where a wide shot could see it.
  `VignetteKit.HideUntilLaunch` hides it every frame until `Reveal`.
  - It hides renderers with `forceRenderingOff`, never `enabled = false`, because Voxelica and the collider baker turn hull pieces on and
    off themselves. Turning one back on once drew two detail levels at once (a cap sticking out of the moon).
  - It also switches the vignette's lights off.
  - Nothing is moved, so physics is unaffected.
  - The screen stays black only while a heavy body is still generating, for at most `readyTimeout` (12 s).
- **The fast moon:** at the game's spacing, a Mass 150,000 moon has 0.55 m voxels in a volume 128 across: about 2 million voxels, slow to
  appear. The vignette's moon uses 1.3 m voxels (one chunk, about 33,000 voxels, roughly 60 times less work) with the same 15 m radius and one
  noise layer fewer. The camera is 20 m or more away, so it looks the same.
- **Bodies must be whole before a scene starts** (2026-12-22): in the threaded web build the ping scene and the grinder's rock showed as loose
  pieces. The 12 s wait had run out, and `Reveal` un-hid bodies still being meshed. Now a body still behind its `BodyStandIn` stays hidden
  until it is whole; `VignetteKit` adds the `HullBudgetController` the menu lacked (every body kept the prefab's 20-frame budget, a cut half
  too); and while the screen is dark the bodies may use 25 ms a frame (`darkVoxelMs`). See PERFORMANCE.md, `StardustBudget`.
- **The grinder scene:** the grinder ship is not kinematic (a kinematic ship can't be anchored) and is marked anchored in its record. Rocks are welded with
  `MooringClamps.WeldBody`, so they count as held and grind at full rate. They are fed at under 0.5 m/s and are no wider than the 5 m mouth; `HeldLayers.Docking`
  keeps the rock off the hull, and `SceneYaw` lights the mouth.
- **Clean-up** sweeps 250 m round the stage, but never what is under another vignette's root. A vignette played over and over is made again only after the last one is cleared.
- **Sounds:**
  - Vignette ships play sounds through the game's normal 3D paths:
    - `ShipAudio` follows the thruster throttles the script sets;
    - `HyperdriveFx` follows the glow the script lights (`ShowShip.Glow`), since the drive itself isn't running.
  - The clamp clunks and the drone loop are made in code (`ProceduralSounds`), so they work in the menu and the web build without an asset.
  - New sounds still follow the Noise Library rule in AGENTS.md.

## Tools (editor)
- **Building:**
  - **Stardust/Build Main Menu Scene** builds `Assets/Scenes/MainMenu.unity`.
  - **Stardust/Menu/Assign Vignette References** fills in the Ship and StreamedAsteroid prefabs.
- **Playing one:**
  - **Stardust/Menu/Play Vignette/...** plays one vignette over and over, or all of them.
  - `MenuVignettes.onlyThis` does the same from the inspector.
  - `MenuVignettes.Force("Scan")` does it from a script eval.
- **Framing:**
  - Each vignette's default shot is in its `Shots`.
  - To tune a framing without code: **Stardust/Menu/Copy Default Shots Into Overrides**, then edit `shotOverrides` on MenuVignettes.
  - `actionRightBias` (0.4) keeps the action right of centre, since the menu is on the left.

## Adding a vignette
1. Write a `Vignette` subclass in `Game/Menu/Vignettes/`: Caption, Shots, OnPrepare (made with `Kit`), and Tick. Use `NeedsCounted` if it
   needs bodies' Mass first (a clamp or a cut does). Keep everything within about 150 m of its stage.
2. Add it to `MenuVignettes.MakeAll` (the play order) and a **Stardust/Menu/Play Vignette** item.
3. Use the real tool's code rather than faking its effect. If it needs a sound, check the sound plays in the menu scene, where no player or
   fleet exists.
4. Check it in Play: no pop-in from the next vignette, the framing at 16:9 with the menu on the left, and a 15 s loop with no leftovers.
