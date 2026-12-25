# Part models: the "open-works industrial" style

How ship parts look, and how to make one. Read it before making or changing a part's model. The user picked the look of the Fusion and Fission
converters and the Tractor beam (2026-12-23) and asked for every part to be remade in it.

**In a few words, for any artist or agent:** open-works industrial: low-poly, hard-surface, industrial sci-fi machinery with its working parts
on show. Thick bevelled frames hold real mechanisms (coils, pipes, cages, vessels) round one glowing heart. No textures doing the work, no
smooth sleek shells, no boxes with things stuck on.

## The rules
1. **Open, not boxed in.** A strong frame, cage or cradle, with the mechanism seen inside it. At least one big opening, normally the front (+Z)
   and one more side. A plain cube with details glued on is the look being replaced.
2. **It shows what it does.** Someone who knows no names should guess the job from the shape: where a thing goes in, what is done to it, where it
   comes out. Pick one idea a part and make it big ("two become one", "a lens held by four prongs").
3. **One glowing heart.** One light colour a part, on the thing that works, at most about a tenth of what you see. The rest is unlit.
4. **Five materials, the same jobs everywhere.**
   - frame: gunmetal with a slight tint of the part's own colour. The structure. About half of what you see.
   - dark: near-black. Armour plates, collars, backs, vents, anything recessed.
   - steel: bright. What moves, carries or is machined: rods, pipes, cages, bolts, pins.
   - copper: electricity and magnets only: coils, bus bars, windings.
   - paint: the part's identity colour, on small areas only (a band, a cap, a stripe), so parts can be told apart across a ship.
   - glow: the light.
5. **Chunky and bevelled.** Every big edge has a one-step chamfer (0.02 to 0.03 on a 1 m part, 0.05 on a 3 m part). Nothing thinner than
   0.02 on a 1 m part. Sizes step: big, medium, small; no even sprinkling of tiny detail.
6. **Held together.** Everything is attached to something: pipes end in collars, coils sit on a core, rods run into sockets, plates have bolts. Nothing floats.
7. **All six sides are finished.** Back: a dark plate, a power inlet, vents. Parts sit against each other, so sides may be plain, never empty or see-through to nothing.
8. **Inside its box.** Parts touch their neighbours, so nothing may pass the box unless its row below says so (`reach`). The kit checks it.
9. **Reads at 30 pixels.** The outline and the big shapes must tell parts apart in the build catalog. Judge the small preview, not a close-up.
10. **Cheap.** 1 m part: aim for 2,000 to 3,500 triangles, 4,000 at most. 3 m: 6,000 to 9,000. 5 m: 12,000 at most. Hull 250, Reinforced hull 700: ships
    have hundreds. At most 6 pieces (meshes) unless something moves. Small round things need only 6 to 12 sides.
11. **No two faces in the same plane** (they flicker): stand details out by at least 0.005, or sink them. Check each exported file with
    `Blender/flicker_check.py` (the user saw it on the Grinder's and the Cockpit's backs, 2026-12-24).
12. **Its direction and its mount are plain** (the user, 2026-12-24). A part that must face a certain way looks different at each end from every side, and the
    side that sits on the ship is square and flat: a round part touching along a line looks like a loose barrel.

The look came from `Blender/converter_parts.py` and `Blender/tractor_part.py`; both are good to copy from.

## Making one
- Models are Python, one script a family, on the shared kit `Blender/part_kit.py` (read its docstrings; everything is in Unity's part space: +Z front, +Y up):
  `parts_structure.py`, `parts_drives.py`, `parts_tools.py`, `parts_industry.py`, `parts_heat.py`, `parts_shredder.py` (the grinder's teeth), `parts_shield.py`. Each part is one function.
- `blender -b --factory-startup --python Blender/parts_tools.py -- - <preview folder> Drill,OozeBeam` checks and renders only those; with an FBX path in
  place of `-` and no names it exports the family (to `Assets/Prefabs/Stardust/Models/`).
- **Look at every render** and fix what is weak: front and back are shown. Most parts take three or four rounds.
- A bigger tier is the same model scaled up, but for the Cargo bay (stretched, `CargoBayMeshes`) and the Storage bay (three models: tier 1, 2-3 and 4-10, `PartView.tierLooks`).
- **After exporting, run the menu Stardust/Build New Part Looks** (`StardustSceneBuilder.NewLooks.cs`). It makes `Parts/New/Part_X.prefab` for every part: the
  original look's colliders, nozzle, flame and tool parts, with its boxes swapped for the meshes (found by name: `<Part><Piece>`). It also makes the grinder's
  rig ("New look") and lists them on the Ship prefab. Colours are the table `newLookColours` there. It rewrites some shared `.mat` files without
  a real change: `git checkout` those, keeping `Materials/New`.
- The user asked for a switch back to the oldest look (2026-12-23): Settings > General > Original part models (`PartLooks`). Keep `Parts/Part_X.prefab` (the
  originals) working. **Every part has both looks**, so a new part needs an original one too: a textured box with a few primitives on it, made in code
  (`PartLookConverters` is an example). The converters' and the Tractor beam's models are files of their own (`HasOwnModel` in NewLooks.cs).
- A hot part's glow follows the `Frame` mesh, so give every part one (solid boxes keep a box). Mesh LODs are on for these files (PERFORMANCE.md, Findings).
- Materials are made in Unity (`StardustSceneBuilder`): frame is the part's own material, dark `PartDark`, steel `PartRing`, copper `PartFusionCoil`, yellow
  `PartTerminal`, and so on. The kit's colours are only for previews.

## Buildings (the Celestial Engine's camp, 2026-12-25)
- The 11 buildings on the engine site's deck are in the same style: `Blender/site_survey.py`, `site_works.py`, `site_power.py` on `site_kit.py` (doors, ladders, railings and a common
  plinth, which show how big a building is). Metres, base at y 0, +Z away from the hole; each stays in its `SiteLayout.SizeOf` box and under 8,000 triangles.
- Seen from up to 900 m in a browser, faces must stand out by 0.12: run `flicker_check.py` with `gap=0.1`. The tractor dishes' emitters are at (-9, 0 and 9, 9, 0), the laser's muzzle at y 40.
- Export to `Models/Site_*.fbx`, then menu Stardust/Build Engine Site Models (`StardustSceneBuilder.EngineSite.cs`: colours; lights are deeper there, or big ones wash out to white).
  It fills `Resources/EngineSiteModels.asset`. Colliders are the original look's shapes for both looks. Past 1 km `SiteLayout.FarModels` draws the outlines: change it with a model.

## Glow, Lit and pieces that move
- `Glow` is shown only while the part works, and is scaled about its own middle: make it symmetrical about that, and put something dark or steel under it to be
  seen when it is off. `Lit` (`part.piece("Lit", "glow")`) is always on. Each part's row says which it has.
- A piece that moves is a mesh of its own with its pivot given: `part.piece("BitSteel", "steel", pivot=(0, 0, 0.26))`, still modelled in place.

## Built piece by piece (2026-12-25)
- Builder drones put a part together one piece at a time, and take it apart the same way (`PartAssembler`, on the Artificer asset; the flights are `PartAssemblyPath`). The pieces are the
  solids a model is made of, so **keep every beam, plate and pipe a closed solid of its own** (each `add` in the kit is one): a part made as one welded lump would fly in whole.
- `PartPieces` cuts the models when Unity imports them, by `PieceSplit`: bolts join what they sit on, and one mesh (one material) gives at most 10 pieces, 39 a part on average. Sub-mesh 0 is
  still the whole mesh and the pieces are sub-meshes 1 and up on the same vertices, so code that reads a part mesh's triangles must ask for sub-mesh 0 only. After changing how
  they are cut: menu Stardust/Cut Part Models Into Pieces. The grinder's teeth and the camp's buildings aren't cut.
- The order is by mesh name: Frame, Dark, Steel, Copper, the rest, then Lit and Glow. The original looks fly in box by box.
- It is only a look: a part is built when its `BuildJob` says so. At most 8 parts at once, within 300 m of the camera; others fill in as a see-through shape, as before. One part being
  built costs about 20 to 40 more draw calls. The grinder being taken off keeps the plain look (its rig draws it).

## Fixed points (what the game hangs on each part)
Sizes are 1 x 1 x 1 unless said. "Reach" is how far it may pass its box. Keep these exactly; the rest is free.

| Part | Must have |
|---|---|
| Thruster | Bell out of the back; reach back 0.24. `Nozzle`: lit throat ring in the bell (turns red when blocked). Flame starts at z -0.74, 0.2 in radius |
| PhotonThruster, MooviumThruster | Photon: a square bolted mount on the front with corner beams out to the block's sides, round only at the back. `Nozzle` (dark): the aperture on the back face, about 0.26 in radius at z -0.5 (turns red when blocked), beam leaves there. `Lit`: a lens, may be seen from the front and sides. Moovium is three times as strong: heavier, richer, milky pink |
| The three omni-thrusters | The same outlet on all six faces, centred, flush (within 0.5), with an open frame between them. Propellant: small bells, `Nozzle` lit rings. Photon and Moovium: ringed lenses, `Lit`. Puffs of flame 0.17 in radius appear 0.68 out from each face |
| Gyroscope | Nested gimbal rings round a heavy rotor, open on all sides. `Lit` small |
| Hyperdrive | Three field coils along Z; `Lit` coils and core; the field cone starts at z 0.5 (0.25 in radius), so an emitter faces front |
| WarpDrive (5 x 5 x 5) | Four big coil rings along Z round a core seen from the front, `Lit` green; `Spark`: red nodes on the corners (own piece, look "hot") |
| Hull | Tiles with itself and anything on all six faces: symmetrical, faces filling the box, no openings. Frame and dark only. The style shows in its plating |
| ReinforcedHull | As Hull, heavier: armour, bolts. Frame, dark, steel |
| Insulation | Quilted blanket and foil (`Foil`, look "foil") in a light frame, no openings needed |
| HeatSink | A heavy mass of metal with deep slots between plates; `Lit` none |
| Radiator | Sheds heat through +Z: a heavy square base at the back, bare fins narrowing to red tips at the front, nothing framing them, so its outward side is plain from anywhere |
| StorageBay, StorageBayMedium, StorageBayLarge | Sealed stores that stand outside in vacuum: no open shelves, crates or anything loose (the user, 2026-12-23). One family: a heavy frame with thick corners, an amber-sealed vault door on the front, pressure vessels, transfer couplings in the middle of the back, top and bottom so stacks look plumbed together. All fill the same 1 x 1 x 1 box; the detail gets finer with the size. `StorageBay` (tier 1, 1 m): one armoured drum, a round hatch with a locking wheel, couplings on the sides too. `StorageBayMedium` (tiers 2 and 3, 3 to 5 m): an armoured hold behind one octagonal vault door, a pressure bottle in each upright edge, shutters on both sides. `StorageBayLarge` (tiers 4 to 10, 7 to 19 m): four silos in a truss, a spine of three vault doors between them, shutters and a ladder on the sides, a manifold on the back. `Lit`: small green lamps on the front's top beam |
| Battery | Cells in a rack, terminals and bus bars. `Lit`: a small charge strip |
| SolarGenerator (3 x 3 x 1) | `Solar` (look "solar"): the cells, across the whole front face, in a frame; workings on the back |
| Cockpit | `Window` (look "window") on the front, glowing; a beacon on the roof (`Lit`). Compact, clearly the ship's head |
| CargoBay (9 x 9 x 9) | Hollow: walls 1 m thick, the inside 7 x 7 x 7 must stay empty, front open. A ribbed container outside, a lined inside. The door is two halves filling the 7 x 7 front opening between z 3.5 and 4.5: `DoorLeftFrame`, `DoorLeftDark`, `DoorLeftYellow` with pivot (-3.5, 0, 4), and `DoorRight...` with pivot (3.5, 0, 4); opening squashes each toward its wall. A yellow frame round the doorway. Bigger bays keep the outer 1.5 m as it is and stretch the middle, so put corner detail within 1.5 m of an edge and only plain runs and evenly spaced ribs in the middle |
| Grinder (5 x 5 x 5) | The front face is an open throat: a separate model of turning shredder shafts stands in front, its discs reaching z 2.4 inside x and y +/-2.2, held by side plates at x +/-2.35. So a recess at least 0.3 deep there. `Glow`: the hot throat behind the shafts |
| GrinderRotor, GrinderMount, GrinderLink | The grinder's shredder (`parts_shredder.py`), laid out by `GrinderShredder` for each width at 1:1 (more teeth on a bigger grinder, not bigger ones). Rotor: 1 m of shaft along X that tiles, wheels at x +/-0.25, tips 1.12 from the axis and leading with a positive turn about X, nothing over 0.22 thick past a radius of 0.88 (the next shaft's teeth pass there). `Edge`: the hard tips, glow while grinding. Mount: holds the +X end from x 2.0 to 2.5, the same upside down. From 15 m wide (tier 6) the teeth use their first Mesh LOD. The original is `shredder_rotor.py` |
| TowingTether | Cable gun: a winch drum with cable in a frame, a barrel to the front, `Lit` lens. The line leaves from (0, 0, 0.78); reach front 0.28 |
| TractorProjector | Done (`tractor_part.py`) |
| MassCannon | Breech, and a barrel to the muzzle at z 1.07; reach front 0.57. The barrel slides back 0.3: pieces `BarrelSteel`, `BarrelDark`, `BarrelFrame` with pivot (0, 0, 0). `Ring0` to `Ring3`: coils that light in turn, look "glow", at z 0.25, 0.45, 0.65, 0.85, 0.25 in radius, pivot at their own middle, with dark rings of 0.225 under them. Tube 0.2 in radius. A vent on each side at (+/-0.47, 0.18, -0.28) |
| LaserCutter | Lens at (0, 0, 0.49), `Lit`; fins, a resonator tube seen in the body |
| ChargeLauncher | Mortar with a drum or rack of charges; the next charge sits in the muzzle at z 0.56, 0.19 in radius (`Charge`, look "paint", and `Lit` lamp at z 0.68); reach front 0.24. Charges leave from z 0.8 |
| Drill | `BitSteel`, `BitDark`: the bit, turns about Z, pivot (0, 0, 0.26), to z 0.6 at most, lopsided enough to see it turn; reach front 0.1. The bit is a cone standing out of its collar. `Glow`: a ring round its foot (z 0.16, 0.36 in radius) |
| OozeBeam | A green goo bulb (`Lit`) at the front in a cage, glands and hoses; beam leaves from z 0.6; reach front 0.1 |
| SensorArray | A dish facing front with a feed, an instrument mast; `Lit` small |
| MooringClamp | Two hooked jaws on rams facing front, open 0.4 apart; reach front 0.4; yellow marks. `Lit`: a small guide lamp |
| DockingArm | Two of them meet face to face at z 0.5: a round docking collar with petals and latches, the same as its mirror image. No reach. `Lit`: a small lamp in the hub |
| Fabricator | Elements in, a simple material out: a small press or furnace. `Glow` |
| Assembler | Robot arms over a work bed. `Glow` |
| Factory | Bigger job: a part taking shape on a gantry or jig. `Glow` |
| Refinery (5 x 5 x 5) | Rock hopper on top, crusher, columns and tanks, outlets. `Glow` |
| Electrolysis | Two gas columns either side of a cell with plates, bubbles of light. `Glow` |
| BuilderBay | Hangar: a hatch on the front with a dock pad (0.25 in radius, its face at z 0.56 to 0.6, `Lit` light in the middle); reach front 0.1 |
| TransportBay | Bigger drone cradle with launch rails out of the front. `Lit` small |
| The four Producers | One chassis, four cores: rare, precious, a little alien. `Glow` cores on front and back, in the material's colour: Moovium pink (1, 0.55, 0.9), Gravitite violet (0.5, 0.4, 1), Helium-3 gold (1, 0.8, 0.3), Cryonite ice blue (0.5, 0.9, 1). Each core has its own shape |
| ThermalGenerator | A hot plate and a cold finned side with thermocouples between. `Lit` |
| CombustionHeater | A burner in a fire grate with a short stack to the front. `Lit` |
| RadioisotopeHeater | A shielded cask with warm pellets behind bars, finned. `Lit` |
| FissionGenerator (3 x 3 x 3) | Fuel rods in an open vessel with control rods above. `Glow` orange |
| FusionGenerator (3 x 3 x 3) | A ring of plasma through field coils and a central solenoid. `Glow` pale blue |
| CoolantPump, CryoniteCoolantPump | Takes heat at the back (`RingCold`, look "cold"), gives it at the front (`RingHot`, look "hot"): flanges on both faces, a motor and impeller casing between. `Glow`: coolant in sight glasses, cyan and icy white. The Cryonite one is clearly the stronger |
| Scoop (3 x 3 x 1) | A funnel facing front with vanes, copper compressor. `Glow`: the lip and throat |
| ShieldGenerator (3 x 3 x 3) | A core in a globe of three coils, a dish held out on each side, in an open cage. `Glow` pale blue: core and dish lenses (`parts_shield.py`) |
| FusionConverter, FissionConverter | Done (`converter_parts.py`) |
