using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Fusion and Fission converters: their recipes, that nothing else in the game uses those, their power, limits, saving and stations.</summary>
public class ConverterTests
{
    static readonly PartKind[] Kinds = { PartKind.FusionConverter, PartKind.FissionConverter };
    const float Dt = 0.02f;

    static Conversion Fusion(Matter makes) => Conversions.Find(PartKind.FusionConverter, "fusion:" + makes);
    static IEnumerable<Conversion> All { get { foreach (Conversion c in Conversions.Fusion) yield return c; foreach (Conversion c in Conversions.Fission) yield return c; } }

    // ------------------------------------------------------------------ the parts

    [Test]
    public void TheConvertersAreNormalPartsAppendedAtTheEnd()
    {
        Assert.AreEqual((int)PartKind.MooviumThruster + 1, (int)PartKind.FusionConverter, "appended: saves store kinds by number");
        Assert.AreEqual((int)PartKind.FusionConverter + 1, (int)PartKind.FissionConverter);
        foreach (PartKind k in Kinds)
        {
            PartDef d = PartDef.Of(k);
            Assert.AreEqual(k, d.Kind);
            Assert.AreEqual(new Int3(3, 3, 3), d.Size);
            Assert.AreEqual(1000000f, d.PowerUse, "a gigawatt");
            Assert.AreEqual(HeatGroup.HotParts, PartHeat.Group(k));
            Assert.AreEqual(2000f, PartHeat.WorkKW(k), "what one Cryonite coolant pump carries off");
            Assert.IsTrue(PartSwitches.IsSwitchable(k));
            Assert.AreEqual("Industry", PalettePages.Get(PalettePages.PageOf(k)).Name);
            Assert.IsTrue(PartRecipes.CanMake(k), "a Factory makes it with its blueprint");
            Assert.IsFalse(d.Findable || d.EngineUnlock || d.Unique);
            Assert.IsFalse(Recipes.TryMachine(k, out _), "it is no crafting machine: orders never reach it");
        }
        CollectionAssert.AreEqual(new[] { Matter.SuperconductorCoil, Matter.CircuitBoard, Matter.Tungsten }, Needs(PartKind.FusionConverter));
        CollectionAssert.AreEqual(new[] { Matter.SuperconductorCoil, Matter.Boron, Matter.Lead }, Needs(PartKind.FissionConverter));
        Assert.AreEqual(5f, ConverterRules.RateAt(PartKind.FusionConverter, 1), 1e-4f);
        Assert.AreEqual(1000000f, ConverterRules.PowerAt(PartKind.FusionConverter, 1), 1f);
        float blocks = PartDef.Of(PartKind.FusionConverter).ScaleAt(3);
        Assert.AreEqual(1000000f * blocks, ConverterRules.PowerAt(PartKind.FusionConverter, 3), 1000f, "power follows the blocks");
        Assert.Greater(ConverterRules.RateAt(PartKind.FusionConverter, 3), 5f * blocks, "and speed gets the size bonus too");
    }

    static List<Matter> Needs(PartKind k) { var l = new List<Matter>(); foreach (RecipePart p in PartRecipes.For(k)) l.Add(p.Matter); return l; }

    [Test]
    public void AShipsPeakUseLeavesConvertersOut()
    {
        var d = new ShipDesign();
        ShipPart c = d.Place(PartKind.FusionConverter, Rot24.Identity, new Int3(0, 0, 0), out string why);
        Assert.IsNotNull(c, why);
        c.Built = true;
        Assert.AreEqual(0f, ShipStats.Compute(d).PeakPowerUse, 1e-3f);
    }

    // ------------------------------------------------------------------ the recipes

    [Test]
    public void EveryRecipeKeepsItsMassAndBalancesItsAtoms()
    {
        Assert.AreEqual(29, Conversions.Fusion.Count);
        Assert.AreEqual(14, Conversions.Fission.Count);
        foreach (Conversion c in All)
        {
            foreach (IReadOnlyList<RecipePart> side in new[] { c.Inputs, c.Outputs })
            {
                float total = 0f;
                foreach (RecipePart p in side)
                {
                    Assert.AreEqual(MatterGroup.Element, MatterInfo.Group(p.Matter), c + ": " + p.Matter);
                    Assert.Greater(p.Share, 0f, c + ": " + p.Matter);
                    total += p.Share;
                }
                Assert.AreEqual(1f, total, 1e-4f, c.ToString());
            }
            foreach (RecipePart i in c.Inputs) foreach (RecipePart o in c.Outputs) Assert.AreNotEqual(i.Matter, o.Matter, c.ToString());
            foreach (RecipePart o in c.Outputs) Assert.LessOrEqual(o.Share, c.Outputs[0].Share, c + ": the main result comes first");
        }
    }

    [Test]
    public void SavedIdsAndNamesAreTheirOwn()
    {
        var ids = new HashSet<string>();
        foreach (Conversion c in All) { Assert.IsTrue(ids.Add(c.Id), c.Id); Assert.AreSame(c, Conversions.Find(c.Converter, c.Id)); }
        foreach (PartKind k in Kinds)
        {
            var names = new HashSet<string>();
            foreach (Conversion c in Conversions.For(k)) Assert.IsTrue(names.Add(c.Name), "two recipes called " + c.Name);
        }
        Assert.IsNull(Conversions.Find(PartKind.FissionConverter, "fusion:Iron"), "a converter only knows its own");
        Assert.IsNull(Conversions.Find(PartKind.FusionConverter, null));
        Assert.AreEqual(0, Conversions.For(PartKind.Fabricator).Count);
        Assert.AreEqual(0, Conversions.For(PartKind.FusionGenerator).Count, "the generators are other parts");
    }

    [Test]
    public void EveryElementCanBeReachedFromHydrogenAndHelium()
    {
        var have = new HashSet<Matter> { Matter.Hydrogen, Matter.Helium };
        for (bool more = true; more;)
        {
            more = false;
            foreach (Conversion c in All)
            {
                bool can = true;
                foreach (RecipePart p in c.Inputs) can &= have.Contains(p.Matter);
                if (can) foreach (RecipePart p in c.Outputs) more |= have.Add(p.Matter);
            }
        }
        for (int i = 0; i < MatterInfo.Count; i++)
            if (MatterInfo.Group((Matter)i) == MatterGroup.Element) Assert.IsTrue(have.Contains((Matter)i), (Matter)i + " can't be made");
    }

    [Test]
    public void HeavyResultsAreSlower()
    {
        Assert.AreEqual(1f, Fusion(Matter.Carbon).Speed);
        Assert.AreEqual(1f, Fusion(Matter.Iron).Speed);
        Assert.AreEqual(0.5f, Fusion(Matter.Nickel).Speed);
        Assert.AreEqual(0.5f, Fusion(Matter.Lead).Speed);
        foreach (Matter m in new[] { Matter.Platinum, Matter.Gold, Matter.Uranium }) Assert.AreEqual(0.25f, Fusion(m).Speed, m.ToString());
    }

    // ------------------------------------------------------------------ nothing else uses them

    [Test]
    public void NoOtherMachineOrderPriceOrPlanKnowsTheRecipes()
    {
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            var m = (Matter)i;
            if (MatterInfo.Group(m) == MatterGroup.Element) Assert.IsNull(Recipes.For(m), m + " is an element: no order, stock rule, producer or engine work can make it");
        }
        foreach (Recipe r in Recipes.Making) Assert.AreNotEqual(MatterGroup.Element, MatterInfo.Group(r.Subject), r.ToString());
        foreach (Recipe r in Recipes.Breaking) Assert.AreEqual(MatterGroup.Natural, MatterInfo.Group(r.Subject), r.ToString());
        foreach (CraftMachine machine in (CraftMachine[])Enum.GetValues(typeof(CraftMachine)))
            foreach (Recipe r in Recipes.ForMachine(machine)) Assert.AreNotEqual(MatterGroup.Element, MatterInfo.Group(r.Subject), machine + ": " + r);
        // The Archives say what a converter does, but link nothing to it.
        foreach (Archive.Link l in Archive.MadeFrom(Matter.Gold)) StringAssert.DoesNotContain("onverter", l.How);
        foreach (Archive.Link l in Archive.UsedIn(Matter.Helium)) StringAssert.DoesNotContain("onverter", l.How);
        StringAssert.Contains("Fusion converter makes it from Platinum and Hydrogen", string.Join(" ", Archive.Sources(Matter.Gold)));
        StringAssert.Contains("Fission converter splits it into Potassium and Hydrogen", string.Join(" ", Archive.Uses(Matter.Calcium)));
    }

    // ------------------------------------------------------------------ working

    static ShipStorage Hold(float room, params (Matter m, float amount)[] stock)
    {
        var hold = new ShipStorage(room);
        foreach ((Matter m, float amount) in stock) hold.Add(m, amount);
        return hold;
    }

    /// <summary>Runs a tier 1 converter for some seconds with all the power it wants, up to give kW. Returns the energy it used, in kJ.</summary>
    static float Run(ConverterRun run, Conversion c, ConverterSetup s, IMatterStore hold, float seconds, float give = float.MaxValue)
    {
        float used = 0f;
        for (int i = 0; i < Math.Round(seconds / Dt); i++)
        {
            float kW = Math.Min(give, ConverterRules.Want(run, c, s, hold, ConverterRules.FullRate, ConverterRules.FullPowerKW, Dt));
            used += ConverterRules.Work(run, s, kW, hold, Vec3.Zero, ConverterRules.FullRate, ConverterRules.FullPowerKW, Dt) * ConverterRules.FullPowerKW * Dt;
        }
        return used;
    }

    [Test]
    public void AtFullPowerItConverts5MassASecondAndKeepsTheMass()
    {
        ShipStorage hold = Hold(1000f, (Matter.Carbon, 400f), (Matter.Helium, 200f));
        var run = new ConverterRun();
        float used = Run(run, Fusion(Matter.Oxygen), new ConverterSetup { Power = 1f, StopAt = 1000f, Keep = 0f }, hold, 20f);
        Assert.AreEqual(100f, hold.Amount(Matter.Oxygen) + run.Owed, 0.5f);
        Assert.AreEqual(600f, hold.Used, 0.05f, "Mass in is Mass out");
        Assert.AreEqual(ConverterStatus.Working, run.Status);
        Assert.AreEqual(5f, run.Rate, 1e-3f);
        Assert.AreEqual(20f * 1000000f, used, 200000f, "a gigawatt all the way");
    }

    [Test]
    public void TenMegawattsIsOnePercentOfTheSpeed()
    {
        ShipStorage hold = Hold(1000f, (Matter.Carbon, 400f), (Matter.Helium, 200f));
        var run = new ConverterRun();
        Run(run, Fusion(Matter.Oxygen), new ConverterSetup { Power = 0.01f, StopAt = 1000f, Keep = 0f }, hold, 60f);
        Assert.AreEqual(0.05f, run.Rate, 1e-5f);
        Assert.AreEqual(10000f, run.PowerKW, 1f);
        Assert.AreEqual(3f, hold.Amount(Matter.Oxygen) + run.Owed, 0.05f, "3 Mass a minute");
    }

    [Test]
    public void ATrickleStillAddsUpInAFullHold()
    {
        ShipStorage hold = Hold(20000f, (Matter.Silicon, 9000f), (Matter.Iron, 5000f));
        var run = new ConverterRun();
        var set = new ConverterSetup { Power = 1f, StopAt = 20000f, Keep = 0f };
        Run(run, Fusion(Matter.Iron), set, hold, 1000f, give: 100f); // 100 kW: 0.0005 Mass a second
        Assert.AreEqual(5000.5f, hold.Amount(Matter.Iron) + run.Owed, 0.02f);
        Assert.AreEqual(ConverterStatus.ShortOfPower, run.Status);
    }

    [Test]
    public void AHeavyResultTakesMoreEnergyAMass()
    {
        var set = new ConverterSetup { Power = 1f, StopAt = 10000f, Keep = 0f };
        ShipStorage gold = Hold(1000f, (Matter.Platinum, 400f), (Matter.Hydrogen, 50f));
        var run = new ConverterRun();
        Run(run, Fusion(Matter.Gold), set, gold, 20f);
        Assert.AreEqual(25f, gold.Amount(Matter.Gold) + run.Owed, 0.2f, "a quarter of the speed at the same power");
        Assert.AreEqual(1000000f, run.PowerKW, 1f);
    }

    [Test]
    public void ItStopsAtTheStockAndLeavesTheInputsItMustKeep()
    {
        ShipStorage hold = Hold(1000f, (Matter.Carbon, 400f), (Matter.Helium, 150f));
        var run = new ConverterRun();
        var set = new ConverterSetup { Power = 1f, StopAt = 50f, Keep = 10f };
        Conversion oxygen = Fusion(Matter.Oxygen);
        Run(run, oxygen, set, hold, 30f);
        Assert.AreEqual(50f, hold.Amount(Matter.Oxygen), 0.2f);
        Assert.LessOrEqual(hold.Amount(Matter.Oxygen), 50.01f);
        Assert.AreEqual(ConverterStatus.StockReached, run.Status);
        Assert.AreEqual(0f, run.PowerKW, "and takes no power");

        set.StopAt = 100000f; set.Keep = 100f;
        Run(run, oxygen, set, hold, 200f);
        Assert.AreEqual(ConverterStatus.NoInputs, run.Status);
        Assert.AreEqual(Matter.Helium, run.Short);
        Assert.GreaterOrEqual(hold.Amount(Matter.Helium), 99.9f);
        Assert.AreEqual(100f, hold.Amount(Matter.Helium), 0.2f);
        Assert.AreEqual(550f, hold.Used, 0.1f);
    }

    [Test]
    public void ItDoesNothingUntilARecipeIsPicked()
    {
        ShipStorage hold = Hold(100f, (Matter.Silicon, 50f));
        var run = new ConverterRun();
        Assert.AreEqual(0f, ConverterRules.Want(run, null, null, hold, 5f, 1000000f, Dt));
        Assert.AreEqual(ConverterStatus.NoRecipe, run.Status);
        Assert.IsNull(new ConverterSetup().Recipe);
        Assert.IsTrue(new ConverterSetup().OnSpare, "and only takes spare power until it is told otherwise");
        hold.Capacity = 20f;
        ConverterRules.Want(run, Fusion(Matter.Iron), new ConverterSetup(), hold, 5f, 1000000f, Dt);
        Assert.AreEqual(ConverterStatus.HoldFull, run.Status);
    }

    [Test]
    public void ASplitGivesEveryResultItsShare()
    {
        Conversion c = Conversions.Find(PartKind.FissionConverter, "fission:Uranium>Neodymium");
        ShipStorage hold = Hold(100f, (Matter.Uranium, 100f));
        Assert.AreEqual(10f, ConverterRules.Make(c, 10f, hold, Vec3.Zero), 1e-3f);
        Assert.AreEqual(90f, hold.Amount(Matter.Uranium), 1e-3f);
        foreach (RecipePart p in c.Outputs) Assert.AreEqual(10f * p.Share, hold.Amount(p.Matter), 1e-3f, p.Matter.ToString());
        Assert.AreEqual(100f, hold.Used, 1e-3f);
    }

    // ------------------------------------------------------------------ power

    static PowerNetwork Net(float generation, float stored, out PartState battery)
    {
        battery = new PartState { ChargeKJ = stored };
        var net = new PowerNetwork { Generation = generation };
        if (stored >= 0f) net.AddBattery(battery, 10000f);
        return net;
    }

    [Test]
    public void SparePowerIsOnlyWhatNothingElseWants()
    {
        PowerNetwork net = Net(4000f, 10000f, out PartState battery);
        float got = 0f;
        for (int i = 0; i < 200; i++)
        {
            got = net.DrawUpTo(PowerUser.Machines, 5, 1000000f, true); // asks first: it must leave the laser's megawatt anyway
            if (i > 0) Assert.IsTrue(net.Draw(PowerUser.LaserCutter, 9, 1000f), "the laser cutter runs, step " + i);
            net.Step(Dt);
        }
        Assert.AreEqual(3000f, got, 150f);
        Assert.Greater(battery.ChargeKJ, 9500f, "the batteries stay full");

        net = Net(4000f, 2000f, out battery);
        Assert.AreEqual(0f, net.DrawUpTo(PowerUser.Machines, 5, 1000000f, true), "the batteries charge first");
        Assert.AreEqual(0f, Net(0f, 10000f, out _).DrawUpTo(PowerUser.Machines, 5, 1000f, true), "and it never drains them");
        Assert.AreEqual(4000f, Net(4000f, -1f, out _).DrawUpTo(PowerUser.Machines, 5, 1000000f, true), 1e-2f, "no batteries: all that is left over");
    }

    [Test]
    public void ASetDrawNeverEmptiesTheBatteriesOrStopsTheShip()
    {
        PowerNetwork net = Net(1000f, 10000f, out PartState battery);
        for (int i = 0; i < 3000; i++) // a minute, set to a gigawatt on a one-megawatt ship
        {
            Assert.IsTrue(net.Draw(PowerUser.Gyroscopes, 1, 300f), "the gyroscopes, step " + i);
            net.DrawUpTo(PowerUser.Machines, 5, 1000000f, false);
            Assert.IsTrue(net.Draw(PowerUser.LaserCutter, 9, 100f) || i == 0, "a later user, step " + i);
            net.Step(Dt);
        }
        Assert.Greater(battery.ChargeKJ, 10000f * PowerNetwork.FlexibleReserve - 50f);
        Assert.AreEqual(600f, net.AskedBy(PowerUser.Machines, 5), 30f, "it settles on what is left of the generators");
    }

    [Test]
    public void ASetConverterComesBeforeASpareOne()
    {
        PowerNetwork net = Net(4000f, -1f, out _);
        float spare = 0f, set = 0f;
        for (int i = 0; i < 10; i++)
        {
            spare = net.DrawUpTo(PowerUser.Machines, 1, 1000000f, true);
            set = net.DrawUpTo(PowerUser.Machines, 2, 1000f, false);
            net.Step(Dt);
        }
        Assert.AreEqual(1000f, set, 1f);
        Assert.AreEqual(3000f, spare, 1f);
        Assert.AreEqual(4000f, net.Consumption, 1f, "never more than is made");
        Assert.AreEqual(set, net.AskedBy(PowerUser.Machines, 2), 1e-3f);
    }

    [Test]
    public void ConvertersShareWhatIsTooLittleForAll()
    {
        foreach (bool spare in new[] { false, true })
        {
            PowerNetwork net = Net(4000f, -1f, out _);
            float a = 0f, b = 0f;
            for (int i = 0; i < 10; i++)
            {
                a = net.DrawUpTo(PowerUser.Machines, 1, 1000000f, spare);
                b = net.DrawUpTo(PowerUser.Machines, 2, 3000000f, spare);
                net.Step(Dt);
                Assert.LessOrEqual(net.Consumption, 4000.5f, "never more than is made, step " + i);
            }
            Assert.AreEqual(1000f, a, 1f);
            Assert.AreEqual(3000f, b, 1f, "by what each asks for");
        }
    }

    // ------------------------------------------------------------------ saving, stations

    [Test]
    public void ItsSettingsAreSavedWithThePart()
    {
        var states = new PartStates();
        var key = new PartKey(new Int3(1, 2, 3), PartKind.FissionConverter);
        states.Get(key).Converter = new ConverterSetup { Recipe = "fission:Uranium>Neodymium", Power = 0.02f, StopAt = 2500f, Keep = 50f };
        states.Get(new PartKey(new Int3(9, 2, 3), PartKind.FusionConverter));
        PartStateData[] data = states.ToData();
        var back = new PartStates();
        back.FromData(data);
        ConverterSetup s = back.Get(key).Converter;
        Assert.AreEqual("fission:Uranium>Neodymium", s.Recipe);
        Assert.AreEqual(0.02f, s.Power, 1e-6f);
        Assert.AreEqual(2500f, s.StopAt);
        Assert.AreEqual(50f, s.Keep);
        Assert.IsNull(back.Get(new PartKey(new Int3(9, 2, 3), PartKind.FusionConverter)).Converter, "never set stays never set");

        foreach (PartStateData d in data) if (d.hasConverter) { d.conversion = "fission:Cheese"; d.convertPower = float.NaN; d.convertKeep = -5f; }
        back.FromData(data);
        Assert.IsNull(back.Get(key).Converter.Recipe, "an unknown recipe is none");
        Assert.AreEqual(0f, back.Get(key).Converter.Power);
        Assert.AreEqual(0f, back.Get(key).Converter.Keep);
    }

    [Test]
    public void AboutOneTradeStationInFourSellsEachAfterEveryOtherLine()
    {
        foreach (PartKind kind in Kinds)
        {
            int stocking = 0;
            for (long id = 1; id <= 400; id++)
            {
                bool has = false, seen = false;
                foreach (StockOffer o in TradeRules.Generate(id, "s" + id))
                {
                    bool converter = o.Kind == StockKind.Part && Conversions.IsConverter(o.Part);
                    if (converter && o.Part == kind) has = true;
                    if (o.Kind == StockKind.Part && o.Part == PartKind.TractorProjector || TradeRules.IsSunLine(o)) continue; // added after them, in their own streams
                    if (converter) seen = true; else Assert.IsFalse(seen, "an older line after a converter's");
                }
                if (has) stocking++;
            }
            Assert.That(stocking / 400.0, Is.InRange(0.18, 0.32), kind.ToString());
        }
        foreach (StockOffer o in TradeRules.Generate(0, "home")) Assert.IsFalse(o.Kind == StockKind.Part && Conversions.IsConverter(o.Part), "never at the home station");
    }

    [Test]
    public void PowerAndSpeedReadWell()
    {
        Assert.AreEqual("100 kW", ConverterRules.PowerText(100f));
        Assert.AreEqual("10 MW", ConverterRules.PowerText(10000f));
        Assert.AreEqual("1 GW", ConverterRules.PowerText(1000000f));
        Assert.AreEqual("5 Mass/s", ConverterRules.RateText(5f));
        Assert.AreEqual("3 Mass/min", ConverterRules.RateText(0.05f));
        Assert.AreEqual("1.8 Mass/h", ConverterRules.RateText(0.0005f));
        StringAssert.Contains("1 GW", PartFacts.Lines(PartKind.FusionConverter, 1));
        Assert.AreEqual(7, ConverterRules.Nearest(ConverterRules.PowerSteps, 0.01f));
    }
}
