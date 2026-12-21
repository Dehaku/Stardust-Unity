using NUnit.Framework;

public class EconomyTests
{
    [Test]
    public void StationsBuyAtEightyPercent()
    {
        Assert.AreEqual(0.8f, Economy.StationBuyRate, 1e-6f);
        Assert.AreEqual(24f, Economy.SellPrice(Matter.Gold), 1e-4f);   // 30 x 0.8
        Assert.AreEqual(0.88f, Economy.SellPrice(Matter.Regolith), 1e-4f); // 1.1 x 0.8
        Assert.AreEqual(8f, Economy.SellPrice(Matter.Platinum), 1e-4f);
    }

    [TestCase(Matter.Regolith, 1.1f)]
    [TestCase(Matter.Iron, 1f)]
    [TestCase(Matter.Gold, 30f)]
    [TestCase(Matter.Nickel, 3f)]
    [TestCase(Matter.Copper, 3f)]
    [TestCase(Matter.Titanium, 3f)]
    [TestCase(Matter.Platinum, 10f)]
    [TestCase(Matter.Silicon, 1f)]
    [TestCase(Matter.Carbon, 1f)]
    [TestCase(Matter.Magnesium, 1f)]
    [TestCase(Matter.Aluminum, 1f)]
    [TestCase(Matter.Uranium, 10f)]
    [TestCase(Matter.Basalt, 1f)]
    [TestCase(Matter.WaterIce, 1f)]
    [TestCase(Matter.Ammonia, 1f)]
    public void BasePricesMatchTheEconomyTable(Matter matter, float price)
    {
        Assert.AreEqual(price, Economy.BasePrice(matter), 1e-5f);
    }

    [Test]
    public void EveryMatterHasAPrice()
    {
        foreach (Matter m in System.Enum.GetValues(typeof(Matter)))
        {
            if (!MatterInfo.Tradeable(m)) { Assert.AreEqual(0f, Economy.BasePrice(m), m.ToString()); continue; }
            Assert.Greater(Economy.BasePrice(m), 0f, m.ToString());
        }
    }

    [Test]
    public void SaleValueIsMassTimesPriceTimesRate()
    {
        Assert.AreEqual(2400, Economy.SaleValue(Matter.Gold, 100f));
        Assert.AreEqual(80, Economy.SaleValue(Matter.Iron, 100f));
        Assert.AreEqual(1000, Economy.SaleValue(Matter.Iron, 100f, 10f)); // an explicit rate
        Assert.AreEqual(0, Economy.SaleValue(Matter.Gold, 0f));
        Assert.AreEqual(0, Economy.SaleValue(Matter.Gold, -5f));
    }
}

public class ShipStorageTests
{
    [Test]
    public void AddStoresAndReports()
    {
        var s = new ShipStorage(100f);
        Assert.AreEqual(30f, s.Add(Matter.Iron, 30f), 1e-5f);
        Assert.AreEqual(30f, s.Amount(Matter.Iron), 1e-5f);
        Assert.AreEqual(30f, s.Used, 1e-5f);
        Assert.AreEqual(70f, s.Free, 1e-5f);
    }

    [Test]
    public void AddClampsAtCapacityAndReturnsWhatFitted()
    {
        var s = new ShipStorage(100f);
        s.Add(Matter.Iron, 80f);
        float accepted = s.Add(Matter.Gold, 50f);
        Assert.AreEqual(20f, accepted, 1e-4f);
        Assert.AreEqual(100f, s.Used, 1e-4f);
        Assert.AreEqual(0f, s.Free, 1e-4f);
        Assert.IsTrue(s.IsFull);
        Assert.AreEqual(0f, s.Add(Matter.Gold, 1f));
        Assert.AreEqual(31f, s.Rejected, 1e-4f);
    }

    [Test]
    public void DefaultCapacityIs500()
    {
        Assert.AreEqual(500f, new ShipStorage().Capacity);
    }

    [Test]
    public void BadAmountsAreIgnored()
    {
        var s = new ShipStorage(10f);
        Assert.AreEqual(0f, s.Add(Matter.Iron, -3f));
        Assert.AreEqual(0f, s.Add(Matter.Iron, float.NaN));
        Assert.AreEqual(0f, s.Used);
    }

    [Test]
    public void SinkInterfaceDepositsAndReportsRoom()
    {
        IHarvestSink sink = new ShipStorage(10f);
        Assert.AreEqual(10f, sink.FreeCapacity, 1e-5f);
        Assert.AreEqual(4f, sink.Deposit(Matter.Copper, 4f), 1e-5f);
        Assert.AreEqual(6f, sink.FreeCapacity, 1e-5f);
        Assert.IsFalse(sink.IsFull);
        sink.Deposit(Matter.Copper, 5.9f);
        Assert.IsTrue(sink.IsFull); // under FullEpsilon of room left
    }

    [Test]
    public void TopListsLargestFirst()
    {
        var s = new ShipStorage(1000f);
        s.Add(Matter.Iron, 10f);
        s.Add(Matter.Gold, 30f);
        s.Add(Matter.Carbon, 20f);
        var top = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Matter, float>>();
        s.Top(top, 2);
        Assert.AreEqual(2, top.Count);
        Assert.AreEqual(Matter.Gold, top[0].Key);
        Assert.AreEqual(Matter.Carbon, top[1].Key);
    }
}

public class PlayerStateTests
{
    [Test]
    public void StartsWithOneHundredCredits()
    {
        Assert.AreEqual(100, new PlayerState().Credits);
    }

    [Test]
    public void SellEmptiesStorageAndPaysCredits()
    {
        var p = new PlayerState();
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Gold, 10f);   // 10 x 30 x 0.8 = 240
        hold.Add(Matter.Iron, 50f);   // 50 x 1 x 0.8  = 40
        hold.Add(Matter.Regolith, 5f); // 5 x 1.1 x 0.8 = 4.4 -> 4

        Assert.AreEqual(284, PlayerState.QuoteSellAll(hold));
        SaleReceipt r = p.SellAll(hold);

        Assert.AreEqual(284, r.TotalCredits);
        Assert.AreEqual(65f, r.TotalMass, 1e-4f);
        Assert.AreEqual(3, r.Lines.Count);
        Assert.AreEqual(Matter.Gold, r.Lines[0].Matter); // largest earner first
        Assert.AreEqual(240, r.Lines[0].Credits);
        Assert.AreEqual(384, p.Credits);   // 100 + 284
        Assert.IsTrue(hold.IsEmpty);
        Assert.AreEqual(0f, hold.Used);
    }

    [Test]
    public void SellingAnEmptyBayPaysNothing()
    {
        var p = new PlayerState();
        var hold = new ShipStorage(500f);
        SaleReceipt r = p.SellAll(hold);
        Assert.IsTrue(r.IsEmpty);
        Assert.AreEqual(0, r.TotalCredits);
        Assert.AreEqual(100, p.Credits);
    }

    [Test]
    public void ReceiptTotalIsTheSumOfItsLines()
    {
        var p = new PlayerState();
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Regolith, 3.3f);
        hold.Add(Matter.Nickel, 7.7f);
        SaleReceipt r = p.SellAll(hold);
        int sum = 0;
        foreach (var line in r.Lines) sum += line.Credits;
        Assert.AreEqual(sum, r.TotalCredits);
    }

    [Test]
    public void RankIsOfHullPlusCargo()
    {
        var p = new PlayerState();
        var hold = new ShipStorage(500f);
        hold.Add(Matter.Iron, 100f);
        Assert.AreEqual(Ranks.Evaluate(1350f).Index, PlayerState.RankOf(1250f, hold).Index);
        Assert.AreEqual(Ranks.Evaluate(1350f).Progress, PlayerState.RankOf(1250f, hold).Progress, 1e-5f);
    }
}

public class RankTests
{
    [TestCase(0f, "Dust")]
    [TestCase(9.99f, "Dust")]
    [TestCase(10f, "Asteroid")]
    [TestCase(1250f, "Asteroid")]
    [TestCase(99999f, "Asteroid")]
    [TestCase(100000f, "Moon")]
    [TestCase(9.9e7f, "Moon")]
    [TestCase(1e8f, "Planet")]
    [TestCase(9.9e10f, "Planet")]
    [TestCase(1.01e11f, "Star")]
    [TestCase(1e15f, "Star")]
    public void TitleFollowsMassRanges(float mass, string title)
    {
        Assert.AreEqual(title, Ranks.Evaluate(mass).Title);
    }

    [Test]
    public void ProgressIsOnALogScale()
    {
        // Asteroid spans 10 to 100,000: 1,000 is 2 of its 4 decades.
        RankStatus r = Ranks.Evaluate(1000f);
        Assert.AreEqual("Moon", r.NextTitle);
        Assert.AreEqual(0.5f, r.Progress, 1e-3f);
        Assert.AreEqual(0f, Ranks.Evaluate(10f).Progress, 1e-4f);
        Assert.AreEqual(0f, Ranks.Evaluate(100000f).Progress, 1e-4f);
    }

    [Test]
    public void TopRankHasNoNext()
    {
        RankStatus r = Ranks.Evaluate(1e15f);
        Assert.IsTrue(r.IsTop);
        Assert.IsNull(r.NextTitle);
        Assert.AreEqual(1f, r.Progress, 1e-6f);
    }

    [Test]
    public void ProgressStaysInRange()
    {
        foreach (float m in new[] { -5f, 0f, 0.5f, 3f, 55f, 7e4f, 3e9f, 5e12f, 1e20f })
        {
            float p = Ranks.Evaluate(m).Progress;
            Assert.GreaterOrEqual(p, 0f);
            Assert.LessOrEqual(p, 1f);
        }
    }
}

public class BodyDeliveryTests
{
    static BodyContents Body(params (Matter matter, float mass)[] parts)
    {
        var c = new BodyContents();
        foreach (var p in parts) c.Add(p.matter, p.mass);
        return c;
    }

    [Test]
    public void BodyValueIsMassTimesBasePriceNaturalMaterialsIncluded()
    {
        BodyContents c = Body((Matter.Regolith, 100f), (Matter.Gold, 10f), (Matter.Iron, 40f));
        Assert.AreEqual(150f, c.TotalMass, 1e-4f);
        Assert.AreEqual(100f * 1.1f + 300f + 40f, Economy.BodyValue(c), 1e-3f); // regolith counts, no markup
        Assert.AreEqual(0f, Economy.BodyValue(new BodyContents()));
        Assert.AreEqual(0f, Economy.BodyValue(null));
    }

    [Test]
    public void SameMatterAddedTwiceAddsUp_BadAmountsAreIgnored()
    {
        var c = new BodyContents();
        c.Add(Matter.Iron, 5f);
        c.Add(Matter.Iron, 7f);
        c.Add(Matter.Iron, -3f);
        c.Add(Matter.Iron, float.NaN);
        Assert.AreEqual(12f, c.Mass(Matter.Iron), 1e-5f);
        Assert.AreEqual(12f, c.TotalMass, 1e-5f);
    }

    [Test]
    public void CargoStationPaysEightyPercentOfTheValue()
    {
        BodyContents c = Body((Matter.Iron, 100f), (Matter.Gold, 5f)); // 100 + 150 = 250
        Assert.AreEqual(200, Economy.CargoStationPrice(c));
        BodyReceipt r = BodyDelivery.Cargo("Rock", c);
        Assert.AreEqual(DeliveryKind.Cargo, r.Kind);
        Assert.AreEqual(0.8f, r.Multiplier, 1e-6f);
        Assert.AreEqual(250f, r.BaseValue, 1e-3f);
        Assert.AreEqual(200, r.TotalCredits);
        Assert.AreEqual(Matter.Gold, r.Lines[0].Matter); // most valuable line first
    }

    [Test]
    public void QuestPaysDoubleTheWholeBodyValue()
    {
        // About POIS.md's first example: 200 Mass for ~600 credits.
        BodyContents c = Body((Matter.Regolith, 100f), (Matter.Copper, 60f), (Matter.Iron, 40f)); // 110 + 180 + 40 = 330
        Assert.AreEqual(660, Economy.QuestPayout(c));
        var request = new BodyRequest(150, Matter.Copper);
        BodyReceipt r = BodyDelivery.Quest("Rock", c, request);
        Assert.IsNotNull(r);
        Assert.AreEqual(DeliveryKind.Quest, r.Kind);
        Assert.AreEqual(2f, r.Multiplier, 1e-6f);
        Assert.AreEqual(660, r.TotalCredits);
        Assert.AreSame(request, r.Request);
        float sum = 0f;
        foreach (var line in r.Lines) sum += line.Value;
        Assert.AreEqual(r.BaseValue, sum, 1e-3f);
    }

    [Test]
    public void QuestPaysNothingForABodyThatDoesNotMeetIt()
    {
        BodyContents c = Body((Matter.Regolith, 100f), (Matter.Iron, 40f));
        Assert.IsNull(BodyDelivery.Quest("Rock", c, new BodyRequest(100, Matter.Gold)));
        Assert.IsNull(BodyDelivery.Quest("Rock", c, null));
    }

    [Test]
    public void RequestNeedsEnoughMassAndTheMatter()
    {
        var request = new BodyRequest(100, Matter.Gold);
        Assert.IsTrue(request.Matches(Body((Matter.Regolith, 120f), (Matter.Gold, 3f))));
        Assert.IsTrue(request.Matches(Body((Matter.Regolith, 99f), (Matter.Gold, 1f)))); // exactly the minimum, exactly the threshold
        Assert.IsFalse(request.Matches(Body((Matter.Regolith, 98.9f), (Matter.Gold, 1f)))); // 99.9 Mass: too small
        Assert.IsFalse(request.Matches(Body((Matter.Regolith, 200f)))); // no gold
        Assert.IsFalse(request.Matches(Body((Matter.Regolith, 200f), (Matter.Gold, 0.99f)))); // under the threshold
        Assert.IsFalse(request.Matches(null));
    }

    [Test]
    public void RequestSaysWhyABodyFails()
    {
        var request = new BodyRequest(100, Matter.WaterIce);
        StringAssert.Contains("Too small", request.WhyNot(Body((Matter.WaterIce, 50f))));
        StringAssert.Contains("Water Ice", request.WhyNot(Body((Matter.Iron, 500f))));
        Assert.IsNull(request.WhyNot(Body((Matter.Iron, 500f), (Matter.WaterIce, 2f))));
    }

    [Test]
    public void GeneratedRequestsAreAlwaysSatisfiable()
    {
        var bodies = new System.Collections.Generic.List<BodyContents>
        {
            Body((Matter.Regolith, 300f), (Matter.Gold, 4f), (Matter.Iron, 20f)),
            Body((Matter.Basalt, 1000f), (Matter.Platinum, 12f)),
            Body((Matter.Iron, 3f)),
            Body((Matter.Ammonia, 45f), (Matter.Uranium, 1.5f), (Matter.Carbon, 0.2f)),
        };
        for (int seed = 0; seed < 300; seed++)
        {
            BodyRequest r = QuestGenerator.Generate(bodies, new System.Random(seed));
            Assert.IsNotNull(r, "seed " + seed);
            Assert.IsTrue(QuestGenerator.Satisfiable(r, bodies), "seed " + seed + ": " + r);
            Assert.GreaterOrEqual(r.MinMass, 1);
        }
    }

    [Test]
    public void GeneratorHandlesEmptyAndUselessLists()
    {
        var random = new System.Random(1);
        Assert.IsNull(QuestGenerator.Generate(new System.Collections.Generic.List<BodyContents>(), random));
        Assert.IsNull(QuestGenerator.Generate(null, random));
        Assert.IsNull(QuestGenerator.Generate(new System.Collections.Generic.List<BodyContents> { new BodyContents(), null, Body((Matter.Iron, 0.4f)) }, random));
        Assert.IsFalse(QuestGenerator.Satisfiable(new BodyRequest(10, Matter.Iron), new System.Collections.Generic.List<BodyContents>()));
        Assert.IsFalse(QuestGenerator.Satisfiable(null, new System.Collections.Generic.List<BodyContents> { Body((Matter.Iron, 50f)) }));
    }

    [Test]
    public void RequestsAreNeverMadeFromMoonsOrPlanets()
    {
        BodyContents planet = Body((Matter.Iron, 3000000f), (Matter.Basalt, 2000000f));
        BodyContents rock = Body((Matter.Iron, 300f), (Matter.Basalt, 500f));
        Assert.IsNull(QuestGenerator.Generate(new System.Collections.Generic.List<BodyContents> { planet }, new System.Random(3)));
        for (int seed = 0; seed < 40; seed++)
        {
            BodyRequest r = QuestGenerator.Generate(new System.Collections.Generic.List<BodyContents> { planet, rock }, new System.Random(seed));
            Assert.IsNotNull(r);
            Assert.LessOrEqual(r.MinMass, 800, "seed " + seed + ": " + r);
        }
    }

    [Test]
    public void StarterQuestIsAboutTwoHundredMassOfACommonMatter()
    {
        var bodies = new System.Collections.Generic.List<BodyContents>
        {
            Body((Matter.Iron, 40f)),                                          // too small
            Body((Matter.Regolith, 700f), (Matter.Iron, 500f)),                // big
            Body((Matter.Regolith, 120f), (Matter.Nickel, 160f), (Matter.Gold, 5f)), // 285: the smallest that qualifies
        };
        BodyRequest r = QuestGenerator.GenerateStarter(bodies);
        Assert.IsNotNull(r);
        Assert.GreaterOrEqual(r.MinMass, 150);
        Assert.LessOrEqual(r.MinMass, 250);
        Assert.AreEqual(200, r.MinMass);
        Assert.AreEqual(Matter.Nickel, r.Wanted, "the most plentiful matter of the body it was made from");
        Assert.IsTrue(QuestGenerator.Satisfiable(r, bodies));
        Assert.IsTrue(r.Matches(bodies[2]));
    }

    [Test]
    public void StarterQuestNeverAsksForMoreThanItsBodyHolds()
    {
        var bodies = new System.Collections.Generic.List<BodyContents> { Body((Matter.Iron, 163f), (Matter.Gold, 4f)) };
        BodyRequest r = QuestGenerator.GenerateStarter(bodies);
        Assert.IsNotNull(r);
        Assert.AreEqual(160, r.MinMass);
        Assert.AreEqual(Matter.Iron, r.Wanted);
        Assert.IsTrue(QuestGenerator.Satisfiable(r, bodies));
    }

    [Test]
    public void StarterQuestIsNullWithoutAQualifyingBody()
    {
        Assert.IsNull(QuestGenerator.GenerateStarter(null));
        Assert.IsNull(QuestGenerator.GenerateStarter(new System.Collections.Generic.List<BodyContents>()));
        Assert.IsNull(QuestGenerator.GenerateStarter(new System.Collections.Generic.List<BodyContents> { null, Body((Matter.Iron, 149f)) }),
            "callers fall back to Generate");
    }

    [Test]
    public void GeneratorIsSeeded()
    {
        var bodies = new System.Collections.Generic.List<BodyContents> { Body((Matter.Regolith, 400f), (Matter.Gold, 9f), (Matter.Copper, 30f)) };
        BodyRequest a = QuestGenerator.Generate(bodies, new System.Random(42));
        BodyRequest b = QuestGenerator.Generate(bodies, new System.Random(42));
        Assert.IsTrue(a.SameAs(b));
    }

    [Test]
    public void GeneratorAvoidsRepeatingTheLastRequestWhenItCan()
    {
        var bodies = new System.Collections.Generic.List<BodyContents> { Body((Matter.Regolith, 400f), (Matter.Gold, 9f), (Matter.Copper, 30f)) };
        var random = new System.Random(7);
        BodyRequest last = null;
        for (int i = 0; i < 40; i++)
        {
            BodyRequest next = QuestGenerator.Generate(bodies, random, last);
            if (last != null) Assert.IsFalse(next.SameAs(last), "round " + i);
            last = next;
        }
    }

    [Test]
    public void AcceptingAReceiptCreditsThePlayer()
    {
        var p = new PlayerState();
        BodyContents c = Body((Matter.Iron, 100f), (Matter.Gold, 5f));
        p.Accept(BodyDelivery.Cargo("Rock", c));
        Assert.AreEqual(300, p.Credits); // 100 + 200
        p.Accept(BodyDelivery.Quest("Rock", c, new BodyRequest(50, Matter.Gold)));
        Assert.AreEqual(800, p.Credits); // + 500
        p.Accept(null);
        Assert.AreEqual(800, p.Credits);
    }
}
