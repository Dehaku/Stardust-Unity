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

## Decided by Claude (2026-12-22), open to change
These were my calls, made while the user was away. Change any of them freely.
- **All three starts were built, not only Standard.**
- **Ships:** in Standard and Fleet the player starts flying Tug 1, docked to the group. Every start gets 100 credits.
- **The Nomad and Tender** are no longer given to new games. Older saves keep their ships and have no First Hour.
- **A goal list, not a forced tutorial:**
  - each goal pays a few credits;
  - it can be hidden or a goal skipped in Settings > General (Interface);
  - hidden goals still count.
- **Fleet reuses the Standard goals.** Nothing has its own shorter list.
- **The tracker** uses the job tracker's spot at the top of the HUD.
- **The marker:** an amber marker picks a nearby small loose rock for the grabbing goals.
- **Clamp 1 has a tractor beam** at its nose, because the Fetch order tows with one, chemical thrusters all round with 400
  Propellant, and a second battery. On photon thrusters alone Fetch could only take rocks up to 40 Mass (`FetchRules.TowLimit`; now over
  800), and they drained its battery on the first trip.

## The starts
| Start | Ships | Made by |
|---|---|---|
| Standard (default) | Grinder 1 (with a Transport bay), Clamp 1 and Tug 1, docked together; you start flying Tug 1 | `FleetManager.MakeStartPilotedShip`, `AddStartFleet` |
| (Almost) Nothing | One small drill ship, "Drill 1" (16 parts: Drill 1 without its Transport bay) | `StarterFleet.SmallDrillVessel` |
| Fleet | Standard's three, plus Drill 1 and Drill 2 harvesting with their ore unloaded into Grinder 1, plus **Pathfinder** (the Tender with a T3 Warp Drive, a T2 battery, a T2 solar panel and a radiator) | `StarterFleet.PathfinderVessel` |

- Grinder 1 has its Transport bay in every new game.
- A game started any other way (Play pressed in the editor, a ship reset) keeps the old six ships and has no First Hour.

## The goals
Standard and Fleet (12 goals, 3,350 credits in all):

| # | Chapter | Goal | Reward |
|---|---|---|---|
| 1 | Bring it home | Undock Clamp 1 from Grinder 1 (Fleet menu, Pilot, then the Dock key) | 50 |
| 2 | | Grab a small rock with Clamp 1 | 100 |
| 3 | | Bring the rock back to Grinder 1 (dock Clamp 1 on its right flank) | 150 |
| 4 | | Grind 200 Mass | 200 |
| 5 | | Sell your ore | 200 |
| 6 | Let the machines work | Order Clamp 1 to Fetch rocks | 150 |
| 7 | | Anchor Grinder 1 | 100 |
| 8 | | Grind 2,000 Mass | 400 |
| 9 | | Take a job at a quest station | 200 |
| 10 | | Buy a blueprint at a quest station | 300 |
| 11 | Our star is dying | Visit the home planet (within 2 km of its surface) | 500 |
| 12 | | Save 10,000 credits for the survey | 1000 |

(Almost) Nothing has 7 goals:
- Drill 100 Mass (50);
- Sell your ore at the trade station (150);
- Drill 1,000 Mass (300);
- then the same last four: job, blueprint, home planet and 10,000 credits.

## How it works
- **Rules** (Stardust.Core, no UnityEngine): `Core/Quests/FirstHour.cs`, tested in `Tests/EditMode/FirstHourTests.cs` and
  `StartKindTests.cs`.
  - `FirstHourPlan.For(start)` gives the goals.
  - `FirstHour.Advance(facts, completed)` moves on and adds the rewards paid. Several "state" goals (undocked, latched) can complete in one
    call. Amounts such as Mass ground count only from when their goal began.
  - The enum is `FirstHourGoal`, because the Game assembly already has a `GoalKind`.
- **Saving:** in player.json as `firstHour` (`FirstHourData`). JsonUtility always writes nested classes, so an `active` flag says whether
  there is a First Hour. `PlayerState.NewGame(start)` starts one.
- **The runner** (`Game/Quests/FirstHourRunner.cs`):
  - It checks four times a second after a 2 s grace, builds `FirstHourFacts` from the game, pays with `AddCredits`, and toasts "GOAL DONE · +N cr".
  - It saves on each goal, and progress at most every 10 s.
  - It shows the story card once (`IntroShown`).
  - **What it reads:**
    - docking: `fleet.IsDocked` (goal 1 is "the flown ship is not docked");
    - grabbing: the flown ship's `Clamps.HeldBodies`, its `Tether.Latched`, or a body in its `Beam` (any meets goal 2);
    - clamps: `Clamps.HeldBodies` across the grinder's dock group;
    - Fetch: `OrderKind.FetchForGrinder`;
    - anchoring: `Anchor.Anchored`;
    - blueprints: the sum of `Blueprints.Top`;
    - grinding, harvesting and selling: the totals `HarvestLog.TotalGround`, `TotalHarvested` and `CargoSale.TotalCredits`;
    - jobs: `JobLog.AcceptedCount`;
    - the home planet: the cell (0,0,0) body in the home planet's Mass range.
- **The rest of the UI:**
  - `FirstHourTracker`: the two HUD lines; hints show `{Action}` as the player's bound key;
  - `FirstHourMarker`: the amber rock marker, during goals 2 and 3 (hidden once the flown ship's clamps hold a rock), for loose rocks of
    50-500 Mass within 2 km;
  - `StoryCard`: the opening card;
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

## Known gaps
- **Fetch with Clamp 1 away holds the rock with the tractor,** because the grinder's group then has no clamps. An earlier test (a Tug
  fetching, Clamp 1 docked) never got a rock into Clamp 1's clamps.
- **Games started before 2026-12-22's change have no tractor or chemical thrusters on Clamp 1,** so it can't carry out the Fetch order there (goal 6 still completes).
- **A wide rock in the clamps may bump the grinder** while Clamp 1 docks again (one of 105 Mass went in cleanly).
- **Fetch without clamps leaves most of a big rock:** Clamp 1 holds it still with the tractor, so the grinder takes what its zone reaches (62 of
  323 Mass), then the rock is given up after 25 s and left by the face.
- **Tested in Play on 2026-12-22 by script:** goals 1-3 (the rock was placed at the clamps and the ship near the dock, so not the flying itself), and a
  Fetch order making three trips.
- **Not yet tested by playing:**
  - the job goal and the home-planet visit;
  - the Fleet drills' ore reaching Grinder 1;
  - Pathfinder warping;
  - goals 1-3 flown by hand, and goal 6 paying out.
- **Flight keys still work behind the story card.**

## Proposed, not built
From the 2026-12-21 overview. Ask the user before building any of them.
- **A set opening:** a marked rock of about 200 Mass about 300 m away, a cluster within 1 km, a trade station in sight.
- **Rock value:** aiming at a rock shows "≈ 1,400 cr · about 3 min to grind", so towing feels like carrying money home.
- **One-time hints:** for example, flying the grinder out to rocks shows "Grinder ships are heavy. Bring the rocks to it, or anchor it."
- **Rewards along the way:** a toast for each milestone (first 1,000 Mass ground, first upgrade, progress toward Moon class), each
  pointing to the next step.
- **The home planet named and marked,** with the Celestial Engine site on it at 0%.
- **The bridge to the endgame:** a Survey stage on the home planet, and a small test engine fired on an asteroid as the first hour's big
  moment (ENDGAME.md).
