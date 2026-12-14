# Stardust (Unity)

Space sandbox built on Voxelica. Design docs live in the Dehaku/Stardust repo; this repo is Dehaku/Stardust-Unity.

## Source of Truth
- This project's own CLAUDE.md (in the Unity project root) is authoritative. Ignore any CLAUDE.md from the GitHub design branch or other repos unless explicitly told otherwise.

## Floating origin: read before writing anything that has a position

Unity's positions are 32-bit floats. They are only precise within a few kilometres of Unity's (0,0,0): at 10 km slow movement is
already 20-40% off, at 100 km slow bodies freeze, at 1,000 km meshes visibly break (measured with `Assets/Scenes/PrecisionTest.unity`
and `Assets/Scripts/Debug/PrecisionProbe.cs`). So Unity coordinates are never the truth for where things are in the galaxy.

**How it works**
- **The truth is `GalacticPosition`** (`Assets/Scripts/Game/Core/Space`): a sector, three 64-bit whole numbers counting 2 km cubes, plus a
  double offset from the sector's centre. It is exact at any distance.
- **Unity position = galactic position minus `WorldOrigin.Origin`**, which is always a sector's centre. Convert with `WorldOrigin.ToUnity`
  and `WorldOrigin.ToGalactic`.
- **The origin moves** when the focus (the player's ship, or the camera when there is none) is more than `FloatingOrigin.ShiftDistance`
  (1250 m) from it along any axis. At the start of the next physics step (first in FixedUpdate, where rendering and physics agree on where
  interpolated bodies are, so nothing hitches), `WorldOrigin`:
  1. moves every root object of every loaded scene (DontDestroyOnLoad included) by the same delta;
  2. offsets the particles of world-space `ParticleSystem`s, and the points of every `TrailRenderer` and world-space `LineRenderer`;
  3. calls `Physics.SyncTransforms`;
  4. raises `WorldOrigin.Shifted(Vector3 delta)`. Add the delta to anything that holds a world position.

**Rules: every system, effect and tool follows these**
1. **Persistent or far-away positions are `GalacticPosition`.** That covers saves, generation, quests, stations and regions, and
   anything not loaded. Never save a Unity world position. A position local to a ship or body is fine.
2. **Don't keep a Unity world position across frames unless you handle `Shifted`.** This covers targets, anchors, previous positions,
   flight paths, `Bounds`, `Ray`, `Plane`, cached matrices, and lists or spatial hashes of positions. Subscribe in OnEnable and
   unsubscribe in OnDisable. Better still, store the position local to the transform it belongs to (ship-local, body-local), which
   survives a shift for free.
3. **Never get a velocity or "how far it moved" from world-position differences across frames** unless you handle `Shifted`. A shift
   would read as a 2 km jump. Use Rigidbody velocities or local positions.
4. **Never feed an absolute Unity position into generation, noise, seeds, ores or anything random.** Use `GalacticPosition` or
   body-local positions. A shift must never change a shape, an ore or a behaviour.
5. **Effects:**
   - Prefer Local simulation space for particles.
   - World-space particles, trails and line renderers are shifted for you, as long as they are components on objects in a loaded scene.
   - Anything else drawn from world positions must handle `Shifted`: custom VFX, `Graphics.Draw*` with cached matrices, GPU or compute
     buffers of world positions, decals placed by position.
   - A line renderer rebuilt every frame from transforms needs nothing.
6. **Queued or background work** (Voxelica edits, jobs, coroutines, async generation) must convert world positions to body-local before
   it waits, or re-read them when it runs. A shift can happen in between.
7. **Physics stays inside the bubble.** Nothing physical should be simulated more than about 3 km from Unity's origin. Distant things are
   data (`GalacticPosition`), drawn as markers or in scaled space, not live bodies.
8. **Never give PhysX huge speeds.** The hyperdrive (and anything faster than about 1 km/s) moves the origin, not the Rigidbody.
9. **Distances and directions to far things:** subtract `GalacticPosition`s (doubles), then convert. Never subtract big floats.
10. **Test every new system with a forced shift** (`WorldOrigin.ForceShift`, see its summary) while it is working: beams locked on,
    drones flying, effects playing. Nothing may jump, streak or reset.

## Working notes
- Pure logic lives in the `Stardust.Core` assembly (`Assets/Scripts/Game/Core`, no UnityEngine) and is covered by EditMode tests in
  `Assets/Tests/EditMode`.
- Files mix CRLF and LF line endings: keep each file's own.
- Never save or commit `Assets/Scenes/GrinderPrototype.unity` without asking; its diff is editor noise.
- The F1 changelog is `Assets/Resources/Changelog.txt` (one version per day of work, newest first). With each commit, add its player-facing
  changes to the top version in a few words; the first commit of a new day starts a new minor version and bumps Player Settings' version
  (`bundleVersion` in ProjectSettings.asset) to match. An EditMode test checks the two agree.
- Never make player builds (WebGL or any other platform) unless the user directly asks for one in that message: a web build takes
  over an hour. When something can only be checked in a build, give the user a list of what to test in it instead.
