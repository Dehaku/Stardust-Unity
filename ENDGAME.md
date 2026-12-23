# The endgame: the Celestial Engine

Where the game is heading, what the user has decided, and what is only proposed so far. The First Hour (FIRSTHOUR.md) leads here.
Read this before building anything for the endgame, the home planet or the megaprojects.

## Decided (by the user)
- **The endgame is the Celestial Engine** (2026-12-21): "Our star is dying, it's time to find a new home for our world." The player builds an
  engine on the **home planet** and flies the planet to a new star. The First Hour encourages it from the start as the ultimate goal.
- **There is a home planet** near the start, and the lore is told at the start of a new game. Both are built (below).
- **The sun is hard to approach** (2026-12-18): the "hard to approach" point is about 10 km out, and touching the surface without
  megaprojects or other special parts should be nearly impossible. The sun is built so its mechanics carry over to gas giants and scooping.

## Built so far
- **The story card:** a new game from the New Game page opens with "Our star is dying". The text is in `Game/Quests/FirstHourRunner.cs`
  (`IntroBody`):
  - the sun is failing, and our world has a few generations at most;
  - the council's last plan is to build the Celestial Engine and fly the home planet to a new star;
  - "It starts small": a grinder, a clamp ship, a tug, rocks and a trade station.
- **The home planet:** the galaxy's home cell, at galactic zero, always has a planet and a moon 3 to 7 km from zero (`BigBodyLayout`).
  - The home planet's Mass is 300 million to 3 billion (`HomePlanetMinMass`, `HomePlanetMaxMass`).
  - The First Hour finds it the same way (`FirstHourRunner.HomeKm`): the body in cell (0,0,0) with a Mass in that range. In a test game it
    was 5.8 km away.
  - It isn't named, marked on the HUD or given an engine site yet.
- **The First Hour's last chapter is "Our star is dying":**
  - visit the home planet (within 2 km);
  - save 10,000 credits "for the survey";
  - when it ends: "THE FIRST HOUR IS DONE", "The Celestial Engine survey comes next."
  - The survey itself doesn't exist yet, so it is the next thing to build.
- **Already in the game and useful here:**
  - planets are galactic positions (`GalacticPosition`), so moving one means moving its data and its far-away view;
  - gas giants are scooped (Hydrogen giants give natural Helium-3);
  - the Warp Drive (T3 on the Fleet start's Pathfinder).

## Proposed (not yet chosen by the user)
Ideas from 2026-12-21. Ask before building any of them.
1. **The opening and the home planet:** the lore card (built), and the home planet named and marked, with the engine site on it at 0%.
2. **The star gets worse as you progress:** flares, cooling and a dimming sky show the pressure. No hard fail state.
3. **A staged engine on the planet:** Survey, Foundations, Thrust frame, Fuel, Ignition. Each stage costs materials and adds visible
   structure to the planet.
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
| Mass driver (asteroid cluster) | About 50 million | Launches asteroids to a linked Cargo station for pay, with no hauling |
| **Celestial engine** (any body) | 20% of the body's Mass | The body flies under its own power |
| Great vault (station) | About 150 million | Storage shared by every ship parked there |
| Garden world (planet) | 5% of the planet's Mass | The planet becomes a station-world that pays you income |

At 20% of a home planet's 300 million to 3 billion Mass, the engine needs 60 to 600 million Mass delivered. That is why it needs stages
and a fleet: the First Hour's grinder and tugs are the start of that.
