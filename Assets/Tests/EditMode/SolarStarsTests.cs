using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Solar generators add up the light of every star in view (EnvelopeRules.Starlight, ShipExposure's LightRay overloads).</summary>
public class SolarStarsTests
{
    static readonly Rot24 Face = Rot24.Identity; // a panel placed with this faces +Z

    /// <summary>A star that gives light but no heat: its strength is exactly 1 inside its light range and (range / distance)^2 beyond it.</summary>
    static readonly BodyEnvelope Plain = new BodyEnvelope(PartHeat.AmbientC, 5000.0, 3.0, 0.0, 3000.0, null, 50000.0);

    static EnvelopeBody StarAt(long id, double x, double y, double z) =>
        new EnvelopeBody(id, GalacticPosition.Zero + new Double3(x, y, z), 3000.0, Plain, "Test star");

    /// <summary>The lights at the origin in a ship that is not turned (galactic and ship frames agree).</summary>
    static List<ShipExposure.LightRay> RaysAtOrigin(List<EnvelopeBody> stars, out double total)
    {
        var lights = new List<EnvelopeRules.StarLight>();
        total = EnvelopeRules.Starlight(GalacticPosition.Zero, stars, lights);
        var rays = new List<ShipExposure.LightRay>();
        foreach (var l in lights) rays.Add(new ShipExposure.LightRay(new Vec3((float)l.Toward.X, (float)l.Toward.Y, (float)l.Toward.Z), (float)l.Strength));
        return rays;
    }

    static ShipDesign OnePanel(out ShipPart panel)
    {
        var d = new ShipDesign();
        panel = d.Place(PartKind.SolarGenerator, Face, new Int3(0, 0, 0));
        Assert.IsNotNull(panel);
        return d;
    }

    [Test] public void TwoStarsAddUp()
    {
        ShipDesign d = OnePanel(out ShipPart panel);
        const double s = 70710.678; // two stars 100 km out, 45 degrees either side of the panel's normal
        var both = new List<EnvelopeBody> { StarAt(1, s, 0, s), StarAt(2, -s, 0, s) };
        var rays = RaysAtOrigin(both, out double total);
        Assert.AreEqual(0.5, total, 1e-6, "(50 km / 100 km)^2 each");
        Assert.AreEqual(150f * 0.25f * 0.70710678f * 2f, ShipExposure.SolarOutput(d, panel, rays), 0.01f);

        var one = RaysAtOrigin(new List<EnvelopeBody> { both[0] }, out _);
        Assert.AreEqual(ShipExposure.SolarOutput(d, panel, rays), 2f * ShipExposure.SolarOutput(d, panel, one), 0.01f);
    }

    [Test] public void AFartherStarGivesLess()
    {
        var lights = new List<EnvelopeRules.StarLight>();
        double total = EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 0, 0, 150000), StarAt(2, 0, 0, 100000) }, lights);
        Assert.AreEqual(2, lights.Count);
        Assert.AreEqual(2L, lights[0].Id, "the nearer one first");
        Assert.AreEqual(2.25, lights[0].Strength / lights[1].Strength, 1e-6);
        Assert.AreEqual(lights[0].Strength + lights[1].Strength, total, 1e-12);
        Assert.AreEqual(1.0, lights[0].Toward.Z, 1e-9);
    }

    [Test] public void FacingAwayFromOneStarButTowardAnother()
    {
        ShipDesign d = OnePanel(out ShipPart panel);
        var behind = new List<EnvelopeBody> { StarAt(1, 0, 0, -100000) };
        Assert.AreEqual(0f, ShipExposure.SolarOutput(d, panel, RaysAtOrigin(behind, out _)), 1e-6f, "the star behind the panel gives it nothing");
        var both = new List<EnvelopeBody> { StarAt(1, 0, 0, -100000), StarAt(2, 0, 0, 100000) };
        var rays = RaysAtOrigin(both, out _);
        Assert.AreEqual(150f * 0.25f, ShipExposure.SolarOutput(d, panel, rays), 0.01f, "only the star in front counts");
        Assert.AreEqual(0.5f, ShipExposure.Star(d, panel, rays), 1e-5f, "exposure averages over both by strength; the star behind sees none of the face");
    }

    [Test] public void ShadingIsPerStar()
    {
        var d = new ShipDesign();
        ShipPart panel = d.Place(PartKind.SolarGenerator, Face, new Int3(0, 0, 0));
        Assert.IsNotNull(d.Place(PartKind.Hull, Face, new Int3(1, 1, 1))); // over the face's centre block: one ray of five blocked, straight on
        var rays = RaysAtOrigin(new List<EnvelopeBody> { StarAt(1, 0, 0, 100000) }, out _);
        Assert.AreEqual(150f * 0.25f * 0.8f, ShipExposure.SolarOutput(d, panel, rays), 0.01f);
    }

    [Test] public void NearAStarItIsTheOldSingleStarValue()
    {
        Star star = new StarLayout(7).InCell(Long3.Zero);
        foreach (double altitude in new[] { 0.0, 5000.0, 10000.0, 25000.0, 40000.0 })
        {
            GalacticPosition at = star.Centre + new Double3(0, star.Radius + altitude, 0);
            var lights = new List<EnvelopeRules.StarLight>();
            double total = EnvelopeRules.Starlight(at, new[] { star.AsBody }, lights);
            Assert.AreEqual(star.Envelope.SolarMultiplier(altitude), total, 1e-9, "altitude " + altitude);
            Assert.AreEqual(1, lights.Count);
            Assert.AreEqual(-1.0, lights[0].Toward.Y, 1e-9);
        }
    }

    [Test] public void FarAwayItFallsWithTheInverseSquare()
    {
        var lights = new List<EnvelopeRules.StarLight>();
        double at75 = EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 75000, 0, 0) }, lights);
        double at150 = EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 0, 150000 - 1, 0) }, lights);
        Assert.AreEqual(4.0, at75 / at150, 1e-3, "twice as far, a quarter of the light");
        Assert.AreEqual(0.0, EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 0, 0, 400000) }, lights), "past the view range: dark");
        Assert.AreEqual(0, lights.Count);
        Assert.AreEqual(0.0, EnvelopeRules.Starlight(GalacticPosition.Zero, new EnvelopeBody[0], lights));
    }

    [Test] public void AStarFadesOutAtTheEdgeOfTheViewInsteadOfPopping()
    {
        var lights = new List<EnvelopeRules.StarLight>();
        double inner = EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 0, 0, 3000 + 150000) }, lights);
        double mid = EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 0, 0, 3000 + 175000) }, lights);
        double edge = EnvelopeRules.Starlight(GalacticPosition.Zero, new List<EnvelopeBody> { StarAt(1, 0, 0, 3000 + 199999) }, lights);
        Assert.That(mid, Is.LessThan(inner));
        Assert.That(edge, Is.LessThan(mid * 0.01));
    }

    [Test] public void OnlyTheStrongestStarsAreKept()
    {
        var many = new List<EnvelopeBody>();
        for (int i = 0; i < 20; i++) many.Add(StarAt(i + 1, 60000 + i * 1000, 0, 0));
        var lights = new List<EnvelopeRules.StarLight>();
        EnvelopeRules.Starlight(GalacticPosition.Zero, many, lights);
        Assert.AreEqual(EnvelopeRules.MaxLights, lights.Count);
        Assert.AreEqual(1L, lights[0].Id, "the nearest is the strongest");
        for (int i = 1; i < lights.Count; i++) Assert.That(lights[i].Strength, Is.LessThanOrEqualTo(lights[i - 1].Strength));
    }

    [Test] public void TheStartIsAtLeastTheSingleStarValue()
    {
        // The home star is 20 to 40 km from the start, inside its 60 km light range: the old value. Other stars only add to it.
        var layout = new StarLayout(7);
        var stars = new List<Star>();
        layout.Around(GalacticPosition.Zero, stars);
        var bodies = new List<EnvelopeBody>();
        foreach (Star s in stars) bodies.Add(s.AsBody);
        Star home = layout.InCell(Long3.Zero);
        double old = home.Envelope.SolarMultiplier(home.AsBody.Altitude(GalacticPosition.Zero));
        double now = EnvelopeRules.Starlight(GalacticPosition.Zero, bodies, new List<EnvelopeRules.StarLight>());
        Assert.That(now, Is.GreaterThanOrEqualTo(old - 1e-9));
        Assert.That(old, Is.InRange(1.0, 2.0));
    }
}
