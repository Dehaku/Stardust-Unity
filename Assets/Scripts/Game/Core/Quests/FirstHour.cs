using System;
using System.Collections.Generic;

/// <summary>How a new game starts (the New Game page's three choices). Saves made before the choice existed have no First Hour at all.</summary>
public enum StartKind
{
    /// <summary>Grinder 1, Clamp 1 and Tug 1 docked together: a parked grinder that Clamp 1 brings rocks to; the Tug moves the group. The player starts flying the Tug.</summary>
    Standard = 0,
    /// <summary>One small drill ship and 100 credits.</summary>
    Nothing = 1,
    /// <summary>Standard's three, two drill ships already harvesting into the grinder's Transport bay, and a big ship with a tier 3 Warp Drive.</summary>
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
        StartKind.Nothing => "One small drill ship and 100 credits. Everything else you earn.",
        StartKind.Fleet => "The Standard trio, two drill ships already harvesting for your grinder, and a big ship with a tier 3 Warp Drive.",
        _ => "A grinder ship, a Clamp ship to bring it rocks and a Tug to move them all, docked together. Recommended.",
    };

    /// <summary>A saved number back to a start (anything unknown is Standard).</summary>
    public static StartKind FromInt(int v) => v == 1 ? StartKind.Nothing : v == 2 ? StartKind.Fleet : StartKind.Standard;
}

/// <summary>What a First Hour goal waits for.</summary>
public enum FirstHourGoal
{
    /// <summary>The flown ship is not docked to another.</summary>
    Undock,
    /// <summary>The flown ship holds a body, in its own clamps or with its tractor beam.</summary>
    Tow,
    /// <summary>A ship with a grinder (or one docked with it) holds a body in its clamps.</summary>
    ClampAtGrinder,
    /// <summary>Target Mass ground by any of the player's grinders since the goal began.</summary>
    Grind,
    /// <summary>Target Mass harvested by any tool (drill, grinder, chips, beam) since the goal began.</summary>
    Harvest,
    /// <summary>Target credits earned by selling matter since the goal began (at least 1).</summary>
    Sell,
    /// <summary>A ship has the Fetch asteroids order.</summary>
    FetchOrder,
    /// <summary>A grinder is anchored.</summary>
    Anchor,
    /// <summary>Target jobs accepted at quest stations since the goal began.</summary>
    AcceptJob,
    /// <summary>A blueprint bought since the goal began.</summary>
    BuyBlueprint,
    /// <summary>The flown ship is within Target km of the home planet's surface.</summary>
    VisitHome,
    /// <summary>Target parts finished by the player's own Factories since the goal began.</summary>
    MakePart,
    /// <summary>The Celestial Engine's Survey camp stands (Target: the Mass it takes, for the count on the tracker).</summary>
    SurveyCamp,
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
    public bool Counts => Kind == FirstHourGoal.Grind || Kind == FirstHourGoal.Harvest || Kind == FirstHourGoal.Sell || Kind == FirstHourGoal.AcceptJob || Kind == FirstHourGoal.MakePart || Kind == FirstHourGoal.SurveyCamp;
}

/// <summary>
/// What the game knows this update, for the First Hour. States are as they are now; the counters (…Delta) are what happened since the last update
/// (the game keeps its own running totals and passes the difference, so nothing here depends on a session's totals).
/// </summary>
public struct FirstHourFacts
{
    public bool FlownDocked, FlownTowing, GrinderHolding, AnyFetchOrder, AnyAnchored;
    /// <summary>The flown ship's own mooring clamps hold a body.</summary>
    public bool FlownClamping;
    public double MassGroundDelta, MassHarvestedDelta;
    public long SalesDelta;
    public int JobsTakenDelta, PartsMadeDelta;
    /// <summary>Blueprint tiers owned, summed over every part (buying one raises it).</summary>
    public int BlueprintTiers;
    /// <summary>From the flown ship to the home planet's surface in km; negative when not known.</summary>
    public double HomePlanetKm;
    /// <summary>The Survey camp stands, and the Mass handed over for it so far.</summary>
    public bool SurveyDone;
    public double SurveyGiven;
}

/// <summary>The First Hour's goals for each start.</summary>
public static class FirstHourPlan
{
    public const string ChapterHome = "Bring it home", ChapterMachines = "Let the machines work", ChapterStar = "Our star is dying";

    static readonly double SurveyMass = EngineRules.Of(EngineSection.SurveyCamp).Mass;

    static readonly Goal[] standard =
    {
        new Goal(ChapterHome, FirstHourGoal.Undock, 0, 50, "Undock Clamp 1 from Grinder 1",
            "Clamp 1 fetches the rocks. Open the Fleet menu ({Fleet}), pick Clamp 1, press Pilot, then press {Dock} to undock it."),
        new Goal(ChapterHome, FirstHourGoal.Tow, 0, 100, "Grab a small rock with Clamp 1",
            "The clamps are on its left side, by the nose. Press {Clamp}, then slide left until they take hold of the marked rock."),
        new Goal(ChapterHome, FirstHourGoal.ClampAtGrinder, 0, 150, "Bring the rock back to Grinder 1",
            "Return to the grinder's right side and press {Dock} to dock Clamp 1 where it was. Its clamps hold the rock at the grinder's face."),
        new Goal(ChapterHome, FirstHourGoal.Grind, 200, 200, "Grind 200 Mass",
            "A rock held still by the clamps grinds at full rate. The drum takes a few seconds to spin up."),
        new Goal(ChapterHome, FirstHourGoal.Sell, 1, 200, "Sell your ore",
            "Open the hold drawer and Send the cargo to the trade station through Grinder 1's Transport bay."),
        new Goal(ChapterMachines, FirstHourGoal.FetchOrder, 0, 150, "Order Clamp 1 to Fetch rocks",
            "Open the Fleet menu ({Fleet}) and Pilot Tug 1 again, then give Clamp 1 the Fetch rocks order for Grinder 1."),
        new Goal(ChapterMachines, FirstHourGoal.Anchor, 0, 100, "Anchor Grinder 1",
            "Undock Tug 1 ({Dock}): a grinder docked to another ship can't anchor. Then Pilot Grinder 1 and turn on Anchor in its grinder's panel. It works twice as fast, but can't fly."),
        new Goal(ChapterMachines, FirstHourGoal.Grind, 2000, 400, "Grind 2,000 Mass",
            "Keep it fed: bring rocks in with Clamp 1's clamps, or leave it on Fetch for the small ones. Bigger rocks grind longer."),
        new Goal(ChapterMachines, FirstHourGoal.AcceptJob, 1, 200, "Take a job at a quest station",
            "Quest stations pay well for bodies and deliveries. Dock at one and press {Interact}, or look in the Jobs tab ({Crafting})."),
        new Goal(ChapterMachines, FirstHourGoal.BuyBlueprint, 0, 300, "Buy a blueprint at a quest station",
            "With a blueprint, a Factory can make that part. Dock at a quest station and press {Interact}. Some of its jobs pay a blueprint too."),
        new Goal(ChapterMachines, FirstHourGoal.MakePart, 1, 400, "Make a part in a Factory",
            "The trade station sells a Factory, a Fabricator and an Assembler: add them in build mode ({BuildMode}). Then order a Hull in the crafting window ({Crafting}); you know its blueprint."),
        new Goal(ChapterStar, FirstHourGoal.VisitHome, 2, 500, "Visit the home planet",
            "Our star is dying, and this world needs a new one. Open the map ({Map}) and fly to the home planet."),
        new Goal(ChapterStar, FirstHourGoal.SurveyCamp, SurveyMass, 1000, "Build the Survey camp",
            "Make 300 Steel and 100 Glass in a Fabricator, then dock at the engine site on the home planet and hand them over. It is the first piece of the Celestial Engine."),
    };

    static readonly Goal[] nothing =
    {
        new Goal(ChapterHome, FirstHourGoal.Harvest, 100, 50, "Drill 100 Mass",
            "Fly up to a rock and hold {Fire} to drill it. What you drill goes into your hold."),
        new Goal(ChapterHome, FirstHourGoal.Sell, 1, 150, "Sell your ore at the trade station",
            "Fly to the trade station and sell your cargo there."),
        new Goal(ChapterHome, FirstHourGoal.Harvest, 1000, 300, "Drill 1,000 Mass",
            "Bigger rocks hold more. Watch your hold: a full hold stops the drill."),
        new Goal(ChapterMachines, FirstHourGoal.AcceptJob, 1, 200, "Take a job at a quest station",
            "Quest stations pay well for bodies and deliveries. Dock at one and press {Interact}, or look in the Jobs tab ({Crafting})."),
        new Goal(ChapterMachines, FirstHourGoal.BuyBlueprint, 0, 300, "Buy a blueprint at a quest station",
            "With a blueprint, a Factory can make that part. Dock at a quest station and press {Interact}. Some of its jobs pay a blueprint too."),
        new Goal(ChapterMachines, FirstHourGoal.MakePart, 1, 400, "Make a part in a Factory",
            "The trade station sells a Factory, a Fabricator and an Assembler: add them in build mode ({BuildMode}). Then order a Hull in the crafting window ({Crafting}); you know its blueprint."),
        new Goal(ChapterStar, FirstHourGoal.VisitHome, 2, 500, "Visit the home planet",
            "Our star is dying, and this world needs a new one. Open the map ({Map}) and fly to the home planet."),
        new Goal(ChapterStar, FirstHourGoal.SurveyCamp, SurveyMass, 1000, "Build the Survey camp",
            "Make 300 Steel and 100 Glass in a Fabricator, then dock at the engine site on the home planet and hand them over. It is the first piece of the Celestial Engine."),
    };

    /// <summary>The goals of a start, in order. Fleet plays the Standard goals (it has the same trio).</summary>
    public static IReadOnlyList<Goal> For(StartKind kind) => kind == StartKind.Nothing ? nothing : standard;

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
    /// <summary>2 (2026-12-24): the Factory goal came in after the blueprint goal, so later steps moved up by one (FirstHour.StepOf).</summary>
    public const int Current = 2;
    public int version = Current;
    public bool active;
    public int start;
    public int step;
    public bool hidden;
    public bool introShown;
    /// <summary>How far the current goal has counted (Mass, credits, jobs).</summary>
    public double progress;
    /// <summary>Blueprint tiers owned when the current goal began (-1: not yet read).</summary>
    public int blueprintBase = -1;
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
    /// <summary>Credits paid out so far.</summary>
    public int Paid { get; private set; }
    /// <summary>The id (BodyId.Key) of the rock placed near the start for the first goals, or null.</summary>
    public string Rock { get; set; }
    /// <summary>How far the current goal has counted.</summary>
    public double Counted { get; private set; }
    int blueprintBase = -1;

    public FirstHour(StartKind start)
    {
        Start = start;
        Goals = FirstHourPlan.For(start);
    }

    public bool Done => Step >= Goals.Count;
    public Goal Current => Done ? null : Goals[Step];
    public int Count => Goals.Count;

    /// <summary>The saved First Hour, or null when the save has none (a game from before the start choice, or none was made).</summary>
    public static FirstHour FromData(FirstHourData d)
    {
        if (d == null || !d.active) return null;
        var f = new FirstHour(StartKinds.FromInt(d.start));
        f.Step = Math.Max(0, Math.Min(StepOf(d, f.Goals), f.Goals.Count));
        f.Hidden = d.hidden;
        f.IntroShown = d.introShown;
        f.Counted = d.progress > 0 && !double.IsNaN(d.progress) ? d.progress : 0;
        f.blueprintBase = d.blueprintBase;
        f.Paid = Math.Max(0, d.paid);
        f.Rock = d.rock;
        return f;
    }

    /// <summary>The saved step in today's list: a save from before the Factory goal that had got past the blueprint goal stays at the goal it was on.</summary>
    static int StepOf(FirstHourData d, IReadOnlyList<Goal> goals)
    {
        if (d.version >= 2) return d.step;
        int added = 0;
        while (added < goals.Count && goals[added].Kind != FirstHourGoal.MakePart) added++;
        return d.step >= added ? d.step + 1 : d.step;
    }

    public FirstHourData ToData() => new FirstHourData
    {
        active = true, start = (int)Start, step = Step, hidden = Hidden, introShown = IntroShown, progress = Counted, blueprintBase = blueprintBase, paid = Paid, rock = Rock,
    };

    /// <summary>How far the current goal is, 0 to 1 (a waiting goal: 0 until it is done).</summary>
    public double Fraction(in FirstHourFacts f)
    {
        Goal g = Current;
        if (g == null) return 1;
        if (g.Kind == FirstHourGoal.SurveyCamp) return g.Target > 0 ? Math.Max(0, Math.Min(1, f.SurveyGiven / g.Target)) : 1;
        if (!g.Counts) return 0;
        return g.Target > 0 ? Math.Min(1, Counted / g.Target) : 1;
    }

    /// <summary>The current goal's count as text for the tracker ("120 / 200"), or null for a goal that waits for a state.</summary>
    public string ProgressText(in FirstHourFacts f, IFormatProvider culture = null)
    {
        Goal g = Current;
        if (g == null || !g.Counts || g.Target <= 1) return null;
        double have = g.Kind == FirstHourGoal.SurveyCamp ? Math.Max(0, f.SurveyGiven) : Counted;
        return Math.Min(have, g.Target).ToString("N0", culture) + " / " + g.Target.ToString("N0", culture);
    }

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
            if (g.Kind == FirstHourGoal.BuyBlueprint && blueprintBase < 0) blueprintBase = f.BlueprintTiers;
            // The counters of this update count toward the goal that was current when they happened: only the first goal checked gets them.
            if (first) Counted += Delta(g.Kind, f);
            first = false;
            if (!Met(g, f)) break;
            completed?.Add(g);
            Paid += g.Reward;
            Step++;
            Counted = 0;
            blueprintBase = -1;
            n++;
        }
        return n;
    }

    static double Delta(FirstHourGoal k, in FirstHourFacts f)
    {
        double d = k switch
        {
            FirstHourGoal.Grind => f.MassGroundDelta,
            FirstHourGoal.Harvest => f.MassHarvestedDelta,
            FirstHourGoal.Sell => f.SalesDelta,
            FirstHourGoal.AcceptJob => f.JobsTakenDelta,
            FirstHourGoal.MakePart => f.PartsMadeDelta,
            _ => 0,
        };
        return d > 0 && !double.IsNaN(d) && !double.IsInfinity(d) ? d : 0;
    }

    bool Met(Goal g, in FirstHourFacts f) => g.Kind switch
    {
        FirstHourGoal.Undock => !f.FlownDocked,
        FirstHourGoal.Tow => f.FlownTowing || f.FlownClamping, // either: games in progress were told to use a tractor
        FirstHourGoal.ClampAtGrinder => f.GrinderHolding || f.MassGroundDelta > 0.0, // a small rock can be ground up before the arms have locked
        FirstHourGoal.FetchOrder => f.AnyFetchOrder,
        FirstHourGoal.Anchor => f.AnyAnchored,
        FirstHourGoal.BuyBlueprint => blueprintBase >= 0 && f.BlueprintTiers > blueprintBase,
        FirstHourGoal.VisitHome => f.HomePlanetKm >= 0 && f.HomePlanetKm <= g.Target,
        FirstHourGoal.SurveyCamp => f.SurveyDone,
        _ => Counted >= Math.Max(1, g.Target),
    };

    /// <summary>Skips the current goal without paying for it (the tracker's Skip): for a goal the player can't or won't do.</summary>
    public void Skip()
    {
        if (Done) return;
        Step++;
        Counted = 0;
        blueprintBase = -1;
    }
}
