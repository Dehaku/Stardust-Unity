using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>Quest stations: standing, themes, craft orders, blueprints as pay, job chains, rare finds, the finder and the target blueprint.</summary>
public class QuestStationTests
{
    const string Home = "h:Quest Station";
    const long HomeSeed = 20261205;

    static long IdAt(long x, long y, long z)
    {
        long h = 1L << 17;
        return StationLayout.FirstId + ((x + h) * (1L << 18) + (y + h)) * (1L << 18) + z + h;
    }

    static PlayerState AtLevel(string key, int level, int credits = 0)
    {
        var state = new PlayerState(credits);
        while (state.Stations.QuestOf(key).Level < level) state.Stations.AddStanding(key, 1);
        return state;
    }

    static PlayerState Reload(PlayerState state)
    {
        var back = new PlayerState();
        back.Apply(JsonUtility.FromJson<PlayerData>(JsonUtility.ToJson(state.ToData())));
        return back;
    }

    static ActiveJob Take(PlayerState state, JobOffer offer, string key = Home)
    {
        ActiveJob job = state.Jobs.Accept(offer, key, "Quest Station", null, out string why);
        Assert.IsNotNull(job, why);
        return job;
    }

    static JobOffer CraftOffer(PartKind kind, int count, int reward = 500) => new JobOffer { Kind = JobKind.Craft, Part = new PartType(kind, 1), Count = count, Reward = reward };

    /// <summary>A plain part store for hand-ins.</summary>
    sealed class Shelf : IPartStore
    {
        readonly Dictionary<PartType, int> held = new Dictionary<PartType, int>();
        public int PartCount(PartType part) => held.TryGetValue(part, out int n) ? n : 0;
        public bool HasRoomFor(PartType part, int count = 1) => true;
        public bool TakePart(PartType part, int count, Vec3 from) { if (PartCount(part) < count) return false; held[part] -= count; return true; }
        public bool DepositPart(PartType part, int count, Vec3 from, bool force = false) { held[part] = PartCount(part) + count; return true; }
        public void PartsHeld(List<KeyValuePair<PartType, int>> into) { into.Clear(); into.AddRange(held); }
    }

    // ------------------------------------------------------------------ standing

    [Test]
    public void OneJobNeverSkipsALevel()
    {
        for (int points = 0; points < 60; points++)
            for (int gain = 1; gain < 60; gain++)
            {
                int after = StandingRules.Add(points, gain);
                Assert.LessOrEqual(StandingRules.LevelOf(after) - StandingRules.LevelOf(points), 1, points + " + " + gain);
                Assert.GreaterOrEqual(after, points + (points >= StandingRules.LevelPoints[3] ? gain : 0), "never lost");
            }
        Assert.AreEqual(StandingRules.LevelPoints[2] - 1, StandingRules.Add(0, 50));
    }

    [Test]
    public void BiggerJobsGiveMoreStandingAndEveryJobGivesSome()
    {
        Assert.AreEqual(1, StandingRules.PointsFor(0));
        int last = 0;
        foreach (int worth in new[] { 100, 400, 2000, 8000 }) { int p = StandingRules.PointsFor(worth); Assert.Greater(p, last); last = p; }
        Assert.AreEqual(last, StandingRules.PointsFor(1000000));
    }

    [Test]
    public void EveryLevelIsBetterThanTheLast()
    {
        for (int l = 2; l <= StandingRules.MaxLevel; l++)
        {
            Assert.Greater(StandingRules.LevelPoints[l - 1], StandingRules.LevelPoints[l - 2]);
            Assert.Greater(StandingRules.Size(l), StandingRules.Size(l - 1));
            Assert.Greater(StandingRules.DeliveryPay(l), StandingRules.DeliveryPay(l - 1));
            Assert.Greater(StandingRules.ClearingPay(l), StandingRules.ClearingPay(l - 1));
            Assert.Greater(StandingRules.BodyPay(l), StandingRules.BodyPay(l - 1));
            Assert.Greater(StandingRules.Discount(l), StandingRules.Discount(l - 1));
            Assert.Greater(StandingRules.CraftBudget(l), StandingRules.CraftBudget(l - 1));
            Assert.AreNotEqual(StandingRules.NameOf(l), StandingRules.NameOf(l - 1));
        }
        Assert.AreEqual(Economy.QuestPayMultiplier, StandingRules.BodyPay(1));
        Assert.AreEqual(JobRules.DeliveryMultiplier, StandingRules.DeliveryPay(1));
        Assert.AreEqual(0f, StandingRules.Discount(1));
        Assert.AreEqual(TradeRules.LockedSlots, StandingRules.SlotsOpen(StandingRules.MaxLevel));
        Assert.AreEqual(0, StandingRules.SlotsOpen(1));
    }

    [Test]
    public void EveryKindOfJobRaisesTheStandingOfItsOwnStationOnly()
    {
        var state = new PlayerState();
        ActiveJob clear = state.Jobs.Accept(new JobOffer { Kind = JobKind.Clearing, BodyCount = 1, Reward = 100 }, Home, "Quest Station", new[] { "a" }, out _);
        Assert.IsNotNull(clear);
        state.Jobs.Sweep(_ => true, null);
        Assert.AreEqual(1, state.Stations.QuestOf(Home).Points, "a Clearing");
        state.Jobs.NoteBodyDone(Home, "Quest Station", null, 500, null);
        Assert.AreEqual(3, state.Stations.QuestOf(Home).Points, "a body worth 500 gives 2");
        Assert.AreEqual(2, state.Stations.QuestOf(Home).Level);
        Assert.AreEqual(1, state.Stations.QuestOf("g9").Level);
        List<string> news = state.TakeQuestNews();
        Assert.IsTrue(news.Exists(n => n.Contains("Known")), "told of the level");
        Assert.IsTrue(news.Exists(n => n.Contains("now sells")), "and of what it opened");
        Assert.IsNull(state.TakeQuestNews());
        Assert.AreEqual(state.Stations.QuestOf(Home).Points, Reload(state).Stations.QuestOf(Home).Points);
    }

    [Test]
    public void StandingTakesALittleOffEveryBlueprint()
    {
        PlayerState state = AtLevel(Home, 3, 1000000);
        StationTrade shop = state.Stations.BlueprintShopOf(Home, 0);
        int full = Blueprints.Price(PartKind.Drill, 1), price = shop.BlueprintPrice(PartKind.Drill, 1);
        Assert.AreEqual((int)Math.Round(full * 0.94), price);
        Assert.AreEqual(ShopResult.Ok, state.Blueprints.Buy(state, PartKind.Drill, 1, shop));
        Assert.AreEqual(1000000 - price, state.Credits);
        Assert.AreEqual(price, Reload(state).Stations.BlueprintShopOf(Home, 0).BlueprintPrice(PartKind.Drill, 1), "after a load too");
    }

    [Test]
    public void AnOlderSaveKeepsWhatItsJobsAndMassHadOpened()
    {
        var old = new PlayerState();
        old.Stations.BlueprintShopOf("g42", 42).AddTraded(TradeRules.UnlockMass[1]);
        PlayerData data = old.ToData();
        data.jobs.done = new[] { new JobDoneData { key = Home + "|0", count = 4 }, new JobDoneData { key = Home + "|2", count = 1 } };
        data.stations.questsSaved = false;
        data.stations.quests = null;
        var back = new PlayerState();
        back.Apply(data);
        Assert.AreEqual(5, back.Stations.QuestOf(Home).Points);
        Assert.AreEqual(2, back.Stations.BlueprintShopOf("g42", 42).UnlockedSlots);
        Assert.AreEqual(5, Reload(back).Stations.QuestOf(Home).Points, "worked out once");
    }

    // ------------------------------------------------------------------ stock

    [Test]
    public void TheHomeStationHasTheSameUsefulStockInEveryGame()
    {
        StationTrade shop = new StationBook().BlueprintShopOf(Home, 0);
        foreach (PartKind k in new[] { PartKind.Factory, PartKind.Drill, PartKind.Fabricator, PartKind.Assembler, PartKind.Battery, PartKind.Thruster })
            Assert.IsTrue(shop.SellsBlueprint(k, 1), k.ToString());
        Assert.AreEqual(shop.Offers.Count, new StationBook().BlueprintShopOf("h:Another name", 0).Offers.Count, "by the id, not the name");
        for (int slot = 0; slot < TradeRules.LockedSlots; slot++)
        {
            StockOffer o = shop.LockedOffer(slot);
            Assert.AreEqual(BlueprintStock.FirstLockedTier + slot, o.Tier);
            Assert.IsTrue(BlueprintStock.Rolled(o.Part) && o.Tier <= PartDef.Of(o.Part).MaxTier);
        }
    }

    [Test]
    public void AStationIdGivesItsCellBack()
    {
        foreach (Long3 c in new[] { new Long3(0, 0, 0), new Long3(-5, 3, 12), new Long3(-131072, 131071, -1) })
        {
            Long3 back = StationLayout.CellOfId(IdAt(c.X, c.Y, c.Z));
            Assert.AreEqual(c.X, back.X); Assert.AreEqual(c.Y, back.Y); Assert.AreEqual(c.Z, back.Z);
        }
    }

    [Test]
    public void ThemesAreEvenAndShapeTheStockAndRareFindsAreFarAway()
    {
        var themes = new int[5];
        int themed = 0, all = 0, rare = 0, n = 0;
        for (long x = -6; x < 6; x++)
            for (long y = -6; y < 6; y++)
                for (long z = -6; z < 6; z++)
                {
                    long id = IdAt(x, y, z);
                    StationTheme theme = StationThemes.Of(id);
                    themes[(int)theme]++;
                    n++;
                    List<StockOffer> offers = BlueprintStock.Generate(id, "g" + id);
                    foreach (StockOffer o in offers.GetRange(5, offers.Count - 5)) { all++; if (StationThemes.Has(theme, o.Part)) themed++; }
                    foreach (StockOffer o in offers)
                    {
                        if (!o.Rare) continue;
                        rare++;
                        Assert.AreEqual(BlueprintStock.RareFindTier, o.Tier);
                        Assert.AreEqual(-1, o.Lock, "open from the start");
                        Assert.GreaterOrEqual(Math.Sqrt(x * x + y * y + z * z) * StationLayout.CellSize, BlueprintStock.RareFindDistance);
                    }
                }
        Assert.AreEqual(0, themes[0], "only the home station is General");
        for (int t = 1; t < 5; t++) Assert.That(themes[t] / (float)n, Is.InRange(0.2f, 0.3f));
        Assert.That(themed / (float)all, Is.InRange(0.6f, 0.95f), "mostly its theme, not only");
        Assert.That(rare / (float)n, Is.InRange(0.08f, 0.18f), "a few");
        Assert.AreEqual(StationTheme.General, StationThemes.Of(0));
        foreach (PartKind k in (PartKind[])Enum.GetValues(typeof(PartKind)))
            if (BlueprintStock.Rolled(k)) Assert.IsTrue(StationThemes.Has(StationTheme.Mining, k) || StationThemes.Has(StationTheme.Power, k) || StationThemes.Has(StationTheme.Propulsion, k) || StationThemes.Has(StationTheme.Industry, k), k + " is in no theme");
    }

    // ------------------------------------------------------------------ offers

    [Test]
    public void OffersAreTheSameEveryTimeAndKeepTheRules()
    {
        var owned = new Blueprints();
        owned.Unlock(PartKind.Battery, 2);
        owned.Unlock(PartKind.Thruster, 1);
        int blueprints = 0, jobs = 0, chains = 0;
        for (int level = 1; level <= StandingRules.MaxLevel; level++)
            for (long id = 0; id < 150; id++)
                foreach (JobKind kind in new[] { JobKind.Delivery, JobKind.Clearing, JobKind.Craft, JobKind.Chain })
                {
                    var c = new OfferContext { Level = level, Owned = owned, Theme = StationThemes.Of(id) };
                    JobOffer a = QuestOffers.Make(kind, id + 1, 1, c), b = QuestOffers.Make(kind, id + 1, 1, c);
                    if (a == null) { Assert.IsTrue(kind == JobKind.Chain && level < StandingRules.ChainLevel, kind + " at level " + level); continue; }
                    Assert.AreEqual(a.Title, b.Title);
                    Assert.AreEqual(a.Reward, b.Reward);
                    Assert.AreEqual(a.Blueprint, b.Blueprint);
                    Assert.Greater(a.Reward, 0);
                    if (kind == JobKind.Craft) { Assert.IsTrue(owned.Has(a.Part), "a part the player can make"); Assert.That(a.Count, Is.InRange(1, QuestOffers.MaxCraftCount)); }
                    if (kind != JobKind.Chain)
                    {
                        jobs++;
                        if (!a.PaysBlueprint) continue;
                        blueprints++;
                        Assert.IsFalse(a.PaysPart);
                        Assert.IsFalse(owned.Has(a.Blueprint), "one the player lacks");
                        Assert.LessOrEqual(a.Blueprint.Tier, QuestOffers.MaxJobTier);
                        Assert.GreaterOrEqual(Blueprints.Price(a.Blueprint.Kind, a.Blueprint.Tier), a.Reward * QuestOffers.PrizeWorth);
                        continue;
                    }
                    chains++;
                    Assert.AreEqual(QuestOffers.ChainSteps, a.Steps.Length);
                    Assert.Greater(a.Steps[2].Reward, a.Steps[0].Reward, "it grows");
                    Assert.That(a.Choices.Length, Is.EqualTo(QuestOffers.ChainChoices));
                    int third = 0;
                    var kinds = new HashSet<PartKind>();
                    foreach (PartType p in a.Choices) { Assert.IsFalse(owned.Has(p)); Assert.IsTrue(kinds.Add(p.Kind)); if (p.Tier == 3) third++; Assert.LessOrEqual(p.Tier, 3); }
                    Assert.AreEqual(level >= QuestOffers.ChainTier3Level ? 1 : 0, third, "one T3, from Trusted on");
                }
        Assert.Greater(chains, 0);
        Assert.That(blueprints / (float)jobs, Is.InRange(0.08f, 0.35f), "some jobs, not most");
    }

    [Test]
    public void OffersHeldBackLeaveTheOthersAsTheyWere()
    {
        foreach (JobKind kind in new[] { JobKind.Delivery, JobKind.Clearing, JobKind.Craft, JobKind.Chain })
            for (long seed = 1; seed < 40; seed++)
            {
                JobOffer usual = QuestOffers.Make(kind, seed, 1, new OfferContext { Level = 3 });
                JobOffer noChains = QuestOffers.Make(kind, seed, 1, new OfferContext { Level = 3, NoChains = true });
                JobOffer noCraft = QuestOffers.Make(kind, seed, 1, new OfferContext { Level = 3, NoCraft = true });
                if (kind == JobKind.Chain) Assert.IsNull(noChains); else { Assert.AreEqual(usual.Title, noChains.Title); Assert.AreEqual(usual.Reward, noChains.Reward); }
                if (kind == JobKind.Chain || kind == JobKind.Craft) Assert.IsNull(noCraft); else { Assert.AreEqual(usual.Title, noCraft.Title); Assert.AreEqual(usual.Blueprint, noCraft.Blueprint); }
            }
    }

    [Test]
    public void TheFirstHourHoldsBackCraftOrdersAndChainsUntilItHasTaughtThem()
    {
        foreach (StartKind start in new[] { StartKind.Standard, StartKind.Nothing })
        {
            PlayerState state = AtLevel(Home, 3);
            JobOffer Offer(JobKind kind) => state.OfferOf(kind, Home, 7);
            Assert.IsNotNull(Offer(JobKind.Craft), "a game with no First Hour has them all");
            string craft = Offer(JobKind.Craft).Title, chain = Offer(JobKind.Chain).Title;
            ActiveJob taken = Take(state, Offer(JobKind.Craft));
            state.FirstHour = new FirstHour(start);
            Assert.IsNull(Offer(JobKind.Craft));
            Assert.IsNull(Offer(JobKind.Chain));
            Assert.IsNotNull(Offer(JobKind.Delivery));
            Assert.IsNotNull(Offer(JobKind.Clearing));
            CollectionAssert.Contains(state.Jobs.Active, taken, "a job already taken stays");
            while (state.FirstHour.Current.Kind != FirstHourGoal.MakePart) state.FirstHour.Skip();
            Assert.IsTrue(state.FirstHour.Passed(FirstHourGoal.AcceptJob));
            Assert.IsNull(Offer(JobKind.Craft), "the part isn't made yet");
            Assert.IsNull(Offer(JobKind.Chain), "a chain has a craft order in it");
            state.FirstHour.Hidden = true;
            Assert.IsNotNull(Offer(JobKind.Chain), "put away, it holds nothing back");
            state.FirstHour.Hidden = false;
            state.FirstHour.Skip();
            Assert.AreEqual(craft, Offer(JobKind.Craft).Title, "the same ones, at once");
            Assert.AreEqual(chain, Offer(JobKind.Chain).Title);
        }
    }

    [Test]
    public void AFewGoodJobsBuyATier2Blueprint()
    {
        double best = 0;
        int n = 0;
        for (long seed = 1; seed <= 200; seed++)
        {
            var c = new OfferContext { Level = 3 };
            double sum = QuestOffers.Make(JobKind.Delivery, seed, 3, c).Reward + QuestOffers.Make(JobKind.Clearing, seed, 3, c).Reward + QuestOffers.Make(JobKind.Craft, seed, 3, c).Reward;
            best += sum; n++;
        }
        Assert.That(best / n, Is.InRange(5000.0, 20000.0), "a Delivery, a Clearing and a craft order at Trusted");
        Assert.LessOrEqual(QuestOffers.Make(JobKind.Delivery, 5, 0, new OfferContext()).Reward, 400, "the first ones stay small");
    }

    [Test]
    public void ACraftOrderPaysTwiceTheParts()
    {
        for (int level = 1; level <= 5; level++)
            for (long seed = 1; seed < 60; seed++)
            {
                JobOffer o = QuestOffers.Make(JobKind.Craft, seed, 2, new OfferContext { Level = level });
                Assert.AreEqual(PartShop.BuyPrice(o.Part.Kind, o.Part.Tier) * 2 * o.Count, o.Reward);
            }
    }

    [Test]
    public void TheTargetBlueprintIsWhatJobsLeanToward()
    {
        PlayerState state = AtLevel("g77", 2);
        var target = new PartType(PartKind.Gyroscope, 2);
        state.Stations.SetTarget("g77", target);
        int hits = 0, other = 0;
        for (int done = 0; done < 40; done++)
        {
            JobOffer o = QuestOffers.Make(JobKind.Delivery, 77, done, state.OffersAt("g77"));
            if (o.PaysBlueprint) { if (o.Blueprint == target) hits++; else other++; }
            CollectionAssert.Contains(QuestOffers.Make(JobKind.Chain, 77, done, state.OffersAt("g77")).Choices, target);
        }
        Assert.Greater(hits, 10);
        Assert.AreEqual(0, other);
        Assert.IsNull(state.OffersAt(Home).Target, "only at the station it was picked for");
    }

    [Test]
    public void ALockedTargetMakesEveryJobThereCountForOneMore()
    {
        var state = new PlayerState();
        StockOffer locked = state.Stations.BlueprintShopOf(Home, 0).LockedOffer(0);
        state.Stations.SetTarget(Home, new PartType(locked.Part, locked.Tier));
        state.Jobs.NoteBodyDone(Home, "Q", null, 10, null);
        Assert.AreEqual(2, state.Stations.QuestOf(Home).Points);
        state.Jobs.NoteBodyDone("g5", "Q", null, 10, null);
        Assert.AreEqual(1, state.Stations.QuestOf("g5").Points);
    }

    // ------------------------------------------------------------------ craft orders

    [Test]
    public void OnlyPartsTheFactoriesMadeAfterwardsCount()
    {
        var state = new PlayerState();
        var battery = new PartType(PartKind.Battery, 1);
        var shelf = new Shelf();
        shelf.DepositPart(battery, 5, Vec3.Zero); // bought ones
        state.Jobs.NotePartMade(battery); // before it was taken
        ActiveJob job = Take(state, CraftOffer(PartKind.Battery, 3, 300));
        Assert.AreEqual(0, state.Jobs.HandInParts(job, shelf, Vec3.Zero, out int n));
        Assert.AreEqual(0, n);
        Assert.IsNull(state.Jobs.NotePartMade(new PartType(PartKind.Battery, 2)), "another tier");
        Assert.AreSame(job, state.Jobs.NotePartMade(battery));
        Assert.AreEqual(100, state.Jobs.HandInParts(job, shelf, Vec3.Zero, out n), "a share of the pay for each");
        Assert.AreEqual(1, n);
        for (int i = 0; i < 5; i++) state.Jobs.NotePartMade(battery);
        Assert.AreEqual(3, job.Made, "no more than it wants");
        Assert.AreEqual(200, state.Jobs.HandInParts(job, shelf, Vec3.Zero, out n));
        Assert.AreEqual(2, n);
        Assert.AreEqual(2, shelf.PartCount(battery));
        Assert.AreEqual(0, state.Jobs.Active.Count);
        Assert.AreEqual(1, state.Jobs.Completed(Home, JobKind.Craft));
    }

    [Test]
    public void AFactoryAndTheWorksTellOfThePartsTheyMake()
    {
        var bay = new CraftingBay();
        Assert.IsNull(bay.PartMade);
        var state = new PlayerState();
        Assert.IsNotNull(state.Stations.Engine.PartMade, "the planet's factories are the player's own");
        ActiveJob job = Take(state, CraftOffer(PartKind.Battery, 1));
        state.Stations.Engine.PartMade(new PartType(PartKind.Battery, 1));
        Assert.AreEqual(1, job.Made);
    }

    [Test]
    public void ACraftOrderSurvivesASave()
    {
        var state = new PlayerState();
        ActiveJob job = Take(state, CraftOffer(PartKind.Battery, 3));
        state.Jobs.NotePartMade(job.Part);
        ActiveJob back = Reload(state).Jobs.Find(Home, JobKind.Craft);
        Assert.AreEqual(job.Part, back.Part);
        Assert.AreEqual(1, back.Made);
        Assert.AreEqual(3, back.Goal);
    }

    // ------------------------------------------------------------------ blueprints as pay

    [Test]
    public void AJobPaysItsBlueprintOrTheCreditsWhenItIsOwned()
    {
        foreach (bool ownedByThen in new[] { false, true })
        {
            var state = new PlayerState();
            var drill = new PartType(PartKind.Drill, 1);
            ActiveJob job = Take(state, new JobOffer { Kind = JobKind.Delivery, Wanted = Matter.Iron, GoalMass = 50, Reward = 100, PaysBlueprint = true, Blueprint = drill });
            state = Reload(state);
            job = state.Jobs.Get(job.Id);
            if (ownedByThen) state.Blueprints.Unlock(PartKind.Drill, 2);
            var hold = new ShipStorage(100f);
            hold.Add(Matter.Iron, 50f);
            Assert.AreEqual(ownedByThen ? 100 : 0, state.Jobs.Deliver(job, hold, out _));
            Assert.IsTrue(state.Blueprints.Has(drill));
            JobRecord record = state.Jobs.History[0];
            if (ownedByThen) Assert.IsNull(record.PaidPart); else StringAssert.Contains("blueprint", record.PaidPart);
        }
    }

    // ------------------------------------------------------------------ chains

    [Test]
    public void AChainRunsThroughItsStepsAndEndsInAChoice()
    {
        PlayerState state = AtLevel(Home, 3);
        JobOffer offer = state.OfferOf(JobKind.Chain, Home, HomeSeed);
        ActiveJob job = Take(state, offer);
        int paid = 0, points = state.Stations.QuestOf(Home).Points;
        for (int step = 0; step < 3; step++)
        {
            Assert.AreEqual(step, job.Step);
            Assert.AreEqual(offer.Steps[step].Task, job.Task);
            Assert.AreEqual(0f, job.Delivered);
            state = Reload(state); // each step survives a save
            job = state.Jobs.Get(job.Id);
            if (job.Task == JobKind.Craft)
            {
                var shelf = new Shelf();
                for (int i = 0; i < job.Goal; i++) { state.Jobs.NotePartMade(job.Part); shelf.DepositPart(job.Part, 1, Vec3.Zero); }
                paid += state.Jobs.HandInParts(job, shelf, Vec3.Zero, out _);
            }
            else
            {
                Assert.Greater(state.Jobs.StillWanted(job.Wanted, out _), 0f, "the cargo page keeps it");
                var hold = new ShipStorage(100000f);
                hold.Add(job.Wanted, job.Goal);
                paid += state.Jobs.Deliver(job, hold, out _);
            }
            Assert.Greater(state.Stations.QuestOf(Home).Points, points, "every step gives standing");
            points = state.Stations.QuestOf(Home).Points;
        }
        Assert.AreEqual(offer.Reward, paid);
        Assert.AreEqual(0, state.Jobs.Active.Count);
        Assert.AreEqual(1, state.Jobs.Completed(Home, JobKind.Chain), "one job, not three");
        state = Reload(state);
        BlueprintChoice choice = state.Jobs.Choices[0];
        CollectionAssert.AreEqual(offer.Choices, choice.Options);
        Assert.IsFalse(state.Choose(choice, new PartType(PartKind.WarpDrive, 1)), "not one of them");
        Assert.AreEqual(0, state.ChooseCredits(choice), "there is one to pick");
        Assert.IsTrue(state.Choose(choice, choice.Options[1]));
        Assert.IsTrue(state.Blueprints.Has(choice.Options[1]));
        Assert.IsFalse(state.Choose(choice, choice.Options[0]), "one only");
        Assert.AreEqual(0, state.Jobs.Choices.Count);
    }

    [Test]
    public void AChainsPrizeIsCreditsWhenAllItsBlueprintsAreOwned()
    {
        PlayerState state = AtLevel(Home, 2);
        ActiveJob job = Take(state, new JobOffer { Kind = JobKind.Chain, Reward = 10, Steps = new[] { new JobStep { Task = JobKind.Delivery, Wanted = Matter.Iron, Goal = 1, Reward = 10 } }, Choices = new[] { new PartType(PartKind.Drill, 2) } });
        var hold = new ShipStorage(10f);
        hold.Add(Matter.Iron, 1f);
        state.Jobs.Deliver(job, hold, out _);
        state.Blueprints.Unlock(PartKind.Drill, 2);
        BlueprintChoice choice = state.Jobs.Choices[0];
        int before = state.Credits;
        Assert.AreEqual(Blueprints.Price(PartKind.Drill, 2) / 2, state.ChooseCredits(choice));
        Assert.Greater(state.Credits, before);
        Assert.AreEqual(0, state.Jobs.Choices.Count);
    }

    [Test]
    public void ABrokenSavedChainIsLeftOut()
    {
        var log = new JobLog();
        log.Apply(new JobLogData
        {
            jobs = new[]
            {
                new ActiveJobData { id = 1, kind = (int)JobKind.Chain, stationKey = "A", goal = 5, reward = 5 },
                new ActiveJobData { id = 2, kind = (int)JobKind.Chain, stationKey = "A", goal = 5, step = 3, choices = new[] { 0 }, steps = new[] { new JobStep { Task = JobKind.Delivery, Goal = 5 } } },
                new ActiveJobData { id = 3, kind = (int)JobKind.Craft, stationKey = "A", goal = 5, part = -1 },
            },
        });
        Assert.AreEqual(0, log.Active.Count);
    }

    // ------------------------------------------------------------------ finder and target

    [Test]
    public void TheFinderKnowsOnlyVisitedStations()
    {
        var state = new PlayerState();
        StationBook book = state.Stations;
        book.QuestOf("g42");
        Assert.AreEqual(0, BlueprintFinder.Find(book, "").Count);
        Assert.IsTrue(book.Visit(Home, "Quest Station", GalacticPosition.Zero));
        Assert.IsFalse(book.Visit(Home, "Quest Station", GalacticPosition.Zero));
        book.Visit("g42", "Vessa Contract Desk", GalacticPosition.Zero + new Double3(1000, 0, 0));
        state = Reload(state);
        book = state.Stations;
        Assert.AreEqual("Vessa Contract Desk", book.QuestOf("g42").Name);
        Assert.AreEqual(1000.0, GalacticPosition.Distance(book.QuestOf("g42").At, GalacticPosition.Zero), 0.01);
        List<BlueprintSource> found = BlueprintFinder.Find(book, "  batt ");
        Assert.AreEqual(3, found.FindAll(s => s.Part.Kind == PartKind.Battery && s.Open).Count, "T1 at both, T2 at home");
        foreach (BlueprintSource s in found) StringAssert.Contains("batt", s.Part.Name.ToLowerInvariant());
        BlueprintSource locked = BlueprintFinder.Find(book, "").Find(s => !s.Open);
        Assert.Greater(locked.NeedLevel, 1);
        state.Blueprints.Unlock(PartKind.Battery, 1);
        Assert.IsFalse(BlueprintFinder.Find(book, "", state.Blueprints).Exists(s => s.Part == new PartType(PartKind.Battery, 1)));
    }

    [Test]
    public void TheTargetTellsWhatIsStillMissing()
    {
        var state = new PlayerState(credits: 0);
        Assert.IsFalse(BlueprintFinder.TargetProgress(state, out _, out _, out _, out _));
        StockOffer locked = state.Stations.BlueprintShopOf(Home, 0).LockedOffer(0);
        var part = new PartType(locked.Part, locked.Tier);
        state.Stations.SetTarget(Home, part);
        state = Reload(state);
        Assert.IsTrue(state.Stations.IsTarget(Home, part));
        Assert.IsTrue(BlueprintFinder.TargetProgress(state, out PartType got, out QuestRecord station, out string text, out float f));
        Assert.AreEqual(part, got);
        Assert.AreEqual(Home, station.Key);
        Assert.AreEqual("3 more standing", text);
        Assert.AreEqual(0f, f);
        state.Stations.AddStanding(Home, 3);
        BlueprintFinder.TargetProgress(state, out _, out _, out text, out _);
        StringAssert.Contains("cr to go", text);
        state.AddCredits(1000000);
        BlueprintFinder.TargetProgress(state, out _, out _, out text, out f);
        Assert.AreEqual("ready to buy", text);
        Assert.AreEqual(1f, f);
        state.Blueprints.Unlock(part.Kind, part.Tier);
        Assert.IsFalse(BlueprintFinder.TargetProgress(state, out _, out _, out _, out _), "owned: done");
    }

    [Test]
    public void BreakEvenCountsTheParts()
    {
        var part = new PartType(PartKind.Battery, 1);
        int price = Blueprints.Price(PartKind.Battery, 1);
        Assert.That(BlueprintFinder.BreakEven(part, price), Is.InRange(59, 61));
        Assert.AreEqual(10, BlueprintFinder.BreakEvenMined(part, price));
    }

    [Test]
    public void ANewGameForgetsStandingPrizesAndTheTarget()
    {
        PlayerState state = AtLevel(Home, 3);
        state.Stations.SetTarget(Home, new PartType(PartKind.Drill, 1));
        state.NewGame();
        Assert.AreEqual(1, state.Stations.QuestOf(Home).Level);
        Assert.IsNull(state.Stations.Target);
        Assert.AreEqual(0, state.Jobs.Choices.Count);
        ActiveJob job = Take(state, CraftOffer(PartKind.Battery, 1));
        state.Jobs.NotePartMade(job.Part);
        Assert.AreEqual(1, job.Made, "still listening");
    }
}
