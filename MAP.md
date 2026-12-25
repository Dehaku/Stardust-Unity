# The region map

The in-game map (M): what it shows, how it is built, what the user decided, and its memory limits. Read this before changing the map, its
data sweeps, its warp button, or anything it draws. Positions on the map follow FLOATING-ORIGIN.md; its memory use follows PERFORMANCE.md.

## What the user asked for
- **2026-12-18:** the map must show points of interest, be 3D, and show fleet ships (preferably grouped). The chosen design was
  region-specific and truly 3D: star cells as a volume, heat and clear zones, fields and bodies in scanned space, grouped fleet badges.
  The mockups are on the "Stardust map concepts" design canvas.
- **2026-12-19:**
  - remember the zoom level;
  - the default range is 100 km, and "star range" is called **scan range**;
  - the X-Z grid is on by default, the X-Y and Z-Y grids off;
  - a toggle for the sector cube on hover, off by default;
  - a selected star shows what can be scooped there and at what ranges.
- **Warp from the map (2026-12-19):**
  - map targets get a Warp button, as well as the Warp Drive's right-click panel;
  - there is no hotkey;
  - the ship aligns before warping.
- **2026-12-22:**
  - keep the last selection, so it is still selected when the map is opened again;
  - an arrow on your ship's map point shows the way you face, scaled with the zoom so it is always visible;
  - stars, gas giants and planets are named from the user's `planet_names.json` lists;
  - **in Creative, the map's Warp always works**, with or without a working Warp Drive and at any distance;
  - **in Creative it starts at once**: no turning, no charge, whatever the heat. A running hyperdrive, an anchor or build mode is let go first.

## What it shows and how you use it
- **What's on it:**
  - stars, sized by their real radius (the home star changes as it dies: its card says the stage and the time to the next, ENDGAME.md);
  - every planet and moon in range as small dots;
  - in galaxies with solar systems (AGENTS.md, 2026-12-24), every orbit as a thin circle and every belt clump by clump (a plain ring beyond 260 km), with
    the Orbits switch (`AddOrbits`). Planet and moon dots are bigger there, as there are only a few hundred;
  - gas giants, stations (live or generated; a Quest station says its specialty, and your standing once you have docked there), and derelicts you've seen or scanned;
  - the flown ship (with its facing arrow), fleet vessels, and the ship's trail;
  - grids, rulers, star links, a gizmo, edge pins, a hover cube and card.
- **Active waypoints, a drawer on the left edge** (2026-12-24, closed at first, like the hold's; `MapScreen.Waypoints.cs`): a line and a switch for every HUD marker there is. A "nearest X" stays in
  the list while off (saved through `Prefs`, `Stardust.Waypoint.*`); a single thing leaves it, and "Show hidden" brings those back. Clicking a line
  selects the thing and glides there. The markers themselves: MENUS.md.
- **Every waypoint shows on the map** (2026-12-23, `MapScreen.Marks.cs`): each switched-on one gets a mark, a name and a right-click menu; what the map
  already marks only gets the name. A new WaypointKind works by itself, and needs a case in `PickFor` only if the map can select its thing.
- **The player's own waypoints** (2026-12-23, `Core/Map/PlayerWaypoints.cs`, saved in player.json): Add waypoint on anything but ships and comets, fields
  too; Rename (an automatic one gets a named copy and keeps working). They hold a galactic position and don't follow things that move.
- **The panel on the right** has the selected thing, Align, Warp, the toggles, the scan range and a mass filter (a two-knob slider).
  A selected star also gets a scoop card (`ScoopTable`).
- **Align closes the map** (the user, 2026-12-25): from the panel, T or the menu, the ship starts turning, the map closes and the camera looks ahead with the ship (`AlignAndLook`).
- **The First Hour's banner** (`MapScreen.Goal.cs`) shows the goal and hint at the top. For the home planet goal the map opens on that planet, selected (FIRSTHOUR.md).
- **The right-click menu** (`MapScreen.Menu.cs`, 2026-12-22): a tap of the right button on a thing: Align, Warp, Centre the map here, and what the
  Celestial Engine's sections add (`MenuExtras`: Scan matter, and the Planet laser on a loaded moon or planet). Holding the button still orbits.
  One list, `MapScreen.OptionsOf`, feeds this menu and the one a right-click on a body opens in flight (`WaypointMenu`, 2026-12-24): add options there. What needs
  the map open calls `ShowThing` first.
  A line from an engine section starts with its name, as in "[Observatory] Scan matter". Right-clicking a line of the left lists opens the same menu.
- **The Observatory** (`MapScreen.Observatory.cs`, rules in `Core/Map/FieldSearch.cs`; a section of the Celestial Engine, always on in Creative):
  - Find fields (top bar) opens a panel beside the Active waypoints' tab, instead of the drawer: the 30 nearest fields to the map's centre, any or with a matter as one of
    the three main ones, within 200 km. They show on the map as clouds in their main ore's colour, only while the panel is open;
  - Scan matter shows a planet's or moon's matters and Mass in the Matter card, from any distance. It reads how the body was made, so what has been
    mined out isn't taken off. It isn't saved;
  - `FieldSearch` walks field cells in shells, 2.5 ms a frame.
- **The Celestial Engine's site** is a gold diamond; past 25 km, where it isn't a live station, the map draws it itself (`MapPickKind.Engine`).
- **Flying the map:**
  - WASD across, Q/E along, Shift for faster;
  - drag to orbit, wheel to zoom;
  - double-click to glide there, F to centre, H back to the ship.
- **While it's open,** the game keeps running: the Ship action maps are off (`ShipControls.MapBlock`) and flight assist holds the ship.
  The map hides the overlay canvases below sort order 15, so the HUD goes with it.
- **Remembered** through `Prefs` (`MapPrefs`): zoom (first open 220 km, 520 km with solar systems), scan range, links, orbits, each grid, the hover cube, each "show" filter
  and the mass range.

## How it's built
- **Files:**
  - `Game/Map/MapScreen.cs` (state), with partials: `.Data` (the stars, bodies and live things), `.Pick` (projection and what the pointer
    is on), `.Draw`, `.Ui`;
  - `MapRenderer`: the map's own camera and its two materials, `Resources/Map/MapSprite` and `MapLine`;
  - `MapBatch` (the meshes), `MapPrefs`, `MapRangeSlider`.
- **Pure rules** in `Core/Map/`, tested in EditMode: `MapCamera`, `BodySweep`, `MapQuery`, `MapPins`, `MapStyle`, `ScoopTable` and
  `AlignMath`.
- **Floating origin:**
  - the map keeps only a MapCamera (a GalacticPosition and an orientation) and a selection, which is data;
  - everything is drawn in **map space** (1 unit = 1 km, the map centre at 0) by the map's own camera, whose pose is set every LateUpdate;
  - so an origin shift moves nothing;
  - never keep a Unity world position here.
- **Names:**
  - `Core/BodyNames.cs` builds "Prefix Core Suffix Modifier" from the user's lists, baked into the code (the user won't change them);
  - a name is four list positions packed in a uint, worked out from the galaxy seed and the body's id;
  - nothing is saved for it, and the string is built only when shown.
- **Warp:** the Warp button uses the flown ship's Warp Drive (aligns first). In Creative it always works, at once (`WarpDrive.StartFree`).

## Scan range and memory (the map caused the worst web OOMs)
- **With solar systems** the scan range starts at 400 km, and the system the map's centre is in always shows whole, whatever the range; planets and moons are swept over all of it,
  a system a step, since there are so few.
- **Limits** (all in `MapScanRules`, the user asked for wider, 2026-12-24): the scan range is 50-1,200 km with solar systems, 50-800 km in older galaxies, in 10 km steps.
  Stations stop at 600 km. In older galaxies giants stop at 600 km, and planets and moons are swept within 330 km of the map centre,
  a few field cells per frame (`BodySweep`, 2 cells a step, 2.5 ms budget).
- **The 2026-12-21 OOM** came from the map. Every 30 km of travel it re-swept every planet cell within 330 km (about 58,000 cells) from
  scratch, because its layout cache forgot everything past 4,000 cells; one minute of that took managed memory from 2.0 to 2.7 GB.
- **The fixes since:**
  - the map's own layout cache keeps up to 70,000 cells (`BodyCacheCells`) and is trimmed by distance;
  - no new sweep starts while the map centre moves faster than 2 km/s;
  - new lists are sized like the last ones;
  - sweeps use shared empty arrays and scratch buffers.
- **Still large:**
  - with the map open at 600 km the map's lists hold tens of thousands of entries each (`bodyLayout`, `shown`, `building`); the editor showed
    237 MB in use with the map open against 157 MB closed (60k cells, 63k bodies);
  - the station layout keeps every station the map's 630 km look-ups found (127k objects, 12.6 MB after a few scans): a limit there is next;
  - since big managed blocks are never freed on the web (PERFORMANCE.md, 2026-12-22), these lists must be reused and cleared, not
    replaced. Fixing that is still to do.
