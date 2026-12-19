using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Exchange stations and derelict ships: the layout, the rules, the stock, the loot and what is saved.</summary>
public class PoiTests
{
    const long Seed = 20261219;

    // ------------------------------------------------------------------ a stand-in hold

    sealed class FakeHold : IMatterStore, IPartStore
    {
        public float Cap;
        public readonly Dictionary<Matter, float> Matters = new Dictionary<Matter, float>();
        public readonly Dictionary<int, int> Parts = new Dictionary<int, int>();
        public int PartRoom = 100;

        public float Capacity => Cap;
        public float Used { get { float u = 0f; foreach (float v in Matters.Values) u += v; return u; } }
        public float Free => Cap - Used;
        public bool IsEmpty => Used <= 0f;
        public float Fraction => Cap <= 0f ? 1f : Used / Cap;
        public float FreeCapacity => Free;
        public bool IsFull => Free < 0.01f;
        public float Amount(Matter m) => Matters.TryGetValue(m, out float v) ? v : 0f;
        public void Top(List<KeyValuePair<Matter, float>> into, int count) { into.Clear(); }
        public float Take(Matter m, float amount) { float got = Math.Min(Amount(m), amount); Matters[m] = Amount(m) - got; return got; }
        public float Take(Matter m, float amount, Vec3 from) => Take(m, amount);
        public float Deposit(Matter m, float amount) { float got = Math.Max(0f, Math.Min(Free, amount)); Matters[m] = Amount(m) + got; return got; }
        public float Deposit(Matter m, float amount, Vec3 from) => Deposit(m, amount);
        public int PartCount(PartType p) => Parts.TryGetValue(p.Slot, out int n) ? n : 0;
        public bool HasRoomFor(PartType p, int count = 1) => PartRoom >= count;
        public bool TakePart(PartType p, int count, Vec3 from) { if (PartCount(p) < count) return false; Parts[p.Slot] -= count; return true; }
        public bool DepositPart(PartType p, int count, Vec3 from, bool force = false)
        {
            if (!force && PartRoom < count) return false;
            PartRoom -= count;
            Parts[p.Slot] = PartCount(p) + count;
            return true;
        }
        public void PartsHeld(List<KeyValuePair<PartType, int>> into) { into.Clear(); }
    }

    // ------------------------------------------------------------------ exchange stations in the layout

    [Test]
    public void ExchangeStationsOnlyFillCellsWithoutAClassicStationAndNeverChangeThem()
    {
        var layout = new StationLayout(Seed);
        var plain = new StationLayout(Seed);
        int exchanges = 0, empty = 0;
        for (long z = -3; z <= 3; z++)
            for (long y = -3; y <= 3; y++)
                for (long x = -3; x <= 3; x++)
                {
                    var cell = new Long3(x, y, z);
                    GeneratedStation classic = layout.InCell(cell);
                    GeneratedStation ex = layout.ExchangeInCell(cell);
                    if (classic != null) { Assert.IsNull(ex, "a cell with a station has no Exchange"); Assert.AreNotEqual(StationRole.Exchange, classic.Role); continue; }
                    empty++;
                    if (ex == null) continue;
                    exchanges++;
                    Assert.AreEqual(StationRole.Exchange, ex.Role);
                    Assert.AreEqual(cell, StationLayout.CellOf(ex.Position));
                    Assert.IsTrue(StationLayout.IsStationId(ex.Id));
                    Assert.IsNull(GalaxyLayout.FieldOfCell(Seed, GalaxyLayout.CellOf(ex.Position.Sector)), "in empty space, so no asteroid is moved");
                    Assert.That(GalacticPosition.Distance(ex.Position, GalacticPosition.Zero), Is.GreaterThanOrEqualTo(StationLayout.HomeKeepOut));
                    Assert.IsTrue(ex.Name.Contains(" "));
                    Assert.AreSame(ex, layout.InCellAny(cell));
                    // The same one comes from a fresh layout, and the classic roll of that cell is unchanged by asking for it.
                    Assert.AreEqual(ex.Position, plain.ExchangeInCell(cell).Position);
                    Assert.IsNull(plain.InCell(cell));
                }
        Assert.That(empty, Is.GreaterThan(100));
        Assert.That(exchanges / (double)empty, Is.InRange(0.08, 0.3), "about a fifth of the empty cells");
    }

    [Test]
    public void ClassicStationsAreTheSameWhetherOrNotExchangesAreAskedFor()
    {
        var asked = new StationLayout(Seed);
        var fresh = new StationLayout(Seed);
        var all = new List<GeneratedStation>();
        var classic = new List<GeneratedStation>();
        GalacticPosition at = GalacticPosition.FromMetres(new Double3(35000, -20000, 60000));
        asked.WithinAll(at, 400000.0, all);
        fresh.Within(at, 400000.0, classic);
        int found = 0;
        foreach (GeneratedStation s in all)
            if (s.Role != StationRole.Exchange)
            {
                found++;
                GeneratedStation same = classic.Find(c => c.Id == s.Id);
                Assert.IsNotNull(same);
                Assert.AreEqual(same.Position, s.Position);
                Assert.AreEqual(same.Role, s.Role);
            }
        Assert.AreEqual(classic.Count, found);
        Assert.That(all.Count, Is.GreaterThan(classic.Count));
        foreach (GeneratedStation c in classic) Assert.AreNotEqual(StationRole.Exchange, c.Role);
        for (int i = 1; i < all.Count; i++)
            Assert.That(GalacticPosition.Distance(at, all[i].Position), Is.GreaterThanOrEqualTo(GalacticPosition.Distance(at, all[i - 1].Position)));
    }

    // ------------------------------------------------------------------ exchange rules

    [Test]
    public void AnExchangeOffersOneToThreeDifferentRareMaterialsFromItsId()
    {
        var counts = new int[4];
        for (long id = 1; id <= 300; id++)
        {
            Matter[] offers = ExchangeRules.OffersFor(StationLayout.FirstId + id);
            Assert.That(offers.Length, Is.InRange(1, 3));
            counts[offers.Length]++;
            var seen = new HashSet<Matter>();
            foreach (Matter m in offers) { Assert.IsTrue(MatterInfo.IsRare(m)); Assert.IsTrue(seen.Add(m), "no repeats"); }
            CollectionAssert.AreEqual(offers, ExchangeRules.OffersFor(StationLayout.FirstId + id), "the same every time");
        }
        Assert.That(counts[1], Is.GreaterThan(30));
        Assert.That(counts[2], Is.GreaterThan(30));
        Assert.That(counts[3], Is.GreaterThan(30));
    }

    [Test]
    public void RaresCostTheirValueTimesTheCutAndNeverLessThanThat()
    {
        foreach (Matter rare in ExchangeRules.Rares)
        {
            Assert.That(Economy.BasePrice(rare), Is.GreaterThan(0f));
            foreach (Matter pay in new[] { Matter.Iron, Matter.Steel, Matter.Gold, Matter.Regolith })
            {
                int mass = ExchangeRules.PayMass(rare, pay, 4);
                Assert.That(mass * Economy.BasePrice(pay), Is.GreaterThanOrEqualTo(4 * Economy.BasePrice(rare) * ExchangeRules.Cut - 0.01f));
                Assert.That((mass - 1) * Economy.BasePrice(pay), Is.LessThan(4 * Economy.BasePrice(rare) * ExchangeRules.Cut), "rounded up by under one Mass");
            }
        }
        Assert.IsFalse(ExchangeRules.CanPayWith(Matter.Moovium));
        Assert.IsTrue(ExchangeRules.CanPayWith(Matter.Iron));
        Assert.AreEqual(0, ExchangeRules.PayMass(Matter.Moovium, Matter.Helium3, 1));
    }

    [Test]
    public void BuyingTakesThePaymentAndTheStockAndGivesTheRare()
    {
        DateTime t = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var stock = new ExchangeStock(new[] { Matter.Gravitite, Matter.Moovium }, t);
        var hold = new FakeHold { Cap = 1000f };
        hold.Matters[Matter.Iron] = 900f;
        int cost = ExchangeRules.PayMass(Matter.Gravitite, Matter.Iron, 3);

        Assert.IsNull(ExchangeRules.Buy(stock, 0, Matter.Iron, 3, hold, Vec3.Zero, t));
        Assert.AreEqual(900f - cost, hold.Amount(Matter.Iron), 0.01f);
        Assert.AreEqual(3f, hold.Amount(Matter.Gravitite), 0.01f);
        Assert.AreEqual(ExchangeRules.MaxStock - 3f, stock.Amount(0, t), 0.01f);
        Assert.AreEqual(ExchangeRules.MaxStock, stock.Amount(1, t), 0.01f, "the other offer is untouched");
    }

    [Test]
    public void BuyingRefusesWithoutChangingAnythingWhenItCant()
    {
        DateTime t = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var stock = new ExchangeStock(new[] { Matter.Moovium }, t);
        var poor = new FakeHold { Cap = 1000f };
        poor.Matters[Matter.Iron] = 2f;
        Assert.IsNotNull(ExchangeRules.Buy(stock, 0, Matter.Iron, 1, poor, Vec3.Zero, t), "not enough to pay with");
        Assert.AreEqual(2f, poor.Amount(Matter.Iron));

        var rich = new FakeHold { Cap = 1000f };
        rich.Matters[Matter.Gold] = 900f;
        Assert.IsNotNull(ExchangeRules.Buy(stock, 0, Matter.Gold, (int)ExchangeRules.MaxStock + 1, rich, Vec3.Zero, t), "more than the stock");
        Assert.IsNotNull(ExchangeRules.Buy(stock, 0, Matter.Moovium, 1, rich, Vec3.Zero, t), "a rare is not payment");
        Assert.IsNotNull(ExchangeRules.Buy(stock, 3, Matter.Gold, 1, rich, Vec3.Zero, t), "no such offer");
        Assert.AreEqual(900f, rich.Amount(Matter.Gold));
        Assert.AreEqual(ExchangeRules.MaxStock, stock.Amount(0, t));

        var full = new FakeHold { Cap = 100f }; // the payment leaves, but the rare is bulkier than what it freed
        full.Matters[Matter.Gold] = 100f;
        float before = full.Amount(Matter.Gold);
        string why = ExchangeRules.Buy(stock, 0, Matter.Gold, 30, full, Vec3.Zero, t);
        if (why != null) Assert.AreEqual(before, full.Amount(Matter.Gold), 0.01f, "a refused purchase puts the payment back");
    }

    [Test]
    public void StockComesBackOverTimeUpToTheMost()
    {
        DateTime t = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        var stock = new ExchangeStock(new[] { Matter.Helium3 }, t);
        stock.Remove(0, ExchangeRules.MaxStock, t);
        Assert.AreEqual(0f, stock.Amount(0, t));
        Assert.That(stock.SecondsToNext(0, t), Is.EqualTo(ExchangeRules.RecoverSeconds).Within(0.01f));
        Assert.AreEqual(2f, stock.Amount(0, t.AddSeconds(2 * ExchangeRules.RecoverSeconds)), 0.01f);
        Assert.AreEqual(ExchangeRules.MaxStock, stock.Amount(0, t.AddDays(3)), 0.01f);
        Assert.AreEqual(ExchangeRules.MaxStock, stock.Amount(0, t.AddDays(1)), 0.01f, "asking with an earlier time changes nothing but doesn't break it");
    }

    [Test]
    public void ExchangeStockSurvivesASaveAndRecoversWhileTheGameIsClosed()
    {
        DateTime t = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
        try
        {
            StationBook.Now = () => t;
            var book = new StationBook();
            ExchangeStock stock = book.ExchangeOf("g42", 42);
            stock.Remove(0, 30f, t);
            StationBookData data = book.ToData();

            StationBook.Now = () => t.AddSeconds(10 * ExchangeRules.RecoverSeconds);
            var loaded = new StationBook();
            loaded.Apply(data);
            ExchangeStock back = loaded.ExchangeOf("g42", 42);
            CollectionAssert.AreEqual(stock.Offers, back.Offers);
            Assert.AreEqual(ExchangeRules.MaxStock - 30f + 10f, back.Amount(0, StationBook.Now()), 0.05f);
            Assert.AreEqual(0, new StationBook().ToData().exchange.Length);
        }
        finally { StationBook.Now = () => DateTime.UtcNow; }
    }

    // ------------------------------------------------------------------ derelicts

    [Test]
    public void DerelictKindsFollowTheWeights()
    {
        var counts = new int[3];
        var rng = new Rng(7);
        for (int i = 0; i < 19000; i++) counts[(int)DerelictRules.KindFor(rng.NextDouble())]++;
        Assert.That(counts[0] / 19000.0, Is.InRange(0.60, 0.66)); // 12 of 19
        Assert.That(counts[1] / 19000.0, Is.InRange(0.29, 0.34)); // 6 of 19
        Assert.That(counts[2] / 19000.0, Is.InRange(0.03, 0.075)); // 1 of 19
    }

    static List<GeneratedDerelict> AllDerelicts(DerelictLayout layout, int radius)
    {
        var all = new List<GeneratedDerelict>();
        for (long z = -radius; z <= radius; z++)
            for (long y = -radius; y <= radius; y++)
                for (long x = -radius; x <= radius; x++) all.AddRange(layout.OfFieldCell(new Long3(x, y, z)));
        return all;
    }

    [Test]
    public void DerelictsAreSeededAndLiveInOrNearTheirField()
    {
        var a = AllDerelicts(new DerelictLayout(Seed), 3);
        var b = AllDerelicts(new DerelictLayout(Seed), 3);
        Assert.That(a.Count, Is.GreaterThan(5));
        Assert.AreEqual(a.Count, b.Count);
        var keys = new HashSet<string>();
        var kinds = new HashSet<DerelictKind>();
        for (int i = 0; i < a.Count; i++)
        {
            Assert.AreEqual(a[i].Key, b[i].Key);
            Assert.AreEqual(a[i].Position, b[i].Position);
            Assert.AreEqual(a[i].Kind, b[i].Kind);
            Assert.IsTrue(keys.Add(a[i].Key), "unique keys");
            kinds.Add(a[i].Kind);
            GalaxyField field = GalaxyLayout.FieldOfCell(Seed, a[i].FieldCell);
            Assert.IsNotNull(field, "only fields hold derelicts");
            double reach = 0.0;
            foreach (FieldLobe l in field.Lobes) reach = Math.Max(reach, (l.Offset.Length + l.Radius) * DerelictLayout.LobeReachFactor);
            Assert.That(GalacticPosition.Distance(a[i].Position, field.Centre), Is.LessThanOrEqualTo(reach + 1.0));
            Assert.IsTrue(a[i].Name.StartsWith(DerelictRules.KindName(a[i].Kind)));
        }
        Assert.IsTrue(kinds.Contains(DerelictKind.Freighter));
        var per = new int[3];
        for (long x = -3; x <= 3; x++)
            for (long y = -3; y <= 3; y++)
                for (long z = -3; z <= 3; z++)
                {
                    int n = new DerelictLayout(Seed).OfFieldCell(new Long3(x, y, z)).Length;
                    Assert.That(n, Is.InRange(0, 2));
                    if (GalaxyLayout.FieldOfCell(Seed, new Long3(x, y, z)) == null) Assert.AreEqual(0, n, "a void holds none");
                }
        Assert.IsNotNull(per);
    }

    [Test]
    public void DerelictsSitClearOfAsteroidsAndTheHomeStart()
    {
        var layout = new DerelictLayout(Seed);
        var generator = new AsteroidGenerator(Seed);
        foreach (GeneratedDerelict d in AllDerelicts(layout, 2))
        {
            for (long dx = -1; dx <= 1; dx++)
                for (long dy = -1; dy <= 1; dy++)
                    for (long dz = -1; dz <= 1; dz++)
                        foreach (GeneratedAsteroid a in generator.Generate(new Long3(d.Position.Sector.X + dx, d.Position.Sector.Y + dy, d.Position.Sector.Z + dz)))
                            Assert.That(GalacticPosition.Distance(d.Position, a.Position) - a.BoundingRadius, Is.GreaterThanOrEqualTo(DerelictLayout.AsteroidClearance - 0.01));
            if (d.FieldCell == Long3.Zero) Assert.That(GalacticPosition.Distance(d.Position, GalacticPosition.Zero), Is.GreaterThanOrEqualTo(DerelictLayout.HomeKeepOut));
        }
    }

    [Test]
    public void WithinFindsTheSameAsASearchOfEveryCellAndFindReturnsByKey()
    {
        var layout = new DerelictLayout(Seed);
        var all = AllDerelicts(new DerelictLayout(Seed), 4);
        Assert.That(all.Count, Is.GreaterThan(0));
        GalacticPosition centre = all[0].Position;
        var found = new List<GeneratedDerelict>();
        layout.Within(centre, 9000.0, found);
        var expected = all.FindAll(d => GalacticPosition.Distance(centre, d.Position) <= 9000.0);
        Assert.AreEqual(expected.Count, found.Count);
        Assert.AreEqual(all[0].Key, found[0].Key, "nearest first: the one at the centre");
        foreach (GeneratedDerelict d in all)
        {
            GeneratedDerelict again = layout.Find(d.Key);
            Assert.IsNotNull(again);
            Assert.AreEqual(d.Position, again.Position);
        }
        Assert.IsNull(layout.Find("nonsense"));
        Assert.IsNull(layout.Find("d1_2_3_9"));
    }

    [Test]
    public void LootMatchesTheKindAndIsTheSameForTheSameSeed()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            List<DerelictItem> freight = DerelictRules.LootFor(DerelictKind.Freighter, seed);
            Assert.That(freight.Count, Is.GreaterThanOrEqualTo(5));
            Assert.IsTrue(freight.Exists(i => i.IsPart));
            Assert.IsTrue(freight.Exists(i => !i.IsPart));
            foreach (DerelictItem i in freight) if (i.IsPart) Assert.IsTrue(i.Part.HasValue);

            List<DerelictItem> barge = DerelictRules.LootFor(DerelictKind.MiningBarge, seed);
            Assert.IsTrue(barge.Exists(i => !i.IsPart && i.Matter == Matter.KineticAmmo));
            foreach (DerelictItem i in barge)
                if (i.IsPart) Assert.IsTrue(Array.IndexOf(DerelictRules.MiningTools, i.Part.Value.Kind) >= 0, "only mining tool parts");

            List<DerelictItem> survey = DerelictRules.LootFor(DerelictKind.SurveyShip, seed);
            Assert.AreEqual(1, survey.Count);
            if (SpecializedProducers.All.Length > 0) Assert.IsTrue(survey[0].IsPart && Array.IndexOf(SpecializedProducers.All, survey[0].Part.Value.Kind) >= 0);
            else Assert.IsTrue(!survey[0].IsPart && MatterInfo.IsRare(survey[0].Matter), "rare material while there are no producers");

            Assert.AreEqual(Describe(freight), Describe(DerelictRules.LootFor(DerelictKind.Freighter, seed)));
        }
    }

    static string Describe(List<DerelictItem> items)
    {
        var parts = new List<string>();
        foreach (DerelictItem i in items) parts.Add(i.Describe());
        return string.Join("|", parts);
    }

    [Test]
    public void LootingTakesWhatFitsAndLeavesTheRest()
    {
        var items = new List<DerelictItem>
        {
            DerelictItem.Parts(new PartType(PartKind.Hull, 1), 6),
            DerelictItem.Of(Matter.Steel, 100f),
            DerelictItem.Of(Matter.Glass, 50f),
        };
        var hold = new FakeHold { Cap = 120f, PartRoom = 4 };
        LootResult result = DerelictLoot.Take(items, hold, hold, Vec3.Zero);
        Assert.IsTrue(result.Any);
        Assert.AreEqual(4, hold.PartCount(new PartType(PartKind.Hull, 1)));
        Assert.AreEqual(100f, hold.Amount(Matter.Steel), 0.01f);
        Assert.AreEqual(20f, hold.Amount(Matter.Glass), 0.01f);
        Assert.AreEqual(2, items.Count, "two hulls and 30 Glass are left");
        Assert.AreEqual(2, items.Find(i => i.IsPart).Count);
        Assert.AreEqual(30f, items.Find(i => !i.IsPart).Amount, 0.01f);
        Assert.AreEqual(2, result.LeftItems);
        StringAssert.Contains("Took", result.Line());
        StringAssert.Contains("No room", result.Line());

        var none = DerelictLoot.Take(items, new FakeHold { Cap = 0f, PartRoom = 0 }, new FakeHold { PartRoom = 0 }, Vec3.Zero);
        Assert.IsFalse(none.Any);
        Assert.AreEqual(2, items.Count);

        var big = new FakeHold { Cap = 1000f, PartRoom = 100 };
        DerelictLoot.Take(items, big, big, Vec3.Zero);
        Assert.AreEqual(0, items.Count, "everything went");
    }

    [Test]
    public void ALootedDerelictStaysLootedAndPartialLootIsRememberedAcrossASave()
    {
        var book = new StationBook();
        List<DerelictItem> fresh = book.DerelictContents("d0_0_0_0", DerelictKind.MiningBarge, 99);
        Assert.IsFalse(book.DerelictLooted("d0_0_0_0"));
        Assert.That(fresh.Count, Is.GreaterThan(0));

        var half = new List<DerelictItem> { DerelictItem.Parts(new PartType(PartKind.Drill, 1), 1), DerelictItem.Of(Matter.KineticAmmo, 33f) };
        book.SetDerelictContents("d0_0_0_0", half);
        book.SetDerelictContents("d1_0_0_1", new List<DerelictItem>());
        book.MarkDerelictSeen("d5_5_5_0");
        Assert.IsFalse(book.DerelictLooted("d0_0_0_0"));
        Assert.IsTrue(book.DerelictLooted("d1_0_0_1"));

        var back = new StationBook();
        back.Apply(book.ToData());
        Assert.IsTrue(back.DerelictLooted("d1_0_0_1"));
        Assert.IsFalse(back.DerelictLooted("d0_0_0_0"));
        Assert.IsTrue(back.DerelictSeen("d5_5_5_0"));
        Assert.IsFalse(back.DerelictSeen("d0_0_0_0"));
        List<DerelictItem> left = back.DerelictContents("d0_0_0_0", DerelictKind.MiningBarge, 99);
        Assert.AreEqual(Describe(half), Describe(left));
        Assert.AreEqual(0, back.DerelictContents("d1_0_0_1", DerelictKind.Freighter, 5).Count, "still empty");

        back.Clear();
        Assert.IsFalse(back.DerelictLooted("d1_0_0_1"));
        Assert.IsFalse(back.DerelictSeen("d5_5_5_0"));
    }

    [Test]
    public void ABookFromBeforeThesePartsLoadsClean()
    {
        var book = new StationBook();
        book.Apply(new StationBookData()); // every field null, as an older save reads
        Assert.IsFalse(book.DerelictLooted("d0_0_0_0"));
        Assert.IsFalse(new List<string>(book.SeenDerelicts).Count > 0);
        Assert.IsNotNull(book.ExchangeOf("g1", 1));
    }
}
