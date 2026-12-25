# Saves: how they are written, protected and recovered

Read this before changing anything that writes or reads a save. The user's request (2026-12-24): protect against save corruption as much as possible, autosaves in 5 slots,
F5 quicksaves in 5 slots of their own.

## What is where
| | |
|---|---|
| `Profiles/<id>/player.json`, `ships.json`, `world_state.json` | the game itself (`Player`, `FleetManager`, `WorldStore`) |
| `Profiles/<id>/world_bodies/*.bytes` | the voxels of each body the player dug (`BodySaves`) |
| `Profiles/<id>/profile.json` | only the summary for the Continue page |
| `Profiles/_autosaves/autosave-1..5.stardust`, `quicksave-1..5.stardust` | the slots, shared by all profiles (`Core/Saves/SaveSlots`) |
| `Profiles/_deleted/` | what the player deleted; nothing is ever removed for good |
| `settings.json` | web build only: the settings and small choices (`Prefs`); elsewhere they are Unity's PlayerPrefs |
| `*.bak` / `*.broken` | the save before this one / a file that couldn't be read, kept |

## The rules
- **Write through `SafeFile.WriteText`** (or `SaveProfiles.SafeWrite`), never `File.WriteAllText`. It writes a temp file, forces it to the disk, reads it back, then swaps it in and
  keeps the old one as `.bak`. A damaged old file goes to `.broken` and never becomes the `.bak`.
- **Never swallow a failed save.** Call `SaveHealth.Failed(what, e)` and `Fine(what)`: the player is told in plain words, and again every two minutes until it works.
- **Every loader falls back to its `.bak`**, keeps the bad file and tells the player (`Profiles.Warn`). `Profiles.Repair` does it for files that aren't JSON; the loader does it for ones
  that parse but can't be used.
- **Reading a file that fails must not look like an empty file.** Whatever is read, changed and written back would write the blank over the good one.
- **No flush on a worker thread.** Tried and removed: while the thread holds the file open, every reader fails, and a profile lost its name. Before and after, the timings showed no clear gain.
- NaN and Infinity: JsonUtility writes and reads them as they are, and one spoils everything computed from it. `SafeFile` writes 0 instead and counts them (`BadNumbers`).
- Delete a body's voxel file only after the world file that no longer mentions it is written.
- Body files end in a checksum (`CRC1`), and counts and sizes read from them are bounds-checked. Older files have none and still load.
- New per-game state: save it in one of the three JSON files. A new file must also be added to `SaveArchive`, or exports and slots lose it.
- Settings and remembered choices go through `Prefs` (same calls as PlayerPrefs), never `PlayerPrefs`: in a web build that forgets everything at the next upload.
- A layout change needs a new version number; a save from a newer version is shown as outdated, never opened.

## Autosaves and quicksaves (`Game/Menu/Autosaver`, `SaveSlots`)
- Settings > General > Autosave every: 1 to 30 minutes, 5 by default, with its on/off switch. The clock stands still while the game is paused. F5 is a fixed key.
- Three stages: **Bodies** (changed bodies written over many frames), **Capture** (player, ships and world in one frame, so they agree), **Copy** (3 ms a frame into the slot's zip, which is read back
  and checked before it replaces the old one). Leaving the game mid-way finishes it at once.
- A body that is dug without pause is written in one go on its first quiet frame after 3 s. With none by 10 s, or with more than 27 chunks, the slot has it as it was last saved.
- The next slot is an empty one, else a damaged one, else the oldest. Order goes by a counter in the file, not the clock.
- **Loading a slot** puts it back into the profile it came from. The game as it was stays in the list as "<name> (before)".
- For buttons: `Autosaver.Quicksave()`, `Autosaver.SaveGameNow()` (its own save, one frame, false on failure), `SaveTransfer.Export(Profiles.CurrentId, ...)`.

## The web build
- **The save folder is fixed: `/idbfs/stardust-f36e7496`** (`WebSaveHome`, 2026-12-25). Unity's own (`persistentDataPath`, and PlayerPrefs with it) is `/idbfs/<hash of the page's address>`, and itch.io
  serves every upload from a new address: the old saves were still in the browser, but the game looked in a new, empty folder. **Never rename it**: every web player's saves are under that name.
- The first time, games in older builds' folders on the same site are copied in (all of them; the newest one's slots and HUD layout). The old folders stay. Settings only come along when the address is the same.
- A browser keeps storage per site (scheme, host, port), so nothing moves between two sites, such as localhost and itch.io, or itch.io and a site of our own. There the player exports and imports.
- `/idbfs` is one database for every Unity game on the site, and itch.io has many games on one. Never delete or read into a folder that isn't ours, and don't take one for ours without `player.json` and `ships.json`.
- Files live in memory and Emscripten copies them to the browser's IndexedDB later, without telling anyone when that fails. `StardustSaves.jslib` watches it: a failure is shown and retried every 20 s,
  and closing the tab asks first while something isn't stored.
  - One kind of failure isn't one (2026-12-25): a file deleted or renamed while Emscripten copies gives `ErrnoError` 44, though every other file was stored. It said "Your game is not being saved" after most
    autosaves. The watcher now asks for another round, and only counts it as a failure after five in a row.
  - An autosave is put together in `/tmp/stardust-slots` (`Profiles.SlotWorkDir`), outside the copied folder, so its half-made file is never stored and seldom causes that.
- Browsers may evict a site's data when the disk is full: the page asks for persistent storage. Private windows lose everything on closing. Export is the only real backup.
- Two tabs overwrite each other: `index.html` lets one play and makes the second wait (Web Locks). On desktop `SaveLock` holds `in_use.lock` in the profile and refuses to open it twice.

## Known gaps
- Another Unity game on the same site, opened before Stardust first made its folder (or before its newest files) and still running after Stardust is closed, deletes those files when it next saves: Emscripten makes
  the database match that tab's memory. While Stardust is open it writes them back. A database of our own would end this; it needs a hook in the engine's JavaScript and a move of the saves.
- `player.json` and `ships.json` are written up to 2 s apart in normal play, so a crash just then can double or lose one small trade. Slots don't have this.
- `_deleted` never shrinks, and on the web it is held in memory, as are the ten slots.
- Exports from before 2026-12-24 have no checksums and are read unchecked.
- The jslib was run against a real build's file code and a real browser database (2026-12-25: 20 false warnings in 40 rounds before, none after; no file lost either way), but not yet inside the game.
- The fixed folder's code only ran in the editor: check it there too. (A real build was seen keeping such a folder when opened from another address, 2026-12-25.) The one-tab guard was tried in a real build, across two addresses, and works.

## Testing it
Always on Dev Saves (AGENTS.md). `SaveSlotsTests`, `SaveProfilesTests` and `WebSaveHomeTests` cover the rules. In Play, 2026-12-24: slot rotation, F5, leaving mid-save, loading a slot (a dug moon came back with the same
Mass), and all three kinds of file cut short at once (all recovered from `.bak`). Damage files after the menu has listed them as well as before: they are repaired at both points.

| Symptom | Look at |
|---|---|
| "Couldn't save ..." on screen | the reason in it (disk full, no permission, open elsewhere); the console has the exception |
| A slot is yellow in the list | the reason is on it; the next save of that kind uses that slot first |
| A dug rock is whole again | its `.bytes.broken`, and the warning at load |
| A web player's saves are gone after an upload | the console's "Saves are in ..." line at the start; a different site or browser; private window |
| A new game's fields hold the last game's values | a static not cleared in `SceneFlow.ForgetLastGame` |
