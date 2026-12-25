using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Fetch asteroids for a grinder order: which rock a tug can tow, where it is delivered, and the brain's steps.</summary>
public class FetchTests
{
    const float Dt = 0.02f;

    static FetchInput Ready() => new FetchInput
    {
        Dt = Dt, HasTractor = true, TargetExists = true, TargetLive = true, TargetName = "Grinder 1", SelfName = "Tug 1",
        TargetHasGrinder = true, TowLimit = 1000f, Search = 2000f,
    };

    static RockCandidate Rock(int key, float gap, float mass, RockKind kind = RockKind.Asteroid, bool held = false, bool banned = false) =>
        new RockCandidate { Key = key, Kind = kind, Gap = gap, Mass = mass, Held = held, Banned = banned };

    /// <summary>Runs a few steps with the same input and returns the last command.</summary>
    static FetchCommand Run(FetchBrain brain, FetchInput input, int steps = 1)
    {
        FetchCommand c = default;
        for (int i = 0; i < steps; i++) c = brain.Step(input);
        return c;
    }

    // ------------------------------------------------------------------ what a tug can tow, and which rock

    [Test]
    public void TheTowLimitFollowsTheThrustAndTheTetherAndIsZeroWithNeither()
    {
        // 5,000 N of thrust at tier 1: 40% of it against 1.5 per Mass = 1,333 Mass.
        Assert.AreEqual(5000f * FetchRules.ThrustShare / FetchRules.HoldAcceleration, FetchRules.TowLimit(5000f, 10000f), 1e-3f);
        Assert.AreEqual(1333.3f, FetchRules.TowLimit(5000f, 10000f), 0.5f);
        // A weak tether is the limit when it is weaker than the share of thrust.
        Assert.AreEqual(300f / FetchRules.HoldAcceleration, FetchRules.TowLimit(50000f, 300f), 1e-3f);
        Assert.AreEqual(0f, FetchRules.TowLimit(0f, 10000f));
        Assert.AreEqual(0f, FetchRules.TowLimit(5000f, 0f));
    }

    [Test]
    public void ThePickIsTheNearestToTheGrinderThatIsLooseAndLightEnough()
    {
        var rocks = new List<RockCandidate>
        {
            Rock(0, 50f, 900f, held: true),            // clamped by someone
            Rock(1, 120f, 2500f),                      // too heavy
            Rock(2, 300f, 800f, banned: true),         // given up on
            Rock(3, 700f, 600f),                       // the one
            Rock(4, 900f, 100f),
            Rock(5, 40f, 50f, RockKind.Chip),          // chips are never fetched
            Rock(6, 30f, 50f, RockKind.Moon),
            Rock(7, 10f, 0.5f),                        // used up
            Rock(8, 2500f, 100f),                      // beyond 2 km
        };
        Assert.AreEqual(3, FetchRules.Pick(rocks, 1000f));
    }

    [Test]
    public void ARockWhoseMassIsNotKnownYetCanBePickedAndAHeavyOneCanNot()
    {
        var rocks = new List<RockCandidate> { Rock(0, 100f, 5000f), Rock(1, 400f, -1f) };
        Assert.AreEqual(1, FetchRules.Pick(rocks, 1000f), "an unloaded rock is checked when it loads");
        Assert.AreEqual(-1, FetchRules.Pick(new List<RockCandidate> { Rock(0, 100f, 5000f) }, 1000f));
    }

    [Test]
    public void WhenNoneFitsTheStatusSaysWhetherTheyWereTooHeavy()
    {
        var heavy = new List<RockCandidate> { Rock(0, 100f, 5000f) };
        Assert.AreEqual(-1, FetchRules.Pick(heavy, 1000f));
        Assert.AreEqual(FetchNone.AllTooHeavy, FetchRules.Why(heavy, 1000f));
        Assert.AreEqual(FetchNone.NoneInRange, FetchRules.Why(new List<RockCandidate>(), 1000f));
        Assert.AreEqual(FetchNone.NoneInRange, FetchRules.Why(new List<RockCandidate> { Rock(0, 5000f, 100f), Rock(1, 10f, 100f, held: true) }, 1000f));
        StringAssert.Contains("can tow", FetchRules.NoRockText("Grinder 1", "Tug 1", FetchNone.AllTooHeavy, 1333f));
        StringAssert.Contains("1333", FetchRules.NoRockText("Grinder 1", "Tug 1", FetchNone.AllTooHeavy, 1333f));
        StringAssert.DoesNotContain("tow", FetchRules.NoRockText("Grinder 1", "Tug 1", FetchNone.NoneInRange, 1333f));
    }

    // ------------------------------------------------------------------ where it waits

    [Test]
    public void WaitingSpotsAreOffTheFlankAndDifferPerShip()
    {
        foreach (int side in new[] { -1, 1 })
        {
            var seen = new List<Vec3>();
            for (int id = 1; id <= 10; id++)
            {
                Vec3 o = FetchRules.WaitOffset(id, 12f, side);
                Assert.GreaterOrEqual(o.X * side, 12f + 40f - 1e-3f, "about 40 m off the flank it was asked for");
                foreach (Vec3 other in seen) Assert.Greater((o - other).Magnitude, 12f, "tugs don't share a spot");
                seen.Add(o);
            }
        }
    }

    // ------------------------------------------------------------------ the order, step by step

    [Test]
    public void ItHoldsWithAClearStatusWhenItCannotWork()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.HasTractor = false;
        StringAssert.Contains("Towing tether", Run(brain, i).Status);
        i = Ready(); i.TargetExists = false;
        StringAssert.Contains("gone", Run(brain, i).Status);
        i = Ready(); i.TargetHasGrinder = false;
        StringAssert.Contains("no grinder", Run(brain, i).Status);
        i = Ready(); i.TargetLive = false;
        StringAssert.Contains("far away", Run(brain, i).Status);
        Assert.AreEqual(FetchMove.Hold, Run(brain, i).Move);
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);
    }

    [Test]
    public void ABusyGrinderMakesItWaitAtTheHoldingSpot()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.GrinderBusy = true;
        FetchCommand c = Run(brain, i);
        Assert.AreEqual(FetchMove.ToWaitSpot, c.Move);
        Assert.AreEqual("Waiting: Grinder 1 is busy", c.Status);
        Assert.AreEqual(FetchStage.Waiting, brain.Stage);
        // Free again: it looks for a rock.
        i.GrinderBusy = false;
        c = Run(brain, i);
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);
        Assert.IsTrue(c.WantCandidate);
    }

    [Test]
    public void WithNoRockItWaitsAndSaysWhyOnceItHasLooked()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.NoneWhy = FetchNone.AllTooHeavy;
        i.TowLimit = 1333f;
        FetchCommand c = Run(brain, i);
        Assert.IsTrue(c.WantCandidate);
        Assert.AreEqual(FetchMove.ToWaitSpot, c.Move);
        StringAssert.Contains("Tug 1 can tow", c.Status);
        StringAssert.Contains("1333", c.Status);
    }

    [Test]
    public void ItFliesToTheRockLatchesTowsFeedsAndGoesForTheNext()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true; i.CandidateName = "asteroid";

        // Finds one and takes it.
        FetchCommand c = Run(brain, i);
        Assert.IsTrue(c.TakeCandidate);
        Assert.AreEqual(FetchStage.Approaching, brain.Stage);
        i.CandidateFound = false;

        // Flies to it until the tether reaches.
        i.RockValid = true; i.Gap = 300f;
        c = Run(brain, i);
        Assert.AreEqual(FetchMove.ToRock, c.Move);
        i.CanLatch = true; i.Gap = 20f;
        c = Run(brain, i);
        Assert.AreEqual(FetchStage.Latching, brain.Stage);

        // Latches (the first step of Latching asks at once).
        c = Run(brain, i);
        Assert.AreEqual(FetchAct.Latch, c.Act);
        i.Latched = true;
        c = Run(brain, i);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);

        // Reels in before it moves.
        i.AtNose = false;
        Assert.AreEqual(FetchMove.ReelIn, Run(brain, i).Move);
        i.AtNose = true; i.RockToDeliver = 90f; i.RockSpeed = 1.2f;
        c = Run(brain, i);
        Assert.AreEqual(FetchMove.Tow, c.Move);
        StringAssert.Contains("Towing", c.Status);

        // Still moving on the post: it keeps towing; slow enough: it feeds the rock in.
        i.RockToDeliver = 0.5f; i.AtPost = i.AtFace = true; i.RockSpeed = 0.8f;
        Assert.AreEqual(FetchMove.Tow, Run(brain, i).Move);
        i.RockSpeed = 0.1f;
        c = Run(brain, i);
        Assert.AreEqual(FetchStage.Feeding, brain.Stage);
        Assert.AreEqual(FetchMove.Feed, c.Move);
        i.GrinderBusy = i.GrinderWorking = true; i.AtPost = false;
        c = Run(brain, i, (int)(FetchBrain.IdleRetrySeconds * 3f / Dt));
        Assert.AreEqual(FetchStage.Feeding, brain.Stage, "for as long as the grinder eats");
        Assert.AreEqual(FetchAct.None, c.Act);

        // Used up: the tether lets go of the crumbs and the order reports the delivery.
        i.RockValid = false;
        c = Run(brain, i);
        Assert.AreEqual(FetchAct.ReleaseTether, c.Act);
        Assert.AreEqual("Delivered asteroid to Grinder 1", c.Status);
        Assert.AreEqual(FetchMove.ToWaitSpot, c.Move, "it backs off to the holding spot");
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);

        // It doesn't start another rock at once; it waits for the grinder to report itself busy, then for it to finish.
        i = Ready(); i.CandidateFound = true; i.CandidateName = "asteroid";
        c = Run(brain, i);
        Assert.IsFalse(c.TakeCandidate, "the delivered message and the back-off come first");
        i.GrinderBusy = true;
        Run(brain, i, (int)(FetchBrain.DeliveredSeconds / Dt) + 5);
        Assert.AreEqual(FetchStage.Waiting, brain.Stage);
        i.GrinderBusy = false;
        Run(brain, i);
        c = Run(brain, i);
        Assert.IsTrue(c.TakeCandidate);
    }

    /// <summary>A brain feeding a rock at the face, and what it sees.</summary>
    static FetchBrain AtTheFace(out FetchInput i)
    {
        var brain = new FetchBrain();
        i = Ready();
        i.CandidateFound = true;
        Run(brain, i);
        i.CandidateFound = false; i.RockValid = i.CanLatch = i.Latched = i.AtNose = i.AtPost = i.AtFace = true; i.RockSpeed = 0.1f;
        Run(brain, i, 3);
        Assert.AreEqual(FetchStage.Feeding, brain.Stage);
        return brain;
    }

    [Test]
    public void AFullHoldOrADeadGrinderNeverCostsItTheRock()
    {
        FetchBrain brain = AtTheFace(out FetchInput i);
        i.GrinderStopped = "has a full hold";
        FetchCommand c = Run(brain, i, (int)(FetchBrain.IdleRetrySeconds * 10f / Dt));
        Assert.AreEqual(FetchStage.Feeding, brain.Stage);
        Assert.AreEqual(FetchAct.None, c.Act);
        Assert.AreEqual("Holding the asteroid: Grinder 1 has a full hold", c.Status);
        i.GrinderStopped = null;
        Assert.AreEqual("Feeding the asteroid to Grinder 1", Run(brain, i).Status);
    }

    [Test]
    public void ItDoesNotSetOutWhileTheGrinderCannotTakeRock()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true; i.GrinderStopped = "is switched off";
        FetchCommand c = Run(brain, i);
        Assert.IsFalse(c.TakeCandidate);
        Assert.AreEqual("Waiting: Grinder 1 is switched off", c.Status);
        i.GrinderStopped = null;
        Assert.IsTrue(Run(brain, i).TakeCandidate);
    }

    [Test]
    public void ARockTheGrinderIsNotReachingIsSetAgainOnceThenGivenUp()
    {
        FetchBrain brain = AtTheFace(out FetchInput i);
        FetchCommand c = default;
        int steps = (int)(FetchBrain.IdleRetrySeconds / Dt) + 5;
        for (int s = 0; s < steps && brain.Stage == FetchStage.Feeding; s++) c = brain.Step(i);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);
        Assert.IsFalse(c.AbandonRock);
        for (int s = 0; s < steps + 5 && brain.Stage != FetchStage.Seeking; s++) c = brain.Step(i);
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);
        Assert.IsTrue(c.AbandonRock);
        Assert.AreEqual(FetchAct.ReleaseTether, c.Act);
    }

    [Test]
    public void ALostTowAtTheFaceSendsItBackForTheSameRockAndADriftTowsItBack()
    {
        FetchBrain brain = AtTheFace(out FetchInput i);
        i.AtFace = i.AtPost = false; i.RockToDeliver = 30f;
        Assert.AreEqual(FetchMove.Tow, Run(brain, i).Move);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);
        brain = AtTheFace(out i);
        i.Latched = false;
        Assert.AreEqual(FetchMove.ToRock, Run(brain, i).Move);
        Assert.AreEqual(FetchStage.Approaching, brain.Stage);
    }

    [Test]
    public void AClampThatTakesTheRockCountsAsDelivered()
    {
        FetchBrain brain = AtTheFace(out FetchInput i);
        i.Clamped = true;
        FetchCommand c = Run(brain, i);
        Assert.AreEqual(FetchAct.ReleaseTether, c.Act);
        Assert.AreEqual("Delivered asteroid to Grinder 1", c.Status);
    }

    [Test]
    public void ALostRockOrABrokenTetherSendsItBackAndAHeavyOneIsGivenUp()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true;
        Run(brain, i);
        i.CandidateFound = false; i.RockValid = true; i.CanLatch = true; i.Gap = 10f;
        Run(brain, i, 2);
        i.Latched = true;
        Run(brain, i);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);

        // The tether snaps: it goes back for the same rock.
        i.Latched = false;
        FetchCommand c = Run(brain, i);
        Assert.AreEqual(FetchStage.Approaching, brain.Stage);
        Assert.AreEqual(FetchMove.ToRock, c.Move);

        // The rock turns out heavier than the limit once it is scanned: gives it up.
        i.RockTooHeavy = true;
        c = Run(brain, i);
        Assert.IsTrue(c.AbandonRock);
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);
    }

    [Test]
    public void ARockItCannotLatchOnToIsGivenUpAfterAWhile()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true;
        Run(brain, i);
        i.CandidateFound = false; i.RockValid = true; i.CanLatch = true; i.Gap = 10f;
        int acts = 0;
        FetchCommand c = default;
        for (int s = 0; s < (int)(FetchBrain.LatchGiveUpSeconds / Dt) + 20 && !c.AbandonRock; s++)
        {
            c = brain.Step(i);
            if (c.Act == FetchAct.Latch) acts++;
        }
        Assert.IsTrue(c.AbandonRock);
        Assert.Greater(acts, 3, "it keeps trying while it can");
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);
    }

    [Test]
    public void AnotherTugDeliveringMakesItHoldWhatItTowsShortOfTheFace()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true;
        Run(brain, i);
        i.CandidateFound = false; i.RockValid = true; i.CanLatch = true; i.Latched = true; i.AtNose = true; i.RockToDeliver = 80f; i.RockSpeed = 1f;
        Run(brain, i, 3);
        i.OthersBusy = true;
        FetchCommand c = Run(brain, i);
        Assert.AreEqual(FetchMove.Hold, c.Move);
        StringAssert.Contains("busy", c.Status);
    }

    [Test]
    public void AnOrderLostMidTowReleasesTheTether()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true;
        Run(brain, i);
        i.CandidateFound = false; i.RockValid = true; i.CanLatch = true; i.Latched = true; i.AtNose = true; i.RockToDeliver = 80f;
        Run(brain, i, 3);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);
        i.TargetExists = false;
        FetchCommand c = Run(brain, i);
        Assert.AreEqual(FetchAct.ReleaseTether, c.Act);
        Assert.AreEqual(FetchStage.Seeking, brain.Stage);
    }

    // ------------------------------------------------------------------ the order itself

    [Test]
    public void TheOrderIsNamedSavedByNameAndKeptWhenYouLeaveTheShip()
    {
        Assert.AreEqual("Fetch asteroids for grinder", OrderInfo.Name(OrderKind.FetchForGrinder));
        Assert.AreEqual(OrderKind.FetchForGrinder, OrderInfo.Parse("FetchForGrinder"));
        Assert.Contains(OrderKind.FetchForGrinder, OrderInfo.All);

        var o = new VesselOrder();
        o.SetFetch(7, GalacticPosition.Zero, Quat4.Identity);
        Assert.AreEqual(OrderKind.FetchForGrinder, o.Kind);
        Assert.AreEqual(7, o.FollowTargetId);
        Assert.IsTrue(o.Given);
        int rev = o.Revision;
        o.SetFetch(7, GalacticPosition.Zero, Quat4.Identity);
        Assert.AreEqual(rev + 1, o.Revision, "giving it again starts it afresh");

        var roster = new FleetRoster();
        var rec = new VesselRecord(3, "Tug 1", new ShipDesign());
        rec.Order.SetFetch(7, GalacticPosition.Zero, Quat4.Identity);
        PilotRules.Leave(roster, rec, GalacticPosition.Zero);
        Assert.AreEqual(OrderKind.FetchForGrinder, rec.Order.Kind);
        Assert.AreEqual(7, rec.Order.FollowTargetId);
        PilotRules.Carried(rec, GalacticPosition.Zero, Quat4.Identity);
        Assert.AreEqual(OrderKind.FetchForGrinder, rec.Order.Kind, "a carried tug keeps its fetch order");
    }
    [Test]
    public void ALowTugRechargesBeforeTheNextTripThenSetsOut()
    {
        var brain = new FetchBrain();
        var input = new FetchInput { Dt = 0.1f, HasTractor = true, TargetExists = true, TargetLive = true, TargetHasGrinder = true, TargetName = "Grinder 1", SelfName = "Tug 1",
                                     ChargeKnown = true, ChargeFraction = 0.3f, CandidateFound = true, CandidateName = "Asteroid" };
        FetchCommand c = brain.Step(input);
        StringAssert.Contains("Recharging", c.Status);
        input.ChargeFraction = 0.75f; // above the set-out level, still recharging to the full level
        StringAssert.Contains("Recharging", brain.Step(input).Status);
        input.ChargeFraction = 0.95f;
        Assert.IsTrue(brain.Step(input).TakeCandidate, "charged: it goes for the rock");
    }

    // ------------------------------------------------------------------ no charge to be had

    static FetchInput Low(float charge, SunCharge sun) => new FetchInput
    {
        Dt = 0.1f, HasTractor = true, TargetExists = true, TargetLive = true, TargetHasGrinder = true, TargetName = "Grinder 1", SelfName = "Clamp 1",
        ChargeKnown = true, ChargeFraction = charge, CandidateFound = true, CandidateName = "asteroid", Sun = sun,
    };

    [Test]
    public void ATugThatCannotRechargeSaysWhyInsteadOfWaitingWithoutAWord()
    {
        foreach (SunCharge why in new[] { SunCharge.NoPanels, SunCharge.Shadow, SunCharge.TooDim, SunCharge.NotGaining })
        {
            var brain = new FetchBrain();
            FetchCommand c = brain.Step(Low(0.3f, why));
            Assert.AreEqual(FetchMove.ToWaitSpot, c.Move);
            Assert.AreEqual($"Can't recharge: {RechargeWatch.Why(why)} (30%)", c.Status);
            Assert.IsNotEmpty(RechargeWatch.Why(why));
        }
    }

    [Test]
    public void ItDocksToRechargeWhenItCanAndSetsOutWithEnoughForATrip()
    {
        var brain = new FetchBrain();
        FetchInput i = Low(0.3f, SunCharge.Shadow);
        i.CanDockToCharge = true;
        Assert.AreEqual(FetchMove.DockToCharge, brain.Step(i).Move);
        Assert.IsTrue(brain.Recharging);
        // It wants 90% before a trip, but with no more to come 60% is enough.
        i.ChargeFraction = 0.65f; i.Sun = SunCharge.Gaining;
        StringAssert.Contains("Recharging", brain.Step(i).Status);
        i.Sun = SunCharge.NotGaining;
        Assert.IsTrue(brain.Step(i).TakeCandidate);
    }

    // ------------------------------------------------------------------ two tugs, one grinder

    static FetchTurn At(int id, FetchStage stage, float since = 0f, bool final = false, bool clearing = false) =>
        new FetchTurn { Id = id, Stage = stage, Since = since, FinalLeg = final, Clearing = clearing };

    [Test]
    public void OfTwoTugsAtTheGrinderExactlyOneGoesFirst()
    {
        var all = new List<FetchTurn>();
        for (int id = 2; id <= 4; id += 2)
            foreach (float since in new[] { 5f, 9f })
            {
                all.Add(At(id, FetchStage.Towing, since));
                all.Add(At(id, FetchStage.Towing, since, final: true));
                all.Add(At(id, FetchStage.Feeding, since));
                all.Add(At(id, FetchStage.Seeking, since, clearing: true));
            }
        foreach (FetchTurn a in all)
            foreach (FetchTurn b in all)
                if (a.Id != b.Id) Assert.AreNotEqual(FetchRules.GoesFirst(a, b), FetchRules.GoesFirst(b, a), $"{a.Id} {a.Stage} {a.FinalLeg}, {b.Id} {b.Stage} {b.FinalLeg}: one waits, never both and never neither");
        Assert.IsTrue(FetchRules.GoesFirst(At(4, FetchStage.Feeding), At(2, FetchStage.Towing, final: true)));
        Assert.IsTrue(FetchRules.GoesFirst(At(4, FetchStage.Seeking, clearing: true), At(2, FetchStage.Towing, final: true)), "it backs out first");
        Assert.IsTrue(FetchRules.GoesFirst(At(4, FetchStage.Towing, 5f), At(2, FetchStage.Towing, 9f)), "the one that began its tow first");
        foreach (FetchStage away in new[] { FetchStage.Seeking, FetchStage.Waiting, FetchStage.Approaching, FetchStage.Latching, FetchStage.Parked })
            Assert.IsFalse(FetchRules.GoesFirst(At(2, away), At(4, FetchStage.Towing)), away + " holds nobody up");
    }

    [Test]
    public void OfTwoTugsAfterOneRockExactlyOneLeavesIt()
    {
        var stages = new[] { FetchStage.Approaching, FetchStage.Latching, FetchStage.Towing, FetchStage.Feeding, FetchStage.Parked };
        foreach (FetchStage a in stages)
            foreach (FetchStage b in stages)
                Assert.AreNotEqual(FetchRules.Yields(a, 2, b, 4), FetchRules.Yields(b, 4, a, 2), $"{a} and {b}");
        Assert.IsTrue(FetchRules.Yields(FetchStage.Approaching, 2, FetchStage.Towing, 4), "the one that has it keeps it");
        Assert.IsFalse(FetchRules.Yields(FetchStage.Approaching, 2, FetchStage.Approaching, 4), "else the lower id");
    }

    [Test]
    public void ATugHeldUpForLongLetsGoOfItsRockAndTakesItUpAgain()
    {
        var brain = new FetchBrain();
        FetchInput i = Ready();
        i.CandidateFound = true;
        Run(brain, i);
        i.CandidateFound = false; i.RockValid = true; i.CanLatch = true; i.Latched = true; i.AtNose = true; i.RockToDeliver = 80f; i.RockSpeed = 1f;
        Run(brain, i, 3);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);
        i.OthersBusy = true;
        bool released = false;
        for (int s = 0; s < (int)((FetchBrain.ParkSeconds + 1f) / Dt) && !released; s++) released = brain.Step(i).Act == FetchAct.ReleaseTether;
        Assert.IsTrue(released);
        Assert.AreEqual(FetchStage.Parked, brain.Stage);
        i.Latched = false;
        FetchCommand c = Run(brain, i, 50);
        Assert.AreEqual(FetchMove.Park, c.Move);
        Assert.IsFalse(c.AbandonRock);
        i.OthersBusy = false; i.ChargeKnown = true; i.ChargeFraction = 0.2f;
        StringAssert.Contains("Recharging", Run(brain, i).Status);
        i.ChargeFraction = 0.5f;
        Run(brain, i);
        Assert.AreEqual(FetchStage.Approaching, brain.Stage);
        Run(brain, i);
        Assert.AreEqual(FetchStage.Latching, brain.Stage);
    }

    [Test]
    public void ATugLowOnPropellantDoesNotSetOut()
    {
        var brain = new FetchBrain();
        var input = new FetchInput { Dt = 0.1f, HasTractor = true, TargetExists = true, TargetLive = true, TargetHasGrinder = true, TargetName = "Grinder 1", SelfName = "Tug 1",
                                     BurnsPropellant = true, Propellant = 5f, CandidateFound = true, CandidateName = "Asteroid" };
        StringAssert.Contains("propellant", brain.Step(input).Status);
        input.Propellant = 300f;
        Assert.IsTrue(brain.Step(input).TakeCandidate);
    }

    // ------------------------------------------------------------------ the player goes first

    [Test]
    public void ItSetsOutForNothingWhileThePlayerIsInFrontOfTheGrinder()
    {
        var brain = new FetchBrain();
        var i = Ready(); i.CandidateFound = true; i.PlayerFirst = true;
        FetchCommand c = Run(brain, i, 50);
        Assert.AreEqual(FetchMove.ToWaitSpot, c.Move);
        StringAssert.Contains("you are in front of Grinder 1", c.Status);
        Assert.IsFalse(c.TakeCandidate);
        i.PlayerFirst = false;
        Run(brain, i, 2);
        Assert.AreEqual(FetchStage.Approaching, brain.Stage);
    }

    [Test]
    public void ItMakesWayWithItsAsteroidThenWaitsBesideItUntilThePlayerIsGone()
    {
        var brain = new FetchBrain();
        var i = Ready(); i.CandidateFound = true; i.RockValid = true; i.CanLatch = true;
        Run(brain, i, 2);
        i.Latched = i.AtNose = true;
        Run(brain, i, 2);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);
        i.PlayerFirst = i.InLane = true;
        FetchCommand c = Run(brain, i, 1000);
        Assert.AreEqual(FetchMove.MakeWay, c.Move, "it never lets go of the asteroid in the player's way");
        Assert.AreEqual(FetchAct.None, c.Act);
        i.InLane = false;
        c = Run(brain, i);
        Assert.AreEqual(FetchMove.Hold, c.Move);
        Run(brain, i, (int)(FetchBrain.ParkSeconds / Dt) + 2);
        Assert.AreEqual(FetchStage.Parked, brain.Stage);
        i.Latched = false;
        Assert.AreEqual(FetchMove.Park, Run(brain, i, 100).Move);
        i.PlayerFirst = false;
        Assert.AreEqual(FetchMove.ToRock, Run(brain, i).Move);
    }

    [Test]
    public void AnAsteroidAlreadyInTheGrinderIsFinished()
    {
        var brain = new FetchBrain();
        var i = Ready(); i.CandidateFound = true; i.RockValid = true; i.CanLatch = true;
        Run(brain, i, 2);
        i.Latched = i.AtNose = true;
        Run(brain, i, 2);
        i.AtPost = i.AtFace = true;
        Run(brain, i, 2);
        Assert.AreEqual(FetchStage.Feeding, brain.Stage);
        i.PlayerFirst = i.InLane = true; i.GrinderWorking = true;
        Assert.AreEqual(FetchMove.Feed, Run(brain, i, 100).Move);
        i.PlayerFeeds = true; // unless the player brings one too
        Assert.AreEqual(FetchMove.MakeWay, Run(brain, i, 3).Move);
        Assert.AreEqual(FetchStage.Towing, brain.Stage);
    }

    [Test]
    public void TheSpaceInFrontOfTheGrinderIsTheOneAShipWithARockNeeds()
    {
        Assert.IsTrue(FetchRules.InLane(20f, 5f, 6f, false));
        Assert.IsTrue(FetchRules.InLane(50f, 0f, 6f, false));
        Assert.IsFalse(FetchRules.InLane(-20f, 0f, 6f, false), "behind it");
        Assert.IsFalse(FetchRules.InLane(20f, 40f, 6f, false), "off to its side");
        Assert.IsFalse(FetchRules.InLane(80f, 0f, 6f, false), "far out");
        Assert.IsFalse(FetchRules.InLane(63f, 0f, 6f, false));
        Assert.IsTrue(FetchRules.InLane(63f, 0f, 6f, true), "it has to go a little further to be out");
    }
}
