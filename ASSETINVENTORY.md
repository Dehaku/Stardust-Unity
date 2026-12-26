# Asset Inventory: finding and importing owned store assets

How agents search the user's Asset Store library and bring files into the project. Read this before searching for, downloading or importing
any store asset (models, sounds, music, textures, UI, tools). For sounds, NOISELIBRARY.md says what to do with the candidates.

## What it is
- **The package:** Asset Inventory (by Wetzold, 4.11.0) is installed at `Assets/AssetInventory`. It is git-ignored like every store pack,
  so a change to it stays on this PC.
- **The catalog:** it indexes the user's owned Asset Store packages (about 2,073 packages and 582,000 files on 2026-12-05).
  - The database is `%USERPROFILE%\Documents\AssetInventory\AssetInventory.db` (about 414 MB).
  - Unpacked files live under `Documents\AssetInventory\Extracted` (12.7 GB).
  - Its settings are in `%LOCALAPPDATA%\AssetInventoryConfig.json`.
- **Its own agent guides** are in `Assets/AssetInventory/AI/Skills/` (setup, finding assets, importing safely, audits, automation). Read
  `asset-inventory-import-assets-safely/SKILL.md` for the details of an import.
- **How agents drive it:** with the Unity Pipeline CLI, from the project folder, with the editor open: `unity command global asset_inventory_<name>`.
  - `unity command global --help` lists all 40 or so commands; `--help` after any one gives its parameters.
  - Editor rules apply: one agent drives the editor at a time, and no editor work while a build runs (AGENTS.md).
- **Without the editor:** the database can be read with sqlite in read-only mode (`mode=ro`), for searching only.

## Permission (from the user)
- **2026-12-05:** agents may download and import owned assets themselves. Still say what will be downloaded or imported, and how, before doing it.
- **2026-12-22:** agents may click Unity's "Missing signature" popup (Reimport Anyway) when importing the user's own packages. It came up when
  a `.unitypackage` was imported from a script (`AssetDatabase.ImportPackage`); Asset Inventory's `import_asset` has never raised it.
- **Before downloading:** give the size of any large download (over about 100 MB). Prefer packs already downloaded when a close match is there.

## The commands
| Step | Command | Notes |
|---|---|---|
| Find packages | `search_packages --search_phrase "Industrial"` | Fields such as `id, displayName, publisher, packageSize, isIndexed, purchaseDate` |
| Find files | `search_assets --search_phrase "thruster" --type wav --max_results 25` | AND terms, `-exclusions`, `~exact phrase`; filters for publisher, `--srp_compatibility URP`, sizes and vertex counts; up to 100 a page |
| List a package | `list_package_files --package_id 2077 --type wav --page 1 --max_results 200` | `--match_file_names_only true` ignores folder and package names |
| Package info | `get_package_details --package_id N` | Description, pipelines, version |
| Download | `download_package --package_id N`, then `get_download_progress --package_id N` | Runs in the background; poll until `"state":"Downloaded"` |
| Import a file | `import_asset --file_id N --target_folder Assets/ThirdParty/<Pack> --with_dependencies true --script_mode 0` | One file plus what it needs |
| Is it here? | `check_asset_in_project --file_id N`, `search_project_assets` | The live project, not the catalog |
| Open its window | `open_window` | When the catalog isn't ready (see below) |

- **Keep the output short:** add `--result_fields "id,fileName,path,packageName"`. Output is JSON-like; `grep -oE '"id":[0-9]+'` pulls ids.
- **Dry run first:** every command that changes anything is a dry run by default. It returns a preview and a `confirmationToken`; repeat
  the same command with `--dry_run=false --confirmation_token <token>`. A script can take the token with
  `grep -oE '"confirmationToken":"[0-9a-f]+"'`.
- **Read the import preview:** it lists every dependency file, the total size and the target. A prop with dependencies can bring tens of MB of
  textures.
- **`--script_mode`:** 0 brings no scripts from the pack (what we use for art and sounds); 2-4 bring scripts and make Unity recompile.

## Where files go
- **Pick-and-choose files:** `Assets/ThirdParty/<Pack or use>/` (git-ignored). Sound candidates: `Assets/ThirdParty/NoiseLibrary/<library>/`.
- **Whole packs that are tools** (the Kamgam Settings Generator): their own folder, added to `.gitignore` (AGENTS.md lists the ignored folders).
- **After importing:**
  - credit the pack on the main menu's About page (`MainMenu.Credits`);
  - the game must still work on a fresh clone without it, or the agent says what is needed (a `Resources` clip with a procedural
    stand-in, as `WorldSound`'s SoundBank does).

## What we've done with it
- **Single files:** the trade station prefab, the sound effects and the jackhammer loop, the SineVFX skyboxes, and every Noise Library
  candidate.
- **The Shift UI pack** (the game's UI look), imported file by file.
- **Kamgam's Settings Generator:** downloaded with `download_package`, then installed through Unity's package import window
  (`AssetDatabase.ImportPackage(path, true)` on the file in `%APPDATA%\Unity\Asset Store-5.x\`).
- **Searches that found nothing usable:** grid-sized ship blocks, reactor models and a finished sun. Those were made in Blender or in code.
- **Version checks:** the index knows each package's version (Voxelica was 2.0.3.0 against 2.0.6.0 on the store, on 2026-12-03).

- **Feel (More Mountains) 6.4, 2026-12-25:** the springs behind `Juice` (MENUS.md, "Game feel"). In at `Assets/Feel`: MMFeedbacks, MMTools, Skills (its own guides) and the licence, 10 MB.
  Left out: demos, HDRP, PostProcessing v2, Cinemachine, NiceVibrations, MMVFX and MMDebugMenu. The game needs it to compile, like Voxelica: a fresh clone must import those folders first.
- **Artificer (Chris West), 2026-12-25:** the pieces of ship parts flying into place (`PartAssembler`). Only its `Scripts` folder is in, at `Assets/Artificer/Scripts`; the demo is left out
  because it has a `CameraShake` class that clashes with ours. It needs Unity's Splines package (in the manifest). To install it again: `download_package`, then `import_asset` for each file
  of its `Scripts` folder with `--target_folder Assets` (it adds the pack's own folders below that).
- **Beautify 3, Umbra Soft Shadows, Radiant Global Illumination (Kronnect), 2026-12-25:** the picture effects (MENUS.md). In `Assets/ThirdParty/Kronnect/` (`Beautify`, `UmbraSoftShadows`, `RadiantGI`): only
  each pack's URP part with its `.meta` files, no demos. A fresh clone needs all three to compile. Versions: 30.2.1, 10.0.6, 32.3.1.
  - **One edit of ours, to make again after a fresh import or an update:** `RadiantGI/Runtime/Scripts/RadiantRenderFeature.cs`, where `mrtDepthSlot` is picked: use `rayWriteRT` for `OpenGLES3`
    as well as `OpenGLCore`. Without it the web build's RayAccum pass gets a depth buffer of another size ("Framebuffer not complete") and bounced light doesn't show.
- **Looked at and left out:** Analytical Volumetric Lighting (Akidevcat, 2026-12-25). It needs compute shaders, which WebGL 2 doesn't have.

## Problems and fixes
- **"Not initialized":** just after the editor starts, commands answer `not_ready` ("Asset Inventory is not initialized"). Run `open_window`,
  wait 20 s or more, then retry.
- **Owned but not downloaded:** a pack the user owns but hasn't downloaded may not be indexed (`isIndexed` false) and can't be imported until
  `download_package` finishes. For the Noise Library, seven such packs were skipped for similar sounds in packs already downloaded; one
  (Hybrid Action Music Pack 3, 241 MB) was downloaded.
- **Indexing crashed the editor** (2026-11-28/29), out of memory. The cause was one 30,236 x 30,236 PNG in "Master Stylized Projectile" (4.6 MB on disk,
  3.6 GB decoded). The fixes:
  - lower worker and preview settings in its config;
  - that package marked **Do Not Index**;
  - a 64-megapixel cap (`MaxDecodePixels`) patched into `Assets/AssetInventory/Reuse/Common/Editor/Utils/Imaging/ImageUtils+UnityDecoder.cs`.
    An Asset Inventory update overwrites it: check it is still there after one (it was on 2026-12-22).
- **Name clashes:** `import_asset`'s dry run doesn't simulate collisions with files already in the project. What happens is the window's Filename
  Conflicts setting, which the commands can't change: check with `search_project_assets` before importing over an existing file.
- **Online sources** (2026-12-25): the user turned on **Openverse** (images and audio, much of it from Freesound) and **Wikimedia Commons**. They are asked live, so there is
  nothing to cache first: `asset_inventory_search_remote_online --source_id openverse|wikimedia --search_phrase "..." --max_results 100`. A result's id goes to
  `asset_inventory_import_asset` like an owned file's, which downloads it.
  - Results mix pictures and sound: keep only types wav, mp3, ogg, flac.
  - Openverse refuses after a few dozen searches in a row (HTTP 429, "could not be reached"): plan the phrases and wait it out, never loop on it.
  - Licences differ per file. Use CC0, public domain or CC-BY only (never NC, ND or SA), and credit CC-BY authors on the About page.
- **The other remote catalogs** (Poly Haven, ambientCG, Sketchfab and others) are turned off. Turning one on is the user's call.

## Not used yet
Tags, saved actions, exports, the other remote catalogs and `add_to_scene`. Read the matching skill in `Assets/AssetInventory/AI/Skills/` first.
