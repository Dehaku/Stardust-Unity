using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Jobs tab: what the Quest stations nearby ask for, and the jobs you have taken (up to JobRules.MaxActive). Each station offers a Delivery job
/// (bring it this much of a matter; pays 2x the price per Mass, partial deliveries count) and a Clearing job (harvest its N nearest asteroids), both
/// seeded from the station and how many it has had done (JobRules.MakeOffer), and shows its Body delivery request, which is always on (tow a body
/// into its bay; it needs no accepting). Accepted jobs live in PlayerState.Jobs and are saved with the player. A Delivery is handed in from the
/// flown ship's hold when it is docked at that station. A Clearing job names its bodies by BodyId when it is accepted and is paid, here, when the last
/// is used up (ground away, harvested, delivered): JobsTick looks once a second, window open or not.
/// </summary>
public partial class CraftingWindow
{
    /// <summary>Stations further than this (metres) aren't loaded, so their jobs aren't shown.</summary>
    const float JobRange = 25000f;

    readonly List<QuestStation> jobStations = new List<QuestStation>();
    readonly List<ActiveJob> jobsFinished = new List<ActiveJob>();
    readonly List<AsteroidStreamer.NearAsteroid> jobNear = new List<AsteroidStreamer.NearAsteroid>();
    float nextJobTick;

    static PlayerState JobState => Player.Active != null ? Player.Active.State : null;

    // ------------------------------------------------------------------ the tick

    /// <summary>Pays Clearing jobs whose bodies are all gone. Once a second, whether or not the window is open.</summary>
    void JobsTick()
    {
        if (Time.unscaledTime < nextJobTick) return;
        nextJobTick = Time.unscaledTime + 1f;
        PlayerState state = JobState;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (state == null || streamer == null || !streamer.Initialised || state.Jobs.Active.Count == 0) return;
        jobsFinished.Clear();
        int credits = state.Jobs.Sweep(key => BodyId.TryParse(key, out BodyId id) && streamer.IsBodyGone(id), jobsFinished);
        if (jobsFinished.Count == 0) return;
        state.AddCredits(credits);
        foreach (ActiveJob job in jobsFinished)
        {
            FindJobStation(job.StationKey)?.NoteJobDone();
            Player.Active.Say("Job complete: " + JobTitle(job, false) + "  " + (job.PaysPart ? "+ " + new PartType(job.RewardPart, JobRules.ProducerTier).Name : "+" + job.Reward.ToString("N0", CultureInfo.InvariantCulture) + " credits"));
        }
        GiveOwedParts(state);
        Player.Active.Save();
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// Hands over the parts finished jobs won (a Specialized producer): into the flown ship's cargo when it has room, else into the player's
    /// part list (Player moves those into a ship's bays as soon as there is room).
    /// </summary>
    void GiveOwedParts(PlayerState state)
    {
        if (state == null) return;
        foreach (PartType part in state.Jobs.TakeOwedParts())
        {
            IPartStore cargo = crafting != null ? crafting.Parts : null;
            Ship ship = Pilot.Ship;
            Vec3 at = Vec3.Zero;
            if (ship != null && ship.Assembly != null && ship.Assembly.Design != null)
            {
                ShipPart cockpit = ship.Assembly.Design.Find(PartKind.Cockpit);
                if (cockpit != null) at = cockpit.Center;
            }
            if (cargo != null && cargo.HasRoomFor(part) && cargo.DepositPart(part, 1, at, true)) Player.Active.Say(part.Name + " is in your cargo");
            else
            {
                state.Parts.Give(part.Kind, 1, part.Tier);
                Player.Active.Say(part.Name + " is waiting for room in your cargo");
            }
        }
    }

    /// <summary>The reward as the job lists show it: credits, or the producer's name.</summary>
    static string RewardText(bool paysPart, PartKind part, int credits) =>
        paysPart ? PartDef.Of(part).Name : credits.ToString("N0", CultureInfo.InvariantCulture) + " cr";

    static QuestStation FindJobStation(string key)
    {
        foreach (Station s in Station.All) if (s is QuestStation q && q != null && q.JobKey == key) return q;
        return null;
    }

    /// <summary>The loaded Quest stations within range of the flown ship, nearest first.</summary>
    static void GatherJobStations(List<QuestStation> into)
    {
        into.Clear();
        Ship ship = Pilot.Ship;
        if (ship == null) return;
        Vector3 at = ship.transform.position;
        foreach (Station s in Station.All)
            if (s is QuestStation q && q != null && Vector3.Distance(at, q.MarkerPosition) <= JobRange) into.Add(q);
        into.Sort((a, b) => Vector3.Distance(at, a.MarkerPosition).CompareTo(Vector3.Distance(at, b.MarkerPosition)));
    }

    /// <summary>A matter's colour as the Cargo tab shows it (the hold drawer's squares use it too).</summary>
    public static Color ColorOfMatter(Matter m) => MatterColor(m);

    static string Dist(double metres) => metres >= 1000.0 ? (metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km" : metres.ToString("0", CultureInfo.InvariantCulture) + " m";

    static string StationDistance(QuestStation q)
    {
        Ship ship = Pilot.Ship;
        return ship != null ? Dist(Vector3.Distance(ship.transform.position, q.MarkerPosition)) : "";
    }

    /// <summary>A job title ("Deliver 50 Mass of Iron"); the HUD tracker uses it too.</summary>
    internal static string JobTitle(ActiveJob job, bool colored)
    {
        if (job.Kind == JobKind.Delivery)
        {
            string name = MatterInfo.DisplayName(job.Wanted);
            return "Deliver " + job.Goal.ToString("N0", CultureInfo.InvariantCulture) + " Mass of " + (colored ? "<color=#" + MatterHex(job.Wanted) + ">" + name + "</color>" : name);
        }
        return "Clear the " + job.Bodies.Count + " nearest asteroids";
    }

    /// <summary>Where a direction (in the ship's own frame) lies, in words.</summary>
    static string Heading(Vector3 local)
    {
        if (local.sqrMagnitude < 1e-6f) return "here";
        local.Normalize();
        var words = new List<string>(3);
        if (local.z > 0.35f) words.Add("ahead"); else if (local.z < -0.35f) words.Add("behind");
        if (local.x > 0.35f) words.Add("right"); else if (local.x < -0.35f) words.Add("left");
        if (local.y > 0.35f) words.Add("above"); else if (local.y < -0.35f) words.Add("below");
        return words.Count == 0 ? "ahead" : string.Join(", ", words);
    }

    /// <summary>One line about a Clearing job's body: gone, or how far and which way from the flown ship.</summary>
    static string BodyLine(string key, AsteroidStreamer streamer)
    {
        if (!BodyId.TryParse(key, out BodyId id)) return Ui.Colored("unknown body", Ui.HexDim);
        if (streamer == null || !streamer.Initialised) return Ui.Colored("not surveyed", Ui.HexDim);
        if (streamer.IsBodyGone(id)) return Ui.Colored("gone", Ui.HexGood);
        Ship ship = Pilot.Ship;
        if (ship == null || !streamer.TryGetBodyPosition(id, out GalacticPosition at)) return Ui.Colored("out of survey range", Ui.HexDim);
        Double3 delta = at - WorldOrigin.ToGalactic(ship.transform.position);
        Vector3 local = ship.transform.InverseTransformDirection(WorldOrigin.ToVector3(delta));
        return Dist(delta.Length) + Ui.Colored("  ·  " + Heading(local), Ui.HexDim);
    }

    // ------------------------------------------------------------------ the page

    void BuildJobs(RectTransform page)
    {
        RectTransform leftBox = Ui.Node("Active jobs", page).Anchors(new Vector2(0f, 0.52f), new Vector2(0.5f, 1f), new Vector2(0f, 6f), new Vector2(-8f, 0f));
        RectTransform left = Ui.Section(leftBox, "ACTIVE", "the jobs you have taken");
        RectTransform active = Ui.Scroll(Ui.Node("List", left).Stretch(12f, 0f, 6f, 12f), 10f);
        AddRegion(Tab.Jobs, active, ActiveJobsSig, r => BuildActiveJobs(r));
        BuildBlueprintShop(page);

        RectTransform rightBox = Ui.Node("Offers", page).Anchors(new Vector2(0.5f, 0.38f), new Vector2(1f, 1f), new Vector2(8f, 6f), Vector2.zero);
        RectTransform right = Ui.Section(rightBox, "OFFERS", "Quest stations within " + (JobRange / 1000f).ToString("0") + " km");
        RectTransform offers = Ui.Scroll(Ui.Node("List", right).Stretch(12f, 0f, 6f, 12f), 8f);
        AddRegion(Tab.Jobs, offers, OffersSig, r => BuildOffers(r));

        RectTransform historyBox = Ui.Node("History", page).Anchors(new Vector2(0.5f, 0f), new Vector2(1f, 0.38f), new Vector2(8f, 0f), new Vector2(0f, -6f));
        RectTransform hist = Ui.Section(historyBox, "HISTORY", "jobs you have finished, newest first");
        RectTransform histList = Ui.Scroll(Ui.Node("List", hist).Stretch(12f, 0f, 6f, 12f), 6f);
        AddRegion(Tab.Jobs, histList, HistorySig, r => BuildHistory(r));

        TopChip(Tab.Jobs, () => { PlayerState s = JobState; return s == null ? "" : s.Jobs.Active.Count + " / " + JobRules.MaxActive + " jobs"; });
        TopChip(Tab.Jobs, () => { PlayerState s = JobState; return s == null ? "" : s.Credits.ToString("N0", CultureInfo.InvariantCulture) + " credits"; }, () => Ui.Gold);
    }

    int ActiveJobsSig()
    {
        PlayerState state = JobState;
        if (state == null) return 1;
        unchecked
        {
            int h = 17;
            foreach (ActiveJob j in state.Jobs.Active) h = h * 31 + j.Id * 3 + (j.Shown ? 1 : 0);
            return h;
        }
    }

    int OffersSig()
    {
        PlayerState state = JobState;
        if (state == null) return 1;
        GatherJobStations(jobStations);
        unchecked
        {
            int h = 19 + (state.Jobs.IsFull ? 1 : 0);
            foreach (QuestStation q in jobStations)
            {
                h = h * 31 + q.JobKey.GetHashCode();
                h = h * 31 + state.Jobs.Completed(q.JobKey, JobKind.Delivery) * 5 + state.Jobs.Completed(q.JobKey, JobKind.Clearing);
                h = h * 31 + (state.Jobs.Find(q.JobKey, JobKind.Delivery) != null ? 1 : 0) + (state.Jobs.Find(q.JobKey, JobKind.Clearing) != null ? 2 : 0);
                BodyRequest request = q.Request;
                h = h * 31 + (request != null ? request.MinMass * 64 + (int)request.Wanted : 0);
            }
            return h;
        }
    }

    int HistorySig()
    {
        PlayerState state = JobState;
        if (state == null) return 1;
        IReadOnlyList<JobRecord> h = state.Jobs.History;
        return h.Count * 31 + (h.Count > 0 ? h[h.Count - 1].FinishedAt.GetHashCode() : 0);
    }

    // ------------------------------------------------------------------ history

    static string StampOf(long ticks)
    {
        if (ticks <= 0) return "-";
        return new System.DateTime(ticks, System.DateTimeKind.Local).ToString("MMM d HH:mm", CultureInfo.InvariantCulture);
    }

    void BuildHistory(Region region)
    {
        PlayerState state = JobState;
        if (state == null) return;
        IReadOnlyList<JobRecord> history = state.Jobs.History;
        if (history.Count == 0)
        {
            Ui.Note(region.Root, "No jobs finished yet. Completed, abandoned and failed jobs are listed here with what they paid.", 60f);
            return;
        }
        for (int i = history.Count - 1; i >= 0; i--) HistoryRow(region, history[i]);
    }

    void HistoryRow(Region region, JobRecord r)
    {
        string tag; string hex;
        switch (r.Outcome)
        {
            case JobOutcome.Completed: tag = "DONE"; hex = Ui.HexGood; break;
            case JobOutcome.Abandoned: tag = "ABANDONED"; hex = Ui.HexDim; break;
            case JobOutcome.Failed: tag = "FAILED"; hex = Ui.HexBad; break;
            default: tag = "EXPIRED"; hex = Ui.HexBad; break;
        }
        string kind = r.Kind == JobKind.Clearing ? "CLEARING" : r.Kind == JobKind.Body ? "BODY DELIVERY" : "DELIVERY";
        RectTransform row = Ui.Row(region.Root, 72f, Ui.Card, Ui.CardEdge);
        Ui.Label(row, Ui.Colored("<b>" + tag + "</b>", hex) + "  " + Ui.Colored(kind, Ui.HexFaint), 15f, Ui.Text, UiWeight.SemiBold).rectTransform.TopBand(14f, 200f, 6f, 20f);
        Ui.Label(row, r.Title, 18f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 200f, 24f, 24f);
        string when = (r.AcceptedAt > 0 ? StampOf(r.AcceptedAt) + " > " : "") + StampOf(r.FinishedAt);
        Ui.Label(row, r.StationName + "  ·  " + when + (string.IsNullOrEmpty(r.Note) ? "" : "  ·  " + r.Note), 15f, Ui.Dim, UiWeight.Medium).rectTransform.TopBand(14f, 14f, 48f, 20f);
        string paid = r.Paid.ToString("N0", CultureInfo.InvariantCulture);
        string money = r.Promised > 0 && r.Promised != r.Paid
            ? Ui.Colored("promised " + r.Promised.ToString("N0", CultureInfo.InvariantCulture) + " cr, paid ", Ui.HexDim) + Ui.Colored(paid + " cr", Ui.HexGold)
            : Ui.Colored(paid + " cr", Ui.HexGold);
        if (!string.IsNullOrEmpty(r.PaidPart)) money = Ui.Colored(r.PaidPart, Ui.HexGold) + (r.Paid > 0 ? Ui.Colored("  +" + paid + " cr", Ui.HexDim) : "");
        Ui.Label(row, money, 17f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(14f, 8f, 260f, 26f);
    }

    // ------------------------------------------------------------------ active jobs

    void BuildActiveJobs(Region region)
    {
        PlayerState state = JobState;
        if (state == null) return;
        if (state.Jobs.Active.Count == 0)
        {
            Ui.Note(region.Root, "No jobs taken. Pick one from a Quest station's offers on the right: a Delivery (bring it matter), a Clearing (harvest the asteroids nearest it) " +
                                 "or its Body delivery request, which is always on.", 80f);
            return;
        }
        foreach (ActiveJob job in state.Jobs.Active) ActiveJobCard(region, job);
    }

    void ActiveJobCard(Region region, ActiveJob job)
    {
        bool clearing = job.Kind == JobKind.Clearing;
        bool expanded = clearing && job.Shown; // also what JobMarkers draws: a green square round each body
        float height = 138f + (expanded ? job.Bodies.Count * 24f + 8f : 0f);
        RectTransform card = Ui.Row(region.Root, height, Ui.Card, Ui.CardEdge);
        Caption(card, clearing ? "CLEARING" : "DELIVERY").rectTransform.TopLeft(14f, 10f, 200f, 18f);
        Ui.Label(card, JobTitle(job, true), 21f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 190f, 28f, 28f);
        Ui.Label(card, RewardText(job.PaysPart, job.RewardPart, job.Reward), job.PaysPart ? 18f : 21f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight)
            .rectTransform.TopRight(14f, 28f, 170f, 28f);

        TMP_Text where = Ui.Label(card, "", 17f, Ui.Dim, UiWeight.Medium);
        where.rectTransform.TopBand(14f, 230f, 58f, 22f);
        TMP_Text progress = Ui.Label(card, "", 18f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        progress.rectTransform.TopRight(14f, 58f, 210f, 22f);
        var bar = new Ui.Bar(card, false, false, 10f);
        bar.Track.TopBand(14f, 14f, 88f, 10f);

        TMP_Text hint = Ui.Label(card, "", 17f, Ui.Dim, UiWeight.Medium);
        hint.rectTransform.TopBand(14f, 260f, 104f, 28f);
        ConfirmClick sure = null; // two clicks: an abandoned job is gone
        Button abandon = Ui.Button(card, "Abandon", UiButton.Ghost, () => sure.Click(), 17f);
        sure = new ConfirmClick(abandon, "Abandon", () => AbandonJob(job), null, 0f);
        ((RectTransform)abandon.transform).TopRight(14f, 102f, 110f, 30f);
        Button act = null;
        if (clearing)
        {
            act = Ui.Button(card, expanded ? "Hide bodies" : "Show bodies", expanded ? UiButton.ChipOn : UiButton.Chip, () =>
            {
                job.Shown = !job.Shown;
                if (Player.Active != null) Player.Active.Save();
            }, 16f);
        }
        else act = Ui.Button(card, "Deliver", UiButton.Primary, () => DeliverJob(job), 17f);
        ((RectTransform)act.transform).TopRight(132f, 102f, 130f, 30f);

        var bodyLines = new List<TMP_Text>();
        if (expanded)
            for (int i = 0; i < job.Bodies.Count; i++)
            {
                TMP_Text line = Ui.Label(card, "", 16f, Ui.Text, UiWeight.Medium);
                line.rectTransform.TopBand(24f, 14f, 140f + i * 24f, 22f);
                bodyLines.Add(line);
            }

        region.Refresh.Add(() =>
        {
            sure.Tick();
            QuestStation station = FindJobStation(job.StationKey);
            where.text = job.StationName + Ui.Colored("  ·  " + (station != null ? StationDistance(station) : "too far to be loaded"), Ui.HexFaint);
            if (clearing)
            {
                progress.text = job.Gone + " / " + job.Bodies.Count + " bodies cleared";
                bar.Show(job.Gone, 0f, job.Bodies.Count, job.Bodies.Count, Ui.Accent);
                hint.text = job.Gone >= job.Bodies.Count ? Ui.Colored("Done: paying out", Ui.HexGood) : "Harvest them, or grind them away. Pays when the last is gone.";
                if (expanded)
                {
                    AsteroidStreamer streamer = AsteroidStreamer.Active;
                    for (int i = 0; i < bodyLines.Count; i++) bodyLines[i].text = Ui.Colored("•  ", Ui.HexDim) + BodyLine(job.Bodies[i], streamer);
                }
                return;
            }
            progress.text = Ui.Num(job.Delivered) + " / " + job.Goal.ToString("N0", CultureInfo.InvariantCulture) + " Mass " + MatterInfo.DisplayName(job.Wanted);
            bar.Show(job.Delivered, 0f, job.Goal, job.Goal, Ui.Good);
            bool ok = CanDeliver(job, station, out string why);
            hint.text = ok ? Ui.Colored(why, Ui.HexGood) : why;
            act.interactable = ok;
        });
    }

    /// <summary>Whether the flown ship can hand this Delivery in right now; Why is the reason it can't, or what it would hand in.</summary>
    bool CanDeliver(ActiveJob job, QuestStation station, out string why)
    {
        Player player = Player.Active;
        if (station == null) { why = "Fly to " + job.StationName + " to deliver"; return false; }
        if (player == null || player.Station != station || player.Dock == DockStatus.NoStation || player.Dock == DockStatus.Far) { why = "Dock at " + station.StationName + " to deliver"; return false; }
        if (player.Dock == DockStatus.TooFast) { why = "Too fast: slow below " + station.MaxDockSpeed.ToString("0") + " m/s"; return false; }
        float have = crafting != null && crafting.Storage != null ? crafting.Storage.Amount(job.Wanted) : 0f;
        if (!(have > 0f)) { why = "No " + MatterInfo.DisplayName(job.Wanted) + " in the hold"; return false; }
        float give = Mathf.Min(have, job.Goal - job.Delivered);
        why = "Hands in " + Ui.Num(give) + " Mass";
        return true;
    }

    void DeliverJob(ActiveJob job)
    {
        PlayerState state = JobState;
        QuestStation station = FindJobStation(job.StationKey);
        if (state == null || crafting == null || crafting.Storage == null || !CanDeliver(job, station, out _)) return;
        int pay = state.Jobs.Deliver(job, crafting.Storage, out float taken);
        if (!(taken > 0f)) return;
        state.AddCredits(pay);
        bool finished = state.Jobs.Get(job.Id) == null;
        if (finished) station.NoteJobDone();
        station.CountHandedIn(state, taken);
        Player.Active.Say("Delivered " + Ui.Num(taken) + " " + MatterInfo.DisplayName(job.Wanted) + (job.PaysPart ? "" : ": +" + pay.ToString("N0", CultureInfo.InvariantCulture) + " credits") + (finished ? ". Job complete" : ""));
        GiveOwedParts(state);
        Player.Active.Save();
    }

    void AbandonJob(ActiveJob job)
    {
        PlayerState state = JobState;
        if (state == null || !state.Jobs.Abandon(job.Id)) return;
        Player.Active.Say("Abandoned: " + JobTitle(job, false));
        Player.Active.Save();
    }

    // ------------------------------------------------------------------ offers

    void BuildOffers(Region region)
    {
        PlayerState state = JobState;
        if (state == null) return;
        GatherJobStations(jobStations);
        if (jobStations.Count == 0)
        {
            Ui.Note(region.Root, "Fly near a Quest station to see its jobs.", 60f);
            return;
        }
        var stations = new List<QuestStation>(jobStations);
        foreach (QuestStation q in stations)
        {
            QuestStation station = q;
            RectTransform head = Ui.Row(region.Root, 34f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
            Ui.Label(head, station.StationName, 20f, Ui.Accent, UiWeight.Bold).rectTransform.TopBand(4f, 160f, 4f, 28f);
            TMP_Text far = Ui.Label(head, "", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
            far.rectTransform.TopRight(4f, 4f, 150f, 28f);
            region.Refresh.Add(() => far.text = station != null ? StationDistance(station) : "");
            OfferRow(region, station, JobRules.MakeOffer(JobKind.Delivery, station.JobSeed, state.Jobs.Completed(station.JobKey, JobKind.Delivery)));
            OfferRow(region, station, JobRules.MakeOffer(JobKind.Clearing, station.JobSeed, state.Jobs.Completed(station.JobKey, JobKind.Clearing)));
            BodyOfferRow(region, station);
        }
    }

    void OfferRow(Region region, QuestStation station, JobOffer offer)
    {
        PlayerState state = JobState;
        bool clearing = offer.Kind == JobKind.Clearing;
        ActiveJob taken = state.Jobs.Find(station.JobKey, offer.Kind);
        RectTransform row = Ui.Row(region.Root, 80f, Ui.Card, Ui.CardEdge);
        Caption(row, clearing ? "CLEARING" : "DELIVERY").rectTransform.TopLeft(14f, 8f, 200f, 18f);
        string title = clearing ? offer.Title : "Deliver " + offer.GoalMass.ToString("N0", CultureInfo.InvariantCulture) + " Mass of <color=#" + MatterHex(offer.Wanted) + ">" + MatterInfo.DisplayName(offer.Wanted) + "</color>";
        Ui.Label(row, title, 20f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 300f, 26f, 28f);
        string how = offer.PaysPart ? "Pays a rare part instead of credits, when done" : clearing ? "Harvest them all: pays when the last is gone" : "2x the price per Mass; partial deliveries count";
        Ui.Label(row, how, 16f, offer.PaysPart ? Ui.Gold : Ui.Dim, UiWeight.Medium).rectTransform.TopBand(14f, 300f, 52f, 22f);
        Ui.Label(row, RewardText(offer.PaysPart, offer.RewardPart, offer.Reward), offer.PaysPart ? 17f : 20f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight)
            .rectTransform.TopRight(150f, 12f, 130f, 28f);
        Button accept = Ui.Button(row, taken != null ? "Taken" : "Accept", taken != null ? UiButton.Ghost : UiButton.Primary, () => AcceptJob(station, offer), 18f);
        ((RectTransform)accept.transform).TopRight(14f, 22f, 124f, 36f);
        accept.interactable = taken == null && !state.Jobs.IsFull;
    }

    void BodyOfferRow(Region region, QuestStation station)
    {
        RectTransform row = Ui.Row(region.Root, 80f, Ui.Card, Ui.CardEdge);
        Caption(row, "BODY DELIVERY").rectTransform.TopLeft(14f, 8f, 200f, 18f);
        BodyRequest request = station.Request;
        string title = request == null ? "Waiting for a survey of the bodies..."
            : "Deliver a body of at least " + request.MinMass.ToString("N0", CultureInfo.InvariantCulture) + " Mass with <color=#" + MatterHex(request.Wanted) + ">" + MatterInfo.DisplayName(request.Wanted) + "</color>";
        Ui.Label(row, title, 20f, request == null ? Ui.Dim : Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 170f, 26f, 28f);
        Ui.Label(row, "Always on: tow it into the station's bay. Pays 2x the whole body's value", 16f, Ui.Dim, UiWeight.Medium).rectTransform.TopBand(14f, 170f, 52f, 22f);
        Ui.Label(row, "always on", 17f, Ui.Faint, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(14f, 26f, 140f, 28f);
    }

    void AcceptJob(QuestStation station, JobOffer offer)
    {
        PlayerState state = JobState;
        if (state == null || station == null) return;
        List<string> bodies = null;
        if (offer.Kind == JobKind.Clearing)
        {
            AsteroidStreamer streamer = AsteroidStreamer.Active;
            if (streamer == null || !streamer.Initialised) { Player.Active.Say("No asteroids are surveyed here yet"); return; }
            streamer.NearestAsteroids(WorldOrigin.ToGalactic(station.MarkerPosition), offer.BodyCount, id => state.Jobs.IsTarget(id.Key), jobNear);
            bodies = new List<string>(jobNear.Count);
            foreach (AsteroidStreamer.NearAsteroid a in jobNear) bodies.Add(a.Id.Key);
        }
        ActiveJob job = state.Jobs.Accept(offer, station.JobKey, station.StationName, bodies, out string why);
        if (job == null) { Player.Active.Say(why); return; }
        Player.Active.Say("Job taken: " + JobTitle(job, false) + " for " + station.StationName);
        Player.Active.Save();
    }
}
