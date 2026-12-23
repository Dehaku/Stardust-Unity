using System;
using System.Collections.Generic;

/// <summary>A job the player has accepted. Bodies are named by their stable ids (BodyId.Key), never by where they are.</summary>
public sealed class ActiveJob
{
    public int Id;
    public JobKind Kind;
    /// <summary>The station that gave it (QuestStation.JobKey) and its name for when it isn't loaded.</summary>
    public string StationKey, StationName;
    public Matter Wanted;
    /// <summary>Delivery: Mass wanted, Mass handed in so far, and the credits paid so far.</summary>
    public int Goal;
    public float Delivered;
    public int Paid;
    /// <summary>What the whole job pays (credits; for a job that PaysPart, what the part is worth).</summary>
    public int Reward;
    /// <summary>It pays a Specialized producer (RewardPart, tier 1) when done, instead of credits.</summary>
    public bool PaysPart;
    public PartKind RewardPart;
    /// <summary>Clearing: the bodies to harvest (BodyId.Key) and how many of them are gone.</summary>
    public readonly List<string> Bodies = new List<string>();
    public int Gone;
    /// <summary>Clearing: the player asked to see the bodies (green squares round them on screen, and their list). Saved with the job; off in a save from before it.</summary>
    public bool Shown;
    /// <summary>When it was accepted (DateTime ticks, local time). 0 in a job saved before the history.</summary>
    public long AcceptedAt;

    public int Total => Kind == JobKind.Clearing ? Bodies.Count : Goal;
    public float Progress => Kind == JobKind.Clearing ? Gone : Delivered;
    /// <summary>0 to 1.</summary>
    public float Fraction => Total > 0 ? Math.Min(1f, Progress / Total) : 0f;
}

/// <summary>How a job in the history ended. Failed and Expired are ready but nothing fails or times out yet.</summary>
public enum JobOutcome { Completed, Abandoned, Failed, Expired }

/// <summary>One finished job in the history.</summary>
public sealed class JobRecord
{
    public JobKind Kind;
    public JobOutcome Outcome;
    public string Title, StationKey, StationName, Note;
    /// <summary>DateTime ticks (local time); AcceptedAt is 0 when there was no accepting (a Body delivery).</summary>
    public long AcceptedAt, FinishedAt;
    /// <summary>What it was meant to pay (0 for a Body delivery, which pays 2x the body's value, whatever the body).</summary>
    public int Promised;
    /// <summary>What it really paid.</summary>
    public int Paid;
    /// <summary>The part it paid (a producer's name), or null.</summary>
    public string PaidPart;
}

/// <summary>
/// The player's accepted jobs and how many each station has had done. Rewards add credits through the caller (PlayerState.AddCredits); this
/// only works out what is owed. Saved with the player (JobLogData). Plain logic, no scene.
/// </summary>
public sealed class JobLog
{
    readonly List<ActiveJob> active = new List<ActiveJob>();
    readonly Dictionary<string, int> done = new Dictionary<string, int>();
    readonly List<JobRecord> history = new List<JobRecord>();
    readonly List<PartType> owed = new List<PartType>();
    int nextId = 1;

    /// <summary>The most records kept; the oldest go first.</summary>
    public const int MaxHistory = 50;
    /// <summary>The clock for timestamps (tests replace it).</summary>
    public static Func<DateTime> Now = () => DateTime.Now;

    public IReadOnlyList<ActiveJob> Active => active;
    /// <summary>Finished jobs, oldest first.</summary>
    public IReadOnlyList<JobRecord> History => history;
    /// <summary>Parts that finished jobs have won and the player hasn't been given yet (TakeOwedParts); saved, so none is lost.</summary>
    public IReadOnlyList<PartType> OwedParts => owed;
    /// <summary>Jobs finished, all stations together.</summary>
    public int CompletedTotal { get; private set; }
    /// <summary>Jobs accepted since this log was made (not saved; the First Hour reads the difference between looks).</summary>
    public int AcceptedCount { get; private set; }

    static string DoneKey(string stationKey, JobKind kind) => stationKey + "|" + (int)kind;

    /// <summary>How many jobs of a kind the station has had done (its next offer grows with it).</summary>
    public int Completed(string stationKey, JobKind kind) => done.TryGetValue(DoneKey(stationKey, kind), out int n) ? n : 0;

    /// <summary>The job of this kind accepted from the station, or null.</summary>
    public ActiveJob Find(string stationKey, JobKind kind)
    {
        foreach (ActiveJob j in active) if (j.Kind == kind && j.StationKey == stationKey) return j;
        return null;
    }

    public ActiveJob Get(int id)
    {
        foreach (ActiveJob j in active) if (j.Id == id) return j;
        return null;
    }

    /// <summary>The Mass of a matter the accepted Delivery jobs still want, all together, and how many of them want it.</summary>
    public float StillWanted(Matter matter, out int jobs)
    {
        float mass = 0f;
        jobs = 0;
        foreach (ActiveJob j in active)
        {
            if (j.Kind != JobKind.Delivery || j.Wanted != matter || !(j.Goal - j.Delivered > 0f)) continue;
            mass += j.Goal - j.Delivered;
            jobs++;
        }
        return mass;
    }

    public bool IsFull => active.Count >= JobRules.MaxActive;

    /// <summary>Whether a body is already a target of an accepted Clearing job.</summary>
    public bool IsTarget(string bodyKey)
    {
        foreach (ActiveJob j in active) if (j.Kind == JobKind.Clearing && j.Bodies.Contains(bodyKey)) return true;
        return false;
    }

    /// <summary>Accepts an offer. Null (and Why says so) when there are too many jobs, the station's job of that kind is already taken, or a Clearing job has too few bodies.</summary>
    public ActiveJob Accept(JobOffer offer, string stationKey, string stationName, IList<string> bodies, out string why)
    {
        why = null;
        if (offer == null || offer.Kind == JobKind.Body) { why = "That isn't a job to accept"; return null; }
        if (IsFull) { why = "You can only hold " + JobRules.MaxActive + " jobs at once"; return null; }
        if (Find(stationKey, offer.Kind) != null) { why = "Already accepted"; return null; }
        var job = new ActiveJob
        {
            Id = nextId, Kind = offer.Kind, StationKey = stationKey, StationName = stationName,
            Wanted = offer.Wanted, Goal = offer.GoalMass, Reward = offer.Reward, AcceptedAt = Now().Ticks,
            PaysPart = offer.PaysPart && SpecializedProducers.Is(offer.RewardPart), RewardPart = offer.RewardPart,
        };
        if (offer.Kind == JobKind.Clearing)
        {
            if (bodies == null || bodies.Count < offer.BodyCount) { why = "Not enough asteroids surveyed near " + stationName; return null; }
            for (int i = 0; i < offer.BodyCount; i++) job.Bodies.Add(bodies[i]);
        }
        nextId++;
        AcceptedCount++;
        active.Add(job);
        return job;
    }

    public bool Abandon(int id)
    {
        ActiveJob j = Get(id);
        if (j == null) return false;
        Finish(j, JobOutcome.Abandoned);
        return true;
    }

    /// <summary>A job's plain title ("Deliver 50 Mass of Iron").</summary>
    public static string TitleOf(ActiveJob job) => job.Kind == JobKind.Delivery
        ? "Deliver " + job.Goal.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " Mass of " + MatterInfo.DisplayName(job.Wanted)
        : "Clear the " + job.Bodies.Count + " nearest asteroids";

    void Record(JobRecord r)
    {
        history.Add(r);
        while (history.Count > MaxHistory) history.RemoveAt(0);
    }

    /// <summary>
    /// Hands in what a Delivery job wants from a hold: as much as the hold has, up to what is still owed. Returns the credits to pay now
    /// (2x the matter's price for the Mass handed in, the rest of the reward when it is done); Taken is the Mass handed in. Partial deliveries count.
    /// </summary>
    public int Deliver(ActiveJob job, IMatterStore cargo, out float taken)
    {
        taken = 0f;
        if (job == null || job.Kind != JobKind.Delivery || cargo == null || !active.Contains(job)) return 0;
        float owed = job.Goal - job.Delivered;
        float have = cargo.Amount(job.Wanted);
        float take = Math.Min(owed, have);
        if (!(take > 0f)) return 0;
        taken = cargo.Take(job.Wanted, take);
        if (!(taken > 0f)) return 0;
        job.Delivered += taken;
        bool finished = job.Goal - job.Delivered < 0.01f;
        if (finished) job.Delivered = job.Goal;
        int owedNow = job.PaysPart ? 0 : finished ? job.Reward : Math.Min(job.Reward, JobRules.DeliveryReward(job.Wanted, job.Delivered));
        int pay = Math.Max(0, owedNow - job.Paid);
        job.Paid += pay;
        if (finished) Finish(job, JobOutcome.Completed);
        return pay;
    }

    /// <summary>
    /// Looks at the Clearing jobs: counts each one's bodies that are gone (IsGone gets a BodyId.Key). A job whose bodies are all gone pays its
    /// reward and is done. Finished receives those jobs; returns the credits owed.
    /// </summary>
    public int Sweep(Func<string, bool> isGone, List<ActiveJob> finished)
    {
        int credits = 0;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            ActiveJob j = active[i];
            if (j.Kind != JobKind.Clearing) continue;
            int gone = 0;
            foreach (string key in j.Bodies) if (isGone(key)) gone++;
            j.Gone = gone;
            if (j.Bodies.Count == 0 || gone < j.Bodies.Count) continue;
            if (!j.PaysPart) { credits += j.Reward; j.Paid = j.Reward; }
            finished?.Add(j);
            Finish(j, JobOutcome.Completed);
        }
        return credits;
    }

    /// <summary>The parts won and not yet given (a Quest job that paid a producer): empties the list, and the caller must put them in the player's hands.</summary>
    public List<PartType> TakeOwedParts()
    {
        var list = new List<PartType>(owed);
        owed.Clear();
        return list;
    }

    void Finish(ActiveJob job, JobOutcome outcome)
    {
        active.Remove(job);
        string paidPart = null;
        if (outcome == JobOutcome.Completed)
        {
            if (job.PaysPart)
            {
                var part = new PartType(job.RewardPart, JobRules.ProducerTier);
                owed.Add(part);
                paidPart = part.Name;
            }
            string key = DoneKey(job.StationKey, job.Kind);
            done[key] = Completed(job.StationKey, job.Kind) + 1;
            CompletedTotal++;
        }
        string note = null;
        if (outcome != JobOutcome.Completed && job.Kind == JobKind.Delivery && job.Delivered > 0f) note = "handed in " + (int)job.Delivered + " of " + job.Goal + " Mass";
        else if (outcome != JobOutcome.Completed && job.Kind == JobKind.Clearing && job.Gone > 0) note = job.Gone + " of " + job.Bodies.Count + " cleared";
        Record(new JobRecord
        {
            Kind = job.Kind, Outcome = outcome, Title = TitleOf(job), StationKey = job.StationKey, StationName = job.StationName, Note = note,
            AcceptedAt = job.AcceptedAt, FinishedAt = Now().Ticks, Promised = job.PaysPart ? 0 : job.Reward, Paid = job.Paid, PaidPart = paidPart,
        });
    }

    /// <summary>Counts a Body delivery the station paid for as a job done (it has no accepted job).</summary>
    public void NoteBodyDone(string stationKey) => NoteBodyDone(stationKey, stationKey, null, 0, null);

    /// <summary>Counts a Body delivery as a job done and records it: Title is what the request asked, Paid what the body fetched.</summary>
    public void NoteBodyDone(string stationKey, string stationName, string title, int paid, string note)
    {
        string key = DoneKey(stationKey, JobKind.Body);
        done[key] = Completed(stationKey, JobKind.Body) + 1;
        CompletedTotal++;
        long now = Now().Ticks;
        Record(new JobRecord
        {
            Kind = JobKind.Body, Outcome = JobOutcome.Completed, Title = title ?? "Deliver a body", StationKey = stationKey, StationName = stationName ?? stationKey,
            Note = note, AcceptedAt = 0, FinishedAt = now, Promised = 0, Paid = paid,
        });
    }

    public void Clear()
    {
        active.Clear();
        done.Clear();
        history.Clear();
        owed.Clear();
        nextId = 1;
        CompletedTotal = 0;
    }

    // ------------------------------------------------------------------ saving

    public JobLogData ToData()
    {
        var data = new JobLogData { nextId = nextId, completedTotal = CompletedTotal, jobs = new ActiveJobData[active.Count], done = new JobDoneData[done.Count] };
        for (int i = 0; i < active.Count; i++)
        {
            ActiveJob j = active[i];
            data.jobs[i] = new ActiveJobData
            {
                id = j.Id, kind = (int)j.Kind, stationKey = j.StationKey, stationName = j.StationName, wanted = (int)j.Wanted,
                goal = j.Goal, delivered = j.Delivered, paid = j.Paid, reward = j.Reward, bodies = j.Bodies.ToArray(), shown = j.Shown, acceptedAt = j.AcceptedAt,
                rewardPart = j.PaysPart ? j.RewardPart.ToString() : null,
            };
        }
        data.history = new JobRecordData[history.Count];
        for (int i = 0; i < history.Count; i++)
        {
            JobRecord r = history[i];
            data.history[i] = new JobRecordData
            {
                kind = (int)r.Kind, outcome = (int)r.Outcome, title = r.Title, stationKey = r.StationKey, stationName = r.StationName, note = r.Note,
                acceptedAt = r.AcceptedAt, finishedAt = r.FinishedAt, promised = r.Promised, paid = r.Paid, paidPart = r.PaidPart,
            };
        }
        data.owedParts = new int[owed.Count];
        for (int i = 0; i < owed.Count; i++) data.owedParts[i] = owed[i].Slot;
        int n = 0;
        foreach (KeyValuePair<string, int> d in done) data.done[n++] = new JobDoneData { key = d.Key, count = d.Value };
        return data;
    }

    /// <summary>Restores saved jobs; null (a save from before jobs) leaves none.</summary>
    public void Apply(JobLogData data)
    {
        Clear();
        if (data == null) return;
        nextId = Math.Max(1, data.nextId);
        CompletedTotal = Math.Max(0, data.completedTotal);
        if (data.jobs != null)
            foreach (ActiveJobData d in data.jobs)
            {
                if (d == null || string.IsNullOrEmpty(d.stationKey) || d.kind < 0 || d.kind > (int)JobKind.Clearing) continue;
                var j = new ActiveJob
                {
                    Id = d.id, Kind = (JobKind)d.kind, StationKey = d.stationKey, StationName = d.stationName ?? d.stationKey, Wanted = (Matter)d.wanted,
                    Goal = Math.Max(0, d.goal), Delivered = Math.Max(0f, d.delivered), Paid = Math.Max(0, d.paid), Reward = Math.Max(0, d.reward), Shown = d.shown, AcceptedAt = d.acceptedAt,
                };
                if (d.bodies != null) j.Bodies.AddRange(d.bodies);
                if (!string.IsNullOrEmpty(d.rewardPart) && PartKindNames.TryParse(d.rewardPart, out PartKind rk) && SpecializedProducers.Is(rk)) { j.PaysPart = true; j.RewardPart = rk; }
                if (j.Kind == JobKind.Delivery && j.Goal <= 0) continue;
                if (j.Kind == JobKind.Clearing && j.Bodies.Count == 0) continue;
                nextId = Math.Max(nextId, j.Id + 1);
                active.Add(j);
            }
        if (data.history != null)
            foreach (JobRecordData d in data.history)
            {
                if (d == null || d.kind < 0 || d.kind > (int)JobKind.Body || d.outcome < 0 || d.outcome > (int)JobOutcome.Expired) continue;
                Record(new JobRecord
                {
                    Kind = (JobKind)d.kind, Outcome = (JobOutcome)d.outcome, Title = d.title ?? "", StationKey = d.stationKey, StationName = d.stationName ?? d.stationKey ?? "",
                    Note = d.note, AcceptedAt = d.acceptedAt, FinishedAt = d.finishedAt, Promised = d.promised, Paid = d.paid, PaidPart = d.paidPart,
                });
            }
        if (data.owedParts != null)
            foreach (int slot in data.owedParts) if (PartType.TryFromSlot(slot, out PartType part)) owed.Add(part);
        if (data.done != null)
            foreach (JobDoneData d in data.done)
                if (d != null && !string.IsNullOrEmpty(d.key) && d.count > 0) done[d.key] = d.count;
    }
}

/// <summary>The jobs in player.json (absent in a save from before jobs).</summary>
[Serializable]
public sealed class JobLogData
{
    public int nextId = 1;
    public int completedTotal;
    public ActiveJobData[] jobs;
    public JobDoneData[] done;
    /// <summary>Finished jobs, oldest first (absent in a save from before the history).</summary>
    public JobRecordData[] history;
    /// <summary>Parts won by finished jobs and not given yet (PartType.Slot each); absent in older saves.</summary>
    public int[] owedParts;
}

[Serializable]
public sealed class ActiveJobData
{
    public int id, kind, wanted, goal, paid, reward;
    public float delivered;
    public string stationKey, stationName;
    public string[] bodies;
    public bool shown;
    public long acceptedAt;
    /// <summary>The producer it pays instead of credits (a PartKind name), or empty.</summary>
    public string rewardPart;
}

[Serializable]
public sealed class JobRecordData
{
    public int kind, outcome, promised, paid;
    public string title, stationKey, stationName, note;
    public long acceptedAt, finishedAt;
    /// <summary>The part it paid (a producer's name), or empty.</summary>
    public string paidPart;
}

[Serializable]
public sealed class JobDoneData
{
    public string key;
    public int count;
}
