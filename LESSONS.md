# Lessons for agents: traps already paid for

Short and general. An area's own notes (the list in AGENTS.md) come first; saves are in SAVES.md, performance in PERFORMANCE.md.

## Testing in the editor
- **Play-test script:** an eval that hooks `EditorApplication.update`, runs steps by time, writes to a file and ends itself. The eval returns at once. Give every wait a limit, or a condition that never
  comes true uses up the whole run.
- **Moving about:** `GalaxyDebug.JumpToField(...)` and `JumpToBigBody(planet, gap, nth, heaviest)`.
- **`Physics.RaycastAll` misses moons and planets.** Use `BodyRaycast.Raycast`, and cut the chunk it hit (`PendingCrater.Cut(hit.chunk, hit.point, ...)`). Check that a test's edits really happened
  (`AsteroidBody.EditCount`) before believing what it says.
- **Virtual keyboard:** also set `backgroundBehavior = IgnoreFocus` and `editorInputBehaviorInPlayMode = AllDeviceInputAlwaysGoesToGameView`, and put both back.
- **After an EditMode run** the editor sits on an untitled scene: open MainMenu again. Wait a few seconds before pressing Play, or the test runner logs two errors of its own.
- `SceneFlow.LeaveToMenu()` from a script skips what the buttons do first (Settings stays open over the menu).
- Leave to the menu and enter again within one Play: most state bugs only show in the second game.
- Editor timings include the editor. Compare before and after in the same scene; don't read them as web numbers.

## Unity and .NET here
- Unity's zip writer compresses whatever level it is asked for, `NoCompression` included, so a big file must be packed in slices. .NET's zip reader doesn't check checksums; `SaveArchive` does.
- Forcing a small save file to the disk costs 5 to 10 ms. Several saves in one frame add up: ask for a save and let it happen once, at the end of the frame (`Player.Save`).
- One handler that throws stops the handlers after it. Catch per ship, per rock, per listener.

## Reading a player's console log
- The minute lines give the web heap and what is in use. The heap never shrinks, so look at whether "in use" levels off.
- Harmless: "getFrequency() is not supported for compressed sound", "Invalid URI. Load of media resource failed", the many Screen lines.
- An F4 census makes a long frame itself: don't count the hitch beside it.
