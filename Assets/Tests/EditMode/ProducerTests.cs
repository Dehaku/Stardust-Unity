using System.Collections.Generic;
using NUnit.Framework;

public class ProducerTests
{
    static readonly PartKind[] Kinds = { PartKind.MooviumProducer, PartKind.GravititeProducer, PartKind.Helium3Producer, PartKind.CryoniteProducer };

    // ------------------------------------------------------------------ the parts

    [Test]
    public void FourProducers_AppendedAtTheEnd_EachMakingItsMaterial()
    {
        Assert.AreEqual(Kinds.Length, SpecializedProducers.All.Length);
        for (int i = 0; i < Kinds.Length; i++) Assert.AreEqual(Kinds[i], SpecializedProducers.All[i]);
        Assert.AreEqual((int)PartKind.Scoop + 1, (int)PartKind.MooviumProducer, "appended: saves store kinds by number");
        Assert.AreEqual((int)PartKind.CryoniteProducer + 1, (int)PartKind.WarpDrive);
        Assert.AreEqual((int)PartKind.CryoniteProducer + 1, (int)PartKind.WarpDrive);
        Assert.AreEqual(Matter.Moovium, SpecializedProducers.MaterialOf(PartKind.MooviumProducer));
        Assert.AreEqual(Matter.Gravitite, SpecializedProducers.MaterialOf(PartKind.GravititeProducer));
        Assert.AreEqual(Matter.Helium3, SpecializedProducers.MaterialOf(PartKind.Helium3Producer));
        Assert.AreEqual(Matter.Cryonite, SpecializedProducers.MaterialOf(PartKind.CryoniteProducer));
        Assert.IsFalse(SpecializedProducers.Is(PartKind.Scoop));
        Assert.IsTrue(SpecializedProducers.TryProducerOf(Matter.Cryonite, out PartKind k) && k == PartKind.CryoniteProducer);
        Assert.IsFalse(SpecializedProducers.TryProducerOf(Matter.Iron, out _));
    }

    [Test]
    public void Producers_CantBeBuiltOrBought_AndAreWorthTheirMaterial()
    {
        foreach (PartKind kind in Kinds)
        {
            PartDef d = PartDef.Of(kind);
            Assert.IsTrue(d.Findable, kind + " is found, not made");
            Assert.IsFalse(PartRecipes.CanMake(kind), kind + " has no recipe");
            Assert.IsFalse(new Blueprints().ForSale(kind, 1), kind + " has no blueprint to sell");
            Assert.AreEqual(new Int3(1, 1, 1), d.Size);
            Assert.AreEqual(1f, d.PowerUse, "1 kW a block");
            Assert.AreEqual(HeatGroup.Electronics, PartHeat.Group(kind));
            Assert.AreEqual(150f, PartHeat.ShutdownC(kind));
            Assert.AreEqual(PartHeat.LowKW, PartHeat.WorkKW(kind));
            Assert.IsTrue(PartSwitches.IsSwitchable(kind));
            Assert.AreEqual(Economy.Credits(100f * Economy.BasePrice(SpecializedProducers.MaterialOf(kind))), Economy.Credits(d.Price), Economy.Credits(d.Price) * 0.02f + 1,
                kind + " is worth about 100 Mass of what it makes");
            Assert.Greater(PartShop.SellValue(kind), 0);
        }
        foreach (PartDef d in PartDef.All) if (!SpecializedProducers.Is(d.Kind)) Assert.IsFalse(d.Findable, d.Name + " is buildable");
    }

    [Test]
    public void Producers_AreOnThePalette_AndGrowWithTier()
    {
        foreach (PartKind kind in Kinds) Assert.AreEqual("Industry", PalettePages.Get(PalettePages.PageOf(kind)).Name);
        PartDef d = PartDef.Of(PartKind.MooviumProducer);
        Assert.AreEqual(new Int3(3, 3, 3), d.SizeAt(2));
        Assert.AreEqual(27f, d.ScaleAt(2));
        Assert.AreEqual(2.7f, ProducerRules.RateFor(d.CellsAt(2)), 1e-4f);
        Assert.AreEqual(0.1f, ProducerRules.RateFor(1), 1e-6f);
        Assert.IsNotEmpty(PartFacts.At(PartKind.GravititeProducer, 3));
    }

    // ------------------------------------------------------------------ working

    [Test]
    public void Moovium_TakesItsRecipeInputsAndMakesTheSameMass()
    {
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Calcium, 10f); hold.Add(Matter.Phosphorus, 10f); hold.Add(Matter.Potassium, 10f);
        float used = hold.Used;
        float amount = ProducerRules.Possible(Matter.Moovium, 0.3f, hold, out ProducerStatus status);
        Assert.AreEqual(ProducerStatus.Working, status);
        Assert.AreEqual(0.3f, amount, 1e-5f);
        Assert.AreEqual(0.3f, ProducerRules.Make(Matter.Moovium, amount, hold, Vec3.Zero), 1e-4f);
        Assert.AreEqual(0.3f, hold.Amount(Matter.Moovium), 1e-4f);
        Assert.AreEqual(10f - 0.1f, hold.Amount(Matter.Calcium), 1e-4f, "an equal third of the Mass from each input");
        Assert.AreEqual(used, hold.Used, 1e-3f, "Mass is kept");
    }

    [Test]
    public void StopsWhenAnInputRunsOut()
    {
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Calcium, 10f); hold.Add(Matter.Phosphorus, 0.03f); hold.Add(Matter.Potassium, 10f);
        float amount = ProducerRules.Possible(Matter.Moovium, 0.3f, hold, out ProducerStatus status);
        Assert.AreEqual(ProducerStatus.Working, status);
        Assert.AreEqual(0.09f, amount, 1e-5f, "the scarcest input sets the pace");
        ProducerRules.Make(Matter.Moovium, amount, hold, Vec3.Zero);
        ProducerRules.Possible(Matter.Moovium, 0.3f, hold, out status);
        Assert.AreEqual(ProducerStatus.NoInputs, status);
        Assert.AreEqual(0f, ProducerRules.Possible(Matter.Moovium, 0.3f, new ShipStorage(500f), out status));
        Assert.AreEqual(ProducerStatus.NoInputs, status);
    }

    [Test]
    public void StopsWhenTheHoldIsOverCapacity()
    {
        var hold = new ShipStorage(10f);
        hold.Add(Matter.Helium, 10f);
        hold.Capacity = 5f;
        Assert.AreEqual(0f, ProducerRules.Possible(Matter.Helium3, 0.1f, hold, out ProducerStatus status));
        Assert.AreEqual(ProducerStatus.StorageFull, status);
    }

    [Test]
    public void EachProducer_UsesItsMaterialsRecipe()
    {
        foreach (PartKind kind in Kinds)
        {
            Matter material = SpecializedProducers.MaterialOf(kind);
            Recipe recipe = Recipes.For(material);
            Assert.IsNotNull(recipe, material + " has a recipe");
            var hold = new ShipStorage(500f);
            foreach (RecipePart p in recipe.Parts) hold.Add(p.Matter, 5f);
            float made = ProducerRules.Make(material, ProducerRules.Possible(material, 1f, hold, out _), hold, Vec3.Zero);
            Assert.AreEqual(1f, made, 1e-3f, material.ToString());
            Assert.AreEqual(1f, hold.Amount(material), 1e-3f);
        }
    }

    // ------------------------------------------------------------------ Quest rewards

    [Test]
    public void Offers_SometimesPayAProducer_AboutOneInTwentyFive_MoreOnBiggerJobs()
    {
        int first = 0, later = 0, n = 0;
        for (long seed = 1; seed <= 3000; seed++)
            foreach (JobKind kind in new[] { JobKind.Delivery, JobKind.Clearing })
            {
                JobOffer a = JobRules.MakeOffer(kind, seed, 0), b = JobRules.MakeOffer(kind, seed, 0), c = JobRules.MakeOffer(kind, seed, JobRules.MaxGrowth);
                Assert.AreEqual(a.PaysPart, b.PaysPart, "seeded");
                Assert.AreEqual(a.RewardPart, b.RewardPart);
                if (a.PaysPart) { first++; Assert.IsTrue(SpecializedProducers.Is(a.RewardPart)); }
                if (c.PaysPart) later++;
                Assert.Greater(a.Reward, 0, "the credit worth stays");
                n++;
            }
        Assert.That(first / (float)n, Is.InRange(0.02f, 0.065f), "about 1 in 25");
        Assert.Greater(later, first, "bigger jobs pay a part more often");
    }

    [Test]
    public void ADeliveryThatPaysAPart_PaysNoCredits_AndOwesThePartWhenDone()
    {
        var log = new JobLog();
        var offer = new JobOffer { Kind = JobKind.Delivery, Wanted = Matter.Iron, GoalMass = 50, Reward = 100, PaysPart = true, RewardPart = PartKind.Helium3Producer };
        ActiveJob job = log.Accept(offer, "A", "Alpha", null, out _);
        Assert.IsTrue(job.PaysPart);
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Iron, 20f);
        Assert.AreEqual(0, log.Deliver(job, hold, out float taken), "no credits on the way");
        Assert.AreEqual(20f, taken, 1e-4f);
        Assert.AreEqual(0, log.OwedParts.Count);
        hold.Add(Matter.Iron, 40f);
        Assert.AreEqual(0, log.Deliver(job, hold, out _));
        Assert.AreEqual(0, log.Active.Count);
        Assert.AreEqual(1, log.OwedParts.Count);
        Assert.AreEqual(PartKind.Helium3Producer, log.OwedParts[0].Kind);
        JobRecord r = log.History[log.History.Count - 1];
        Assert.AreEqual("Helium-3 producer", r.PaidPart);
        Assert.AreEqual(0, r.Paid);

        // The part is owed through a save, and given only once.
        var again = new JobLog();
        again.Apply(log.ToData());
        Assert.AreEqual(1, again.OwedParts.Count);
        Assert.AreEqual("Helium-3 producer", again.History[again.History.Count - 1].PaidPart);
        List<PartType> given = again.TakeOwedParts();
        Assert.AreEqual(1, given.Count);
        Assert.AreEqual(0, again.OwedParts.Count);
    }

    [Test]
    public void AnAcceptedPartJob_SurvivesASave_AndAClearingJobOwesItToo()
    {
        var log = new JobLog();
        var offer = new JobOffer { Kind = JobKind.Clearing, BodyCount = 3, Reward = 150, PaysPart = true, RewardPart = PartKind.CryoniteProducer };
        string[] bodies = { "0_0_0_1", "0_0_0_2", "0_0_0_3" };
        log.Accept(offer, "A", "Alpha", bodies, out _);
        var again = new JobLog();
        again.Apply(log.ToData());
        Assert.IsTrue(again.Active[0].PaysPart);
        Assert.AreEqual(PartKind.CryoniteProducer, again.Active[0].RewardPart);
        int credits = again.Sweep(key => true, new List<ActiveJob>());
        Assert.AreEqual(0, credits);
        Assert.AreEqual(PartKind.CryoniteProducer, again.OwedParts[0].Kind);
    }
}
