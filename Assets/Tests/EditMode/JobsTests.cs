using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class JobsTests
{
    static JobOffer Delivery(Matter m = Matter.Iron, int goal = 50) => new JobOffer { Kind = JobKind.Delivery, Wanted = m, GoalMass = goal, Reward = JobRules.DeliveryReward(m, goal) };
    static JobOffer Clearing(int n = 4) => new JobOffer { Kind = JobKind.Clearing, BodyCount = n, Reward = JobRules.ClearingReward(n) };

    [Test]
    public void DefaultDelivery_PaysAHundred()
    {
        Assert.AreEqual(1f, Economy.BasePrice(Matter.Iron), 1e-4f, "the example in ECONOMY.md assumes a 1 credit matter");
        Assert.AreEqual(100, JobRules.DeliveryReward(Matter.Iron, 50f));
        Assert.AreEqual(300, JobRules.DeliveryReward(Matter.Nickel, 50f), "Nickel is 3 credits a Mass");
    }

    [Test]
    public void Clearing_PaysTwoDeliveriesForTheDefaultSize()
    {
        Assert.AreEqual(200, JobRules.ClearingReward(JobRules.DefaultClearCount));
        Assert.AreEqual(300, JobRules.ClearingReward(6));
        Assert.Greater(JobRules.ClearingReward(5), JobRules.ClearingReward(3));
    }

    [Test]
    public void Offers_AreSeededAndStable()
    {
        for (int completed = 0; completed < 4; completed++)
        {
            JobOffer a = JobRules.MakeOffer(JobKind.Delivery, 12345, completed), b = JobRules.MakeOffer(JobKind.Delivery, 12345, completed);
            Assert.AreEqual(a.Wanted, b.Wanted);
            Assert.AreEqual(a.GoalMass, b.GoalMass);
            Assert.AreEqual(a.Reward, b.Reward);
            JobOffer c = JobRules.MakeOffer(JobKind.Clearing, 12345, completed), d = JobRules.MakeOffer(JobKind.Clearing, 12345, completed);
            Assert.AreEqual(c.BodyCount, d.BodyCount);
        }
        Assert.IsNull(JobRules.MakeOffer(JobKind.Body, 1, 0), "the Body delivery request is the station's own");
    }

    [Test]
    public void Offers_AreReasonable()
    {
        for (long seed = 1; seed < 200; seed++)
        {
            JobOffer del = JobRules.MakeOffer(JobKind.Delivery, seed, 0);
            Assert.IsTrue(MatterInfo.IsOre(del.Wanted), "asks for what bodies hold");
            Assert.GreaterOrEqual(del.GoalMass, 1);
            Assert.AreEqual(JobRules.DeliveryReward(del.Wanted, del.GoalMass), del.Reward);
            Assert.That(del.Reward, Is.InRange(50, 200), "a first Delivery pays about 100");
            JobOffer clr = JobRules.MakeOffer(JobKind.Clearing, seed, 0);
            Assert.That(clr.BodyCount, Is.InRange(JobRules.MinClearCount, JobRules.MaxClearCount));
            Assert.AreEqual(JobRules.ClearingReward(clr.BodyCount), clr.Reward);
        }
    }

    [Test]
    public void Offers_GrowWithJobsDone()
    {
        Assert.Greater(JobRules.Scale(3), JobRules.Scale(0));
        Assert.AreEqual(JobRules.Scale(JobRules.MaxGrowth), JobRules.Scale(JobRules.MaxGrowth + 20), 1e-6f);
    }

    [Test]
    public void Tidy_RoundsGoals()
    {
        Assert.AreEqual(50, JobRules.Tidy(50.0));
        Assert.AreEqual(35, JobRules.Tidy(33.3));
        Assert.AreEqual(120, JobRules.Tidy(118.0));
        Assert.AreEqual(1, JobRules.Tidy(0.2));
    }

    [Test]
    public void Accept_HoldsLimitsAndOnePerKindPerStation()
    {
        var log = new JobLog();
        Assert.IsNotNull(log.Accept(Delivery(), "A", "Alpha", null, out _));
        ActiveJob dup = log.Accept(Delivery(), "A", "Alpha", null, out string why);
        Assert.IsNull(dup);
        Assert.AreEqual("Already accepted", why);
        Assert.IsNotNull(log.Accept(Delivery(), "B", "Beta", null, out _), "another station may offer the same kind");
        Assert.IsNull(log.Accept(Clearing(), "A", "Alpha", new[] { "0_0_0_1" }, out _), "too few bodies for a Clearing job");
        for (int i = 0; log.Active.Count < JobRules.MaxActive; i++) log.Accept(Delivery(), "S" + i, "S", null, out _);
        Assert.IsNull(log.Accept(Delivery(), "Z", "Zed", null, out _), "no more than the cap");
        Assert.IsNull(log.Accept(new JobOffer { Kind = JobKind.Body }, "Q", "Q", null, out _), "Body delivery is not accepted");
    }

    [Test]
    public void Deliver_PartialThenFinish()
    {
        var log = new JobLog();
        ActiveJob job = log.Accept(Delivery(Matter.Iron, 50), "A", "Alpha", null, out _);
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Iron, 20f);
        hold.Add(Matter.Nickel, 10f);
        int pay = log.Deliver(job, hold, out float taken);
        Assert.AreEqual(20f, taken, 1e-4f);
        Assert.AreEqual(40, pay);
        Assert.AreEqual(0f, hold.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(10f, hold.Amount(Matter.Nickel), 1e-4f, "other matter stays");
        Assert.AreEqual(1, log.Active.Count);
        Assert.AreEqual(0, log.Deliver(job, hold, out taken), "nothing to hand in");

        hold.Add(Matter.Iron, 100f);
        pay = log.Deliver(job, hold, out taken);
        Assert.AreEqual(30f, taken, 1e-4f);
        Assert.AreEqual(60, pay, "the rest of the reward");
        Assert.AreEqual(70f, hold.Amount(Matter.Iron), 1e-4f, "never more than the goal");
        Assert.AreEqual(0, log.Active.Count);
        Assert.AreEqual(1, log.Completed("A", JobKind.Delivery));
        Assert.AreEqual(1, log.CompletedTotal);
    }

    [Test]
    public void Deliver_RoundingNeverOverpays()
    {
        var log = new JobLog();
        JobOffer offer = Delivery(Matter.Regolith, 37); // 1.1 credits a Mass
        ActiveJob job = log.Accept(offer, "A", "Alpha", null, out _);
        var hold = new ShipStorage(500f);
        int total = 0;
        for (int i = 0; i < 37 && log.Active.Count > 0; i++)
        {
            hold.Add(Matter.Regolith, 1f);
            total += log.Deliver(job, hold, out _);
        }
        Assert.AreEqual(offer.Reward, total);
    }

    [Test]
    public void Clearing_PaysWhenEveryBodyIsGone()
    {
        var log = new JobLog();
        string[] bodies = { "0_0_0_1", "0_0_0_2", "0_0_0_3", "0_0_0_4" };
        ActiveJob job = log.Accept(Clearing(4), "A", "Alpha", bodies, out _);
        var gone = new HashSet<string>();
        var finished = new List<ActiveJob>();
        gone.Add(bodies[0]); gone.Add(bodies[2]);
        Assert.AreEqual(0, log.Sweep(gone.Contains, finished));
        Assert.AreEqual(2, job.Gone);
        Assert.AreEqual(0.5f, job.Fraction, 1e-4f);
        Assert.AreEqual(0, finished.Count);
        gone.Add(bodies[1]); gone.Add(bodies[3]);
        Assert.AreEqual(200, log.Sweep(gone.Contains, finished));
        Assert.AreEqual(1, finished.Count);
        Assert.AreEqual(0, log.Active.Count);
        Assert.AreEqual(0, log.Sweep(gone.Contains, finished), "paid once");
    }

    [Test]
    public void Clearing_BodiesAreTakenByOneJobOnly()
    {
        var log = new JobLog();
        log.Accept(Clearing(3), "A", "Alpha", new[] { "0_0_0_1", "0_0_0_2", "0_0_0_3" }, out _);
        Assert.IsTrue(log.IsTarget("0_0_0_2"));
        Assert.IsFalse(log.IsTarget("0_0_0_9"));
    }

    [Test]
    public void Abandon_DropsTheJobAndKeepsTheHistory()
    {
        var log = new JobLog();
        ActiveJob job = log.Accept(Delivery(), "A", "Alpha", null, out _);
        Assert.IsTrue(log.Abandon(job.Id));
        Assert.IsFalse(log.Abandon(job.Id));
        Assert.AreEqual(0, log.Completed("A", JobKind.Delivery), "abandoned is not done: the same offer comes back");
        Assert.IsNotNull(log.Accept(Delivery(), "A", "Alpha", null, out _));
    }

    [Test]
    public void SaveAndLoad_KeepsJobsAndProgress()
    {
        var log = new JobLog();
        ActiveJob del = log.Accept(Delivery(Matter.Nickel, 20), "g123", "Alpha", null, out _);
        var hold = new ShipStorage(100f);
        hold.Add(Matter.Nickel, 8f);
        log.Deliver(del, hold, out _);
        ActiveJob clr = log.Accept(Clearing(3), "h:Home", "Home", new[] { "1_-2_3_40", "1_-2_3_41", "1_-2_3_42" }, out _);
        log.NoteBodyDone("h:Home");

        string json = JsonUtility.ToJson(log.ToData());
        var loaded = new JobLog();
        loaded.Apply(JsonUtility.FromJson<JobLogData>(json));
        Assert.AreEqual(2, loaded.Active.Count);
        ActiveJob d = loaded.Find("g123", JobKind.Delivery);
        Assert.AreEqual(8f, d.Delivered, 1e-4f);
        Assert.AreEqual(20, d.Goal);
        Assert.AreEqual(Matter.Nickel, d.Wanted);
        Assert.AreEqual(del.Paid, d.Paid);
        ActiveJob c = loaded.Find("h:Home", JobKind.Clearing);
        CollectionAssert.AreEqual(clr.Bodies, c.Bodies);
        Assert.AreEqual(1, loaded.Completed("h:Home", JobKind.Body));
        Assert.AreEqual(1, loaded.CompletedTotal);
        ActiveJob next = loaded.Accept(Delivery(), "other", "Other", null, out _);
        Assert.AreNotEqual(d.Id, next.Id);
        Assert.AreNotEqual(c.Id, next.Id, "new ids never repeat a loaded one");
    }

    [Test]
    public void ShownBodies_AreOnAtFirstSurviveASaveAndOldSavesAreOff()
    {
        var log = new JobLog();
        ActiveJob job = log.Accept(new JobOffer { Kind = JobKind.Clearing, BodyCount = 2, Reward = 10 }, "A", "Alpha", new[] { "k1", "k2" }, out _);
        Assert.IsNotNull(job);
        Assert.IsTrue(job.Shown);
        var other = new JobLog();
        other.Apply(JsonUtility.FromJson<JobLogData>(JsonUtility.ToJson(log.ToData())));
        Assert.IsTrue(other.Active[0].Shown);
        job.Shown = false;
        other.Apply(JsonUtility.FromJson<JobLogData>(JsonUtility.ToJson(log.ToData())));
        Assert.IsFalse(other.Active[0].Shown, "hidden stays hidden");
        var old = new JobLog();
        old.Apply(new JobLogData { jobs = new[] { new ActiveJobData { id = 1, kind = (int)JobKind.Clearing, stationKey = "A", bodies = new[] { "k1" } } } });
        Assert.IsFalse(old.Active[0].Shown);
    }

    [Test]
    public void OldSaveWithoutJobs_Loads()
    {
        var state = new PlayerState();
        state.Jobs.Accept(Delivery(), "A", "Alpha", null, out _);
        state.Apply(new PlayerData { credits = 500 });
        Assert.AreEqual(500, state.Credits);
        Assert.AreEqual(0, state.Jobs.Active.Count);
        state.Jobs.Apply(null);
        Assert.AreEqual(0, state.Jobs.Active.Count);
    }

    [Test]
    public void PlayerState_SavesJobsAndNewGameClearsThem()
    {
        var state = new PlayerState();
        state.Jobs.Accept(Delivery(), "A", "Alpha", null, out _);
        PlayerData data = JsonUtility.FromJson<PlayerData>(JsonUtility.ToJson(state.ToData()));
        var other = new PlayerState();
        other.Apply(data);
        Assert.AreEqual(1, other.Jobs.Active.Count);
        other.NewGame();
        Assert.AreEqual(0, other.Jobs.Active.Count);
    }

    [Test]
    public void Apply_SkipsBrokenEntries()
    {
        var data = new JobLogData
        {
            jobs = new[]
            {
                new ActiveJobData { id = 1, kind = (int)JobKind.Delivery, stationKey = "A", goal = 0, reward = 10 },
                new ActiveJobData { id = 2, kind = (int)JobKind.Clearing, stationKey = "A", bodies = new string[0] },
                new ActiveJobData { id = 3, kind = 9, stationKey = "A", goal = 5 },
                new ActiveJobData { id = 4, kind = (int)JobKind.Delivery, stationKey = "A", goal = 5, reward = 10 },
            },
        };
        var log = new JobLog();
        log.Apply(data);
        Assert.AreEqual(1, log.Active.Count);
        Assert.AreEqual(4, log.Active[0].Id);
    }

    [Test]
    public void History_RecordsCompleteAndAbandon()
    {
        var log = new JobLog();
        ActiveJob del = log.Accept(Delivery(Matter.Iron, 50), "A", "Alpha", null, out _);
        Assert.AreNotEqual(0L, del.AcceptedAt);
        var hold = new ShipStorage(100f);
        hold.Add(Matter.Iron, 60f);
        log.Deliver(del, hold, out _);
        ActiveJob clr = log.Accept(Clearing(3), "A", "Alpha", new[] { "k1", "k2", "k3" }, out _);
        log.Abandon(clr.Id);
        Assert.AreEqual(2, log.History.Count);
        Assert.AreEqual(JobOutcome.Completed, log.History[0].Outcome);
        Assert.AreEqual(100, log.History[0].Promised);
        Assert.AreEqual(100, log.History[0].Paid);
        Assert.AreEqual("Deliver 50 Mass of " + MatterInfo.DisplayName(Matter.Iron), log.History[0].Title);
        Assert.AreEqual(JobOutcome.Abandoned, log.History[1].Outcome);
        Assert.AreEqual(0, log.History[1].Paid);
        Assert.GreaterOrEqual(log.History[1].FinishedAt, log.History[1].AcceptedAt);
    }

    [Test]
    public void History_RecordsASweepAndABodyTurnIn()
    {
        var log = new JobLog();
        log.Accept(Clearing(3), "A", "Alpha", new[] { "k1", "k2", "k3" }, out _);
        log.Sweep(k => true, null);
        log.NoteBodyDone("A", "Alpha", "Deliver a body", 300, "2x body value");
        Assert.AreEqual(2, log.History.Count);
        Assert.AreEqual(JobKind.Clearing, log.History[0].Kind);
        Assert.AreEqual(log.History[0].Promised, log.History[0].Paid);
        Assert.AreEqual(JobKind.Body, log.History[1].Kind);
        Assert.AreEqual(300, log.History[1].Paid);
        Assert.AreEqual(0L, log.History[1].AcceptedAt);
    }

    [Test]
    public void History_KeepsTheNewestFifty()
    {
        var log = new JobLog();
        for (int i = 0; i < JobLog.MaxHistory + 7; i++) log.NoteBodyDone("A", "Alpha", "Body " + i, i, null);
        Assert.AreEqual(JobLog.MaxHistory, log.History.Count);
        Assert.AreEqual("Body 7", log.History[0].Title);
        Assert.AreEqual("Body " + (JobLog.MaxHistory + 6), log.History[JobLog.MaxHistory - 1].Title);
    }

    [Test]
    public void History_SurvivesASaveAndOldSavesHaveNone()
    {
        var log = new JobLog();
        ActiveJob job = log.Accept(Delivery(), "A", "Alpha", null, out _);
        log.Abandon(job.Id);
        log.NoteBodyDone("A", "Alpha", "Deliver a body", 120, "2x body value");
        var loaded = new JobLog();
        loaded.Apply(JsonUtility.FromJson<JobLogData>(JsonUtility.ToJson(log.ToData())));
        Assert.AreEqual(2, loaded.History.Count);
        Assert.AreEqual(JobOutcome.Abandoned, loaded.History[0].Outcome);
        Assert.AreEqual(log.History[0].AcceptedAt, loaded.History[0].AcceptedAt);
        Assert.AreEqual(120, loaded.History[1].Paid);
        Assert.AreEqual("2x body value", loaded.History[1].Note);
        var old = new JobLog();
        old.Apply(new JobLogData());
        Assert.AreEqual(0, old.History.Count);
    }
}
