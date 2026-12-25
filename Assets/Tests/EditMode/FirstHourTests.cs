using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The First Hour questline: plans, Advance, counting goals, saves and the PlayerState link.</summary>
public class FirstHourTests
{
    // Facts where nothing holds yet (docked, home unknown).
    static FirstHourFacts Idle() => new FirstHourFacts { HomePlanetKm = -1 };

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
        var f = Idle(); f.ClampLoose = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(1, h.Step);
    }
    [Test] public void StateGoalsThatAlreadyHoldCompleteInOneCallInOrder()
    {
        var h = new FirstHour(StartKind.Standard);
        var f = Idle(); f.ClampLoose = true; f.Flown = FlightControl.All; f.FlownTowing = true; f.GrinderHolding = true;
        var done = new List<Goal>();
        Assert.AreEqual(1, Adv(h, f, done)); // keys pressed before the controls were the goal don't count toward it
        Assert.AreEqual(3, Adv(h, f, done));
        Assert.AreEqual(4, h.Step);
        Assert.AreEqual(4, done.Count);
        var plan = FirstHourPlan.For(StartKind.Standard);
        for (int i = 0; i < 4; i++) Assert.AreSame(plan[i], done[i]);
        Assert.AreEqual(FirstHourGoal.Grind, h.Current.Kind); // needs mass
    }
    [Test] public void GrabbingIsMetByTheFlownShipsClampsOrItsTractor()
    {
        foreach (bool clamps in new[] { true, false })
        {
            var h = AtStep(2);
            var f = Idle(); f.ClampLoose = true;
            Assert.AreEqual(0, Adv(h, f));
            if (clamps) f.FlownClamping = true; else f.FlownTowing = true;
            Assert.AreEqual(1, Adv(h, f), clamps ? "clamps" : "tractor");
            Assert.AreEqual(FirstHourGoal.ClampAtGrinder, h.Current.Kind);
        }
    }
    [Test] public void FlownClampsAloneDoNotCountAsHeldAtTheGrinder()
    {
        var h = AtStep(3);
        var f = Idle(); f.ClampLoose = true; f.FlownClamping = true;
        Assert.AreEqual(0, Adv(h, f));
    }
    [Test] public void TheClampShipDoesTheFetchingInTheStandardGoals()
    {
        var plan = FirstHourPlan.For(StartKind.Standard);
        foreach (int i in new[] { 0, 2, 6 })
        {
            StringAssert.Contains(i == 6 ? "Clamp ship" : "Clamp 1", plan[i].Title); // either Clamp ship may do the fetching
            StringAssert.DoesNotContain("tractor", plan[i].Title);
        }
    }
    [Test] public void HintsNameOnlyRealActions()
    {
        var actions = new HashSet<string> { "Dock", "Hold", "Clamp", "Tractor", "Fire", "Fleet", "Arrange", "Map", "Interact", "BuildMode", "Move", "Vertical", "Roll", "LookAround", "LookHold" };
        foreach (StartKind k in new[] { StartKind.Standard, StartKind.Nothing })
            foreach (Goal g in FirstHourPlan.For(k))
                for (int open = g.Hint.IndexOf('{'); open >= 0; open = g.Hint.IndexOf('{', open + 1))
                {
                    string name = g.Hint.Substring(open + 1, g.Hint.IndexOf('}', open) - open - 1).Split(':', '|')[0];
                    Assert.IsTrue(actions.Contains(name), g.Title + ": " + name);
                }
    }
    [Test] public void PaidAddsRewards()
    {
        var h = new FirstHour(StartKind.Standard);
        var f = Idle(); f.ClampLoose = true;
        Adv(h, f);
        f.Flown = FlightControl.All;
        Adv(h, f);
        var plan = FirstHourPlan.For(StartKind.Standard);
        Assert.AreEqual(plan[0].Reward + plan[1].Reward, h.Paid);
    }
    [Test] public void NullCompletedListIsAllowed()
    {
        var h = new FirstHour(StartKind.Standard);
        var f = Idle(); f.ClampLoose = true;
        Assert.DoesNotThrow(() => Adv(h, f, null));
        Assert.AreEqual(1, h.Step);
    }
    [Test] public void FetchAndAnchorAreStates()
    {
        var h = AtStep(6);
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
        var h = AtStep(4);
        var f = Idle(); f.MassHarvestedDelta = 500;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(0, h.Counted);
        f = Idle(); f.MassGroundDelta = 120;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(120, h.Counted, 1e-9);
        f.MassGroundDelta = 80; f.MassHarvestedDelta = 9999;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(5, h.Step);
        Assert.AreEqual(0, h.Counted);
    }
    [Test] public void DeltaIsNotCountedTowardTheNextGoal()
    {
        // Bringing the rock completes this call; the 5000 ground mass was not for the next goal (Grind 200).
        var h = AtStep(3);
        var f = Idle(); f.GrinderHolding = true; f.MassGroundDelta = 5000;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(4, h.Step);
        Assert.AreEqual(0, h.Counted);
        Assert.AreEqual(1, Adv(h, new FirstHourFacts { HomePlanetKm = -1, GrinderHolding = true, MassGroundDelta = 200 }));
        Assert.AreEqual(5, h.Step);
    }
    [Test] public void ARockGroundUpBeforeTheArmsLockStillCountsAsBrought()
    {
        var h = AtStep(3);
        Assert.AreEqual(0, Adv(h, Idle()));
        var f = Idle(); f.MassGroundDelta = 5;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(4, h.Step);
    }
    [Test] public void BadDeltasAreIgnored()
    {
        var h = AtStep(4);
        foreach (double bad in new[] { -50.0, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            var f = Idle(); f.MassGroundDelta = bad;
            Assert.AreEqual(0, Adv(h, f));
            Assert.AreEqual(0, h.Counted);
        }
        Assert.AreEqual(4, h.Step);
    }
    [Test] public void CountedResetsAfterCompletion()
    {
        var h = AtStep(4);
        var f = Idle(); f.MassGroundDelta = 250;
        Adv(h, f);
        Assert.AreEqual(0, h.Counted);
        Assert.AreEqual(FirstHourGoal.Sell, h.Current.Kind);
    }
    [Test] public void SellNeedsAtLeastOneCredit()
    {
        var h = AtStep(5);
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
        var h = AtStep(9);
        var f = Idle();
        Assert.AreEqual(0, Adv(h, f));
        f.JobsTakenDelta = 1;
        Assert.AreEqual(1, Adv(h, f));
    }

    // ---- blueprint
    [Test] public void TheElectrolysisBlueprintIsTheOneToBuy()
    {
        var h = AtStep(14);
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, h.Current.Kind);
        var f = Idle();
        Assert.AreEqual(0, Adv(h, f));
        f.ElectrolysisKnown = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.BuildElectrolysis, h.Current.Kind);
        f.ElectrolysisBuilt = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.ScanSilicon, h.Current.Kind);
        f.SiliconScanned = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.GetOxygen, h.Current.Kind);
        f.OxygenHeld = FirstHourPlan.OxygenTarget;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.VisitHome, h.Current.Kind);
    }
    [Test] public void OxygenUsedForGlassMeanwhileIsNotLostFromTheCount()
    {
        var h = AtStep(17);
        var f = Idle(); f.OxygenHeld = 20;
        Assert.AreEqual(0, Adv(h, f));
        f.OxygenHeld = 3;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual("20 / 35", h.ProgressText(f, System.Globalization.CultureInfo.InvariantCulture));
        h = FirstHour.FromData(h.ToData());
        Assert.AreEqual(20, h.Counted, 1e-9);
        f.OxygenHeld = 35;
        Assert.AreEqual(1, Adv(h, f));
    }
    [Test] public void TheOxygenIsEnoughForTheSurveyCampsGlass()
    {
        Recipe glass = Recipes.For(Matter.Glass);
        double oxygen = 0;
        foreach (RecipePart p in glass.Parts) if (p.Matter == Matter.Oxygen) oxygen = FirstHourGuide.SurveyNeed(Matter.Glass) * p.Share / glass.TotalShare;
        Assert.Greater(oxygen, 0);
        Assert.GreaterOrEqual(FirstHourPlan.OxygenTarget, oxygen);
    }
    [Test] public void TheHomeQuestStationSellsTheElectrolysisBlueprintFromTheStart()
    {
        bool sold = false;
        foreach (StockOffer o in BlueprintStock.Generate(0, "home")) if (o.Part == PartKind.Electrolysis && o.Tier == 1 && o.Lock < 0) sold = true;
        Assert.IsTrue(sold);
    }
    [Test] public void SavesFromBeforeTheGlassGoalsGoOnWhereTheyWere()
    {
        FirstHour Old(int version, int step, StartKind kind = StartKind.Standard) => FirstHour.FromData(new FirstHourData { version = version, active = true, start = (int)kind, step = step });
        for (int i = 0; i <= 14; i++) Assert.AreEqual(i, Old(4, i).Step);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(4, 15).Current.Kind);
        Assert.AreEqual(FirstHourGoal.SurveyCamp, Old(4, 16).Current.Kind);
        Assert.IsTrue(Old(4, 17).Done);
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, Old(4, 8, StartKind.Nothing).Current.Kind);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(4, 9, StartKind.Nothing).Current.Kind);
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, Old(3, 13).Current.Kind);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(3, 14).Current.Kind);
        Assert.IsTrue(Old(3, 13, StartKind.Nothing).Done);
        Assert.AreEqual(FirstHourGoal.VisitHome, FirstHour.FromData(Old(4, 15).ToData()).Current.Kind);
    }

    // ---- home and credits
    [Test] public void TheMachinesAreBoughtThenBuilt()
    {
        var h = AtStep(10);
        Assert.AreEqual(FirstHourGoal.BuyMachines, h.Current.Kind);
        var f = Idle(); f.MachinesOwned = 2;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual("2 / 3", h.ProgressText(f, System.Globalization.CultureInfo.InvariantCulture));
        f.MachinesOwned = 3;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.BuildMachines, h.Current.Kind);
        f.MachinesBuilt = 3;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.MakePart, h.Current.Kind);
    }
    [Test] public void TheCraftGoalWaitsForBothPartsInAnyOrderAndKeepsThemInTheSave()
    {
        var h = AtStep(12);
        Assert.AreEqual(FirstHourGoal.MakePart, h.Current.Kind);
        var f = Idle(); f.DrillMade = true;
        Assert.AreEqual(0, Adv(h, f));
        Assert.IsTrue(h.DrillMade); Assert.IsFalse(h.SensorMade);
        h = FirstHour.FromData(h.ToData());
        Assert.AreEqual(0, Adv(h, f)); // a second drill isn't a sensor
        f = Idle(); f.SensorMade = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.BuildGift, h.Current.Kind);
    }
    [Test] public void APartBuiltBeforeTheOtherIsMadeStillCounts()
    {
        // The Fleet start has two drills already: only a new one counts.
        var h = AtStep(12, StartKind.Fleet);
        var f = Idle(); f.DrillsBuilt = 2; f.DrillMade = true;
        Assert.AreEqual(0, Adv(h, f));
        f.DrillMade = false; f.DrillsBuilt = 3; // placed before the Sensor Array is done
        Assert.AreEqual(0, Adv(h, f));
        f.SensorMade = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(1, h.Now(FirstHourGoal.BuildGift, f));
        h = FirstHour.FromData(h.ToData());
        f.SensorsBuilt = 1;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.BuyBlueprint, h.Current.Kind);
    }
    [Test] public void DrillsThatWereThereBeforeDontCount()
    {
        var h = AtStep(13, StartKind.Fleet);
        var f = Idle(); f.DrillsBuilt = 2; f.SensorsBuilt = 1;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(0, h.Now(FirstHourGoal.BuildGift, f));
    }
    [Test] public void PassedIsTrueOnlyWhenNoSuchGoalIsLeft()
    {
        Assert.IsFalse(AtStep(9).Passed(FirstHourGoal.AcceptJob));
        Assert.IsTrue(AtStep(10).Passed(FirstHourGoal.AcceptJob));
        Assert.IsFalse(AtStep(5).Passed(FirstHourGoal.Grind), "a second Grind goal comes later");
        Assert.IsFalse(AtStep(12).Passed(FirstHourGoal.MakePart));
        Assert.IsTrue(AtStep(13).Passed(FirstHourGoal.MakePart));
        Assert.IsTrue(AtStep(99).Passed(FirstHourGoal.SurveyCamp));
    }
    [Test] public void TheCouncilsGiftIsRawElementsEnoughForBothParts()
    {
        var have = new Dictionary<Matter, float>();
        foreach (var kv in CouncilGift.Elements())
        {
            Assert.IsNull(Recipes.For(kv.Key), kv.Key + " is raw");
            Assert.IsTrue(MatterInfo.Group(kv.Key) != MatterGroup.Material, kv.Key.ToString());
            have[kv.Key] = kv.Value;
        }
        bool Take(Matter m, float mass)
        {
            Recipe made = Recipes.For(m);
            if (made == null) { if (!have.TryGetValue(m, out float h) || h < mass) return false; have[m] = h - mass; return true; }
            foreach (RecipePart p in made.Parts) if (!Take(p.Matter, mass * p.Share / made.TotalShare)) return false;
            return true;
        }
        foreach (PartKind k in CouncilGift.Parts)
            foreach (RecipePart p in PartRecipes.For(k)) Assert.IsTrue(Take(p.Matter, p.Share * new PartType(k, 1).Mass), k + " needs more " + p.Matter);
        Assert.Less(CouncilGift.Mass(), 60f, "it fits a small hold");
        Assert.IsFalse(AtStep(12).GiftGiven);
        var given = AtStep(12); given.GiftGiven = true;
        Assert.IsTrue(FirstHour.FromData(given.ToData()).GiftGiven);
    }
    [Test] public void OlderSavesKeepTheirPlace()
    {
        FirstHour Old(int version, int step, StartKind kind = StartKind.Standard) => FirstHour.FromData(new FirstHourData { version = version, active = true, start = (int)kind, step = step });
        foreach (int v in new[] { 1, 2 })
        {
            Assert.AreEqual(FirstHourGoal.Undock, Old(v, 0).Current.Kind);
            for (int i = 1; i <= 8; i++) Assert.AreEqual(i + 1, Old(v, i).Step); // the controls goal came in after the undocking
            Assert.AreEqual(FirstHourGoal.BuyMachines, Old(v, 9).Current.Kind); // was the blueprint goal
        }
        // Version 1: ..., 10 home, 11 the last, 12 done.
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(1, 10).Current.Kind);
        Assert.AreEqual(FirstHourGoal.SurveyCamp, Old(1, 11, StartKind.Fleet).Current.Kind);
        Assert.IsTrue(Old(1, 12).Done);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(1, 5, StartKind.Nothing).Current.Kind);
        Assert.IsTrue(Old(1, 7, StartKind.Nothing).Done);
        // Version 2: ..., 10 a Factory part, 11 home, 12 Survey camp, 13 done.
        Assert.AreEqual(FirstHourGoal.BuyMachines, Old(2, 10).Current.Kind);
        Assert.AreEqual(FirstHourGoal.VisitHome, Old(2, 11).Current.Kind);
        Assert.AreEqual(FirstHourGoal.SurveyCamp, Old(2, 12).Current.Kind);
        Assert.IsTrue(Old(2, 13).Done);
        // Saved again, it is today's version and doesn't move once more.
        FirstHourData again = Old(2, 11).ToData();
        Assert.AreEqual(FirstHourData.Current, again.version);
        Assert.AreEqual(FirstHourGoal.VisitHome, FirstHour.FromData(again).Current.Kind);
    }
    [Test] public void SavesFromBeforeTheControlsGoalGoOnWhereTheyWere()
    {
        FirstHour Old(int step, StartKind kind = StartKind.Standard) => FirstHour.FromData(new FirstHourData { version = 3, active = true, start = (int)kind, step = step });
        Assert.AreEqual(FirstHourGoal.Undock, Old(0).Current.Kind);
        Assert.AreEqual(FirstHourGoal.Tow, Old(1).Current.Kind);
        Assert.AreEqual(FirstHourGoal.FetchOrder, Old(5).Current.Kind);
        Assert.AreEqual(FirstHourGoal.SurveyCamp, Old(15, StartKind.Fleet).Current.Kind);
        Assert.IsTrue(Old(16).Done);
        for (int i = 0; i <= 8; i++) Assert.AreEqual(i, Old(i, StartKind.Nothing).Step); // it has no such goal
        Assert.AreEqual(FirstHourGoal.BuyMachines, FirstHour.FromData(new FirstHourData { version = 2, active = true, start = 1, step = 4 }).Current.Kind);
    }
    [Test] public void TheControlsAreTickedOffOneByOneInAnyOrder()
    {
        var h = AtStep(1);
        Assert.AreEqual(FirstHourGoal.Controls, h.Current.Kind);
        Assert.AreEqual((int)FlightControl.All, (1 << (int)h.Current.Target) - 1, "one bit for each");
        var f = Idle(); f.Flown = FlightControl.Steer | FlightControl.Left;
        Assert.AreEqual(0, Adv(h, f));
        Assert.AreEqual(0, Adv(h, f)); // again: no further
        Assert.AreEqual("2 / 10", h.ProgressText(f, System.Globalization.CultureInfo.InvariantCulture));
        h = FirstHour.FromData(h.ToData());
        Assert.AreEqual(FlightControl.Steer | FlightControl.Left, h.Tried);
        f.Flown = FlightControl.All & ~FlightControl.Steer;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.Tow, h.Current.Kind);
    }
    [Test] public void ARockBesideTheGrinderCountsWithoutDocking()
    {
        var h = AtStep(3);
        var f = Idle(); f.FlownClamping = true; f.RockAtGrinder = true;
        Assert.AreEqual(1, Adv(h, f));
        Assert.AreEqual(FirstHourGoal.Grind, h.Current.Kind);
    }
    [Test] public void VisitHomeNegativeDistanceNeverCompletes()
    {
        var h = AtStep(18);
        var f = Idle(); f.HomePlanetKm = -1;
        Assert.AreEqual(0, Adv(h, f));
        f.HomePlanetKm = -0.001;
        Assert.AreEqual(0, Adv(h, f));
    }
    [Test] public void VisitHomeCompletesWithinTarget()
    {
        var h = AtStep(18);
        var f = Idle(); f.HomePlanetKm = 2.5;
        Assert.AreEqual(0, Adv(h, f));
        f.HomePlanetKm = 2;
        Assert.AreEqual(1, Adv(h, f));
        var h2 = AtStep(18);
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
            StringAssert.Contains(n.Mass.ToString("0") + " " + n.Name, FirstHourPlan.For(StartKind.Standard)[19].Hint);
        var h = AtStep(19);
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
        var h = AtStep(4);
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
        var h = AtStep(5); // Sell, target 1
        Assert.IsNull(h.ProgressText(Idle()));
    }

    // ---- skip
    [Test] public void SkipMovesOnWithoutPaying()
    {
        var h = AtStep(4);
        var f = Idle(); f.MassGroundDelta = 50;
        Adv(h, f);
        h.Skip();
        Assert.AreEqual(5, h.Step);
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

    // ---- save
    [Test] public void SaveRoundTripKeepsEverything()
    {
        var h = AtStep(4, StartKind.Fleet);
        h.Hidden = true; h.IntroShown = true;
        var f = Idle(); f.MassGroundDelta = 77;
        Adv(h, f);
        var h2 = FirstHour.FromData(h.ToData());
        Assert.IsNotNull(h2);
        Assert.AreEqual(StartKind.Fleet, h2.Start);
        Assert.AreEqual(4, h2.Step);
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
