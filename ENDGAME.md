# The endgame: the Celestial Engine

Where the game is heading, what the user has decided, and what is only proposed so far. The First Hour (FIRSTHOUR.md) leads here.
Read this before building anything for the endgame, the home planet or the megaprojects.

## Decided (by the user)
- **The endgame is the Celestial Engine** (2026-12-21): "Our star is dying, it's time to find a new home for our world." The player builds an
  engine on the **home planet** and flies the planet to a new star. The First Hour encourages it from the start as the ultimate goal.
- **There is a home planet** near the start, and the lore is told at the start of a new game. Both are built (below).
- **The sun is hard to approach** (2026-12-18): the "hard to approach" point is about 10 km out, and touching the surface without
  megaprojects or other special parts should be nearly impossible. The sun is built so its mechanics carry over to gas giants and scooping.

### The engine site's early stages pay off on their own (2026-12-22)
Finishing the engine isn't needed to gain from them. What is built says so.
- **Planet vault:** the foundations double as a large store for the player's matter. Matter can be taken out again as well as put in.
- **Ground grinder:** a planet-sized grinder on the site. Bring it a whole body and it grinds it. What it makes goes **into the vault first, never
  straight to the project**, so the player keeps what they want and hands over the rest.
  Built 2026-12-22 (`EngineSite.Grinder.cs`, `EngineProject.Grind`): a loose body in its mouth is swallowed by itself, a held one on T, and a body the
  vault has no room for is refused whole.
- **Paid deliveries:** matter handed to the project pays credits at **0.5x** its price, under a Trade station's 0.8x, so trading with stations stays worth it.
- **Council contracts:** the council's jobs at the site. They include a wanted list: now and then it asks for one material and pays more for it (0.7x
  was the figure proposed), still under the stations.
- **Tractor array, "the devourer":** the site reels bodies in to the ground grinder by itself. Once the planet flies it eats its way along: a huge
  devourer golem.
  - **Do it with data, not live bodies:** move the body's galactic position (`BodyRecord`), draw its stand-in, and at the grinder put its
    recipe of matter (`GeneratedAsteroid.Mass`, `Makeup`) in the vault and `Consume` it. No voxels are needed.
  - **To solve:** a body near a ship (200 m) loads as a real one, so the array must let go of it or keep it a stand-in; and a body already mined
    keeps its voxels in a file while its record has only the Mass it started with, so what is left in it must be saved or counted.
  - **Built 2026-12-22** (`EngineProject.Array.cs`, `EngineRunner.Array.cs`): four beams, 12 km, 80 m/s, round the planet and never through it. A body is
    used up in the world the moment it is picked and is only data after that, so ships pass through it. Left alone: bodies loaded or within 400 m of a ship,
    named by a job, or changed in any way (mined, moved), which settles both points above. Big ones first: about 22 million Mass is in reach of the site.
- **Vault factories:** Factories and crafting machines at the site work straight from the vault.
  Built 2026-12-22 (`EngineProject.Factories.cs`): three factories, one order each, 400 Mass a second; what goes into a product is made on the way. Parts need
  their blueprints. They run wherever the player is, while the game runs.
- **Home shipyard:** pick a design from the Ship catalog and the site builds it from vault matter.
  Built 2026-12-22 (`EngineProject.Yard`): finished parts in the vault are used first, the rest need blueprints. The ship appears beside the player's.
- **Engine unlocks:** the **Moovium thruster** (a new part) and the **Moovium omni-thruster** come from the Celestial Engine. The stations must then stop
  selling the omni one. The Propellant omni-thruster stays, and a **Photon omni-thruster** joins it. Built 2026-12-22 (`PartDef.EngineUnlock`,
  `OmniShare`): a station that used to roll the Moovium omni sells the Photon omni in its place.
- **Planet laser:** fired from the home world, at **any range**.
  - **Called with the Laser cutter** (2026-12-22): once the engine site has the Planet laser, the ship's Laser cutter is also a **beacon**. Aim it as
    now, then choose whether it cuts by itself or calls the planet's laser down on the same line. The same tool gets stronger, and the beam from home
    is the spectacle. The ship is there, so the body is loaded and splits the normal way.
  - **Dicing mode:** the planet laser cuts a 3x3 grid through the body: four planes, up to nine long pieces.
    - **To solve:** each cut freezes the game for a moment (PERFORMANCE.md, laser splits), so make the four one after another; and nine pieces
      are nine live bodies, against a cap of 25 on the web.
  - The user first asked for it as a right-click action on the map; the beacon replaces the need to cut a body that isn't loaded.
  - **Built 2026-12-23** (`PlanetLaser.cs`, `LaserCutter.Beacon.cs`, rules in `PlanetLaserRules.cs`): the tool's key goes beam, planet laser, dicing, put
    away. The beacon marks up to 1.5 km and costs the ship nothing. Recharge 8 s after a cut, 30 s after dicing. It never fires on the home planet, and
    planets can be cut but not diced. Each cut is an ordinary laser cut, one at a time, on planes kept in the body's own space. The map's right-click
    menu has "Planet laser: cut in two" for a moon or planet that is loaded. Not measured in a web build yet.
- **Observatory:** at **any range**, a right-click action on the map scans a moon, planet or any other body and shows what matter it holds. The map doesn't show
  that now. The generator knows it without loading the body (`GeneratedAsteroid.Makeup`, a gas giant's mix).
  - **Field search** (the user's idea, 2026-12-22): pick a matter and the map shows the asteroid fields rich in it, nearest first, each with its top
    matters. Fields aren't on the map at all yet. It is cheap: `GalaxyLayout.FieldOfCell` gave the 29,810 fields of a 490 km cube in 0.25 s
    (editor), so spread it over frames like the body sweep. A field's bulk and signature are fixed; the rest is picked rock by rock.
  - **A second ore for every field** (approved and built 2026-12-22, `AsteroidFamily.Second`): a field has three matters of its own, about 55% main rock,
    27% main ore and 10% second ore, then 2-3 random traces picked rock by rock. Measured over 1,021 fields: 49% / 32% / 9% on average.
    Rocks kept their places; what untouched ones hold changed in existing saves.
- **Planet-sized Refinery and Electrolysis:** they work through the vault's Regolith, Basalt, Water ice and Ammonia (the user turned the proposed
  "matter converter" into this).
  Built 2026-12-22: a switch for each of the four, off at first, 500 Mass a second each.
- **Planetcrete:** the site presses Basalt and Regolith into blocks for the foundations, so the early stages are built mostly from common rock.
- **The trace elements need nothing new** (checked 2026-12-22): Phosphorus, Potassium, Tungsten and Neodymium are already in asteroids, moons and planets
  (6.5%, 7%, 3.4% and 1.2% of asteroids hold them), so Moovium and Gravitite can be made from mined matter.
- **Answers for the first build (2026-12-22):**
  - **The site pays 0.5x for everything**, even what no section needs. Council contracts pay more for certain things.
  - **What the stages take:** Survey: Steel and Glass. Foundations: mostly Planetcrete, some Steel. Works: Steel, Circuit Boards, Actuators. Thrust frame:
    Titanium Alloy, Steel, some Moovium. Power core: Superconductor Coils, Gold, Gravitite.
  - **Vault:** 100,000 Mass at first, growing with each project (2026-12-23); loaded and unloaded while docked at the site.
  - **Moovium thruster:** three times a Thruster's push, on electricity, no Propellant.
  - **Omni-thrusters (a rule for all of them):** 1/6 of the push of the normal thruster of their kind, and they need no clear line to space.
  - **Looks:** extremely simple shapes at first (better models since 2026-12-25). The ground grinder is a **circular hole with teeth**, like a sarlacc pit or a dune worm. Since 2026-12-23 it is
    **metal, its teeth the wheels of a grinder** (the worm look was too much), in the middle of the base camp; the hole becomes the engine's thruster later.
  - Old saves needn't be kept as they are: the user is happy to start a new game.
  - Stages 1 to 5 come first; Ignition (the planet flies) and the Helium-3 tanks are for a later session.

## Built so far
- **The story card:** a new game from the New Game page opens with "Our star is dying". The text is in `Game/Quests/FirstHourRunner.cs`
  (`IntroBody`):
  - the sun is failing: it was thought to have generations left, and now it is hours;
  - the council's last plan is to build the Celestial Engine and fly the home planet to a new star;
  - "It starts small": a grinder, a clamp ship, a tug, rocks and a trade station.
- **The home planet:** the galaxy's home cell, at galactic zero, always has a planet and a moon 3 to 7 km from zero (`BigBodyLayout`).
  - The home planet's Mass is 300 million to 3 billion (`HomePlanetMinMass`, `HomePlanetMaxMass`).
  - The First Hour finds it the same way (`FirstHourRunner.HomeKm`): the body in cell (0,0,0) with a Mass in that range. In a test game it
    was 5.8 km away.
  - Everything finds it with `BigBodyLayout.HomePlanet`.
- **The First Hour's last chapter is "Our star is dying":**
  - visit the home planet (within 2 km);
  - build the Survey camp, the site's first section (the user, 2026-12-23: the First Hour leads straight into the engine);
  - when it ends: "THE FIRST HOUR IS DONE", "The Celestial Engine has begun. Its Foundations are next, at the same site."
- **The engine site and its rules** (2026-12-22):
  - **Rules** (`Core/Engine/`, no UnityEngine, tested in `EngineProjectTests`): `EngineRules` (every section, what it takes and gives, pay, vault
    sizes, where the site is), `EngineProject` (what has been given; contracts; what is done), `EngineVault`. To change a cost or a pay rate,
    change `EngineRules`. Saved with the stations (`StationBook.Engine`).
  - **In the game** (`Game/Engine/`): `EngineRunner` (added by the asteroid streamer) makes the site within 25 km and removes it past 30 km, ticks
    contracts, and hands out what a finished section gives. `EngineSite` is a Station (`StationKind.Engine`), a deck on a pillar on the side of the
    home planet that faces galactic zero; `EngineSite.Model.cs` stands each section up, growing with its progress. Since 2026-12-25 the buildings have open-works industrial models
    (PARTSTYLE.md, Buildings); the first simple shapes are what Original part models shows, and still make the colliders.
    `EnginePanel` (T while docked) has the pages Project, Contracts, Vault, Works and Array; `EnginePanel.OpenRemote()` opens it from anywhere (map,
    waypoint, right-click on a building). A button that needs the ship there checks `here` when drawn and `Docked` when clicked.
  - **By projects done** (the user, 2026-12-23; `EngineRules`): one more contract slot with each (3 to 14), the vault's room (100,000 at 3 projects to 12.5
    million at all 12), and for each project after the Tractor array one more beam and 5 km more reach (4 beams and 12 km, to 8 and 32 km).
  - **Grinder with no vault:** only Interact feeds it. Projects and contracts take what they need and pay; the rest is wasted, and the prompt says so.
  - **Tractor array:** needs no line of sight: it moves bodies round the planet as data. It takes untouched comets too (`EngineHaul.OfComet`).
    `ArraySearch` builds its sector list a few field cells a frame: never from every sector in reach.
  - **The site's shape** is in `SiteLayout` (Core, tested): hole radius 34, sections at radius 59, deck radius 76: a ring 42 m wide, half what it was (the user, 2026-12-24); the sections leave no
    room for a narrower one. `DeckHeight` must stay above `PitDepth`. A new
    section needs a size in `SiteLayout.SizeOf`, a shape in `BuildSection`, a model, and an outline in both far looks (`FarBuildings`, `FarModels`). Past 1 km `EngineSite.Far.cs` draws a far model in layers, each 3 depth
    steps nearer the camera: the web's depth step is distance² / (near x 2^24), 21 m at 6 km, so thin layers flicker.
  - **Small choices made while building** (change them if the user says so): the Survey camp's own 400 Mass is unpaid; three contracts at
    first; a new one 10 minutes after one is filled or turned down; Moovium blueprints come at every tier; the hold's reserves are kept back when handing over or storing; in Creative a section can
    be finished for free from its row.
- **The dying sun** (the user, 2026-12-24: by time, one stage an hour, debug buttons in Settings (since 2026-12-25 in Creative mode only), neutron stars too, no fleet "take shelter" order):
  - **Clock:** play time in that game (`SunClock`, saved in player.json as `sun`; older saves start at stage 0). `DyingSun.StageSeconds` is the hour; a stage's look
    comes in over 150 s. The table of stages is `DyingSun.Stages`: yellow, flickering, orange, deep orange, red giant, dying red giant, then the collapse at
    hour 6. Light for Solar generators near home goes 100, 95, 85, 70, 55, 40%, then 8%. There is no game over: the sandbox carries on round a neutron star.
  - **How it reaches the game:** `SunRunner` puts the sun as it is now in `StarLayout.HomeOverride`, so light, heat, scooping, the map, warp and the HUD all follow. Anything that keeps a
    `Star` must look again when `StarLayout.Version` changes. The swollen sun is worked out so home never gets hotter than `DyingSun.HomeLimitC`.
  - **Flares** (`FlareRules`, `ShipFlare` on every ship): a minute's warning, 30 s of heat on parts facing the sun and battery drain (never the last tenth). Stage 1's are
    harmless, but always easy to see (the user, 2026-12-24), and only near home: no warning when another star is closer (`SunRunner.FlareMatters`, the user, 2026-12-25): looks use `FlareRules.Sight`, `Eruption` and `Front`, harm uses `FlareLevel`; never mix them.
    `SunClock.SendFlare(seconds, strength)` sends one to test. Weaker with distance, half on ships over 2 km from the flown one. Solar generators surge and Scoops gather Helium-3 from them.
  - **Shade** (`SunShadow`): planets, moons and gas giants now block starlight and star heat from ships at all times; big rocks also shelter from a flare.
  - **Shield generator** (`PartKind.ShieldGenerator`, 3 x 3 x 3, 100 kW, `Blender/parts_shield.py`): comes up by itself for a flare and covers 25 m (+10 m a tier), other ships
    too. It stops flares only, not collisions or crush. The home Trade station sells it and about half the others. Made with Voidglass.
  - **Neutron stars:** what our sun becomes, and about 1 in 10 other stars (`StarLayout.NeutronChance`, nothing else moved). Scoops gather **Neutronium** there: backup
    Fission fuel, ten times the heat per Mass.
  - **The home planet freezes over** from the poles (`_BodyFrost` in `AsteroidOre.shader`), and council contracts pay 1.5% more a stage (70% to 79%, still under a station's 80%).
  - **Not built:** Ignition, so nothing the player does stops the clock yet; sounds for flares and the collapse (Noise Library, the user picks).
- **Already in the game and useful here:**
  - planets are galactic positions (`GalacticPosition`), so moving one means moving its data and its far-away view;
  - gas giants are scooped (Hydrogen giants give natural Helium-3);
  - the Warp Drive (T3 on the Fleet start's Pathfinder).

## Proposed (not yet chosen by the user)
Ideas from 2026-12-21. Ask before building any of them.
1. **The opening and the home planet:** the lore card (built), and the home planet named and marked, with the engine site on it at 0%.
2. (Built 2026-12-24: "The dying sun" above.)
3. **A staged engine on the planet:** Survey, Foundations, Thrust frame, Fuel, Ignition. Each stage costs materials and adds visible
   structure to the planet.
   - **The order, agreed 2026-12-22,** each section unlocking its benefit the moment it is done. Costs go up ten times a stage, about 60 million
     in all, in place of 20% of the planet's Mass:

     | Stage | Mass | Sections and what each unlocks |
     |---|---|---|
     | 1 Survey | 1,000 | Survey camp: council contracts and paid deliveries. Observatory: scan any body from the map |
     | 2 Foundations | 10,000, mostly Planetcrete | Vault. Ground grinder |
     | 3 Works | 100,000 | Refinery and Electrolysis. Vault factories. Home shipyard |
     | 4 Thrust frame | 1 million | Tractor array. Moovium thruster. Moovium omni-thruster |
     | 5 Power core | 10 million | Planet laser with the beacon. Dicing. Helium-3 tanks |
     | 6 Ignition | 50 million | The planet flies: the devourer |
4. **A council station at the home planet:** it gives out quests and is the hub for the project.
5. **Choosing the new star:** scan nearby systems for habitability and stability, and plot the route.
6. **Fuel:** the engine burns Helium-3 scooped from gas giants.
7. **Clear the path:** escort the planet, and grind or tow away rocks in its way.
8. **A test engine first:** in the first hour, build a small engine on an asteroid and fire it, as a proof of concept.
9. **Take the moons along:** extra goals for players who want more.
10. **Lore from derelicts:** earlier attempts at the same journey, and why they failed.
11. **Arrival:** an ending scene at the new star; then the sandbox carries on.
12. **Rank becomes "Planet":** a final title for finishing.

For the First Hour, a stage needs to show progress early. The fixed-size projects below start at 50 million Mass, while a starter
asteroid is about 1,000, so they would need stages ("Stage 1 at 10,000 Mass gives a small bonus").

## Megaprojects (in the design docs, none built yet)
From the design repo (Dehaku/Stardust), as listed on 2026-12-21. The Celestial Engine is the one chosen as the endgame.

| Project | Mass needed | What it gives |
|---|---|---|
| Dyson swarm (star) | No total; grows from 1,000 Mass | Solar generators using that star make more: +5% per doubling of what's delivered |
| Star lifter (star) | About 800 million | A steady supply of Hydrogen, Helium and Helium-3 in a tank you collect from |
| Orbital shipyard (moon or planet) | About 100 million | 10x build speed and unlimited drones while docked there |
| Mass driver (asteroid cluster) | About 50 million | Launches asteroids to a linked Mining station for pay, with no hauling |
| **Celestial engine** (any body) | 20% of the body's Mass | The body flies under its own power |
| Great vault (station) | About 150 million | Storage shared by every ship parked there |
| Garden world (planet) | 5% of the planet's Mass | The planet becomes a station-world that pays you income |

At 20% of a home planet's 300 million to 3 billion Mass, the engine needs 60 to 600 million Mass delivered. That is why it needs stages
and a fleet: the First Hour's grinder and tugs are the start of that.
