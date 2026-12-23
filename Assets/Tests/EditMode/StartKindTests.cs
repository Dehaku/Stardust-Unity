using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The New Game page's three starts: their numbers, and the ships they hand out.</summary>
public class StartKindTests
{
    [Test] public void FromIntRoundTripsEveryStartAndTakesAnythingElseAsStandard()
    {
        foreach (StartKind k in new[] { StartKind.Standard, StartKind.Nothing, StartKind.Fleet }) Assert.AreEqual(k, StartKinds.FromInt((int)k), k.ToString());
        Assert.AreEqual(StartKind.Standard, StartKinds.FromInt(-1));
        Assert.AreEqual(StartKind.Standard, StartKinds.FromInt(99));
    }

    [Test] public void TheMenuListsEachStartOnceWithATitleAndABlurb()
    {
        var seen = new HashSet<StartKind>(StartKinds.Menu);
        Assert.AreEqual(3, StartKinds.Menu.Length);
        Assert.AreEqual(3, seen.Count);
        foreach (StartKind k in StartKinds.Menu)
        {
            Assert.IsNotEmpty(StartKinds.Title(k));
            Assert.IsNotEmpty(StartKinds.Blurb(k));
        }
    }

    static IEnumerable<ShipDesign> Designs() => new[] { StarterFleet.GrinderVessel(), StarterFleet.ClampVessel(), StarterFleet.SmallDrillVessel(), StarterFleet.PathfinderVessel() };

    [Test] public void EachNewDesignIsOnePieceFliesEveryWayAndBlocksNoThruster()
    {
        foreach (ShipDesign d in Designs())
        {
            Assert.IsTrue(d.IsConnected(), "parts connected");
            ShipStats s = ShipStats.Compute(d);
            Assert.AreEqual(0, s.BlockedThrusters, "no blocked thruster");
            for (int i = 0; i < ShipDirs.Count; i++) Assert.Greater(s.ThrustCapacity[i], 0f, ShipDirs.Name(i));
            Assert.Greater(s.GyroTorque, 0f);
            Assert.Greater(s.EnergyCapacity, 0f);
            Assert.Greater(s.SolarOutput, 0f);
            Assert.IsNotNull(d.Find(PartKind.Cockpit));
            // no two parts share a cell (Place refuses it, but the save must say the same)
            var cells = new HashSet<Int3>();
            foreach (ShipPart p in d.Parts) foreach (Int3 c in p.Cells()) Assert.IsTrue(cells.Add(c), "overlap at " + c);
            ShipDesign back = ShipDesign.FromData(d.ToData(), out string why);
            Assert.NotNull(back, why);
            Assert.AreEqual(d.Parts.Count, back.Parts.Count);
        }
    }

    [Test] public void ClampOneCarriesATractorAtItsNoseForTheFetchOrder()
    {
        ShipDesign c = StarterFleet.ClampVessel();
        Assert.AreEqual(1, c.CountOf(PartKind.TowingTether));
        ShipPart tether = c.PartAt(new Int3(1, 1, 7));
        Assert.AreEqual(PartKind.TowingTether, tether?.Kind);
        Assert.AreEqual(new Int3(0, 0, 1), tether.Facing);
        Assert.IsTrue(c.IsConnected());
        Assert.AreEqual(0, ShipStats.Compute(c).BlockedThrusters);
        Assert.AreEqual(2, c.CountOf(PartKind.MooringClamp));
    }

    [Test] public void ClampOneHasTheThrustToFetchTheRocksItIsTold()
    {
        ShipDesign c = StarterFleet.ClampVessel();
        ShipStats s = ShipStats.Compute(c);
        float weaker = System.Math.Min(s.ThrustCapacity[4], s.ThrustCapacity[5]); // forward and back, as FetchRunner reads them
        Assert.GreaterOrEqual(FetchRules.TowLimit(weaker, 1e9f), 500f, "the First Hour marks rocks of up to 500 Mass");
        Assert.GreaterOrEqual(s.StorageCapacity, StarterFleet.ClampPropellant, "a bay for the propellant");
    }

    [Test] public void GrinderOneHasATransportBayOnItsNetwork()
    {
        ShipDesign g = StarterFleet.GrinderVessel();
        Assert.AreEqual(1, g.CountOf(PartKind.TransportBay));
        Assert.AreEqual(3, g.CountOf(PartKind.DockingArm), "the docking arms are as before");
        Assert.Greater(TransportPlanner.TotalLoad(g.Parts), 0f, "it can send cargo");
    }

    [Test] public void TheSmallDrillShipDrillsAndHasNoTransportBay()
    {
        ShipDesign d = StarterFleet.SmallDrillVessel();
        Assert.AreEqual(1, d.CountOf(PartKind.Drill));
        Assert.AreEqual(PartKind.Drill, d.PartAt(StarterFleet.SmallDrillCell)?.Kind);
        Assert.AreEqual(0, d.CountOf(PartKind.TransportBay));
        Assert.Greater(ShipStats.Compute(d).StorageCapacity, 0f, "a bay for what it drills");
    }

    [Test] public void PathfinderCarriesATierThreeWarpDriveItCanCharge()
    {
        ShipDesign d = StarterFleet.PathfinderVessel();
        ShipPart drive = d.Find(PartKind.WarpDrive);
        Assert.IsNotNull(drive);
        Assert.AreEqual(3, drive.Tier);
        Assert.AreEqual(1, d.CountOf(PartKind.WarpDrive));
        ShipStats s = ShipStats.Compute(d);
        // the batteries hold the energy of the drive's longest warp (625 km), and can feed its 3 MW draw at the restart horizon
        Assert.GreaterOrEqual(s.EnergyCapacity, WarpRules.ChargeEnergyKJ(WarpRules.RangeMetres(3), s.Mass));
        Assert.GreaterOrEqual(s.EnergyCapacity / PowerGrid.RestartSeconds, WarpRules.ChargeRateKW(3));
    }
}
