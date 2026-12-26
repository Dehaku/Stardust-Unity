# The fleet

Owned ships, their orders, docking, transport drones and the Ship catalog. Read this before changing an order, the Fleet menu (U), docking,
the Transport bay, or what a starting fleet holds. The rule that every ship runs every part is in AGENTS.md ("All ships simulate");
positions follow FLOATING-ORIGIN.md.

## What the user asked for and decided
- **2026-12-08:**
  - a Fleet menu where each vessel has a dropdown of orders: Follow [vessel] (with a min and max distance), Maintain Position (come back
    if it drifts more than 10 m), and Harvest Nearest Asteroids;
  - the fleet saves and loads.
- **2026-12-09:**
  - a **Pilot** button swaps control to a ship; the ship you leave gets Maintain Position if it had no order;
  - a **Marker** toggle per ship;
  - the user's saved driller became the default drill ship;
  - Harvest has a "transport when Mass is above" field (under 100 allowed);
  - a manual Transport launch for your own ship, with a searchable target dropdown and the electricity cost;
  - a welded body and the battery charge save with the ship.
- **Docking arms (2026-12-09):** like the clamp, but they link two vessels, with a slight turning force so the grids line up. The test was
  three ships combining and separating.
- **The starting fleet (2026-12-09):** a grinder ship, a small clamp ship that detaches, and a third ship of engines and a hyperdrive to move
  them.
- **2026-12-14:**
  - the Fleet menu became a roster table with an order panel, in the Operations window's Shift style, draggable and resizable;
  - you can drag ship rows to reorder them;
  - "create a new ship from your current ship": now **Build a new ship here** on a free docking arm's part panel;
  - the **Ship catalog**: save designs with their settings and orders, export and import them as text between games, and a debug button
    that spawns one whole (Creative mode only);
  - the Save a Ship dropdown starts on the flown ship.
- **Harvest fixes (2026-12-14):**
  - a harvester picks the rock nearest **itself**, not the player, and may go off and freeze far away;
  - only the rock it targets loads in detail;
  - auto-pull docking switches Assist off while it docks and back on after.
- **2026-12-21:**
  - the **Fetch asteroids for the Grinder** order (tugs feed the grinder, the grinder is fed, not flown; AGENTS.md);
  - the three starts (FIRSTHOUR.md): Standard's grinder ship has a Transport bay, and the Fleet start adds drills set to harvest and a big
    ship with a tier 3 Warp Drive.
- **2026-12-22:**
  - **the roles of the three starting ships:** **Clamp 1 moves bodies** (it goes out, takes small ones and brings them to the grinder).
    **Tug 1 moves ships, not bodies:** it is the big engine of the docked group (thrusters for the heavy grinder and its processed mass,
    and the Hyperdrive);
  - **Scuttle** sits to the right of Pilot (dull red, with a confirm) and blows up every block of the ship;
  - ships on Harvest that fly themselves take **no collision damage**;
  - "Send all" queues launches of one matter until it is gone, and turns into Cancel;
  - a launch under the bays' full load costs its share (3.3 Mass of a 100 load costs 3.3%), tuned to the bay's tier.
- **Warp (2026-12-19):** each ship gets its own bubble, but all docked ships count as one ship of their group.

## The model
- **The roster** (`Core/Fleet/FleetRoster`):
  - every owned ship has a stable id that is never reused;
  - the flown ship is a record like any other;
  - piloting swaps records, so a ship keeps its id and name;
  - `FleetRoster.Me` (0) means "whichever ship the player flies", for Follow and unload targets;
  - follow loops are refused when the order is given.
- **`FleetManager`:**
  - one ship prefab for every ship;
  - a ship more than 2 km from the focus, or 3 km from Unity's origin, freezes into data, and thaws within 1.5 km and 2.6 km (`FarRules`);
  - the flown ship's dock group never freezes;
  - followers within 1 km come along on a hyperdrive jump.
- **Saving:** `ships.json` in the profile, through a temp file, on changes, every 20 s and on quit. A broken file is kept as
  `ships.json.broken` and a new game starts. Drones in flight and the dock links save in it too (`ShipSaveV3`; older comments still say fleet.json).
- **Piloting** moves the controls, camera and HUD to the other ship's object and copies nothing (`PilotRules`).

## Orders (`Core/Fleet/FleetOrder.cs`, saved by name)
- **Follow:** keep between a min and a max distance of another ship (`FollowRules`, `FollowFlight`). The approach speed counts on the thrust that can brake (`TravelBrake`, 2026-12-25:
  the Tug rammed the player), and a ship with weak reverse turns round to brake. It keeps clear of the whole docked group and moves aside when the target comes at it.
- **Maintain Position:** hold where the order was given and come back when more than 10 m away (`HoldRules.ReturnDistance`, in FollowRules.cs).
- **Harvest Nearest Asteroids:**
  - `HarvestBrain` in Core decides, `HarvestRunner` flies it;
  - it takes the nearest valid rock within 2 km of the vessel (asteroids, pieces and chips; never moons or planets, or anything the player
    holds or tows);
  - it drills until the hold is full, then unloads: it moves the cargo across within range, launches a Transport drone, or flies there;
  - a rock it gives up on is banned for 120 s; the list clears when the order changes;
  - while live, the vessel is an extra focus of the asteroid streamer.
- **Dock with** (remade 2026-12-25): `DockPlanner` picks the pair of arms and the roll whose hulls don't overlap, `DockFlight` goes round the target (`RouteRound`), lines up and goes in.
  Only the ordered ship is pulled. It needs thrust all six ways. The flown ship docks by order too, with Autopilot on.
- **Changing the autopilot:** `FlightSim` (EditMode tests) flies the real designs: try it there first. A docked ship's own body is kinematic and says it stands still: take its speed
  from `BodyHolds.Mover(...).GetPointVelocity`.
- **Fetch asteroids for a grinder:**
  - `FetchBrain` and `FetchRunner` run it;
  - the grinder can be the ship the player flies (`FetchChoices`; 2026-12-25);
  - any ship with a Towing tether can run it ("tug" below and in the code means that ship, not Tug 1); in the starting fleet it is a Clamp ship's job;
  - the tug finds a loose asteroid within 2 km of the grinder that it can tow, latches the tether, reels it to the nose, and tows it to a
    staging point 45 m out, then slowly up to a post a metre off the face;
  - reeled right in, a rock is carried in front of the beam (`TowingTether.CarryAhead`, 2026-12-25; its forces, and why they are capped to what the ship can take, are in `TetherRules`) and brought round the ship when a turn swings it aside. The grinder's own feed
    (`SteerHeld`) is only for a ship with a grinder: on a Clamp it pushed such a rock slowly away, and the trip stalled at "Reeling in";
  - **it feeds the rock in until it is used up** (`FetchFeed` in Core, 2026-12-24): rays from the grinder's side measure how far the rock sticks out
    ahead of the nose, over a grid that shrinks with it. The mouth is kept over what sticks out most, so a rock wider than the mouth is milled
    down evenly; rock stays 0.5 m and the nose 0.7 m off the face; under 0.42 m/s in all, so the grinder works at full rate. `FetchFeedTests` runs it
    on a simulated rock. In Play: 792 of 797 Mass, 525 of 525, 44 of 44;
  - no clamps are used (they held a rock at one fixed spot, so most of a big one was never reached). If a clamp does take the rock, the tug lets go;
  - while the grinder is off, unpowered or full, the tug holds the rock 2.5 m off and says why; it doesn't set out for another;
  - a rock the grinder takes nothing of for 20 s is set again once, then given up and left alone for 120 s;
  - harvesting ships and tugs keep off each other's rocks (`FetchRunner.Claims`, `HeldByAnother`);
  - several tugs on one grinder (2026-12-24): `FetchRules.GoesFirst` is the queue and `Yields` settles two after one rock; exactly one of any two waits, and tests pin
    it. A tug waits on the side of the grinder it was on when the order began;
  - **the player goes first** (the user, 2026-12-25): while the flown ship is in front of the grinder (`FetchRules.InLane`: 60 m out, 20 m to each side; what that ship holds counts as the ship), and 3 s after,
    tugs don't set out, one with a rock moves out to the side with it (`FetchMove.MakeWay`) and waits there, and rocks in that space are left alone. One already
    feeding finishes, unless the player brings a rock too and that is nearer the grinder, and one on its last leg that is nearer the grinder than the player goes on. Ships docked with the grinder don't count;
  - goals beside a moving ship carry its velocity (`AutopilotGoal.Velocity`).
- **Waiting for charge** (the user, 2026-12-24): any order that waits for charge turns the ship to `ShipPower.SunFacing`, the best facing for all its panels together
  (`SolarFacing` in Core), and asks `RechargeWatch` whether charge is coming at all and why not. Fetch then docks to a free arm of the grinder's group if that has
  5 kW to spare, and undocks at 90%; `FetchRunner.FixedUpdate` watches it, since a docked ship's order isn't run.
- **Groups** (`FleetGroups`, the menu's Groups tab):
  - groups you make: Hold, Follow (the lead follows, the rest follow the lead), Harvest or Dock with;
  - docked groups: the order goes to the lead, which flies the rest; Sharing switches power and storage flow; Undock all.

## Docking (`Game/Fleet/DockGroups.cs`, rules in `Core/Ship/DockRules.cs`)
- **The keys:** Y (the Ship map's Dock action) engages the flown ship's arms, and Y again undocks. A Dock order engages a vessel's arms.
- **Locking:**
  - an arm reaches 3 m, plus 1 m per tier;
  - the lighter group is pulled gently into the nearest of the four rolls;
  - it locks within 0.15 m, 5° and 0.4 m/s, then snaps exactly.
- **What a link is:** each ship keeps its own design, record, bays and batteries. Links are data (`DockGraph`, in ships.json); a group is
  held rigidly under its root.
- **A rock in the clamps doesn't bump the other ship** (2026-12-24): while engaged arms face each other within 15 m, a ship holding nothing shares the
  holding ship's Held layer (`HeldLayers.Docking`), as it will once docked.
- **Arm power:** each arm draws 10 kW per tier block while engaged or linked.
- **Building off an arm:** "Build a new ship here" on a free arm starts a new ship of one docking arm, docked face to face.
- **Welds:** bodies welded in cargo bays save on the ship (`WeldRecord`) and are welded back after a load (`WeldRestorer`).
- **Docked ships fill their reserves from each other** (2026-12-22, `Core/Network/ReserveRefill.cs`, stepped by `ShipNetworkHub`): a ship below
  its reserve of a matter pulls it, at 25 Mass a second, from ships holding more than theirs, so a ship leaves its dock refuelled.
  - Only within a crossfeed network: a link with either arm's crossfeed off lets nothing through.
  - Nobody drops below their reserve. A ship with full bays swaps something it holds above its own reserve.
  - It waits while a manual transfer runs. Ships that are only data (frozen) don't take part.
- **Docked ships craft as one** (the user, 2026-12-24; `CraftingPlan`): any ship on a crossfeed network can order, and every machine on the network works on it.
  - Nothing is stored on the network. A new order goes to the ship with the machine for it, so it carries on when the ship it was ordered from undocks.
  - A stock rule counts only on a ship with the machine for it: every ship starts with a Propellant rule on, and docking a Tug must not turn on what the player turned off.
  - One ship (most machines, then lowest id) steps them all with one shared `CraftingWork`, so two ships never make the same thing twice.
  - Read orders, rules and machines through `ShipCrafting.Settings`, `Machines` and `HasMachine`, never `VesselRecord.Crafting` or `Bay`, which are one ship's.

- **A held rock's Mass is counted live** (2026-12-24): `ShipAssembly.RefreshCargo` recounts four times a second, so a ship gets lighter as its rock is ground up.

## Transport bays and drones
- **What a launch is** (`TransportRules`): a launch is a drone (data with a GalacticPosition) flying at 40 m/s that delivers into a ship's
  hold or sells at a Trade station. What doesn't fit goes back; with no sender left the cargo is lost.
- **Cost:**
  - 100 kJ up to 300 m, then doubling every 300 m;
  - past about 2.3 km a one-battery ship flies instead;
  - a part load pays its share of a full launch, at least 1%.
- **Load and cooldown:**
  - one tier 1 bay carries 100 Mass (2,835 at tier 2);
  - every ready bay of one ship launches together (`TransportBays`);
  - 5 s cooldown each.
- **Manual launches:**
  - from the Fleet menu's Transport tab, the hold drawer's Send strip, or the Operations window's Cargo tab;
  - the targets list the Celestial Engine first (2026-12-23, `UnloadKind.Engine`, `EngineDropOff`: into the vault, the rest handed over for pay), then the
    nearest Trade station, which stays the default pick (`TransportTargets.AddPlaces`);
- **One queue for sends by hand** (2026-12-25, `SendQueues`; rules in Core `SendQueue`, `SendPlanner`): the hold drawer, the Cargo tab and the Transport tab all send through it.
  - one queue per ship, and one for ships that share a hold; not saved; cleared when a game ends;
  - a launch takes every queued matter for its target that fits, in queue order, and pays by its total Mass (`TransportDrone.Cargo` holds an amount per matter);
  - an entry whose target is full, out of credits or too far is passed over and waits; too little charge holds the whole queue; an entry goes when its matter or its target is gone;
  - a part panel's Launch, the Ships tab's strip and Harvest launch directly.
- **Docked ships send with each other's bays** (2026-12-25, `TransportBays.SourceFor`): the hold drawer and the Cargo tab launch from any ship on the flown ship's crossfeed
  network, its own bays first (`TransportSource.Pick`). Matter and charge come from that network; with no bay, `TransportSource.WhyNone` says why, and names a ship of the fleet that has one. Harvest launches use only their own ship's bays.
- **Building beside docked ships** (`DockedRoom`, 2026-12-25): a new part may not overlap any ship of the group or stand on a docking arm's face. It reads the poses from the
  `DronePool`, so only a group that is all live can be built on. Parts come from that ship's own network, or the flown ship's hold when crossfeed is off (`BuildSupply`). MENUS.md, "Build mode".
- **The grinder's anchor works docked** (2026-12-25, `GrinderAnchor`): set from any ship of the group, and it holds the whole group (`GrinderAnchor.Holds`).
- **Docked ships' poses are held** (`DockGroups.HoldPoses`, 2026-12-25): a player saw their grinder squished after a hyperdrive trip. The cause was never found (Feel only scales the UI), so
  each step puts a held ship back on its pose with a unit rotation and a scale of one. If it is seen again, compare `localToWorldMatrix` of the ship and its parts first.
- **The Harvest threshold** (`TransportPlanner`) is 1 up to the load, 100 by default.

## The Fleet menu (U) and the Ship catalog
- **Tabs:**
  - **Ships:** a roster table with marker, name, order, status, distance and cargo; docked ships sit under their host. The order panel has
    rename, order and its settings, then Pilot / Scuttle / Marker / Undock;
  - **Transport:** drones in flight, each ship's bays, recent deliveries, and launch by hand;
  - **Groups;**
  - **Catalog.**
- **Widgets:** `FleetUi` and `SearchDropdown` (a nested canvas, so a scrolling mask never clips it); newer windows use `Ui` (MENUS.md).
- **The catalog** (`Core/Fleet/ShipCatalog`, `ShipCatalogStore`): `ship_catalog.json` in the saves root. It is the player's, not one game's,
  so a new game keeps it. It holds the design, part settings, crafting setup and order. Export and import go through text.
- **Markers:** `FleetMarkers` draws a diamond, name and distance per ship, with edge arrows, from galactic doubles. Ships docked together show one between them
  (the user, 2026-12-25): the ship the First Hour points at, else the grinder, else the lowest id; none for the group the player flies.
- **Scuttle:** `ShipScuttler` destroys every part through the damage path, over about a second; pieces that break off blow up too.

## Starting ships (`Core/Fleet/StarterFleet.cs`)
- **Standard:** Grinder 1 (a 5x5x5 grinder, a Transport bay and three arms) with Clamp 1 on its right flank (two mooring clamps and a
  tractor; it moves bodies), Clamp 2, its mirror, on the left (2026-12-24: one to fly while the other fetches), and Tug 1 on its rear arm (nine forward chemical thrusters, a Hyperdrive and a spare tractor; it moves the
  group), all docked.
- **(Almost) Nothing:** a small drill ship with no Transport bay.
- **Fleet:** Standard plus drill ships on Harvest and Pathfinder (a tier 3 Warp Drive, 625 km a warp).
- **Drill 1:** the user's own design from 2026-12-09.
- **More:** FIRSTHOUR.md has each start's goals.
