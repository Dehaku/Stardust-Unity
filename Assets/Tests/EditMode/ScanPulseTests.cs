using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Sensor Array's scan pulse (ScanRules) and the crafting window's Archives (Archive).</summary>
public class ScanPulseTests
{
    // ------------------------------------------------------------------ the scan pulse

    [Test]
    public void AScanTakesOneMegajouleAtOneHundredKilowattsSoTenSeconds()
    {
        Assert.AreEqual(1000f, ScanRules.EnergyKJ);
        Assert.AreEqual(100f, ScanRules.ChargeKW);
        Assert.AreEqual(10f, ScanRules.ChargeSeconds, 1e-6f);
        float charge = 0f;
        for (int step = 0; step < 499; step++) charge = ScanRules.Charged(charge, 0.02f); // 9.98 s of 50 Hz steps
        Assert.Less(charge, ScanRules.EnergyKJ);
        charge = ScanRules.Charged(charge, 0.02f);
        Assert.AreEqual(ScanRules.EnergyKJ, charge, 1e-3f);
        Assert.AreEqual(ScanRules.EnergyKJ, ScanRules.Charged(charge, 5f), "the charge stops at a full scan");
    }

    [Test]
    public void ABodyIsInReachWhenItsSurfaceIsWithinRangeAndAnswersWhenTheWaveGetsThere()
    {
        Assert.IsTrue(ScanRules.InRange(3990.0, 5.0));
        Assert.IsTrue(ScanRules.InRange(4500.0, 600.0), "a big body's surface can be in reach while its centre is not");
        Assert.IsFalse(ScanRules.InRange(4100.0, 50.0));
        Assert.AreEqual(1.0, ScanRules.Delay(2100.0, 100.0), 1e-9, "2 km to the surface at 2 km/s");
        Assert.AreEqual(0.0, ScanRules.Delay(50.0, 200.0), 1e-9, "a body around the ship answers at once");
        Assert.AreEqual(2.0, ScanRules.SweepSeconds, 1e-9);
    }

    [Test]
    public void OnlyWhatBodiesAreMadeOfCanBeScannedFor()
    {
        Assert.IsTrue(ScanRules.Scannable(Matter.Iron));
        Assert.IsTrue(ScanRules.Scannable(Matter.WaterIce));
        Assert.IsFalse(ScanRules.Scannable(Matter.Steel));
        Assert.IsFalse(ScanRules.Scannable(Matter.Propellant));
    }

    [Test]
    public void AMakeupHoldsItsNaturalMaterialAndItsElementsAndNothingElse()
    {
        var makeup = new AsteroidMakeup(Matter.Basalt, new[] { Matter.Iron, Matter.Gold }, new[] { 2f, 1f });
        Assert.IsTrue(ScanRules.Holds(makeup, Matter.Basalt));
        Assert.IsTrue(ScanRules.Holds(makeup, Matter.Iron));
        Assert.IsTrue(ScanRules.Holds(makeup, Matter.Gold));
        Assert.IsFalse(ScanRules.Holds(makeup, Matter.Copper));
        Assert.IsFalse(ScanRules.Holds(makeup, Matter.Regolith));
        Assert.IsFalse(ScanRules.Holds((AsteroidMakeup)null, Matter.Iron));
        Assert.IsTrue(ScanRules.Holds(new[] { (int)Matter.Regolith, (int)Matter.Nickel }, Matter.Nickel), "a saved palette");
        Assert.IsFalse(ScanRules.Holds(new[] { (int)Matter.Regolith }, Matter.Nickel));
    }

    [Test]
    public void EveryAsteroidOfAFieldHoldsTheFieldsNaturalMaterialAndSignature()
    {
        for (ulong id = 1; id <= 200; id++)
        {
            AsteroidFamily family = AsteroidFamily.Make(id * 7919UL);
            for (ulong seed = 1; seed <= 10; seed++)
            {
                AsteroidMakeup makeup = family.MakeupFor(seed * 104729UL + id);
                Assert.IsTrue(ScanRules.Holds(makeup, family.Natural));
                Assert.IsTrue(ScanRules.Holds(makeup, family.Signature));
            }
        }
    }

    // ------------------------------------------------------------------ the archives

    [Test]
    public void EveryMatterAndPartHasAWayToGetIt()
    {
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            List<string> lines = Archive.Sources((Matter)i);
            Assert.IsNotEmpty(lines, ((Matter)i).ToString());
            Assert.IsFalse(lines.Contains("Nothing makes or sells it yet."), ((Matter)i) + " has no source");
            Assert.IsNotEmpty(Archive.Uses((Matter)i));
        }
        foreach (PartKind k in (PartKind[])Enum.GetValues(typeof(PartKind))) Assert.GreaterOrEqual(Archive.Sources(k).Count, 2, k.ToString());
    }

    [Test]
    public void NitrogenComesFromAmmoniaByElectrolysisOrATradeStation()
    {
        string all = string.Join("\n", Archive.Sources(Matter.Nitrogen));
        StringAssert.Contains("Electrolysis", all);
        StringAssert.Contains("Ammonia", all);
        StringAssert.Contains("Trade stations sell it", all);
        StringAssert.DoesNotContain("Asteroids", all, "no body holds Nitrogen itself");
        StringAssert.Contains("Planets only", string.Join("\n", Archive.Sources(Matter.Ammonia)));
    }

    [Test]
    public void NoAsteroidOrMoonFieldHoldsAmmonia()
    {
        for (ulong id = 1; id <= 2000; id++)
        {
            AsteroidFamily family = AsteroidFamily.Make(id * 31UL);
            Assert.AreNotEqual(Matter.Ammonia, family.Natural);
            Assert.IsFalse(Array.IndexOf(family.Elements, Matter.Ammonia) >= 0);
        }
    }

    [Test]
    public void MadeMaterialsNameTheirMachineAndPartsTheirFactoryRecipe()
    {
        StringAssert.Contains("Fabricator makes it from", string.Join("\n", Archive.Sources(Matter.TitaniumAlloy)));
        StringAssert.Contains("Hull", string.Join("\n", Archive.Uses(Matter.TitaniumAlloy)));
        StringAssert.Contains("Refinery", string.Join("\n", Archive.Sources(Matter.Iron)));
        StringAssert.Contains("\"Iron-rich\"", string.Join("\n", Archive.Sources(Matter.Iron)));
        string hull = string.Join("\n", Archive.Sources(PartKind.Hull));
        StringAssert.Contains("Factory makes it from Titanium Alloy", hull);
        StringAssert.Contains("start with its blueprints up to tier 3", hull);
        StringAssert.Contains("only bought", string.Join("\n", Archive.Sources(PartKind.Hyperdrive)));
    }
    [Test]
    public void EveryElementButTheGasesIsFoundInBodies()
    {
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            var m = (Matter)i;
            if (MatterInfo.Group(m) != MatterGroup.Element) continue;
            Assert.AreEqual(!MatterInfo.IsGas(m), AsteroidFamily.InBodies(m), MatterInfo.DisplayName(m));
            Assert.AreEqual(!MatterInfo.IsGas(m), MatterInfo.IsOre(m), MatterInfo.DisplayName(m));
            if (!MatterInfo.IsGas(m)) Assert.Less(i, MatterInfo.OreCount, "the shader and palettes index it: " + MatterInfo.DisplayName(m));
        }
    }

    [Test]
    public void TheNewElementsTurnUpInFieldBodies()
    {
        var seen = new System.Collections.Generic.HashSet<Matter>();
        for (ulong id = 1; id <= 400; id++)
        {
            AsteroidFamily family = AsteroidFamily.Make(id * 7919UL);
            for (ulong seed = 1; seed <= 6; seed++)
                foreach (Matter m in family.MakeupFor(seed * 104729UL + id).Palette()) seen.Add(m);
        }
        foreach (Matter m in new[] { Matter.Lithium, Matter.Calcium, Matter.Sulfur, Matter.Tungsten, Matter.Lead, Matter.Neodymium })
            Assert.IsTrue(seen.Contains(m), MatterInfo.DisplayName(m) + " never turned up");
        foreach (Matter m in seen) Assert.IsFalse(MatterInfo.IsGas(m), "a gas in a body: " + m);
    }
    [Test]
    public void ArchiveListsWhatUsesAnEntryAndWhatItIsMadeFrom()
    {
        var iron = Archive.UsedIn(Matter.Iron);
        Assert.IsTrue(iron.Exists(l => !l.IsPart && l.Matter == Matter.Steel), "Iron goes into Steel");
        Assert.IsTrue(Archive.MadeFrom(Matter.Steel).Exists(l => !l.IsPart && l.Matter == Matter.Iron), "Steel is made from Iron");
        Assert.IsTrue(Archive.UsedIn(Matter.WaterIce).Exists(l => l.Matter == Matter.Oxygen), "Electrolysis gets Oxygen from Water ice");
        Assert.IsTrue(Archive.MadeFrom(Matter.Nitrogen).Exists(l => l.Matter == Matter.Ammonia));
        Assert.IsTrue(Archive.UsedIn(Matter.TitaniumAlloy).Exists(l => l.IsPart && l.Part == PartKind.Hull), "the Factory makes Hull from Titanium Alloy");
        Assert.IsEmpty(Archive.MadeFrom(PartKind.Hyperdrive));
    }
}
