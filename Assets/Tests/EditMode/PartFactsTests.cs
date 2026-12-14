using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>PartFacts: every part's numbers at a tier, read from the rules, with their formulas (build menu, Parts tab, Archives).</summary>
public class PartFactsTests
{
    static string Value(PartKind kind, int tier, string label)
    {
        foreach (PartFact f in PartFacts.At(kind, tier)) if (f.Label == label) return f.Value;
        Assert.Fail(kind + " has no " + label);
        return null;
    }

    [Test]
    public void EveryPartHasFactsWithFormulasAtEveryTier()
    {
        foreach (PartKind k in (PartKind[])Enum.GetValues(typeof(PartKind)))
        {
            PartDef d = PartDef.Of(k);
            for (int t = 1; t <= d.MaxTier; t++)
            {
                List<PartFact> facts = PartFacts.At(k, t);
                Assert.GreaterOrEqual(facts.Count, 3, k.ToString());
                foreach (PartFact f in facts)
                {
                    Assert.IsNotEmpty(f.Label, k.ToString());
                    Assert.IsNotEmpty(f.Value, k + " " + f.Label);
                    Assert.IsNotEmpty(f.Formula, k + " " + f.Label);
                }
            }
        }
    }

    [Test]
    public void ABuilderBaysDronesAndPowerFollowItsTier()
    {
        PartDef bay = PartDef.Of(PartKind.BuilderBay);
        for (int t = 1; t <= 3; t++)
        {
            int drones = bay.DronesAt(t);
            Assert.AreEqual(drones.ToString(), Value(PartKind.BuilderBay, t, "Builder drones"));
            StringAssert.StartsWith(PartFacts.Num(PartDef.PowerPerDrone * drones) + " kW", Value(PartKind.BuilderBay, t, "Power"));
        }
        Assert.AreNotEqual(Value(PartKind.BuilderBay, 1, "Builder drones"), Value(PartKind.BuilderBay, 2, "Builder drones"));
    }

    [Test]
    public void ThrustChargeAndRoomAreListedAndGrowWithTheTier()
    {
        Assert.AreEqual("3 kN", Value(PartKind.Thruster, 1, "Thrust"));
        PartDef battery = PartDef.Of(PartKind.Battery);
        Assert.AreEqual(PartFacts.Num(battery.EnergyCapacity * battery.OutputScaleAt(2)) + " kJ", Value(PartKind.Battery, 2, "Charge"));
        PartDef bay = PartDef.Of(PartKind.StorageBay);
        Assert.AreEqual(PartFacts.Num(bay.Storage * bay.OutputScaleAt(3)) + " Mass", Value(PartKind.StorageBay, 3, "Cargo room"));
        StringAssert.Contains("each way", Value(PartKind.MooviumOmniThruster, 1, "Thrust"));
    }

    [Test]
    public void EveryPartListsItsSize_AndBigOnesShowIt()
    {
        PartDef grinder = PartDef.Of(PartKind.Grinder), solar = PartDef.Of(PartKind.SolarGenerator);
        Int3 g = grinder.SizeAt(1), s = solar.SizeAt(2);
        Assert.AreEqual(g.X + " x " + g.Y + " x " + g.Z, Value(PartKind.Grinder, 1, "Size"));
        StringAssert.StartsWith(s.X + " x " + s.Y + " x " + s.Z, Value(PartKind.SolarGenerator, 2, "Size"));
    }

    [Test]
    public void NoSummaryHardCodesATierOneNumber()
    {
        foreach (PartDef d in PartDef.All)
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(d.Summary, @"\d+ ?(kW|MW|kN|m\b|Mass|seconds?|C\b)"), d.Name + ": " + d.Summary);
    }
}
