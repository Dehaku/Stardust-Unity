using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class StarTests
{
    const long Seed = 20260701;
    static readonly long[] Seeds = { 1, 2, 3, 7, 42, 99, 123456789, Seed, -5, 987654321012345 };

    static bool SameStar(Star a, Star b) =>
        a.Id == b.Id && a.Kind == b.Kind && a.Centre == b.Centre && a.Radius == b.Radius && a.Cell == b.Cell;

    [Test]
    public void TheSameSeedGivesTheSameStarsAndAnotherSeedGivesOthers()
    {
        var a = new StarLayout(Seed);
        var b = new StarLayout(Seed);
        int found = 0, differ = 0;
        for (long z = -3; z <= 3; z++)
            for (long y = -3; y <= 3; y++)
                for (long x = -3; x <= 3; x++)
                {
                    var cell = new Long3(x, y, z);
                    Star sa = a.InCell(cell), sb = b.InCell(cell), other = new StarLayout(Seed + 1).InCell(cell);
                    Assert.AreEqual(sa == null, sb == null, cell.ToString());
                    if (sa == null) continue;
                    Assert.IsTrue(SameStar(sa, sb), cell.ToString());
                    found++;
                    if (other == null || other.Centre != sa.Centre) differ++;
                }
        Assert.Greater(found, (int)(343 * StarLayout.StarChance * 0.75), "about StarChance of the 343 cells hold a star");
        Assert.Greater(differ, found / 2, "another seed puts the stars elsewhere");
    }

    [Test]
    public void IdsAreUniqueAndRecognised()
    {
        var ids = new HashSet<long>();
        var layout = new StarLayout(Seed);
        for (long z = -6; z <= 6; z++)
            for (long y = -6; y <= 6; y++)
                for (long x = -6; x <= 6; x++)
                {
                    Star s = layout.InCell(new Long3(x, y, z));
                    if (s == null) continue;
                    Assert.IsTrue(StarLayout.IsStarId(s.Id));
                    Assert.IsTrue(ids.Add(s.Id), "duplicate id " + s.Id);
                }
        Assert.IsFalse(StarLayout.IsStarId(BigBodyLayout.FirstIndex));
        Assert.IsFalse(StarLayout.IsStarId(0));
    }

    [Test]
    public void TheStaticLookupMatchesTheCachedOne()
    {
        foreach (long seed in Seeds)
        {
            var layout = new StarLayout(seed);
            for (long z = -2; z <= 2; z++)
                for (long y = -2; y <= 2; y++)
                    for (long x = -2; x <= 2; x++)
                    {
                        var cell = new Long3(x, y, z);
                        Star cached = layout.InCell(cell), fresh = StarLayout.StarOfCell(seed, cell);
                        Assert.AreEqual(cached == null, fresh == null, cell.ToString());
                        if (cached != null) Assert.IsTrue(SameStar(cached, fresh));
                        if (cached != null) Assert.AreEqual(cell, StarLayout.CellOf(cached.Centre), "a star lies inside its own cell");
                    }
        }
    }

    [Test]
    public void TheHomeStarIsYellowAndItsSurfaceIs20To40KmFromZeroWhateverTheSeed()
    {
        for (long seed = -100; seed <= 400; seed++)
        {
            Star home = StarLayout.StarOfCell(seed, Long3.Zero);
            Assert.NotNull(home, "seed " + seed);
            Assert.AreEqual(StarKind.Yellow, home.Kind, "seed " + seed);
            double surface = GalacticPosition.Distance(home.Centre, GalacticPosition.Zero) - home.Radius;
            Assert.That(surface, Is.InRange(StarLayout.HomeMinSurface - 1.0, StarLayout.HomeMaxSurface + 1.0), "seed " + seed);
            Assert.That(home.Radius, Is.InRange(StarLayout.HomeMinRadius, StarLayout.HomeMaxRadius));
        }
    }

    [Test]
    public void TheHomeStarsClearZoneMissesTheHomeArea()
    {
        for (long seed = -100; seed <= 400; seed++)
        {
            Star home = StarLayout.StarOfCell(seed, Long3.Zero);
            double edge = GalacticPosition.Distance(home.Centre, GalacticPosition.Zero) - home.ClearRadius;
            Assert.Greater(edge, 8500.0, "the clear zone's edge is well past the planet and moon, seed " + seed);
            // The start, the stations (a few hundred metres out) and the home field.
            Assert.IsTrue(StarLayout.IsClear(seed, GalacticPosition.Zero, 500.0), "start and stations, seed " + seed);
            GalaxyField field = GalaxyLayout.FieldOfCell(seed, Long3.Zero);
            Assert.NotNull(field, "the home field is never dropped, seed " + seed);
            Assert.IsTrue(StarLayout.IsClear(seed, field.Centre, field.Reach), "home field, seed " + seed);
            foreach (GeneratedAsteroid b in new BigBodyLayout(seed).BodiesOfCell(Long3.Zero))
                Assert.Greater(GalacticPosition.Distance(b.Position, home.Centre), home.ClearRadius + b.BoundingRadius, $"{b.Id} seed {seed}");
        }
    }

    [Test]
    public void TheHomeBodiesAreTheSameWithOrWithoutTheStarKeepOut()
    {
        // The home cell is exempt: its planet and moon are placed by the same rolls as before stars existed (3 to 7 km from zero, clear of the field).
        for (long seed = -20; seed <= 60; seed++)
        {
            GeneratedAsteroid[] home = new BigBodyLayout(seed).BodiesOfCell(Long3.Zero);
            Assert.AreEqual(2, home.Length, "seed " + seed);
            foreach (GeneratedAsteroid b in home)
                Assert.That(GalacticPosition.Distance(b.Position, GalacticPosition.Zero), Is.InRange(BigBodyLayout.HomeMinDistance, BigBodyLayout.HomeMaxDistance));
        }
    }

    [Test]
    public void StarFrequencyIsAboutTheChanceAndEveryKindAppearsByWeight()
    {
        int cells = 0, stars = 0;
        var kinds = new int[StarKindDef.All.Count()];
        for (long z = -14; z <= 15; z++)
            for (long y = -14; y <= 15; y++)
                for (long x = -14; x <= 15; x++)
                {
                    var cell = new Long3(x, y, z);
                    if (cell == Long3.Zero) continue; // always has a star
                    cells++;
                    Star s = StarLayout.StarOfCell(Seed, cell);
                    if (s == null) continue;
                    stars++;
                    kinds[(int)s.Kind]++;
                    Assert.That(s.Radius, Is.InRange(s.Def.MinRadius, s.Def.MaxRadius));
                }
        Assert.That(stars / (double)cells, Is.InRange(StarLayout.StarChance - 0.02, StarLayout.StarChance + 0.02), "stars per cell");
        double total = StarKindDef.All.Sum(d => d.Weight);
        foreach (StarKindDef d in StarKindDef.All)
        {
            Assert.Greater(kinds[(int)d.Kind], 0, d.Name);
            // A tenth of what the weights give are dead: neutron stars, which have no weight of their own.
            double share = d.Kind == StarKind.NeutronStar ? StarLayout.NeutronChance : d.Weight / total * (1.0 - StarLayout.NeutronChance);
            Assert.That(kinds[(int)d.Kind] / (double)stars, Is.InRange(share - 0.03, share + 0.03), d.Name);
        }
    }

    [Test]
    public void NoTwoStarsClearZonesOverlap()
    {
        var layout = new StarLayout(Seed);
        for (long z = -5; z <= 5; z++)
            for (long y = -5; y <= 5; y++)
                for (long x = -5; x <= 5; x++)
                {
                    Star a = layout.InCell(new Long3(x, y, z));
                    if (a == null) continue;
                    for (int d = 1; d < 27; d++) // each neighbour once-ish: all 26, order does not matter
                    {
                        int dx = d % 3 - 1, dy = d / 3 % 3 - 1, dz = d / 9 - 1;
                        if (dx == 0 && dy == 0 && dz == 0) continue;
                        Star b = layout.InCell(new Long3(x + dx, y + dy, z + dz));
                        if (b == null) continue;
                        Assert.Greater(GalacticPosition.Distance(a.Centre, b.Centre), a.ClearRadius + b.ClearRadius, $"{a.Cell} and {b.Cell}");
                    }
                }
    }

    [Test]
    public void FieldsMoonsPlanetsAndSatellitesStayOutOfEveryClearZone()
    {
        int fields = 0, bodies = 0, dropped = 0;
        foreach (long seed in new[] { 1L, Seed, -5L })
        {
            var layout = new BigBodyLayout(seed);
            var generator = new AsteroidGenerator(seed);
            foreach (Long3 starCell in new[] { new Long3(1, 0, 0), new Long3(0, -1, 1), new Long3(-1, 1, -1) })
            {
                Star star = StarLayout.StarOfCell(seed, starCell);
                if (star == null) continue;
                Long3 centre = GalaxyLayout.CellOf(star.Centre.Sector);
                for (long z = -6; z <= 6; z++)
                    for (long y = -6; y <= 6; y++)
                        for (long x = -6; x <= 6; x++)
                        {
                            var cell = new Long3(centre.X + x, centre.Y + y, centre.Z + z);
                            GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
                            if (field != null)
                            {
                                fields++;
                                foreach (FieldLobe lobe in field.Lobes)
                                    Assert.GreaterOrEqual((field.Centre + lobe.Offset - star.Centre).Length - lobe.Radius, star.ClearRadius - 1e-6, $"field {cell} seed {seed}");
                            }
                            else dropped++;
                            GeneratedAsteroid[] big = layout.BodiesOfCell(cell);
                            foreach (GeneratedAsteroid b in big)
                            {
                                bodies++;
                                Assert.GreaterOrEqual(GalacticPosition.Distance(b.Position, star.Centre) - b.BoundingRadius, star.ClearRadius - 1e-6, $"{b.Id} seed {seed}");
                            }
                            if (big.Any(b => BigBodyLayout.KindOf(b.Mass) == BigBodyKind.Planet))
                                foreach (GeneratedAsteroid s in generator.SatellitesOfCell(cell))
                                    Assert.GreaterOrEqual(GalacticPosition.Distance(s.Position, star.Centre) - s.BoundingRadius, star.ClearRadius - 1e-6, $"satellite {s.Id} seed {seed}");
                        }
            }
        }
        Assert.Greater(fields, 100);
        Assert.Greater(bodies, 20);
        Assert.Greater(dropped, 0, "the sampled cells include void and dropped cells");
    }

    [Test]
    public void TheFieldKeepOutAgreesWithTheStarLayoutsOwnQuery()
    {
        // StarKeepOut (cached, per thread) gives the same answer as StarLayout.IsClear (27 cells).
        var rng = new Random(5);
        foreach (long seed in new[] { 1L, Seed })
            for (int i = 0; i < 400; i++)
            {
                var p = GalacticPosition.CentreOf(new Long3(rng.Next(-40, 41), rng.Next(-40, 41), rng.Next(-40, 41)));
                double reach = rng.Next(0, 3000);
                Assert.AreEqual(StarLayout.IsClear(seed, p, reach), StarKeepOut.IsClear(seed, p, reach), $"{p.Sector} seed {seed}");
            }
    }

    // ---------------------------------------------------------------- envelopes

    static Star OfKind(StarKind kind)
    {
        for (long x = 1; x < 60; x++)
        {
            Star s = StarLayout.StarOfCell(Seed, new Long3(x, 0, 0));
            if (s != null && s.Kind == kind) return s;
        }
        Assert.Fail("no " + kind + " found");
        return null;
    }

    [Test]
    public void TheEnvironmentIsHardCAtTheHardAltitudeAndFallsWithAltitude()
    {
        foreach (StarKindDef def in StarKindDef.All)
        {
            BodyEnvelope e = OfKind(def.Kind).Envelope;
            Assert.AreEqual(BodyEnvelope.HardC, e.EnvironmentC(def.HardAltitude), 0.5, def.Name);
            Assert.AreEqual(def.SurfaceC, e.EnvironmentC(0.0), 1e-6, def.Name);
            double last = double.MaxValue;
            for (double alt = 0; alt <= e.Reach; alt += e.Reach / 50.0)
            {
                double c = e.EnvironmentC(alt);
                Assert.Less(c, last, def.Name + " at " + alt);
                Assert.GreaterOrEqual(c, PartHeat.AmbientC - 1e-9);
                last = c;
            }
        }
    }

    [Test]
    public void AColdEnvelopeGivesNoHeat()
    {
        var cold = new BodyEnvelope(PartHeat.AmbientC, 5000.0, 0.0, 2.0, 3000.0, null);
        foreach (double alt in new[] { 0.0, 100.0, 5000.0, 1e6 }) Assert.AreEqual(PartHeat.AmbientC, cold.EnvironmentC(alt), 1e-9);
        Assert.AreEqual(1.0, cold.SolarMultiplier(0.0), 1e-9);
        Assert.Greater(cold.Reach, 0.0, "it still scoops");
    }

    [Test]
    public void ReachIsWhereHeatAndScoopingAreNegligible()
    {
        foreach (StarKindDef def in StarKindDef.All)
        {
            BodyEnvelope e = OfKind(def.Kind).Envelope;
            Assert.LessOrEqual(e.EnvironmentC(e.Reach) - PartHeat.AmbientC, BodyEnvelope.NegligibleC * 1.001, def.Name);
            Assert.LessOrEqual(e.ScoopRate(e.Reach), e.ScoopMax * BodyEnvelope.NegligibleScoop * 1.001, def.Name);
            Assert.IsTrue(e.EnvironmentC(e.Reach * 0.9) - PartHeat.AmbientC > BodyEnvelope.NegligibleC || e.ScoopRate(e.Reach * 0.9) > e.ScoopMax * BodyEnvelope.NegligibleScoop,
                          "something is still noticeable a little inside the reach, " + def.Name);
        }
    }

    [Test]
    public void SolarMultiplierIsOneFarAwayAndOnePlusLightBoostAtTheSurface()
    {
        foreach (StarKindDef def in StarKindDef.All)
        {
            BodyEnvelope e = OfKind(def.Kind).Envelope;
            Assert.AreEqual(1.0, e.SolarMultiplier(1e9), 1e-6, def.Name);
            Assert.AreEqual(1.0 + def.LightBoost, e.SolarMultiplier(0.0), 1e-9, def.Name);
            Assert.Greater(e.SolarMultiplier(0.0), e.SolarMultiplier(def.HardAltitude));
        }
    }

    [Test]
    public void ScoopingGivesTraceFarAwayAndTheStarsMixNearIt()
    {
        var perSecond = new float[MatterInfo.Count];
        var none = new List<EnvelopeBody>();
        double trace = EnvelopeRules.ScoopPerSecond(GalacticPosition.Zero, none, perSecond);
        Assert.AreEqual(EnvelopeRules.TraceScoopRate, trace, 1e-6);
        Assert.AreEqual(EnvelopeRules.TraceScoopRate * 0.75, perSecond[(int)Matter.Hydrogen], 1e-6);
        Assert.AreEqual(0f, perSecond[(int)Matter.Helium3]);

        foreach (StarKindDef def in StarKindDef.All)
        {
            Star star = OfKind(def.Kind);
            Assert.AreEqual(1.0, star.Envelope.Mix.Sum(kv => kv.Value), 1e-3, def.Name + " mix shares add up");
            var bodies = new List<EnvelopeBody> { star.AsBody };
            GalacticPosition far = star.Centre + new Double3(1e7, 0, 0);
            double farTotal = EnvelopeRules.ScoopPerSecond(far, bodies, perSecond);
            Assert.AreEqual(EnvelopeRules.TraceScoopRate, farTotal, 1e-5, def.Name + " far");
            GalacticPosition surface = star.Centre + new Double3(star.Radius, 0, 0);
            double nearTotal = EnvelopeRules.ScoopPerSecond(surface, bodies, perSecond);
            Assert.AreEqual(EnvelopeRules.TraceScoopRate + def.ScoopMax, nearTotal, 1e-3, def.Name + " at the surface");
            Assert.AreEqual(def.ScoopMax * def.Helium3Share, perSecond[(int)Matter.Helium3], 1e-4, def.Name + " Helium-3");
            Assert.AreEqual(nearTotal, perSecond.Sum(), 1e-3, "the parts add up to the total");
        }
    }
}
