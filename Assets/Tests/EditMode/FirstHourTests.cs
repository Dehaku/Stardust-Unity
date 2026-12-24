using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The First Hour questline: plans, Advance, counting goals, saves and the PlayerState link.</summary>
public class FirstHourTests
{
    // Facts where nothing holds yet (docked, home unknown).
    static FirstHourFacts Idle() => new FirstHourFacts { FlownDocked = true, HomePlanetKm = -1 };

    static FirstHour AtStep(int step, StartKind kind = StartKind.Standard)
    {
        var d = new FirstHourData { active = true, start = (int)kind, step = step };
        return FirstHour.FromData(d);
    }

    static int Adv(FirstHour h, FirstHourFacts f, List<Goal> done = null) => h.Advance(f, done);

    // ---- plans
    [Test] public void StandardAndFleetShareGoals()
    {
        Assert.AreSame(FirstHourPlan.For(StartKind.Standard), FirstHourPlan.For(StartKind.Fleet));
        Assert.AreNotSame(FirstHourPlan.For(StartKind.Standard), FirstHourPlan.For(StartKind.Nothing));
    }
    [Test] public void NothingHasItsOwnGoals()
    {
        Assert.AreEqual(FirstHourGoal.Harvest, FirstHourPlan.For(StartKind.Nothing)[0].Kind);
        Assert.AreEqual(FirstHourGoal.Undock, FirstHourPlan.For(StartKind.Standard)[0].Kind);
    }
    [Test] public void EveryGoalHasTitleHintAndReward()
    {
        foreach (StartKind k in new[] { StartKind.Standard, StartKind.Nothing, StartKind.Fleet })
            foreach (Goal g in FirstHourPlan.For(k))
            {
                Assert.IsNotEmpty(g.Title); Assert.IsNotEmpty(g.Hint); Assert.IsNotEmpty(g.Chapter);
                Assert.Greater(g.Reward, 0, g.Title);
            }
    }
    [Test] public void TotalRewardSums()
    {
        foreach (StartKind k in new[] { StartKind.Standard, StartKind.Nothing, StartKind.Fleet })
        {
            int sum = 0;
            foreach (Goal g in FirstHourPlan.For(k)) sum += g.Reward;
            Assert.AreEqual(sum, FirstHourPlan.TotalReward(k));
            Assert.Greater(sum, 0);
        }
    }
    [Test] public void StartKindFromIntFallsBackToStandard()
    {
        Assert.AreEqual(StartKind.Nothing, StartKinds.FromInt(1));
        Assert.AreEqual(StartKind.Fleet, StartKinds.FromInt(2));
        Assert.AreEqual(StartKind.Standard, StartKinds.FromInt(0));
        Assert.AreEqual(StartKind.Standard, StartKinds.FromInt(99));
        Assert.AreEqual(StartKind.Standard, StartKinds.FromInt(-5));
    }

    // ---- advance
    [Test] public void UndockWaitsForItsFact()
    {
        var h = new FirstHour(StartKind.Standard);
        Assert.AreEqual(0, Adv(h, Idle()));
        Assert.AreEqual(0, h.Step);
        var f = Idle(); f.FlownDocked = false;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(1, h.Step);
    }
    [Test] public void StateGoalsThatAlreadyHoldCompleteInOneCallInOrder()
    {
        var h = new FirstHour(StartKind.Standard);
        var f = Idle(); f.FlownDocked = false; f.FlownTowing = true; f.GrinderHolding = true;
        var done = new List<Goal>();
        Assert.AreEqual(3, Adv(h, f, done));
        Assert.AreEqual(3, h.Step);
        Assert.AreEqual(3, done.Count);
        var plan = FirstHourPlan.For(StartKind.Standard);
        for (int i = 0; i < 3; i++) Assert.AreSame(plan[i], done[i]);
        Assert.AreEqual(FirstHourGoal.Grind, h.Current.Kind); // needs mass
    }
    [Test] public void GrabbingIsMetByTheFlownShipsClampsOrItsTractor()
    {
        foreach (bool clamps in new[] { true, false })
        {
            var h = AtStep(1);
            var f = Idle(); f.FlownDocked = false;
            Assert.AreEqual(0, Adv(h, f));
            if (clamps) f.FlownClamping = true; else f.FlownTowing = true;
            Assert.AreEqual(1, Adv(h, f), clamps ? "clamps" : "tractor");
            Assert.AreEqual(FirstHourGoal.ClampAtGrinder, h.Current.Kind);
        }
    }
    [Test] public void FlownClampsAloneDoNotCountAsHeldAtTheGrinder()
    {
        var h = AtStep(2);
        var f = Idle(); f.FlownDocked = false; f.FlownClamping = true;
        Assert.AreEqual(0, Adv(h, f));
    }
    [Test] public void TheClampShipDoesTheFetchingInTheStandardGoals()
    {
        var plan = FirstHourPlan.For(StartKind.Standard);
        foreach (int i in new[] { 0, 1, 5 })
        {
            StringAssert.Contains("Clamp 1", plan[i].Title);
            StringAssert.DoesNotContain("tractor", plan[i].Title);
        }
    }
    [Test] public void HintsNameOnlyRealActions()
    {
        var actions = new HashSet<string> { "Dock", "Clamp", "Tractor", "Fire", "Fleet", "Crafting", "Map", "Interact", "BuildMode" };
        foreach (StartKind k in new[] { StartKind.Standard, StartKind.Nothing })
            foreach (Goal g in FirstHourPlan.For(k))
                for (int open = g.Hint.IndexOf('{'); open >= 0; open = g.Hint.IndexOf('{', open + 1))
                {
                    string name = g.Hint.Substring(open + 1, g.Hint.IndexOf('}', open) - open - 1);
                    Assert.IsTrue(actions.Contains(name), g.Title + ": " + name);
                }
    }
    [Test] public void PaidAddsRewards()
    {
        var h = new FirstHour(StartKind.Standard);
        var f = Idle(); f.FlownDocked = false; f.FlownTowing = true;
        Adv(h, f);
        var plan = FirstHourPlan.For(StartKind.Standard);
        Assert.AreEqual(plan[0].Reward + plan[1].Reward, h.Paid);
    }
    [Test] public void NullCompletedListIsAllowed()
    {
        var h = new FirstHour(StartKind.Standard);
        var f = Idle(); f.FlownDocked = false;
        Assert.DoesNotThrow(() => Adv(h, f, null));
        Assert.AreEqual(1, h.Step);
    }
    [Test] public void FetchAndAnchorAreStates()
    {
        var h = AtStep(5);
        var f = Idle(); f.AnyFetchOrder = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.Anchor, h.Current.Kind);
        f.AnyAnchored = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.Grind, h.Current.Kind);
    }
    [Test] public void DoneAfterAllGoalsAndNothingMoreHappens()
    {
        var h = AtStep(FirstHourPlan.For(StartKind.Standard).Count - 1);
        var f = Idle(); f.SurveyDone = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.IsTrue(h.Done);
        Assert.IsNull(h.Current);
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(1.0, h.Fraction(f));
        Assert.IsNull(h.ProgressText(f));
    }

    // ---- counting goals
    [Test] public void GrindCountsOnlyGroundMassAcrossCalls()
    {
        var h = AtStep(3);
        var f = Idle(); f.MassHarvestedDelta = 500;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(0, h.Counted);
        f = Idle(); f.MassGroundDelta = 120;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(120, h.Counted, 1e-9);
        f.MassGroundDelta = 80; f.MassHarvestedDelta = 9999;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(4, h.Step);
        Assert.AreEqual(0, h.Counted);
    }
    [Test] public void DeltaIsNotCountedTowardTheNextGoal()
    {
        // Goal 2 (clamp) completes this call; the 5000 ground mass was not for goal 3 (Grind 200).
        var h = AtStep(2);
        var f = Idle(); f.GrinderHolding = true; f.MassGroundDelta = 5000;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(3, h.Step);
        Assert.AreEqual(0, h.Counted);
        Assert.AreEqual(1, Adv(h, new FirstHourFacts { HomePlanetKm = -1, GrinderHolding = true, MassGroundDelta = 200, FlownDocked = true }));
        Assert.AreEqual(4, h.Step);
    }
    [Test] public void ARockGroundUpBeforeTheArmsLockStillCountsAsBrought()
    {
        var h = AtStep(2);
        Assert.AreEqual(0, Adv(h, Idle()));
        var f = Idle(); f.MassGroundDelta = 5;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(3, h.Step);
    }
    [Test] public void BadDeltasAreIgnored()
    {
        var h = AtStep(3);
        foreach (double bad in new[] { -50.0, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            var f = Idle(); f.MassGroundDelta = bad;
            Assert.AreEqual(0, Adv(h, f));
            Assert.AreEqual(0, h.Counted);
        }
        Assert.AreEqual(3, h.Step);
    }
    [Test] public void CountedResetsAfterCompletion()
    {
        var h = AtStep(3);
        var f = Idle(); f.MassGroundDelta = 250;
        Adv(h, f);
        Assert.AreEqual(0, h.Counted);
        Assert.AreEqual(FirstHourGoal.Sell, h.Current.Kind);
    }
    [Test] public void SellNeedsAtLeastOneCredit()
    {
        var h = AtStep(4);
        var f = Idle(); f.SalesDelta = 0;
        Assert.AreEqual(0, Adv(h, f));
        f.SalesDelta = 1;
        Assert.AreEqual(1, Adv(h, f));
    }
    [Test] public void HarvestCountsHarvestedNotGround()
    {
        var h = new FirstHour(StartKind.Nothing);
        var f = Idle(); f.MassGroundDelta = 1000;
        Assert.AreEqual(0, Adv(h, f));
        f = Idle(); f.MassHarvestedDelta = 100;
        Assert.AreEqual(1, Adv(h, f));
    }
    [Test] public void AcceptJobCountsJobs()
    {
        var h = AtStep(8);
        var f = Idle();
        Assert.AreEqual(0, Adv(h, f));
        f.JobsTakenDelta = 1;
        Assert.AreEqual(1, Adv(h, f));
    }

    // ---- blueprint
    [Test] public void BlueprintNeedsTiersAboveBaseline()
    {
        var h = AtStep(9);
        var f = Idle(); f.BlueprintTiers = 5;
        Assert.AreEqual(0, Adv(h, f));   // baseline read now
        Assert.AreEqual(0, Adv(h, f));   // same tiers: no
        f.BlueprintTiers = 4;
        Assert.AreEqual(0, Adv(h, f));   // fewer: no
        f.BlueprintTiers = 6;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(10, h.Step);
    }
    [Test] public void BlueprintBaselineIsReadWhenGoalBecomesCurrent()
    {
        // Goal 8 (job) completes with tiers 3 in the same call that makes the blueprint goal current: baseline 3, not completed by that call.
        var h = AtStep(8);
        var f = Idle(); f.JobsTakenDelta = 1; f.BlueprintTiers = 3;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, h.Current.Kind);
        f.JobsTakenDelta = 0;
        Assert.AreEqual(0, Adv(h, f));
        f.BlueprintTiers = 4;
        Assert.AreEqual(1, Adv(h, f));
    }
    [Test] public void BlueprintBaselineSurvivesSaveRoundTrip()
    {
        var h = AtStep(9);
        var f = Idle(); f.BlueprintTiers = 7;
        Adv(h, f);
        var h2 = FirstHour.FromData(h.ToData());
        Assert.AreEqual(0, Adv(h2, f));
        f.BlueprintTiers = 8;
        Assert.AreEqual(1, Adv(h2, f));
    }

    // ---- home and credits
    [Test] public void MakePartCountsPartsFinished()
    {
        var h = AtStep(10);
        Assert.AreEqual(FirstHourGoal.MakePart, h.Current.Kind);
        Assert.AreEqual(0, Adv(h, Idle()));
        var f = Idle(); f.PartsMadeDelta = 1;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.VisitHome, h.Current.Kind);
    }
    [Test] public void AFirstHourSavedBeforeTheFactoryGoalStaysAtItsGoal()
    {
        // Version 1: ..., 9 BuyBlueprint, 10 VisitHome, 11 Save 10,000 credits (now the Survey camp), 12 done.
        FirstHour Old(int step, StartKind kind) => FirstHour.FromData(new FirstHourData { version = 1, active = true, start = (int)kind, step = step });
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, Old(9, StartKind.Standard).Current.Kind);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(10, StartKind.Standard).Current.Kind);
        Assert.AreEqual(FirstHourGoal.SurveyCamp, Old(11, StartKind.Fleet).Current.Kind);
        Assert.IsTrue(Old(12, StartKind.Standard).Done);
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, Old(4, StartKind.Nothing).Current.Kind);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(5, StartKind.Nothing).Current.Kind);
        Assert.IsTrue(Old(7, StartKind.Nothing).Done);
        // Saved again, it is a version 2 save and doesn't move once more.
        FirstHourData again = Old(10, StartKind.Standard).ToData();
        Assert.AreEqual(FirstHourData.Current, again.version);
        Assert.AreEqual(FirstHourGoal.VisitHome, FirstHour.FromData(again).Current.Kind);
    }
    [Test] public void VisitHomeNegativeDistanceNeverCompletes()
    {
        var h = AtStep(11);
        var f = Idle(); f.HomePlanetKm = -1;
        Assert.AreEqual(0, Adv(h, f));
        f.HomePlanetKm = -0.001;
        Assert.AreEqual(0, Adv(h, f));
    }
    [Test] public void VisitHomeCompletesWithinTarget()
    {
        var h = AtStep(11);
        var f = Idle(); f.HomePlanetKm = 2.5;
        Assert.AreEqual(0, Adv(h, f));
        f.HomePlanetKm = 2;
        Assert.AreEqual(1, Adv(h, f));
        var h2 = AtStep(11);
        f.HomePlanetKm = 0;
        Assert.AreEqual(1, Adv(h2, f));
    }
    [Test] public void TheLastGoalIsTheEnginesSurveyCamp()
    {
        foreach (StartKind k in new[] { StartKind.Standard, StartKind.Nothing, StartKind.Fleet })
        {
            var plan = FirstHourPlan.For(k);
            Assert.AreEqual(FirstHourGoal.SurveyCamp, plan[plan.Count - 1].Kind);
            Assert.AreEqual(EngineRules.Of(EngineSection.SurveyCamp).Mass, plan[plan.Count - 1].Target);
        }
        // The hint names what the camp takes: it must follow the rules.
        foreach (EngineNeed n in EngineRules.Of(EngineSection.SurveyCamp).Needs)
            StringAssert.Contains(n.Mass.ToString("0") + " " + n.Name, FirstHourPlan.For(StartKind.Standard)[12].Hint);
        var h = AtStep(12);
        var f = Idle(); f.SurveyGiven = 200;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(0.5, h.Fraction(f), 1e-9);
        Assert.AreEqual("200 / 400", h.ProgressText(f, System.Globalization.CultureInfo.InvariantCulture));
        f.SurveyDone = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.IsTrue(h.Done);
    }
    [Test] public void FractionAndProgressTextForCounting()
    {
        var h = AtStep(3);
        var f = Idle(); f.MassGroundDelta = 50;
        Adv(h, f);
        Assert.AreEqual(0.25, h.Fraction(f), 1e-9);
        Assert.AreEqual("50 / 200", h.ProgressText(f, System.Globalization.CultureInfo.InvariantCulture));
    }
    [Test] public void StateGoalsHaveNoProgress()
    {
        var h = new FirstHour(StartKind.Standard);
        Assert.AreEqual(0, h.Fraction(Idle()));
        Assert.IsNull(h.ProgressText(Idle()));
    }
    [Test] public void SingleTargetCountingGoalHasNoProgressText()
    {
        var h = AtStep(4); // Sell, target 1
        Assert.IsNull(h.ProgressText(Idle()));
    }

    // ---- skip
    [Test] public void SkipMovesOnWithoutPaying()
    {
        var h = AtStep(3);
        var f = Idle(); f.MassGroundDelta = 50;
        Adv(h, f);
        h.Skip();
        Assert.AreEqual(4, h.Step);
        Assert.AreEqual(0, h.Paid);
        Assert.AreEqual(0, h.Counted);
    }
    [Test] public void SkipWhenDoneDoesNothing()
    {
        var h = AtStep(FirstHourPlan.For(StartKind.Standard).Count);
        Assert.IsTrue(h.Done);
        h.Skip();
        Assert.AreEqual(h.Count, h.Step);
    }
    [Test] public void SkipResetsBlueprintBaseline()
    {
        var h = AtStep(9);
        var f = Idle(); f.BlueprintTiers = 3;
        Adv(h, f);
        h.Skip();   // now MakePart
        Assert.AreEqual(10, h.Step);
        Assert.AreEqual(-1, h.ToData().blueprintBase);
    }

    // ---- save
    [Test] public void SaveRoundTripKeepsEverything()
    {
        var h = AtStep(3, StartKind.Fleet);
        h.Hidden = true; h.IntroShown = true;
        var f = Idle(); f.MassGroundDelta = 77;
        Adv(h, f);
        var h2 = FirstHour.FromData(h.ToData());
        Assert.IsNotNull(h2);
        Assert.AreEqual(StartKind.Fleet, h2.Start);
        Assert.AreEqual(3, h2.Step);
        Assert.IsTrue(h2.Hidden);
        Assert.IsTrue(h2.IntroShown);
        Assert.AreEqual(77, h2.Counted, 1e-9);
        Assert.AreEqual(h.Paid, h2.Paid);
    }
    [Test] public void SaveRoundTripKeepsPaid()
    {
        var h = new FirstHour(StartKind.Nothing);
        var f = Idle(); f.MassHarvestedDelta = 100;
        Adv(h, f);
        Assert.Greater(h.Paid, 0);
        Assert.AreEqual(h.Paid, FirstHour.FromData(h.ToData()).Paid);
        Assert.AreEqual(StartKind.Nothing, FirstHour.FromData(h.ToData()).Start);
    }
    [Test] public void InactiveDataGivesNull()
    {
        Assert.IsNull(FirstHour.FromData(null));
        Assert.IsNull(FirstHour.FromData(new FirstHourData()));
    }
    [Test] public void OutOfRangeStepIsClamped()
    {
        Assert.AreEqual(FirstHourPlan.For(StartKind.Standard).Count, AtStep(999).Step);
        Assert.IsTrue(AtStep(999).Done);
        Assert.AreEqual(0, AtStep(-4).Step);
    }
    [Test] public void BadSavedNumbersAreSanitised()
    {
        var h = FirstHour.FromData(new FirstHourData { active = true, progress = double.NaN, paid = -5 });
        Assert.AreEqual(0, h.Counted);
        Assert.AreEqual(0, h.Paid);
        h = FirstHour.FromData(new FirstHourData { active = true, progress = -3 });
        Assert.AreEqual(0, h.Counted);
    }
    [Test] public void DoneWhenStepEqualsCount()
    {
        var h = AtStep(0);
        Assert.IsFalse(h.Done);
        var last = AtStep(h.Count - 1);
        Assert.IsFalse(last.Done);
        last.Skip();
        Assert.IsTrue(last.Done);
        Assert.AreEqual(last.Count, last.Step);
    }

    // ---- PlayerState
    [Test] public void NewGameWithStartMakesFirstHour()
    {
        var p = new PlayerState();
        p.NewGame(StartKind.Standard);
        Assert.IsNotNull(p.FirstHour);
        Assert.AreEqual(StartKind.Standard, p.FirstHour.Start);
        Assert.AreEqual(0, p.FirstHour.Step);
    }
    [Test] public void NewGameWithoutStartLeavesNull()
    {
        var p = new PlayerState();
        p.FirstHour = new FirstHour(StartKind.Nothing);
        p.NewGame();
        Assert.IsNull(p.FirstHour);
    }
    [Test] public void PlayerDataFirstHourMatches()
    {
        var p = new PlayerState();
        p.NewGame();
        Assert.IsFalse(p.ToData().firstHour.active);
        p.NewGame(StartKind.Fleet);
        var d = p.ToData();
        Assert.IsTrue(d.firstHour.active);
        Assert.AreEqual((int)StartKind.Fleet, d.firstHour.start);
    }
    [Test] public void ApplyRestoresFirstHour()
    {
        var p = new PlayerState();
        p.NewGame(StartKind.Nothing);
        var f = Idle(); f.MassHarvestedDelta = 100;
        p.FirstHour.Advance(f, null);
        p.FirstHour.Hidden = true;
        PlayerData data = p.ToData();

        var q = new PlayerState();
        q.Apply(data);
        Assert.IsNotNull(q.FirstHour);
        Assert.AreEqual(StartKind.Nothing, q.FirstHour.Start);
        Assert.AreEqual(1, q.FirstHour.Step);
        Assert.IsTrue(q.FirstHour.Hidden);
        Assert.AreEqual(p.FirstHour.Paid, q.FirstHour.Paid);
    }
    [Test] public void ApplyWithDefaultFirstHourDataGivesNull()
    {
        var q = new PlayerState();
        q.NewGame(StartKind.Standard);
        q.Apply(new PlayerData { firstHour = new FirstHourData() });
        Assert.IsNull(q.FirstHour);
        q.NewGame(StartKind.Standard);
        q.Apply(new PlayerData { firstHour = null });
        Assert.IsNull(q.FirstHour);
    }
}
