using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// The business of a Quest station, shared by its own window (QuestPanel) and the Operations window's Jobs tab: the words for jobs and offers, taking a job,
/// handing in what it asks for, and buying a blueprint. The rules are in Stardust.Core (QuestOffers, JobLog, StandingRules, PlayerState.Quests); this adds
/// the flown ship, the messages and the saving.
/// </summary>
public static class QuestDesk
{
    static readonly List<AsteroidStreamer.NearAsteroid> near = new List<AsteroidStreamer.NearAsteroid>();
    /// <summary>The kinds of job a station offers, in the order they are listed (its Body request is its own: QuestStation.Request).</summary>
    public static readonly JobKind[] Kinds = { JobKind.Chain, JobKind.Craft, JobKind.Delivery, JobKind.Clearing };

    public static PlayerState State => Player.Active != null ? Player.Active.State : null;

    /// <summary>The loaded Quest station with this key, or null.</summary>
    public static QuestStation Find(string key)
    {
        foreach (Station s in Station.All) if (s is QuestStation q && q != null && q.JobKey == key) return q;
        return null;
    }

    /// <summary>The Quest station the ship is docked at now, or null.</summary>
    public static QuestStation Docked
    {
        get
        {
            Player p = Player.Active;
            return p != null && p.Dock == DockStatus.Ready ? p.Station as QuestStation : null;
        }
    }

    public static QuestRecord RecordOf(QuestStation station) => State?.Stations.QuestOf(station.JobKey);

    // ------------------------------------------------------------------ words

    static string N(double v) => v.ToString("N0", CultureInfo.InvariantCulture);

    public static string KindName(JobKind kind)
    {
        switch (kind)
        {
            case JobKind.Clearing: return "CLEARING";
            case JobKind.Body: return "BODY DELIVERY";
            case JobKind.Craft: return "CRAFT ORDER";
            case JobKind.Chain: return "JOB CHAIN";
            default: return "DELIVERY";
        }
    }

    static string Matters(Matter m, bool coloured) =>
        coloured ? "<color=#" + ColorUtility.ToHtmlStringRGB(CraftingWindow.ColorOfMatter(m)) + ">" + MatterInfo.DisplayName(m) + "</color>" : MatterInfo.DisplayName(m);

    static string TitleOf(JobKind task, Matter wanted, int goal, int bodies, PartType part, bool coloured) =>
        task == JobKind.Delivery ? "Deliver " + N(goal) + " Mass of " + Matters(wanted, coloured) : JobRules.TitleOf(task, wanted, goal, bodies, part, goal);

    /// <summary>An offer's title ("Deliver 50 Mass of Iron"); a chain's is its first step's.</summary>
    public static string Title(JobOffer o, bool coloured) =>
        o.Kind == JobKind.Chain ? StepTitle(o.Steps[0], coloured) : TitleOf(o.Kind, o.Wanted, o.Kind == JobKind.Craft ? o.Count : o.GoalMass, o.BodyCount, o.Part, coloured);

    /// <summary>A taken job's title; a chain's is its current step's.</summary>
    public static string Title(ActiveJob j, bool coloured) => TitleOf(j.Task, j.Wanted, j.Goal, j.Bodies.Count, j.Part, coloured);

    public static string StepTitle(JobStep s, bool coloured)
    {
        PartType.TryFromSlot(s.Part, out PartType part);
        return TitleOf(s.Task, s.Wanted, s.Goal, 0, part, coloured);
    }

    static string Pay(bool part, PartKind producer, bool blueprint, PartType paid, int credits) =>
        part ? PartDef.Of(producer).Name : blueprint ? paid.Name + " blueprint" : N(credits) + " cr";

    /// <summary>What it pays, in a few words: credits, a producer's name, a blueprint's.</summary>
    public static string RewardText(JobOffer o) => Pay(o.PaysPart, o.RewardPart, o.PaysBlueprint, o.Blueprint, o.Reward);
    public static string RewardText(ActiveJob j) => Pay(j.PaysPart, j.RewardPart, State != null && !j.PaysPart && State.Jobs.PaysInKind(j), j.Blueprint, j.Reward);

    /// <summary>What counts for a craft order, in plain words.</summary>
    public const string CraftRule = "Must be made in your own Factory after you accept. Bought parts don't count.";

    /// <summary>One line on how an offer works and pays.</summary>
    public static string HowText(JobOffer o)
    {
        if (o.PaysPart) return "Pays a rare part instead of credits, when done";
        if (o.PaysBlueprint) return "Pays a blueprint instead of " + N(o.Reward) + " cr, when done";
        switch (o.Kind)
        {
            case JobKind.Chain: return "Three jobs, each bigger. Then pick one of " + o.Choices.Length + " blueprints";
            case JobKind.Craft: return CraftRule;
            case JobKind.Clearing: return "Harvest them all: pays when the last is gone";
            default: return "Partial deliveries count";
        }
    }

    // ------------------------------------------------------------------ offers

    /// <summary>What the station offers now, in the order of Kinds; a kind already taken from it is left out unless WithTaken.</summary>
    public static List<JobOffer> Offers(QuestStation station, bool withTaken = false)
    {
        var list = new List<JobOffer>();
        PlayerState state = State;
        if (state == null || station == null) return list;
        foreach (JobKind kind in Kinds)
        {
            if (!withTaken && state.Jobs.Find(station.JobKey, kind) != null) continue;
            JobOffer o = state.OfferOf(kind, station.JobKey, station.JobSeed);
            if (o != null) list.Add(o);
        }
        return list;
    }

    /// <summary>A number that changes whenever a station's offers, standing or taken jobs do, for a list that is rebuilt only then.</summary>
    public static int OffersSig(QuestStation station)
    {
        PlayerState state = State;
        if (state == null || station == null) return 0;
        unchecked
        {
            int h = station.JobKey.GetHashCode() * 31 + (state.Jobs.IsFull ? 1 : 0);
            foreach (JobKind k in Kinds) h = h * 31 + state.Jobs.Completed(station.JobKey, k) * 2 + (state.Jobs.Find(station.JobKey, k) != null ? 1 : 0);
            h = h * 31 + state.Stations.QuestOf(station.JobKey).Points;
            h = h * 31 + (state.Stations.Target != null ? state.Stations.Target.Part.Slot + 1 : 0);
            h = h * 31 + (state.ChainsHeldBack ? 1 : 0) + (state.CraftHeldBack ? 2 : 0);
            foreach (PartKind k in BlueprintKinds) h = h * 31 + state.Blueprints.Top(k);
            BodyRequest request = station.Request;
            return h * 31 + (request != null ? request.MinMass * 64 + (int)request.Wanted : 0);
        }
    }

    static readonly PartKind[] BlueprintKinds = (PartKind[])System.Enum.GetValues(typeof(PartKind));

    /// <summary>Takes an offer. Says so, or why not.</summary>
    public static bool Accept(QuestStation station, JobOffer offer)
    {
        PlayerState state = State;
        if (state == null || station == null || offer == null) return false;
        List<string> bodies = null;
        if (offer.Kind == JobKind.Clearing)
        {
            AsteroidStreamer streamer = AsteroidStreamer.Active;
            if (streamer == null || !streamer.Initialised) { Player.Active.Say("No asteroids are surveyed here yet"); return false; }
            streamer.NearestAsteroids(WorldOrigin.ToGalactic(station.MarkerPosition), offer.BodyCount, id => state.Jobs.IsTarget(id.Key), near);
            bodies = new List<string>(near.Count);
            foreach (AsteroidStreamer.NearAsteroid a in near) bodies.Add(a.Id.Key);
        }
        ActiveJob job = state.Jobs.Accept(offer, station.JobKey, station.StationName, bodies, out string why);
        if (job == null) { Player.Active.Say(why); return false; }
        Player.Active.Say("Job taken: " + Title(job, false) + " for " + station.StationName);
        Player.Active.Save();
        return true;
    }

    public static void Abandon(ActiveJob job)
    {
        PlayerState state = State;
        if (state == null) return;
        string title = Title(job, false);
        if (!state.Jobs.Abandon(job.Id)) return;
        Player.Active.Say("Abandoned: " + title);
        Player.Active.Save();
    }

    // ------------------------------------------------------------------ handing in

    /// <summary>Whether the flown ship can hand something in for this job right now; Why is the reason it can't, or what it would hand in.</summary>
    public static bool CanHandIn(ActiveJob job, out string why)
    {
        Player player = Player.Active;
        QuestStation station = Find(job.StationKey);
        bool craft = job.Task == JobKind.Craft;
        Ship ship = player != null ? player.Ship : null;
        if (job.Task == JobKind.Clearing) { why = "Harvest them, or grind them away. Pays when the last is gone."; return false; }
        if (craft && job.ReadyParts == 0) { why = job.Delivered + job.ReadyParts >= job.Goal ? "" : "Build " + (job.Goal - job.Made) + " more in your own Factory"; return false; }
        if (station == null) { why = "Fly to " + job.StationName + " to deliver"; return false; }
        if (ship == null || player.Station != station || player.Dock == DockStatus.NoStation || player.Dock == DockStatus.Far) { why = "Dock at " + station.StationName + " to deliver"; return false; }
        if (player.Dock == DockStatus.TooFast) { why = "Too fast: slow below " + station.MaxDockSpeed.ToString("0") + " m/s"; return false; }
        if (craft)
        {
            int n = Mathf.Min(job.ReadyParts, ship.Hold.PartCount(job.Part));
            if (n <= 0) { why = "The " + job.ReadyParts + " you built aren't in this ship's cargo"; return false; }
            why = "Hands in " + n + " × " + job.Part.Name;
            return true;
        }
        float have = ship.Storage.Amount(job.Wanted);
        if (!(have > 0f)) { why = "No " + MatterInfo.DisplayName(job.Wanted) + " in the hold"; return false; }
        why = "Hands in " + Ui.Num(Mathf.Min(have, job.Goal - job.Delivered)) + " Mass";
        return true;
    }

    /// <summary>Hands in what the flown ship has for the job, and pays.</summary>
    public static void HandIn(ActiveJob job)
    {
        PlayerState state = State;
        if (state == null || !CanHandIn(job, out _)) return;
        Ship ship = Player.Active.Ship;
        QuestStation station = Find(job.StationKey);
        bool craft = job.Task == JobKind.Craft, inKind = state.Jobs.PaysInKind(job);
        string what = craft ? job.Part.Name : MatterInfo.DisplayName(job.Wanted), given, title = Title(job, false);
        int pay, done = state.Jobs.CompletedTotal, step = job.Step;
        if (craft)
        {
            pay = state.Jobs.HandInParts(job, ship.Hold, Door(ship), out int count);
            if (count == 0) return;
            given = count + " × ";
        }
        else
        {
            pay = state.Jobs.Deliver(job, ship.Storage, out float taken);
            if (!(taken > 0f)) return;
            given = Ui.Num(taken) + " ";
        }
        state.AddCredits(pay);
        bool finished = state.Jobs.CompletedTotal > done;
        if (finished) station.NoteJobDone();
        if (finished) TellDone(job.Kind == JobKind.Chain ? "JOB CHAIN COMPLETE" : "JOB COMPLETE", pay, title);
        else if (job.Step != step) TellDone("CHAIN STEP DONE", pay, title);
        else Player.Active.Say("Delivered " + given + what + (inKind ? "" : ": +" + N(pay) + " credits"));
        Player.Active.Save();
    }

    static Vec3 Door(Ship ship)
    {
        ShipPart cockpit = ship != null && ship.Assembly != null && ship.Assembly.Design != null ? ship.Assembly.Design.Find(PartKind.Cockpit) : null;
        return cockpit != null ? cockpit.Center : Vec3.Zero;
    }

    /// <summary>
    /// Hands over the parts finished jobs won (a Specialized producer): into the flown ship's cargo when it has room, else into the player's part list (Player
    /// moves those into a ship's bays as soon as there is room). Adds to Told what to say of each.
    /// </summary>
    static void GiveOwedParts(List<string> told)
    {
        PlayerState state = State;
        if (state == null || state.Jobs.OwedParts.Count == 0) return;
        Ship ship = Player.Active.Ship;
        foreach (PartType part in state.Jobs.TakeOwedParts())
        {
            if (ship != null && ship.Hold.HasRoomFor(part) && ship.Hold.DepositPart(part, 1, Door(ship), true)) told.Add(part.Name + " is in your cargo");
            else
            {
                state.Parts.Give(part.Kind, 1, part.Tier);
                told.Add(part.Name + " is waiting for room in your cargo");
            }
        }
    }

    /// <summary>Orders what a craft order still needs built at the flown ship's Factories. False (saying why) when the ship can't take the order.</summary>
    public static bool OrderParts(ActiveJob job)
    {
        Ship ship = Player.Active != null ? Player.Active.Ship : null;
        ShipCrafting crafting = ship != null ? ship.GetComponent<ShipCrafting>() : null;
        int left = job.Goal - job.Made;
        if (crafting == null || crafting.Settings == null || left <= 0) return false;
        if (ship.Assembly == null || ship.Assembly.Design == null || ship.Assembly.Design.Find(PartKind.Factory) == null) { Player.Active.Say("This ship has no Factory"); return false; }
        if (crafting.Settings.AddOrder(job.Part, left) == null) { Player.Active.Say("Too many orders already"); return false; }
        Player.Active.Say("Ordered " + left + " × " + job.Part.Name + " from the Factory");
        return true;
    }

    // ------------------------------------------------------------------ prizes and news

    /// <summary>The news of a finished job stays up this long, as it is easily missed (the user, 2026-12-24); a click puts it away at once.</summary>
    public const float DoneSeconds = 30f;
    /// <summary>The most that fits on a toast's second line; what doesn't goes to F1's Messages tab.</summary>
    const int DoneLetters = 140;
    static readonly Color DoneColour = new Color(0.82f, 0.58f, 1f);

    /// <summary>
    /// Announces a finished job, or a chain's step: gives the part it won and shows it all in one long toast (its title, the part, a level reached, a blueprint won), so
    /// that none of the news takes the rest's place.
    /// </summary>
    public static void TellDone(string head, int credits, string title)
    {
        var lines = new List<string> { title };
        GiveOwedParts(lines);
        List<string> news = State?.TakeQuestNews();
        if (news != null) lines.AddRange(news);
        ShowDone(head, credits, lines);
    }

    /// <summary>Shows a long toast that a click puts away: a headline with the credits, and as many of these lines as fit.</summary>
    public static void ShowDone(string head, int credits, List<string> lines)
    {
        if (credits > 0) head += "   <color=#" + ColorUtility.ToHtmlStringRGB(Ui.Good) + ">+" + N(credits) + " CR</color>";
        string detail = "";
        foreach (string line in lines)
        {
            if (detail.Length == 0) detail = line;
            else if (detail.Length + line.Length <= DoneLetters) detail += "   ·   " + line;
            else MessageLog.Add(line, MessageKind.Good);
        }
        if (HudStrip.Instance != null) HudStrip.Instance.Toast(head, detail, DoneColour, DoneSeconds, true);
        else if (Player.Active != null) Player.Active.Say(head + "  " + detail);
    }

    /// <summary>Takes one of a finished chain's blueprints.</summary>
    public static bool Choose(BlueprintChoice choice, PartType part)
    {
        if (State == null || !State.Choose(choice, part)) return false;
        Tell();
        Player.Active.Save();
        return true;
    }

    /// <summary>Takes the credits for a chain's prize when all its blueprints are owned (PlayerState.ChoiceCredits).</summary>
    public static void ChooseCredits(BlueprintChoice choice)
    {
        int credits = State != null ? State.ChooseCredits(choice) : 0;
        if (credits <= 0) return;
        Player.Active.Say("You own them all already: +" + N(credits) + " credits");
        Player.Active.Save();
    }

    /// <summary>Picks a blueprint as the target, or drops it when it is the target already.</summary>
    public static void ToggleTarget(string stationKey, PartType part)
    {
        PlayerState state = State;
        if (state == null) return;
        bool on = !state.Stations.IsTarget(stationKey, part);
        state.Stations.SetTarget(on ? stationKey : null, part);
        Player.Active.Say(on ? "Target: the " + part.Name + " blueprint" : "No target blueprint");
        Player.Active.Save();
    }

    /// <summary>Shows the Quest news that has gathered (levels, blueprints won, chain steps).</summary>
    public static void Tell()
    {
        List<string> news = State?.TakeQuestNews();
        if (news != null) foreach (string line in news) Player.Active.Say(line);
    }

    /// <summary>Now and then, window open or not: tells the news and remembers the Quest station the ship is docked at.</summary>
    public static void Tick()
    {
        Tell();
        PlayerState state = State;
        QuestStation here = Docked;
        if (state == null || here == null) return;
        QuestRecord q = state.Stations.QuestOf(here.JobKey);
        if (q.Visited && q.Name == here.StationName) return;
        if (state.Stations.Visit(here.JobKey, here.StationName, WorldOrigin.ToGalactic(here.MarkerPosition))) Player.Active.Save();
    }
}
