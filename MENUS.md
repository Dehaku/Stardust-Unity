# Menus, windows and the HUD

The main menu, the Operations window (J), the settings, the HUD strip and hold drawer, part panels, build mode's catalog and the shared UI kit.
Read this before adding or restyling a window, a tab, a HUD element or a setting. The Fleet menu is in FLEET.md, the region map in MAP.md,
the main menu's background scenes in VIGNETTES.md, and the First Hour goal list and start picker in FIRSTHOUR.md.

## The user's standing rules
- **One look for every window:** the "Shift - Complete Sci-Fi UI" pack (2026-12-12), built in code with `Ui` and `UiSkin` (font Rajdhani).
  Windows made before it (the Fleet menu's `FleetUi`) were restyled to match. Credit packs on the About page (AGENTS.md).
- **Every window can be dragged** (the user, 2026-12-23: a baseline part of the menus): `Ui.MakeWindow` makes the back, the title bar and registers it; with a
  minimum size its edges resize too. Panels with their own look use `WindowFrame.Movable`. Double-clicking the title bar puts it back.
  `WindowFrame.Over(pointer)` is the one "the pointer is on a window" check. A test fails if a window is made without it.
  The size and place go through `HudArranger` and save in `hud_layout.json`. The main menu's pages share one window ("Main menu page"; 2026-12-25).
- **The HUD can be arranged** (2026-12-06):
  - hold Tab (longer than a tap) to drag panels with LMB;
  - scroll over a panel to scale it (0.5x to 2x), right-click it to reset;
  - saved per player in `hud_layout.json`, which a new game leaves alone;
  - the user's own layout became the default on 2026-12-09.
- **Settings stays the rightmost tab** of the Operations window, however many tabs are added, and opening it closes the window
  (2026-12-19).
- **No hint lines** of controls along the bottom (2026-12-19); the Keys page in Settings lists every control instead.
- **Confirms that matter show in the centre of the screen**, above the build menu (`CenterWarning`; 2026-12-14). Real confirms (delete a
  profile, scuttle) use `ConfirmDialog`.
- **Search boxes** have a faint X that clears them (2026-12-13). A dropdown keeps showing the choice made, not "pick a matter...".
- **The browser must not steal keys:** Ctrl shortcuts (Ctrl+W once closed the game) are blocked by the `.jslib`, F1-F10 by the page
  (AGENTS.md); Alt+F4 still works. Esc leaves full screen in a browser, so every menu Esc opens can also be reached by a button.

## Main menu (`Game/Menu/MainMenu.cs`, scene `Assets/Scenes/MainMenu.unity`)
- **Asked for:**
  - a basic main menu with New Game, Continue, Settings and About (2026-12-19), the buttons on the left;
  - "STARDUST" floating at the top in the sun's textures (`MenuTitle`; the letters glow like a star);
  - vignettes behind it (VIGNETTES.md).
- **Continue:**
  - lists the save profiles; a corrupt or outdated one is greyed out with what's wrong in yellow;
  - rename and delete ask first; each row has Export and shows the save's size;
  - Open in Explorer and Import save buttons;
  - below the saves, "Autosaves and quicksaves" (2026-12-24): up to 5 of each, newest first, named "<save>-autosave 2", with Load, Export and Delete (SAVES.md).
- **New Game** makes a profile (`Profiles.CreateProfile`) with the start picker (FIRSTHOUR.md).
- **About** says what the game is and credits every pack (`MainMenu.Credits`).
- **Loading** a game and leaving one: `LoadingScreen`, in the look of the web page's loading screen (PERFORMANCE.md 3.1).
- **The scene** holds only a camera, the sky and this component; everything else is built in code.
- **Profiles** (`Core/Saves/SaveProfiles`, `Game/Menu/Profiles.cs`):
  - each game is `Profiles/<id>/` with a small `profile.json` for the list;
  - nothing deletes a save: a deleted profile moves to `Profiles/_deleted`, and a replaced file keeps a `.bak`.
- **Save transfer** (`SaveTransfer`, `Core/Saves/SaveArchive`; 2026-12-19): one `.stardust` file.
  - Desktop: export to an Exports folder and open it; import with the system Open dialog.
  - Web: export is a browser download, import uses the browser's file picker (`StardustSaves.jslib`).
  - Only transfer packs anything; normal saves aren't zipped.

## The Operations window (J or a tap of Tab; `Game/Crafting/CraftingWindow*.cs`)
- **Name:** it was the crafting window, renamed when Jobs joined (2026-12-19).
- **Tabs:**
  - **Make:** orders (drag to reorder), stock rules, and recipes with what the cargo can make;
  - **Parts:** every part by tier, with buy and sell at a Trade station, its blueprint (bought at a Quest station, in its own window; the Jobs tab's finder says where, since 2026-12-23), and making it; Scrap (2026-12-22) returns all of the recipe's matter,
    anywhere, all or nothing (`Core/Crafting/PartScrap.cs`);
  - **Machines:** Manual and Auto Factories and crafting machines;
  - **Cargo:**
    - the whole storage network, with rates, value, selling and buying (1/10/100/All), and ejecting as chips;
    - at a trader, items not sold there are listed last, and an item nobody buys shows 0 cr in red;
    - the Transport block takes the place of Used By (2026-12-21), and Used By is listed under it for every matter (2026-12-22);
    - right-clicking a matter offers Archives;
    - Creative (End) buys for free;
    - a part has Scrap 1/10/100/All (2026-12-22), each asking first (`Player.TryScrapParts`);
    - Keep in Reserve (2026-12-22): an amount per matter for each ship, saved with the ship (`CargoReserves`; ask `VesselRecord.ReserveOf`). A
      ship that burns Propellant and has a bay keeps 100 of it until the player chooses. The page has a row for each ship that shares the
      storage. "Sell all but reserves" obeys the sum, and also keeps what accepted jobs still need; the other sales, Transport drones and
      harvest orders ignore reserves. Docked ships fill theirs from each other: FLEET.md, Docking;
  - **Scan:** the Sensor Array's pulse for one matter (1 MJ at 100 kW);
  - **Archives:** every matter and part, searchable, and how to get each; worked out from the game's tables, formulas rather than per-tier
    lists. Alt+click a part on a ship, or a matter, to open its page;
  - **Jobs:** the jobs taken, what the Quest stations nearby offer, a jobs history (accepted and finished times, promised and paid reward), and the
    blueprint finder. Quest stations and their own window (T when docked, `QuestPanel`): QUESTSTATIONS.md;
  - **Settings:** a button that opens the settings menu.
- **Remembered:** the last tab and the cargo sort (`CraftingPrefs`), and the Fleet menu's tab and ship per game (`FleetPrefs`), through `Prefs`.
- **Tab looks (2026-12-14):** tabs have borders, are evenly spaced and are aligned.

## Settings (`Game/Settings/`; Esc, or the Operations window's Settings tab)
- **The engine:** Kamgam's Settings Generator (chosen 2026-12-19 over Ilumisoft for the web build) keeps and applies the values in
  `GameSettings`, saved through `Prefs` (PlayerPrefs; `settings.json` in a web build). `SettingsMenu` draws them in the game's own uGUI.
- **Pages:**
  - **General:** HUD bar at the bottom (on by default), Original part models (off; ship parts and the engine site's buildings, PARTSTYLE.md), First Hour goals (show and skip), Music every (2-30 min), Dying sun debug buttons (`SettingsMenu.Sun.cs`, in a game with Creative mode on), Collect garbage early (web);
  - **Keys:** a list of every control, read from the live bindings;
  - **Graphics:** quality, render scale, MSAA, shadows and Fine shadows, Glow (a strength and a switch) and Bounced light, the seven rock and ice switches (`BodyLook`), full screen;
  - **Audio:** master, ambience and music volume, and the audio history (NOISELIBRARY.md);
  - **Controls:** mouse feel (`ControlPrefs`) and the rebindable keys (`KeyBindings`; the "Ship", "Windows and map" and "Build mode" maps).
    A chord keeps its Ctrl and rebinds the other key. Two keys clash only when both work at the same time (`Core/Settings/KeyClash.cs`): a
    new Ship action that does nothing in build mode goes in its `FlightOnly` list.
- **Picture effects** (2026-12-25, `PictureEffects`), each with its own switch, from three Kronnect packs (ASSETINVENTORY.md). Costs: PERFORMANCE.md, Findings.
  - **Glow** (Beautify 3): on everywhere. **Fine shadows** (Umbra): on everywhere. **Bounced light** (Radiant): on for the web, off for desktop (the user, 2026-12-25).
  - **Too slow for them** (web only, `GraphicsOptimizer`, rule and numbers in `FrameRateWatch`): in the first two minutes in a game, 4 s in a row below 30 fps (the user, 2026-12-25; it was 57) shows "Optimizing Graphics", and 5 frames later all three go off,
    saved. 57, not 60, because a healthy game on a 60 Hz screen measures 59. The 5 s after loading or being away are not judged. It acts once: an effect the player puts back on stays on.
    Reset to defaults on the Graphics page lets it watch again from the next start.
  - Both renderers (`PC_Renderer`, `Mobile_Renderer`) hold the three features; menu Stardust/Set Up Picture Effects puts them back. The camera's own post-processing stays off: turning it on changes the whole look.
  - **The editor writes to three settings files by itself**, once each time an effect pack is added or a part of Beautify is switched on or off: `DefaultVolumeProfile.asset` (Unity adds every
    installed effect to it, switched to neutral values) and both renderers (Beautify clears the textures of what `BeautifyStrip` leaves out). Commit the result with that change; it then stays put.
  - The nebula is up to ten times white, so it would glow over everything. `SkyCap.shader` holds the sky at white while Glow is on. The sky writes a depth near 0.95 of the far plane, so the cap sits
    at 0.9: solid things must be drawn nearer than that (`MostDrawFraction` is 0.8).
  - The map's camera and the part pictures' camera sit on layers 31 and 30, which the features skip. A new camera that must stay plain goes on one of them.
  - A sun made after a scene has loaded calls `PictureEffects.LightSuns`.
- **Game feel** (2026-12-25, `Assets/Scripts/Game/Juice`), three settings: Bounces and bursts, Camera shake (0 to 150%), Screen flashes. No confetti (the user, 2026-12-25). Built on Feel's springs (More Mountains, ASSETINVENTORY.md).
  - `Juice` has one method for each thing that happens (Docked, PartLost, Crash, Jump, Recoil, Celebrate, Warning, HoldFull...); a new spot gets a call there. It never touches forces or time.
  - `JuiceRig` puts sizes on last thing in the frame and takes them off at the start of the next, so HudArranger never sees or saves a window's bounce. The screen glow is a canvas at order 9, under the HUD.
  - `JuiceCamera` tips and widens the view only while the camera draws, so aiming, the HUD's markers and HyperdriveFx never see it (markers stay still while the view kicks).
  - Feel's own post-processing shakers can't work here: the camera's post-processing is off.
  - Every `Ui.Button` has a `JuiceButton`. A window pops in and plays its sound by itself (`WindowFrame.NoteShown`).
  - Credits (`HudStrip.Credits.cs`) count to their new value, with the change on a small plate that rises off the strip.
- **Changes** apply and save at once, and each page has Reset to defaults.
- **Esc:** the map, build mode, a part panel, an open dropdown or a text field get Esc first.
- **Tests:** settings are PlayerPrefs, which Dev Saves doesn't move. Put back anything a test changes (AGENTS.md).

## HUD
- **Keys named on screen** come from the live bindings (`KeyBindings.KeyText`), never written into the text.
- **Anything hard to undo** takes two clicks on its button (`Ui/ConfirmClick.cs`): sell all, Abandon job, delete from the catalog.
- **The strip** (`Hud/HudStrip.cs`, filled by `GameHud.Strip.cs`; chosen 2026-12-19):
  - one bar with credits, hold, power (a battery-shaped bar with a segment per battery), fuel, heat, speed and rank;
  - it sits at the bottom by default, or at the top (Settings > General);
  - Rad On, the heat view and Assist are clickable;
  - speed turns yellow above the crash speed;
  - the job tracker sits under it (or above it at the bottom), with a centred toast for events.
- **The ship's class** sits above the build menu, not in the strip (2026-12-21).
- **Canvas order:**
  - the HUD is 10, the strip 11, part panels 12, the map 12-15, windows 15-30;
  - the map hides every overlay canvas under 15.
- **The hold drawer** (`Hud/HoldDrawer*.cs`): a HOLD tab on the right edge (P) that slides out the credits, a grid of matter squares, a row
  per matter and the Send strip (no total value: the user, 2026-12-25).
  - Send queues while the bays cool (FLEET.md); the queue is listed under the buttons, with an X on each, Clear, and the wheel. The drawer grows downward by it (`queueHeight`);
  - In the Send strip, the wheel scrolls targets and matters;
  - clicking a square picks its matter, and hovering one shows its name (and, with docked ships sharing the hold, how much each ship holds);
  - it sends with a docked ship's Transport bay when the flown ship has none ready, and names that ship (FLEET.md);
  - Organic Goo's squares swirl green and black (`GooLook`).
- **Markers:**
  - station and fleet markers;
  - a Clearing job's green squares (`JobMarkers`);
  - the First Hour marker;
  - **every marker is a waypoint** (`Hud/Waypoints.cs`, 2026-12-22): a new kind of marker reports through a `WaypointSource` every frame (also
    while the map is open) and draws only when its waypoint is `Drawable` (the player's own hides the automatic one on the same thing). A right-click tap on one opens `WaypointMenu` (canvas order 35).
- **Drawing the eye** (2026-12-24): `UiPulse.Glow` (once) and `UiPulse.Keep` (while something wants it) put a glowing square round a control. The First Hour finds
  its controls by `GuideTag` (FIRSTHOUR.md).
- **Notes that must be read** use `HudStrip.Toast(..., clickToDismiss: true)`: they stay their whole time and go when clicked.
- **A click on a matter in the hold drawer** opens the Cargo tab with it picked (`CraftingWindow.OpenCargo`).
- **Asking for a name in the game:** `ConfirmDialog.Prompt`. It blocks the ship's keys, and Esc cancels it. Anything else that reads Esc checks
  `ConfirmDialog.UsesEscape`.
- **The HUD's own texts** (the user, 2026-12-25: the old plain font looked outdated): `GameHud.Look.cs` gives every text on the HUD canvas the UI font at start, so a text the scene
  builder adds needs nothing, and puts cards behind the prompt and the target readout. Build mode's stats are a window (`GameHud.BuildStats.cs`): a labelled row for each
  figure in plain words, no centre of mass numbers (the ball in the world shows it).
- **Low power** (the user, 2026-12-25): draining under 25%, and again under 5%, the power section pulses red and orange for 5 s with LOW POWER over it (`HudStripRules.PowerWarningAfter`, `HudStrip.WarnPower`).
- **The ASSIST chip pulses** while assist only brakes the ship from above the collision speed (`ShipFlight.AssistBraking`), to encourage switching it off to coast. Only after a second with no thrust or brake key (2026-12-25).
- **Every window closes with the same X** in its top right corner: `Ui.CloseButton` (2026-12-25), never a "Close" button.
- **A matter scan closes Operations** when it lets its pulses go, so the player sees them (`PulseCloses`, 2026-12-25).
- **Say Tab, not J, for Operations** in every hint and button. Opening Operations closes the Quest station's window, which is drawn over it.
- **"Currently crafting 53%"** with a bar is under EACH TAKES in the Parts tab (`MakingNow`).
- **Aim marks** (the user, 2026-12-25): the Sensor Array has its own teal diamond, beam (`Ship/SensorBeam.cs`) and scan card (`GameHud.Sensor.cs`); with one at work the Towing tether's
  mark is only a target point with its keys. `AimCards` (pure) keeps the two cards apart and on the screen: put a new aim readout through it.
- **The tools bar** (2026-12-23; MMO-style buttons on the strip's edge): `Hud/ToolsBar.cs` draws, `GameHud.Tools.cs` decides, `ToolsBarRules` and
  `ToolIconShapes` are pure. A new tool needs a `ToolSlot`, its shape, and its cases in `GameHud.Tools.cs`. The buttons aren't uGUI Buttons on purpose:
  a clicked one would stay selected, and Space would press it again.
- **Other panels:**
  - F1 is the changelog and the message history (`ChangelogPanel`, two tabs; 2026-12-22):
    - the text is made as you scroll and dropped on closing, or it holds 51 MB (2026-12-25), so it always opens at the top;
    - lines added since the player last played are marked NEW (`Prefs`, `Stardust.ChangelogSeen`);
    - Messages keeps the last 50 in memory, for one game at a time (`MessageLog`). It is fed by the toasts, `ShipAssembly.Announce`, the
      hyperdrive and the centre warnings; a new way of showing a short message records there too;
  - F3 is the performance panel, on by default;
  - F4 is the memory census (PERFORMANCE.md), and F5 the quicksave (SAVES.md). Both are fixed keys, as F1 and F3 are.

## The Celestial Engine's window (`Game/Engine/EnginePanel*.cs`; T while docked at the site)
- Pages: Project (sections, and handing matter over), Contracts, Vault, Works. Built like the Exchange panel (canvas order 17, closes with Esc or on leaving).
- Rows are pooled (`LineList`, `Line`) and refilled four times a second; a text or button is only touched when it changed. New pages use them too.

## The Quest station's window (`Game/Stations/QuestPanel*.cs`; T while docked at one, 2026-12-23)
- The standing across the top; then three columns: jobs, blueprints, and the picked blueprint's details. Built like the Exchange panel (canvas order 17).
- All its business (offers, handing in, prizes, the target) is `QuestDesk`'s, shared with the Jobs tab: change it there, not in the window.
- The part's picture is `PartPicture`: the prefab drawn once into a texture on layer 30, with the star's light off for that one call. Use it for any
  other window that wants to show a part.
- **A button that can't be used looks grey** (the user, 2026-12-23): `Ui.GreyButton`, which `Ui.Button` and `FleetUi.MakeButton` make, dims as a whole
  whenever `interactable` is false. Never dim one by hand.

## Part panels and build mode
- **Part panels** (`Game/Panels/`):
  - a quick right-click on any live ship's part opens its panel (holding the button still steers). What the tap opens, in order: panels and markers, a ship's part,
    the engine site, then the asteroid, moon, planet, giant, comet or star behind (2026-12-24, `MapScreen.BodyUnder`; MAP.md);
  - several can be open; each follows its part, drags by its title, and closes with X or Esc;
  - rows are Section, Readout, Toggle, Button, Choice and Dynamic, added by the ship's `IPartPanelSource` components;
  - with two bays or two batteries open, the Transfer section moves matter, finished parts or charge between them (`PartTransfers`), crossfeed on or off.
- **Building on docked ships** (2026-12-25): the ship under the cursor is the one built on (`ShipBuildMode.EditedAssembly`, steadied by `SteadyPick`). It can't change during a lock, a paste, a hold
  on X or a camera drag. New build-mode code uses the edited ship, not the flown one, and hangs what it draws under a `Frame`. Undo goes over the whole group in time order (`GroupHistory`).
- **Build mode's catalog** (B, `Game/Ship/BuildCatalog.cs`; 2026-12-13):
  - a window on the left with search, a Have only filter, group chips, and part cards showing how many you have at the chosen tier;
  - the picked part's stats, recipe, and Place / Make / Buy; the buy button says when the station has none in stock;
  - the camera shifts so the ship sits in the free space;
  - Creative (End, works anywhere) shows every part as free;
  - the 1-0 keys no longer pick parts (they pick tools now; some code comments still say otherwise), and a category can hold more than 10;
  - a 3D arrow at the top shows the ship's forward and up, and a checkered ball and a purple arrow show the centre of mass and thrust.

## Known issues
- **The web full-screen bug:** "a menu doesn't show until I leave full screen". `ScreenWatch` logs screen and menu changes to catch it,
  and no export has caught it yet.
