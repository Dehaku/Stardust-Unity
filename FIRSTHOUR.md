# The First Hour

The goal list a new game runs through, the three new-game starts it builds on, and what is left to do. It leads into the endgame
(ENDGAME.md). Read this before changing a goal, a start, the story card, or anything a goal watches (undocking, tethers, clamps, grinding,
selling, Fetch, anchoring, jobs, blueprints).

## Decided (by the user, 2026-12-21)
- **Three starts** on the New Game page:
  - **"Start from (Almost) Nothing":** the bare minimum ship to get started.
  - **"Standard":** the three docked ships, built around a stationary-ish grinder you bring asteroids to. The grinder ship gets a Transport
    bay by default.
  - **"Fleet":** the three docked ships, plus a couple of Drills set to harvest and send their ore to you, plus a big ship with a tier 3
    Warp Drive.
- **The First Hour is designed around the Standard start.**
- **It encourages the endgame** (the Celestial Engine) as the ultimate goal.
- **The grinder decisions behind Standard:**
  - the grinder bites;
  - its drum spins up;
  - it grinds at full rate only when the rock is held still, with a warning otherwise;
  - Fetch asteroids for the grinder;
  - anchoring;
  - cargo has weight.
  - These are in AGENTS.md under "The grinder is fed, not flown". The user likes the emphasis on feeding it with clamps and keeping it still.

## The three ships' roles (by the user, 2026-12-22)
- **Clamp 1 moves bodies.** It goes out, takes small bodies and brings them to the grinder.
- **Tug 1 moves ships, not bodies.** It is the big engine of the docked group: many thrusters to move the heavy grinder and its processed mass,
  and the Hyperdrive. No goal or hint sends it to tow or fetch a rock.
- **Grinder 1** stays put and is fed.

## Decided (by the user, 2026-12-23)
- **The last goal starts the Celestial Engine:** build the Survey camp, instead of saving 10,000 credits, so the First Hour leads straight into the
  full play loop.
- **"Make a part in a Factory"** comes after the blueprint goal, **a rock of about 200 Mass** always lies about 300 m from the start, and the quest
  station, home planet and engine site are marked while a goal is about them.
- **The starting ships don't get a Tractor beam:** it is close to an endgame part. Fetch works with the Towing tether. (Stations still sell the beam.)

## Decided (by the user, 2026-12-24)
- **Hold the player's hand.** The objective glows until the pointer has been over it, and again after about 30 minutes. With the pointer over it, it points
  at what to use. The right thing glows: a docking arm, a panel's button, a tab, a card.
- **Goals complete by what happened, not by who is flown:** goal 1 is the ships coming apart, and any rock and either Clamp ship will do.
- **No docking to feed the grinder.** Grinder 1's own marker blinks while a rock is brought to it.
- **A second Clamp ship** on the grinder's other side, to play with while the first one fetches.
- **Blueprints come after crafting.** First the machines are bought and built, then the council gives both blueprints and the raw elements for a Sensor Array
  and a Drill, to be crafted and built. The checks are only "was it built", not where.
- **No job chains and no craft orders at quest stations** until the player has made parts (QUESTSTATIONS.md).
- **The controls, once** (2026-12-25): right after the undocking, a short checklist of the flight keys, the camera button and the steering button. Only here; keep it light.
- **One marker for ships docked together** (2026-12-25), so nothing covers the blinking one (FLEET.md).
- **A full grinder is said** (2026-12-25): during the grinding goals the hint, the glow and a notice send the player to sell its ore.
- **Three goals for glass** (2026-12-25), after the blueprint: build an Electrolysis, scan for Silicon, get Oxygen from Water ice (a scan, or a comet). The blueprint to buy is the
  Electrolysis: first in the station's list and picked.
- **The Parts tab ignores Trade stations during the craft goal only** (`FirstHourRunner.HidesShop`): a shop there hides the ordering it teaches.
- **Name a menu and its tab in full:** "switch to the 'Make' tab in the Operations menu", never "Make tab" (it reads as "make a tab"). Operations is opened with Tab (`{Arrange}`), not J.
- **The line to a control shows by itself** for about 1.5 s when another control starts to glow, then fades.
- **The map guides too:** for the home planet goal it opens on the planet, a banner has the goal and hint, and Align glows. The Celestial Engine's marker is kept off (HUD and map) until that
  goal is done, then it comes on and can be switched as any other (`HidesEngine`).
- **Hard hits break no parts during the First Hour** (`ProtectsShips`); a notice says what would have happened. Not while the player has it hidden.
- **No First Hour for the (Almost) Nothing start** (2026-12-25): it is a challenge. No goals, story card, council's gift, marked first rock or protection from hard hits, and quest stations
  hold nothing back. It gets no free Sensor Array either. A save of it from before loses its goals when loaded (`StartKinds.HasFirstHour`).
- **Take the controls of Clamp 1 before learning them** (2026-12-25): goal 2, between undocking and the controls checklist. The one goal that asks who is flown.
- **Waypoints wait until they matter** (2026-12-25, `FirstHour.Shows`, `FirstHourRunner.Hides`): stations and comets until a goal needs them, the Mining station and derelicts until the first job is
  taken, moons until the home planet's marker comes on.
- **"A rock held still, grinds faster."** is the user's own wording, comma and all: leave it.
- **While the last goal is on, the Make tab is set to All** (`ShowsAllRecipes`): with "Can make now" the recipe to order may not be listed. Its hint names the Tug's Hyperdrive.
- **The council's message at the end** (`EndTitle`, `EndBody` in FirstHourRunner): shown once, when the last goal is done.
- **The last goal always guides to ordering the Steel and Glass,** even when they are in the hold.

## Decided by Claude (2026-12-22), open to change
These were my calls, made while the user was away. Change any of them freely.
- **All three starts were built, not only Standard.** (Only Standard and Fleet have the First Hour since 2026-12-25.)
- **Ships:** in Standard and Fleet the player starts flying Tug 1, docked to the group. Every start gets 100 credits.
- **The Nomad and Tender** are no longer given to new games. Older saves keep their ships and have no First Hour.
- **A goal list, not a forced tutorial:**
  - each goal pays a few credits;
  - it can be hidden or a goal skipped in Settings > General (Interface);
  - hidden goals still count.
- **Fleet reuses the Standard goals.**
- **The tracker** uses the job tracker's spot at the top of the HUD.
- **The marker:** an amber marker picks a nearby small loose rock for the grabbing goals.
- **Clamp 1 has a Towing tether** at its nose, because the Fetch order tows with one, chemical thrusters all round with 400
  Propellant, and a second battery. On photon thrusters alone Fetch could only take rocks up to 40 Mass (`FetchRules.TowLimit`; now over
  800), and they drained its battery on the first trip.

## The starts
| Start | Ships | Made by |
|---|---|---|
| Standard (default) | Grinder 1 (with a Transport bay), Clamp 1 on its right, Clamp 2 (its mirror) on its left and Tug 1 behind, docked together; you start flying Tug 1 | `FleetManager.MakeStartPilotedShip`, `AddStartFleet` |
| (Almost) Nothing | One small drill ship, "Drill 1" (16 parts: Drill 1 without its Transport bay) | `StarterFleet.SmallDrillVessel` |
| Fleet | Standard's four, plus Drill 1 and Drill 2 harvesting with their ore unloaded into Grinder 1, plus **Pathfinder** (the Tender with a T3 Warp Drive, a T2 battery, a T2 solar panel and a radiator) | `StarterFleet.PathfinderVessel` |

- Grinder 1 has its Transport bay in every new game.
- A game started any other way (Play pressed in the editor, a ship reset) keeps the old six ships and has no First Hour.

## The goals
Standard and Fleet (21 goals, 5,150 credits in all):

| # | Chapter | Goal | Reward |
|---|---|---|---|
| 1 | Bring it home | Undock Clamp 1 from Grinder 1 (either Clamp ship, from any ship) | 50 |
| 2 | | Take the controls of Clamp 1 (either Clamp ship) | 50 |
| 3 | | Try the controls (the ten keys and buttons, ticked off in the hint) | 50 |
| 4 | | Grab a small rock with Clamp 1 (any rock) | 100 |
| 5 | | Bring the rock to Grinder 1 (within 45 m; no docking) | 150 |
| 6 | | Feed the rock into Grinder 1 (200 Mass ground) | 200 |
| 7 | | Sell the ore from Grinder 1 (from it, or a ship docked to it: HOLD tab, pick an ore, Send) | 200 |
| 8 | Let the machines work | Order a Clamp ship to Fetch rocks | 150 |
| 9 | | Anchor Grinder 1 (no need to undock the Tug while Grinder 1 is the one flown) | 100 |
| 10 | | Grind 2,000 Mass | 400 |
| 11 | | Take a job at a quest station | 200 |
| 12 | Make your own | Buy a Factory, a Fabricator and an Assembler | 200 |
| 13 | | Build the three machines | 200 |
| 14 | | Craft a Sensor Array and a Drill (the council's gift) | 400 |
| 15 | | Build the Sensor Array and the Drill | 200 |
| 16 | What glass is made of | Buy the Electrolysis blueprint | 300 |
| 17 | | Build an Electrolysis (made, or bought at a Trade station) | 200 |
| 18 | | Scan for Silicon | 200 |
| 19 | | Get Oxygen from Water ice (35 Mass, enough for the camp's Glass) | 300 |
| 20 | Our star is dying | Visit the home planet (within 2 km of its surface) | 500 |
| 21 | | Build the Survey camp (300 Steel and 100 Glass, handed over at the engine site) | 1000 |

(Almost) Nothing has none.

## How it works
- **Rules** (Stardust.Core, no UnityEngine): `Core/Quests/FirstHour.cs`, tested in `Tests/EditMode/FirstHourTests.cs` and
  `StartKindTests.cs`.
  - `FirstHourPlan.For(start)` gives the goals.
  - `FirstHour.Advance(facts, completed)` moves on and adds the rewards paid. Several "state" goals (undocked, latched) can complete in one
    call. Amounts such as Mass ground count only from when their goal began.
  - `FirstHourData.version` is 6: `StepOf` puts an older save at the same goal (without taking the controls of Clamp 1 when it was past the undocking, without the controls goal when it was past the undocking, and without the three glass goals when it was past the blueprint), or at the machines goal when it was at the blueprint or Factory goal. Raise the version when a goal is put in or taken out.
  - `FirstHourGuide` (Core, tested in `FirstHourGuideTests.cs`): for a goal and how things stand (`GuideState`), the hint, the mark and the keys of the
    controls to light up, from the last thing to press back to the first. Change what the player is told here.
  - `CouncilGift` (Core): the gift's elements, worked out from the recipes plus a quarter.
  - `FirstHour.Passed(kind)`: a goal is behind the player (the quest stations ask it).
  - `FirstRock` (Core) finds the place and Mass of the first rock; `AsteroidStreamer.PlaceFirstRock` adds it to a new galaxy and `FirstHour.Rock` remembers its id.
  - The enum is `FirstHourGoal`, because the Game assembly already has a `GoalKind`.
- **Saving:** in player.json as `firstHour` (`FirstHourData`). JsonUtility always writes nested classes, so an `active` flag says whether
  there is a First Hour. `PlayerState.NewGame(start)` starts one.
- **The runner** (`Game/Quests/FirstHourRunner.cs`):
  - It checks four times a second after a 2 s grace, builds `FirstHourFacts` from the game, pays with `AddCredits`, and toasts "GOAL DONE · +N cr".
  - It saves on each goal, and progress at most every 10 s.
  - It shows the story card once (`IntroShown`).
  - **What it reads:**
    - docking: a ship with mooring clamps whose dock group has no grinder (`fleet.HasGrinder`);
    - grabbing: any ship's `Clamps.HeldBodies`, the flown ship's `Tether.Latched`, or a body in its `Beam` (any meets the grabbing goal);
    - a rock at the grinder: a ship holding one within 45 m of a ship with a grinder;
    - the controls: the ship's own key map every frame (`WatchControls`), so rebound keys count; the mouse buttons must be held 0.35 s;
    - Fetch: `OrderKind.FetchForGrinder`;
    - anchoring: `Anchor.Anchored`;
    - blueprints: `Blueprints.Top(Electrolysis)`; the scan: any `Ship.Sensor.LastScan`; Oxygen: the most any hold has had since the goal began;
    - grinding and selling: the totals `HarvestLog.TotalGround` and `CargoSale.TotalCredits`;
    - jobs: `JobLog.AcceptedCount`; parts made: `JobLog.MadeOf(kind)`; machines, sensors and drills: the parts of every ship's design, and the holds; the Survey camp: `StationBook.Engine`;
    - the home planet: the cell (0,0,0) body in the home planet's Mass range.
- **The guiding** (`FirstHourRunner.Guide.cs`): reads the `GuideState`, asks `FirstHourGuide`, and draws the answer:
  - **Controls:** a window names its own with `GuideTag.Set(control, key)` (keys in `FirstHourGuide`). The first key whose control is on screen, not greyed
    out and not scrolled away glows (`UiPulse.Keep`). A new window or button the guiding should reach only needs a tag.
  - **In the world:** `FirstHourMarker` marks a body (`MarkBody`), a place (`MarkPlace`) or something on a ship (`MarkOn`, a transform read every frame).
    `FleetMarkers.BlinkId` makes a ship's own marker blink.
  - **The line** from the objective while the pointer is over it: `FirstHourMarker.Pointer`, on its own canvas over the windows.
  - **On the map** the line starts at the banner (`MapScreen.Goal.cs`), and `GuideState.MapOpen` changes the hint. `OpsTab` says which Operations tab shows, so a hint only says the way there when it is needed (`InTab`).
  - **`Wanted`:** the parts a goal is about come first in the Parts tab and the build catalog.
- **The rest of the UI:**
  - `FirstHourTracker`: the two HUD lines; hints show `{Action}` as the player's bound key;
  - `StoryCard`: the opening card; the ship gets no keys behind it (`ShipControls.StoryBlock`);
  - the start cards on `MainMenu`'s New Game page; `Profiles.CreateProfile(name, creative, start)` hands the start to the new game.

## Testing it
- Use Dev Saves (AGENTS.md).
- Make a new game through `Profiles.CreateProfile(..., StartKind)` and select it.
- After leaving a game for the main menu, wait about 15 s first. Otherwise the old game's last saves land in the new profile, and it loads
  as an old save with no First Hour.
- Tested on 2026-12-22:
  - all three starts load with the right ships;
  - completed through the game itself and paid correctly: undock, latch, sell, Fetch, anchor and blueprint;
  - the grind goals counted correctly from fed numbers;
  - the end message shows, and the save keeps the progress.

- The 13-goal list was tested in Play on 2026-12-24 by script, through the game's own systems: all 13 Standard goals and the end message (goal 8's Mass was fed in as a number,
  goal 13's Steel and Glass handed over by script); docking Clamp 1 with rocks of 207 and 813 Mass in its clamps; Fetch (FLEET.md); the Fleet drills' ore
  reaching Grinder 1; Pathfinder warping 312 km.

## Known gaps
- **Games started before 2026-12-22's change have no Towing tether or chemical thrusters on Clamp 1,** so it can't carry out the Fetch order there (the Fetch goal still completes).
- **Not yet tested by playing:** the grabbing and bringing goals flown by hand.

## Proposed, not built
From the 2026-12-21 overview. Ask the user before building any of them.
- **More of a set opening:** a cluster of rocks within 1 km and a trade station in sight (the marked first rock is built).
- **Rock value:** aiming at a rock shows "≈ 1,400 cr · about 3 min to grind", so towing feels like carrying money home.
- **One-time hints:** for example, flying the grinder out to rocks shows "Grinder ships are heavy. Bring the rocks to it, or anchor it."
- **Rewards along the way:** a toast for each milestone (first 1,000 Mass ground, first upgrade, progress toward Moon class), each
  pointing to the next step.
- **A small test engine fired on an asteroid** as the first hour's big moment (ENDGAME.md).
