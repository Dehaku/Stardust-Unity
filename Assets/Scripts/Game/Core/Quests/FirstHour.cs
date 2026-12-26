using System;
using System.Collections.Generic;

/// <summary>How a new game starts (the New Game page's three choices). Saves made before the choice existed have no First Hour at all.</summary>
public enum StartKind
{
    /// <summary>Grinder 1, Clamp 1, Clamp 2 and Tug 1 docked together: a parked grinder that the Clamp ships bring rocks to; the Tug moves the group. The player starts flying the Tug.</summary>
    Standard = 0,
    /// <summary>One small drill ship and 100 credits: a challenge, with no First Hour.</summary>
    Nothing = 1,
    /// <summary>Standard's four, two drill ships already harvesting into the grinder's Transport bay, and a big ship with a tier 3 Warp Drive.</summary>
    Fleet = 2,
}

/// <summary>What the New Game page says about each start.</summary>
public static class StartKinds
{
    public static readonly StartKind[] Menu = { StartKind.Nothing, StartKind.Standard, StartKind.Fleet };

    public static string Title(StartKind k) => k switch
    {
        StartKind.Nothing => "Start from (Almost) Nothing",
        StartKind.Fleet => "Fleet",
        _ => "Standard",
    };

    public static string Blurb(StartKind k) => k switch
    {
        StartKind.Nothing => "A challenge: one small drill ship, 100 credits and no First Hour to guide you. Everything else you earn.",
        StartKind.Fleet => "The Standard four, two drill ships already harvesting for your grinder, and a big ship with a tier 3 Warp Drive.",
        _ => "A grinder ship, two Clamp ships to bring it rocks and a Tug to move them all, docked together. Recommended.",
    };

    /// <summary>Whether a game with this start gets the First Hour. (Almost) Nothing is the challenge start, without one (the user, 2026-12-25).</summary>
    public static bool HasFirstHour(StartKind k) => k != StartKind.Nothing;

    /// <summary>A saved number back to a start (anything unknown is Standard).</summary>
    public static StartKind FromInt(int v) => v == 1 ? StartKind.Nothing : v == 2 ? StartKind.Fleet : StartKind.Standard;
}

/// <summary>What a First Hour goal waits for.</summary>
public enum FirstHourGoal
{
    /// <summary>A ship with clamps is not docked to a grinder's group, whoever flies it.</summary>
    Undock,
    /// <summary>The flown ship holds a body, in its own clamps or with its tractor beam.</summary>
    Tow,
    /// <summary>A body in a ship's clamps is beside a grinder (docked or not).</summary>
    ClampAtGrinder,
    /// <summary>Target Mass ground by any of the player's grinders since the goal began.</summary>
    Grind,
    /// <summary>Target credits earned by selling matter since the goal began (at least 1).</summary>
    Sell,
    /// <summary>A ship has the Fetch asteroids order.</summary>
    FetchOrder,
    /// <summary>A grinder is anchored.</summary>
    Anchor,
    /// <summary>Target jobs accepted at quest stations since the goal began.</summary>
    AcceptJob,
    /// <summary>The Electrolysis blueprint is owned.</summary>
    BuyBlueprint,
    /// <summary>The flown ship is within Target km of the home planet's surface.</summary>
    VisitHome,
    /// <summary>The Sensor Array and the Drill the council gave the matter for are made (CouncilGift).</summary>
    MakePart,
    /// <summary>The Celestial Engine's Survey camp stands (Target: the Mass it takes, for the count on the tracker).</summary>
    SurveyCamp,
    /// <summary>A Factory, a Fabricator and an Assembler are owned, held or built.</summary>
    BuyMachines,
    /// <summary>All three are built on the player's ships.</summary>
    BuildMachines,
    /// <summary>A Sensor Array and a Drill were built since the goal to craft them began, on any ship.</summary>
    BuildGift,
    /// <summary>Every flight control on the checklist (FlightControl) was used once.</summary>
    Controls,
    /// <summary>An Electrolysis stands built on a ship.</summary>
    BuildElectrolysis,
    /// <summary>A Sensor Array's scan pulse for Silicon went out.</summary>
    ScanSilicon,
    /// <summary>Target Mass of Oxygen is in the ships' holds, or was at once.</summary>
    GetOxygen,
    /// <summary>The player flies a ship with mooring clamps.</summary>
    PilotClamp,
}

/// <summary>What the First Hour keeps the HUD's markers off until it is about them (FirstHour.Shows).</summary>
public enum FirstHourSight { TradeStation, QuestStation, OtherStation, Derelict, Comet, World, Engine }

/// <summary>The flight controls the checklist asks for, as bits.</summary>
[Flags]
public enum FlightControl
{
    None = 0,
    Forward = 1, Left = 2, Back = 4, Right = 8,
    Up = 16, Down = 32,
    RollLeft = 64, RollRight = 128,
    /// <summary>The camera's button held: looking round the ship.</summary>
    Look = 256,
    /// <summary>The steering button held: turning the ship.</summary>
    Steer = 512,
    All = 1023,
}

/// <summary>One step of the First Hour. Hints may name keys as {Action} (an input action of the Ship or Hud map); the game puts the bound key there.</summary>
public sealed class Goal
{
    public readonly FirstHourGoal Kind;
    public readonly double Target;
    public readonly string Chapter, Title, Hint;
    public readonly int Reward;

    public Goal(string chapter, FirstHourGoal kind, double target, int reward, string title, string hint)
    {
        Chapter = chapter; Kind = kind; Target = target; Reward = reward; Title = title; Hint = hint;
    }

    /// <summary>The goal counts something up to Target (a progress bar), rather than waiting for a state.</summary>
    public bool Counts => Kind == FirstHourGoal.Grind || Kind == FirstHourGoal.Sell || Kind == FirstHourGoal.AcceptJob || Kind == FirstHourGoal.GetOxygen || CountsNow;
    /// <summary>What it counts is how things are now (FirstHour.Now), not a running total.</summary>
    public bool CountsNow => Kind == FirstHourGoal.SurveyCamp || Kind == FirstHourGoal.BuyMachines || Kind == FirstHourGoal.BuildMachines || Kind == FirstHourGoal.MakePart || Kind == FirstHourGoal.BuildGift || Kind == FirstHourGoal.Controls;
}

/// <summary>
/// What the game knows this update, for the First Hour. States are as they are now; the counters (…Delta) are what happened since the last update
/// (the game keeps its own running totals and passes the difference, so nothing here depends on a session's totals).
/// </summary>
public struct FirstHourFacts
{
    public bool FlownTowing, GrinderHolding, AnyFetchOrder, AnyAnchored;
    /// <summary>The flight controls used since the last update.</summary>
    public FlightControl Flown;
    /// <summary>A ship with mooring clamps is free of every grinder (not docked to its group).</summary>
    public bool ClampLoose;
    /// <summary>A ship holds a body in its clamps close beside a grinder.</summary>
    public bool RockAtGrinder;
    /// <summary>The flown ship's own mooring clamps (or another clamp ship's) hold a body.</summary>
    public bool FlownClamping;
    /// <summary>The flown ship has mooring clamps.</summary>
    public bool FlyingClamp;
    public double MassGroundDelta;
    public long SalesDelta;
    public int JobsTakenDelta;
    /// <summary>The player's Factories finished one of these since the last update.</summary>
    public bool SensorMade, DrillMade;
    /// <summary>How many of the Factory, Fabricator and Assembler are owned (held or built), and how many are built: 0 to 3.</summary>
    public int MachinesOwned, MachinesBuilt;
    /// <summary>How many Sensor Arrays and Drills stand built on the player's ships.</summary>
    public int SensorsBuilt, DrillsBuilt;
    /// <summary>The Electrolysis blueprint is owned, one stands built, a scan pulse for Silicon went out.</summary>
    public bool ElectrolysisKnown, ElectrolysisBuilt, SiliconScanned;
    /// <summary>Oxygen in the holds of the ships near enough to be simulated.</summary>
    public double OxygenHeld;
    /// <summary>From the flown ship to the home planet's surface in km; negative when not known.</summary>
    public double HomePlanetKm;
    /// <summary>The Survey camp stands, and the Mass handed over for it so far.</summary>
    public bool SurveyDone;
    public double SurveyGiven;
}

/// <summary>The First Hour's goals for each start.</summary>
public static class FirstHourPlan
{
    public const string ChapterHome = "Bring it home", ChapterMachines = "Let the machines work", ChapterCraft = "Make your own", ChapterGlass = "What glass is made of", ChapterStar = "Our star is dying";

    static readonly double SurveyMass = EngineRules.Of(EngineSection.SurveyCamp).Mass;
    /// <summary>Oxygen enough for the Survey camp's Glass, with a little over.</summary>
    public const double OxygenTarget = 35;

    /// <summary>The goals from the first job on.</summary>
    static Goal[] Tail() => new[]
    {
        new Goal(ChapterMachines, FirstHourGoal.AcceptJob, 1, 200, "Take a job at a quest station",
            "Fly to the marked quest station, press {Interact} there, and Accept a job. Clearing nearby bodies is an easy first one."),
        new Goal(ChapterCraft, FirstHourGoal.BuyMachines, 3, 200, "Buy a Factory, a Fabricator and an Assembler",
            "Fly to the marked trade station and press {Interact}. The three are at the top of the 'Parts' tab in the Operations menu."),
        new Goal(ChapterCraft, FirstHourGoal.BuildMachines, 3, 200, "Build the three machines on your ship",
            "Press {BuildMode} to build. Pick each machine from the catalog and place it anywhere on the ship you fly."),
        new Goal(ChapterCraft, FirstHourGoal.MakePart, 2, 400, "Craft a Sensor Array and a Drill",
            "The council's materials are in your hold. Order one of each in the 'Parts' tab of the Operations menu ({Arrange}): your machines do the rest."),
        new Goal(ChapterCraft, FirstHourGoal.BuildGift, 2, 200, "Build the Sensor Array and the Drill",
            "Press {BuildMode}. The Sensor Array goes well on top of the ship, and the Drill at the front, facing ahead."),
        new Goal(ChapterGlass, FirstHourGoal.BuyBlueprint, 0, 300, "Buy the Electrolysis blueprint",
            "The engine will need glass, and glass needs oxygen. An Electrolysis makes it. Fly to the marked quest station, press {Interact} and buy its blueprint: it teaches your Factory the part."),
        new Goal(ChapterGlass, FirstHourGoal.BuildElectrolysis, 0, 200, "Build an Electrolysis",
            "Order an Electrolysis in the 'Parts' tab of the Operations menu ({Arrange}), then place it on your ship. A trade station sells them too."),
        new Goal(ChapterGlass, FirstHourGoal.ScanSilicon, 0, 200, "Scan for Silicon",
            "Glass is made of Silicon, Oxygen and Calcium. Scan for Silicon in the 'Scan' tab of the Operations menu ({Arrange}): the bodies that hold it answer with a green pulse."),
        new Goal(ChapterGlass, FirstHourGoal.GetOxygen, OxygenTarget, 300, "Get Oxygen from Water ice",
            "Drill or grind some Water ice: your Electrolysis splits it into Oxygen by itself. Scan for Water ice to find a body with it, or hunt a comet, which is mostly ice."),
        new Goal(ChapterStar, FirstHourGoal.VisitHome, 2, 500, "Visit the home planet",
            "Our star is dying, and this world needs a new one. Open the map ({Map}): it opens on the home planet. Press Align there, then fly to it."),
        new Goal(ChapterStar, FirstHourGoal.SurveyCamp, SurveyMass, 1000, "Build the Survey camp",
            "Order 300 Steel and 100 Glass in the 'Make' tab of the Operations menu ({Arrange}), then dock at the engine site on the home planet and hand them over. The Tug's Hyperdrive ({Hyperdrive}) makes the trip easier."),
    };

    static Goal[] With(params Goal[] first)
    {
        Goal[] tail = Tail();
        var all = new Goal[first.Length + tail.Length];
        first.CopyTo(all, 0);
        tail.CopyTo(all, first.Length);
        return all;
    }

    static readonly Goal[] standard = With(
        new Goal(ChapterHome, FirstHourGoal.Undock, 0, 50, "Undock Clamp 1 from Grinder 1",
            "Right-click the marked docking arm and press Undock this link."),
        new Goal(ChapterHome, FirstHourGoal.PilotClamp, 0, 50, "Take the controls of Clamp 1",
            "Right-click Clamp 1 and press Pilot, or pick it in the Fleet menu ({Fleet})."),
        new Goal(ChapterHome, FirstHourGoal.Controls, 10, 50, "Try the controls", FirstHourGuide.ControlsHint(FlightControl.None)),
        new Goal(ChapterHome, FirstHourGoal.Tow, 0, 100, "Grab a small rock with Clamp 1",
            "Any small rock will do; a close one is marked. Press {Clamp}, then slide against it, clamps first, until they take hold. They are on the ship's side, by the nose."),
        new Goal(ChapterHome, FirstHourGoal.ClampAtGrinder, 0, 150, "Bring the rock to Grinder 1",
            "Fly back to Grinder 1: its marker is blinking."),
        new Goal(ChapterHome, FirstHourGoal.Grind, 200, 200, "Feed the rock into Grinder 1",
            "Push the rock slowly into the grinder's open front, which is marked. Keep holding it and creep in: a rock held still, grinds faster."),
        new Goal(ChapterHome, FirstHourGoal.Sell, 1, 200, "Sell the ore from Grinder 1",
            "Open the HOLD tab on the right edge ({Hold}), click an ore's squares, and Send it to the trade station."),
        new Goal(ChapterMachines, FirstHourGoal.FetchOrder, 0, 150, "Order a Clamp ship to Fetch rocks",
            "Open the Fleet menu ({Fleet}), pick Clamp 1, press Fetch rocks, then choose Grinder 1. It feeds the grinder by itself."),
        new Goal(ChapterMachines, FirstHourGoal.Anchor, 0, 100, "Anchor Grinder 1",
            "Right-click the marked grinder and press Anchor this ship here. It grinds twice as fast, but can't fly until you release it."),
        new Goal(ChapterMachines, FirstHourGoal.Grind, 2000, 400, "Grind 2,000 Mass",
            "While Clamp 1 works, you can set Clamp 2 to Fetch too, or fly it yourself while you wait!"));

    /// <summary>The goals of a start, in order: none for a start without a First Hour. Fleet plays the Standard goals (it has the same ships).</summary>
    public static IReadOnlyList<Goal> For(StartKind kind) => StartKinds.HasFirstHour(kind) ? standard : Array.Empty<Goal>();

    /// <summary>Every goal's reward of a start, added up.</summary>
    public static int TotalReward(StartKind kind)
    {
        int sum = 0;
        foreach (Goal g in For(kind)) sum += g.Reward;
        return sum;
    }
}

/// <summary>The First Hour as saved in player.json. JsonUtility always makes this object, so Active says whether the game has a First Hour.</summary>
[Serializable]
public sealed class FirstHourData
{
    /// <summary>2 (2026-12-24): the Factory goal came in after the blueprint goal, so later steps moved up by one (FirstHour.StepOf).
    /// 3 (2026-12-25): the goals after the first job were made anew (machines, the council's gift, then the blueprint).
    /// 4 (2026-12-25): the controls came in after the undocking.
    /// 5 (2026-12-25): the Electrolysis, the Silicon scan and the Oxygen came in between the blueprint and the home planet.
    /// 6 (2026-12-25): taking Clamp 1's controls came in after the undocking, and the council's last message (endShown).</summary>
    public const int Current = 6;
    public int version = Current;
    public bool active;
    public int start;
    public int step;
    public bool hidden;
    public bool introShown;
    /// <summary>The council's message at the end was read.</summary>
    public bool endShown;
    /// <summary>How far the current goal has counted (Mass, credits, jobs).</summary>
    public double progress;
    /// <summary>What the craft goal has seen made: 1 the Sensor Array, 2 the Drill.</summary>
    public int made;
    /// <summary>The flight controls used so far (FlightControl), for the controls goal.</summary>
    public int tried;
    /// <summary>Sensor Arrays and Drills that stood built when the craft goal began (-1: not yet read).</summary>
    public int sensorBase = -1, drillBase = -1;
    /// <summary>The council's gift for the craft goal was handed over.</summary>
    public bool gift;
    public int paid;
    /// <summary>The id of the rock placed near the start (FirstRock), empty for none.</summary>
    public string rock;
}

/// <summary>
/// The First Hour questline (plain C#, tested in EditMode): an ordered list of goals for the chosen start, each paying a few credits. Only a game
/// started from the New Game page's start choice has one; older saves have none. The game reads the facts a few times a second and calls Advance;
/// what Advance completes, the game pays and announces.
/// </summary>
public sealed class FirstHour
{
    public StartKind Start { get; }
    public IReadOnlyList<Goal> Goals { get; }
    public int Step { get; private set; }
    public bool Hidden { get; set; }
    public bool IntroShown { get; set; }
    /// <summary>The council's message at the end was read (or the First Hour ended before there was one).</summary>
    public bool EndShown { get; set; }
    /// <summary>Credits paid out so far.</summary>
    public int Paid { get; private set; }
    /// <summary>The id (BodyId.Key) of the rock placed near the start for the first goals, or null.</summary>
    public string Rock { get; set; }
    /// <summary>How far the current goal has counted.</summary>
    public double Counted { get; private set; }
    int made, sensorBase = -1, drillBase = -1;
    /// <summary>The flight controls the controls goal has seen used.</summary>
    public FlightControl Tried { get; private set; }
    /// <summary>The council's gift (CouncilGift) has been handed over.</summary>
    public bool GiftGiven { get; set; }
    /// <summary>The craft goal has seen a Sensor Array, or a Drill, made.</summary>
    public bool SensorMade => (made & 1) != 0;
    public bool DrillMade => (made & 2) != 0;

    public FirstHour(StartKind start)
    {
        Start = start;
        Goals = FirstHourPlan.For(start);
    }

    public bool Done => Step >= Goals.Count;
    public Goal Current => Done ? null : Goals[Step];
    public int Count => Goals.Count;

    /// <summary>The saved First Hour, or null when the save has none (a game from before the start choice, or none was made), or its start no longer has one.</summary>
    public static FirstHour FromData(FirstHourData d)
    {
        if (d == null || !d.active || !StartKinds.HasFirstHour(StartKinds.FromInt(d.start))) return null;
        var f = new FirstHour(StartKinds.FromInt(d.start));
        f.Step = Math.Max(0, Math.Min(StepOf(d, f.Goals), f.Goals.Count));
        f.Hidden = d.hidden;
        f.IntroShown = d.introShown;
        f.EndShown = d.endShown || (d.version < 6 && f.Done);
        f.Counted = d.progress > 0 && !double.IsNaN(d.progress) ? d.progress : 0;
        f.made = d.made & 3;
        f.Tried = (FlightControl)d.tried & FlightControl.All;
        f.sensorBase = d.sensorBase;
        f.drillBase = d.drillBase;
        f.GiftGiven = d.gift;
        f.Paid = Math.Max(0, d.paid);
        f.Rock = d.rock;
        return f;
    }

    /// <summary>
    /// The saved step in today's list. Version 6 put taking the controls of Clamp 1 after the undocking: a game past the undocking goes on where it was. Version 5 put three goals after the blueprint: a game past it goes on where it was, without them. The controls goal came in with version 4: a game past the undocking goes on where it was, without it. Up to the first
    /// job every version has the same goals otherwise. Version 2 went on with blueprint, Factory part, home planet and
    /// Survey camp, and version 1 the same without the Factory part. A game that was at one of the first two starts the crafting goals from their beginning
    /// (what it already has completes at once), and the last two are where they were.
    /// </summary>
    static int StepOf(FirstHourData d, IReadOnlyList<Goal> goals)
    {
        if (d.version >= 6) return d.step;
        int step = d.version == 5 ? d.step : StepOf5(d, goals);
        return step >= IndexOf(goals, FirstHourGoal.PilotClamp) ? step + 1 : step;
    }

    /// <summary>The step of a save from before version 5 in version 5's list.</summary>
    static int StepOf5(FirstHourData d, IReadOnlyList<Goal> goals)
    {
        int step = d.version == 4 ? d.step : StepOf4(d, goals), blueprint = IndexOf5(goals, FirstHourGoal.BuyBlueprint);
        return step > blueprint ? step + IndexOf5(goals, FirstHourGoal.VisitHome) - blueprint - 1 : step;
    }

    /// <summary>Where a goal was in version 5's list, which had no PilotClamp.</summary>
    static int IndexOf5(IReadOnlyList<Goal> goals, FirstHourGoal kind) => IndexOf(goals, kind) - (kind == FirstHourGoal.Undock ? 0 : 1);

    /// <summary>The step of a save from before version 4 in version 4's list, whose last goals were the blueprint, the home planet and the Survey camp.</summary>
    static int StepOf4(FirstHourData d, IReadOnlyList<Goal> goals)
    {
        int moved = d.step >= IndexOf5(goals, FirstHourGoal.Controls) ? d.step + 1 : d.step;
        if (d.version == 3) return moved;
        int job = IndexOf5(goals, FirstHourGoal.AcceptJob) - 1; // where it was then
        if (d.step <= job) return moved;
        int past = d.step - job;                       // 1 blueprint, 2 Factory part, 3 home, 4 Survey camp, 5 done
        if (d.version < 2 && past >= 2) past++;
        return past <= 2 ? job + 2 : IndexOf5(goals, FirstHourGoal.BuyBlueprint) + Math.Min(past, 5) - 2;
    }

    static int IndexOf(IReadOnlyList<Goal> goals, FirstHourGoal kind)
    {
        for (int i = 0; i < goals.Count; i++) if (goals[i].Kind == kind) return i;
        return goals.Count;
    }

    /// <summary>No goal of this kind is the current one or still to come (true for all when the First Hour is done).</summary>
    public bool Passed(FirstHourGoal kind)
    {
        for (int i = Step; i < Goals.Count; i++) if (Goals[i].Kind == kind) return false;
        return true;
    }

    /// <summary>The goal of this kind is the current one or behind the player.</summary>
    public bool Reached(FirstHourGoal kind) => Step >= IndexOf(Goals, kind);

    /// <summary>
    /// Whether the HUD marks such things yet: each comes on with the goal that is about it, so the screen isn't full of markers that mean nothing
    /// so far (the user, 2026-12-25). JobTaken: a quest station's job was ever accepted.
    /// </summary>
    public bool Shows(FirstHourSight what, bool jobTaken) => Done || what switch
    {
        FirstHourSight.TradeStation => Reached(FirstHourGoal.Sell),
        FirstHourSight.QuestStation => jobTaken || Reached(FirstHourGoal.AcceptJob),
        FirstHourSight.OtherStation => jobTaken || Passed(FirstHourGoal.AcceptJob),
        FirstHourSight.Derelict => jobTaken || Passed(FirstHourGoal.AcceptJob),
        FirstHourSight.Comet => Reached(FirstHourGoal.GetOxygen),
        FirstHourSight.World => Reached(FirstHourGoal.VisitHome),
        FirstHourSight.Engine => Passed(FirstHourGoal.VisitHome),
        _ => true,
    };

    public FirstHourData ToData() => new FirstHourData
    {
        active = true, start = (int)Start, step = Step, hidden = Hidden, introShown = IntroShown, endShown = EndShown, progress = Counted,
        made = made, tried = (int)Tried, sensorBase = sensorBase, drillBase = drillBase, gift = GiftGiven, paid = Paid, rock = Rock,
    };

    /// <summary>How far the current goal is, 0 to 1 (a waiting goal: 0 until it is done).</summary>
    public double Fraction(in FirstHourFacts f)
    {
        Goal g = Current;
        if (g == null) return 1;
        if (g.CountsNow) return g.Target > 0 ? Math.Max(0, Math.Min(1, Now(g.Kind, f) / g.Target)) : 1;
        if (!g.Counts) return 0;
        return g.Target > 0 ? Math.Min(1, Counted / g.Target) : 1;
    }

    /// <summary>The current goal's count as text for the tracker ("120 / 200"), or null for a goal that waits for a state.</summary>
    public string ProgressText(in FirstHourFacts f, IFormatProvider culture = null)
    {
        Goal g = Current;
        if (g == null || !g.Counts || g.Target <= 1) return null;
        double have = g.CountsNow ? Now(g.Kind, f) : Counted;
        return Math.Min(have, g.Target).ToString("N0", culture) + " / " + g.Target.ToString("N0", culture);
    }

    /// <summary>How far a goal that counts the present is (Goal.CountsNow).</summary>
    public double Now(FirstHourGoal kind, in FirstHourFacts f) => kind switch
    {
        FirstHourGoal.SurveyCamp => Math.Max(0, f.SurveyGiven),
        FirstHourGoal.BuyMachines => Math.Max(f.MachinesOwned, f.MachinesBuilt),
        FirstHourGoal.BuildMachines => f.MachinesBuilt,
        FirstHourGoal.MakePart => (made & 1) + (made >> 1),
        FirstHourGoal.Controls => CountOf(Tried),
        FirstHourGoal.BuildGift => (SensorBuilt(f) ? 1 : 0) + (DrillBuilt(f) ? 1 : 0),
        _ => 0,
    };

    static int CountOf(FlightControl used)
    {
        int n = 0;
        for (int bits = (int)used; bits != 0; bits &= bits - 1) n++;
        return n;
    }

    /// <summary>How many Sensor Arrays and Drills stood built when the craft goal began (-1: not read yet).</summary>
    public int SensorBase => sensorBase;
    public int DrillBase => drillBase;

    /// <summary>A Sensor Array (a Drill) was built since the goal to craft them began.</summary>
    public bool SensorBuilt(in FirstHourFacts f) => sensorBase >= 0 && f.SensorsBuilt > sensorBase;
    public bool DrillBuilt(in FirstHourFacts f) => drillBase >= 0 && f.DrillsBuilt > drillBase;

    /// <summary>
    /// Adds this update's facts and completes every goal they finish (a state that already holds can finish several in a row). Completed goals are
    /// added to Completed in order; the caller pays each one's Reward (Paid already counts it) and announces it. Returns how many were completed.
    /// </summary>
    public int Advance(in FirstHourFacts f, List<Goal> completed)
    {
        int n = 0;
        bool first = true;
        while (!Done)
        {
            Goal g = Current;
            if (g.Kind == FirstHourGoal.MakePart || g.Kind == FirstHourGoal.BuildGift)
            {
                if (sensorBase < 0) sensorBase = Math.Max(0, f.SensorsBuilt); // kept from the craft goal to the building one: either can be built before the other is made
                if (drillBase < 0) drillBase = Math.Max(0, f.DrillsBuilt);
            }
            if (g.Kind == FirstHourGoal.Controls && first) Tried |= f.Flown & FlightControl.All;
            if (g.Kind == FirstHourGoal.MakePart) made |= (f.SensorMade ? 1 : 0) | (f.DrillMade ? 2 : 0);
            // The counters of this update count toward the goal that was current when they happened: only the first goal checked gets them.
            if (first) Counted += Delta(g.Kind, f);
            if (g.Kind == FirstHourGoal.GetOxygen && f.OxygenHeld > Counted) Counted = f.OxygenHeld; // the most there was: glass being made meanwhile takes none away
            first = false;
            if (!Met(g, f)) break;
            completed?.Add(g);
            Paid += g.Reward;
            Step++;
            Counted = 0;
            n++;
        }
        return n;
    }

    static double Delta(FirstHourGoal k, in FirstHourFacts f)
    {
        double d = k switch
        {
            FirstHourGoal.Grind => f.MassGroundDelta,
            FirstHourGoal.Sell => f.SalesDelta,
            FirstHourGoal.AcceptJob => f.JobsTakenDelta,
            _ => 0,
        };
        return d > 0 && !double.IsNaN(d) && !double.IsInfinity(d) ? d : 0;
    }

    bool Met(Goal g, in FirstHourFacts f) => g.Kind switch
    {
        FirstHourGoal.Undock => f.ClampLoose,
        FirstHourGoal.PilotClamp => f.FlyingClamp,
        FirstHourGoal.Tow => f.FlownTowing || f.FlownClamping, // either: games in progress were told to use a tractor
        FirstHourGoal.ClampAtGrinder => f.RockAtGrinder || f.GrinderHolding || f.MassGroundDelta > 0.0,
        FirstHourGoal.FetchOrder => f.AnyFetchOrder,
        FirstHourGoal.Anchor => f.AnyAnchored,
        FirstHourGoal.BuyBlueprint => f.ElectrolysisKnown,
        FirstHourGoal.BuildElectrolysis => f.ElectrolysisBuilt,
        FirstHourGoal.ScanSilicon => f.SiliconScanned,
        FirstHourGoal.VisitHome => f.HomePlanetKm >= 0 && f.HomePlanetKm <= g.Target,
        FirstHourGoal.SurveyCamp => f.SurveyDone,
        FirstHourGoal.BuyMachines => Now(g.Kind, f) >= g.Target,
        FirstHourGoal.BuildMachines => Now(g.Kind, f) >= g.Target,
        FirstHourGoal.MakePart => Now(g.Kind, f) >= g.Target,
        FirstHourGoal.BuildGift => Now(g.Kind, f) >= g.Target,
        FirstHourGoal.Controls => Now(g.Kind, f) >= g.Target,
        _ => Counted >= Math.Max(1, g.Target),
    };

    /// <summary>Skips the current goal without paying for it (the tracker's Skip): for a goal the player can't or won't do.</summary>
    public void Skip()
    {
        if (Done) return;
        Step++;
        Counted = 0;
    }
}
