using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Jobs tab: the jobs you have taken (up to JobRules.MaxActive), what the Quest stations nearby offer (QuestDesk, QuestOffers), and the history. Accepted
/// jobs live in PlayerState.Jobs and are saved with the player. Deliveries and craft orders are handed in from the flown ship's cargo when it is docked at the
/// station. A Clearing job names its bodies by BodyId when it is accepted and is paid, here, when the last is used up (ground away, harvested, delivered):
/// JobsTick looks once a second, window open or not. A station's own window (QuestPanel) shows the same jobs with its blueprints.
/// </summary>
public partial class CraftingWindow
{
    /// <summary>Stations further than this (metres) aren't loaded, so their jobs aren't shown.</summary>
    const float JobRange = 25000f;

    readonly List<QuestStation> jobStations = new List<QuestStation>();
    readonly List<ActiveJob> jobsFinished = new List<ActiveJob>();
    float nextJobTick;

    static PlayerState JobState => Player.Active != null ? Player.Active.State : null;

    // ------------------------------------------------------------------ the tick

    /// <summary>Pays Clearing jobs whose bodies are all gone. Once a second, whether or not the window is open.</summary>
    void JobsTick()
    {
        if (Time.unscaledTime < nextJobTick) return;
        nextJobTick = Time.unscaledTime + 1f;
        QuestDesk.Tick();
        PlayerState state = JobState;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (state == null || streamer == null || !streamer.Initialised || state.Jobs.Active.Count == 0) return;
        jobsFinished.Clear();
        int credits = state.Jobs.Sweep(key => BodyId.TryParse(key, out BodyId id) && streamer.IsBodyGone(id), jobsFinished);
        if (jobsFinished.Count == 0) return;
        state.AddCredits(credits);
        string titles = "";
        foreach (ActiveJob job in jobsFinished)
        {
            QuestDesk.Find(job.StationKey)?.NoteJobDone();
            titles += (titles.Length > 0 ? ", " : "") + QuestDesk.Title(job, false);
        }
        QuestDesk.TellDone(jobsFinished.Count > 1 ? jobsFinished.Count + " JOBS COMPLETE" : "JOB COMPLETE", credits, titles);
        Player.Active.Save();
    }

    // ------------------------------------------------------------------ helpers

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
            foreach (ActiveJob j in state.Jobs.Active) h = (h * 31 + j.Id * 3 + (j.Shown ? 1 : 0)) * 31 + j.Step * 2 + (state.Jobs.PaysInKind(j) ? 1 : 0);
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
            foreach (QuestStation q in jobStations) h = h * 31 + QuestDesk.OffersSig(q);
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
        string kind = QuestDesk.KindName(r.Kind);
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
            Ui.Note(region.Root, "No jobs taken. Pick one from a Quest station's offers on the right: matter, parts from your Factory, or asteroids to clear. " +
                                 "Its Body delivery request is always on.", 80f);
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
        Caption(card, QuestDesk.KindName(job.Kind) + (job.Steps != null ? "  ·  STEP " + (job.Step + 1) + " OF " + job.Steps.Length : "")).rectTransform.TopLeft(14f, 10f, 260f, 18f);
        Ui.Label(card, QuestDesk.Title(job, true), 21f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, job.PaysPart || job.PaysBlueprint ? 270f : 190f, 28f, 28f);
        bool inKind = JobState.Jobs.PaysInKind(job);
        Ui.Label(card, QuestDesk.RewardText(job), inKind ? 16f : 21f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight)
            .rectTransform.TopRight(14f, 28f, inKind ? 250f : 170f, 28f);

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
        sure = new ConfirmClick(abandon, "Abandon", () => QuestDesk.Abandon(job), null, 0f);
        ((RectTransform)abandon.transform).TopRight(14f, 102f, 110f, 30f);
        Button act = null;
        if (clearing)
        {
            act = Ui.Button(card, expanded ? "Hide bodies" : "Show bodies", expanded ? UiButton.ChipOn : UiButton.Normal, () =>
            {
                job.Shown = !job.Shown;
                if (Player.Active != null) Player.Active.Save();
            }, 16f);
        }
        else act = Ui.Button(card, "Deliver", UiButton.Primary, () => QuestDesk.HandIn(job), 17f);
        ((RectTransform)act.transform).TopRight(132f, 102f, 130f, 30f);
        Button order = null;
        if (job.Task == JobKind.Craft)
        {
            order = Ui.Button(card, "Order parts", UiButton.Normal, () => QuestDesk.OrderParts(job), 16f);
            ((RectTransform)order.transform).TopRight(270f, 102f, 120f, 30f);
            hint.rectTransform.TopBand(14f, 398f, 104f, 28f);
        }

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
            QuestStation station = QuestDesk.Find(job.StationKey);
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
            bool craft = job.Task == JobKind.Craft;
            progress.text = craft ? job.Made + " built, " + Ui.Num(job.Delivered) + " / " + job.Goal + " handed in"
                : Ui.Num(job.Delivered) + " / " + job.Goal.ToString("N0", CultureInfo.InvariantCulture) + " Mass " + MatterInfo.DisplayName(job.Wanted);
            if (order != null) order.interactable = job.Made < job.Goal;
            bar.Show(job.Delivered, 0f, job.Goal, job.Goal, Ui.Good);
            bool ok = QuestDesk.CanHandIn(job, out string why);
            hint.text = ok ? Ui.Colored(why, Ui.HexGood) : why;
            act.interactable = ok;
        });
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
            QuestRecord standing = QuestDesk.RecordOf(station);
            string theme = StationThemes.Name(standing.Theme);
            Ui.Label(head, station.StationName + Ui.Colored("  " + (theme.Length > 0 ? theme + "  ·  " : "") + StandingRules.NameOf(standing.Level), Ui.HexDim), 20f, Ui.Accent, UiWeight.Bold)
                .rectTransform.TopBand(4f, 160f, 4f, 28f);
            TMP_Text far = Ui.Label(head, "", 17f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
            far.rectTransform.TopRight(4f, 4f, 150f, 28f);
            region.Refresh.Add(() => far.text = station != null ? StationDistance(station) : "");
            foreach (JobOffer offer in QuestDesk.Offers(station, true)) OfferRow(region, station, offer);
            BodyOfferRow(region, station);
        }
    }

    void OfferRow(Region region, QuestStation station, JobOffer offer)
    {
        PlayerState state = JobState;
        ActiveJob taken = state.Jobs.Find(station.JobKey, offer.Kind);
        bool prize = offer.PaysPart || offer.PaysBlueprint;
        RectTransform row = Ui.Row(region.Root, 80f, Ui.Card, Ui.CardEdge);
        Caption(row, QuestDesk.KindName(offer.Kind)).rectTransform.TopLeft(14f, 8f, 200f, 18f);
        Ui.Label(row, QuestDesk.Title(offer, true), 20f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 300f, 26f, 28f);
        Ui.Label(row, QuestDesk.HowText(offer), 16f, prize || offer.Kind == JobKind.Chain ? Ui.Gold : Ui.Dim, UiWeight.Medium).rectTransform.TopBand(14f, 300f, 52f, 22f);
        Ui.Label(row, QuestDesk.RewardText(offer), prize ? 15f : 20f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight)
            .rectTransform.TopRight(150f, 12f, prize ? 230f : 130f, 28f);
        Button accept = Ui.Button(row, taken != null ? "Taken" : "Accept", taken != null ? UiButton.Ghost : UiButton.Primary, () => QuestDesk.Accept(station, offer), 18f);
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
        Ui.Label(row, "Always on: tow it into the station's bay. Pays " + station.BodyPayText, 16f, Ui.Dim, UiWeight.Medium).rectTransform.TopBand(14f, 170f, 52f, 22f);
        Ui.Label(row, "always on", 17f, Ui.Faint, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(14f, 26f, 140f, 28f);
    }
}
