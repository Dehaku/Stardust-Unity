# Quest stations: jobs, standing and blueprints

Read this before changing a Quest station, its jobs, its blueprints or its window. The user approved these ideas on 2026-12-23.

## What the user decided
- **Quest stations are for parts and blueprints.** They no longer ask for a body by themselves (the user, 2026-12-25: "Remove the automatic body quests"); whole bodies go to the Mining station. Bulk matter stays with the Celestial Engine's council contracts.
- **Standing** (a level per station) comes from job points, not Mass. Every kind of job gives some, bigger jobs give more, and one job never skips a level.
- **A few good jobs buy a T2 blueprint**: pay grows with standing.
- **Craft orders** count only parts the player's own Factories finished after taking the order (no buying and reselling), and pay 2x the parts' price.
- **Jobs pay blueprints of T1 and T2 only**, and one T3 at the end of a chain.
- **The home station's stock is fixed** in every game, has the Factory, and its locked rewards are hand-picked.
- Buttons that can't be used look greyed out.
- **First Hour games** (2026-12-24): job chains and craft orders wait until the player has made a part (`PlayerState.ChainsHeldBack`, `CraftHeldBack`); a First Hour
  hidden in Settings holds nothing back. Clearing jobs show their bodies from the start, and a finished job's note stays 30 s or until clicked.

## The rules (Stardust.Core, tested in `QuestStationTests`, `BlueprintStockTests`, `JobsTests`)
| What | Where | Numbers |
|---|---|---|
| Levels | `StandingRules` | Newcomer, Known, Trusted, Partner, Ally at 0, 3, 9, 20, 40 points |
| Points for a job | `StandingRules.PointsFor` | 1, or 2, 3, 4 when it is worth 400, 2,000, 8,000 cr |
| Locked blueprints (T3, T4, T5) | `StandingRules.SlotLevels` | open at levels 2, 3 and 5 |
| Discount on blueprints | `StandingRules.Discount` | 3% a level above the first |
| Pay by level | `StandingRules` | Delivery 2x to 6x the matter's price and up to 8 times as big; Clearing up to 12x |
| Offers | `QuestOffers` | JobRules makes the first level's; seeded by station and jobs done, so they never reroll by themselves |
| Themes | `StationThemes` | Mining, Power, Propulsion, Industry, from the station's id; most stock, craft orders and prizes keep to it |
| Rare finds | `BlueprintStock` | 15% of stations 400 km or more from home sell a T5, open from the start |
| Chains | `QuestOffers` | from level 2: Delivery, craft order, big Delivery, then pick one of three blueprints (one is T3 from level 3) |

- **A blueprint job** is 1.5 times as big and pays the blueprint instead of credits. If the player owns it by then it pays its credits after all.
- **The target blueprint** (`StationBook.Target`): that station's jobs pay it when they can (T1, T2), its chain always offers it (up to T3), and while it is
  still locked there every job gives one point more.
- **New job kinds** go at the end of `JobKind` (saved as numbers). `ActiveJob.Task` is the work wanted now: a chain's is its current step's. Ask for `Task`,
  not `Kind`, when what matters is the work.
- **Parts made** are told by `CraftingBay.PartMade` (every ship's Factories) and `EngineProject.PartMade` (the planet's Works), to `JobLog.NotePartMade`.
- **What a finished job gives** happens in one place, `PlayerState.OnJobDone`: standing, the blueprint, and news lines the game shows (`QuestDesk.Tell`).
  Say that a job is finished only through `QuestDesk.TellDone` / `ShowDone`.
- **Saves:** standing, visited stations and the target are in `StationBookData` (`quests`, `target*`). A save from before (`questsSaved` false) gets a point for
  every job done, and keeps the locked blueprints its handed-in Mass had opened.

## The game side
- `Stations/QuestDesk.cs`: all the business (take, hand in, choose, target), used by both windows. Change it there, not in a window.
- `Stations/QuestPanel*.cs`: the station's own window, T when docked.
- Operations' Jobs tab (`CraftingWindow.Jobs.cs`): every taken job, nearby offers, history, and the blueprint finder (`CraftingWindow.Blueprints.cs`), which
  knows only the stations the player has docked at.
- The map shows each Quest station's theme; the job tracker on the HUD has a line for the target blueprint.
- A part added to the game that can be made goes into a theme in `StationThemes` (a test fails otherwise).
