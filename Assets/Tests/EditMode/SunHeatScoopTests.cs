using NUnit.Framework;

/// <summary>Milestone 19: a star's heat on a ship (ShipThermal's environment, EnvelopeRules.SunCoupling), starlight, and the Scoop (ScoopRules).</summary>
public class SunHeatScoopTests
{
    static readonly Rot24 Up = Rot24.Identity; // faces +Z

    static ShipDesign OneHull(out ShipPart hull)
    {
        var d = new ShipDesign();
        hull = d.Place(PartKind.Hull, Up, new Int3(0, 0, 0), out string w);
        Assert.IsNotNull(hull, w);
        return d;
    }

    [Test] public void TheEnvironmentPullsAPartTowardItsTemperatureAndNeverPast()
    {
        ShipDesign d = OneHull(out ShipPart hull);
        var t = new ShipThermal();
        t.Rebuild(d);
        t.SetSunCoupling(hull, 50f); // far stronger than the part can take in one step: the update must still stop at the environment
        t.EnvironmentC = 300f;
        for (int i = 0; i < 200; i++) t.Step(0.1f);
        Assert.That(t.Temperature(hull), Is.GreaterThan(250f));
        Assert.That(t.Temperature(hull), Is.LessThanOrEqualTo(300.01f), "never past the environment");
        Assert.That(t.SunKW(hull), Is.GreaterThanOrEqualTo(0f));

        t.EnvironmentC = PartHeat.AmbientC; // out of the star's reach: it cools as usual and nothing more comes in
        float hot = t.Temperature(hull);
        for (int i = 0; i < 50; i++) t.Step(0.1f);
        Assert.That(t.Temperature(hull), Is.LessThanOrEqualTo(hot));
        Assert.AreEqual(0f, t.SunTotalKW, 0.01f);
    }

    [Test] public void NoCouplingMeansNoHeatFromOutside()
    {
        ShipDesign d = OneHull(out ShipPart hull);
        var t = new ShipThermal();
        t.Rebuild(d);
        t.EnvironmentC = 2000f;
        for (int i = 0; i < 50; i++) t.Step(0.1f);
        Assert.AreEqual(PartHeat.AmbientC, t.Temperature(hull), 0.01f);
    }

    [Test] public void SunCouplingIsTheSunFacingAreaClearOfTheShip()
    {
        ShipDesign d = OneHull(out ShipPart hull);
        float face = EnvelopeRules.SunCoupling(d, hull, new Vec3(0, 0, 1));
        Assert.AreEqual(EnvelopeRules.SunKWPerCPerSquareMetre, face, 1e-4f, "one square metre, square on");
        float corner = EnvelopeRules.SunCoupling(d, hull, new Vec3(1, 1, 1));
        Assert.That(corner, Is.GreaterThan(face), "three faces see a star off the corner");
        Assert.AreEqual(0f, EnvelopeRules.SunCoupling(d, hull, new Vec3(0, 0, 0)));

        ShipPart shade = d.Place(PartKind.Hull, Up, new Int3(0, 0, 1), out string w);
        Assert.IsNotNull(shade, w);
        Assert.AreEqual(0f, EnvelopeRules.SunCoupling(d, hull, new Vec3(0, 0, 1)), 1e-6f, "a part in front shades it");
        Assert.AreEqual(EnvelopeRules.SunKWPerCPerSquareMetre, EnvelopeRules.SunCoupling(d, shade, new Vec3(0, 0, 1)), 1e-4f);
    }

    /// <summary>The starter ship, its sun-facing side toward a Yellow star, left to settle at an altitude: how many parts shut down.</summary>
    static int ShutdownsAt(double altitude)
    {
        ShipDesign design = StarterShip.Create();
        var t = new ShipThermal();
        t.Rebuild(design);
        foreach (ShipPart p in t.Parts) t.SetSunCoupling(p, EnvelopeRules.SunCoupling(design, p, new Vec3(0, 0, 1)));
        var star = new StarLayout(12345).InCell(Long3.Zero);
        t.EnvironmentC = (float)star.Envelope.EnvironmentC(altitude);
        for (int i = 0; i < 3000; i++) t.Step(0.1f);
        return t.ShutdownCount;
    }

    [Test] public void ApproachGetsHardAroundTenKilometresAndTheSurfaceIsOutOfReach()
    {
        Assert.AreEqual(0, ShutdownsAt(20000), "the home star's distance is safe for the starter ship");
        Assert.AreEqual(0, ShutdownsAt(15000));
        Assert.That(ShutdownsAt(10000), Is.GreaterThan(0), "about 10 km up, unprotected parts start to go");
        Assert.That(ShutdownsAt(0), Is.GreaterThan(ShutdownsAt(10000)), "at the surface far more");
    }

    [Test] public void TheScoopIsAFlatMachineryPartOnTheMiningPageWithNoPowerCost()
    {
        PartDef def = PartDef.Of(PartKind.Scoop);
        Assert.AreEqual(new Int3(3, 3, 1), def.Size);
        Assert.AreEqual(0f, def.PowerUse, "no electricity cost");
        Assert.AreEqual(HeatGroup.Machinery, PartHeat.Group(PartKind.Scoop));
        Assert.AreEqual(400f, PartHeat.ShutdownC(PartKind.Scoop));
        Assert.IsTrue(PartRecipes.CanMake(PartKind.Scoop));
        Assert.IsTrue(PartSwitches.IsSwitchable(PartKind.Scoop));
        Assert.AreEqual("Mining", PalettePages.Get(PalettePages.PageOf(PartKind.Scoop)).Name);
    }

    [Test] public void AScoopGathersByItsViewOfSpaceAndSize()
    {
        var d = new ShipDesign();
        ShipPart scoop = d.Place(PartKind.Scoop, Up, new Int3(0, 0, 0), out string w);
        Assert.IsNotNull(scoop, w);
        Assert.IsNotNull(d.Place(PartKind.Hull, Up, new Int3(1, 1, -1), out w), w); // behind it: doesn't block
        Assert.AreEqual(1f, ScoopRules.Exposure(d, scoop), 1e-6f);
        Assert.AreEqual(scoop.OutputScale, ScoopRules.Strength(d, scoop), 1e-6f);
        Assert.IsNotNull(d.Place(PartKind.Hull, Up, new Int3(1, 1, 1), out w), w); // on its face's centre: one ray of five blocked
        Assert.AreEqual(0.8f, ScoopRules.Exposure(d, scoop), 1e-6f);
        scoop.Built = false;
        Assert.AreEqual(0f, ScoopRules.Strength(d, scoop));
    }

    [Test] public void ScoopingIsATrickleInOpenSpaceAndRichWithHeliumThreeNearAStar()
    {
        var perSecond = new float[MatterInfo.Count];
        double far = EnvelopeRules.ScoopPerSecond(GalacticPosition.Zero, new EnvelopeBody[0], perSecond);
        Assert.AreEqual(EnvelopeRules.TraceScoopRate, far, 1e-6);
        Assert.AreEqual(0f, perSecond[(int)Matter.Helium3]);

        Star star = new StarLayout(7).InCell(Long3.Zero);
        GalacticPosition close = star.Centre + new Double3(star.Radius + 5000.0, 0, 0);
        double near = EnvelopeRules.ScoopPerSecond(close, new[] { star.AsBody }, perSecond);
        Assert.That(near, Is.GreaterThan(far * 50));
        Assert.That(perSecond[(int)Matter.Helium3], Is.GreaterThan(0f));
        Assert.That(perSecond[(int)Matter.Hydrogen], Is.GreaterThan(perSecond[(int)Matter.Helium]));
    }

    [Test] public void StarlightAndHeatComeFromTheHottestNearbyBody()
    {
        Star star = new StarLayout(7).InCell(Long3.Zero);
        GalacticPosition at = star.Centre + new Double3(0, star.Radius + 10000.0, 0);
        double c = EnvelopeRules.EnvironmentC(at, new[] { star.AsBody }, out Double3 toward, out int index);
        Assert.AreEqual(0, index);
        Assert.AreEqual(BodyEnvelope.HardC, c, 1.0, "the home star is Yellow: hard at 10 km");
        Assert.AreEqual(-1.0, toward.Y, 1e-9, "the way is toward the star's centre");
        double light = EnvelopeRules.SolarMultiplier(at, new[] { star.AsBody }, out _, out _);
        Assert.That(light, Is.GreaterThan(2.0));
        Assert.AreEqual(1.0, EnvelopeRules.SolarMultiplier(GalacticPosition.Zero, new EnvelopeBody[0], out _, out int none), 1e-9);
        Assert.AreEqual(-1, none);
    }
}
