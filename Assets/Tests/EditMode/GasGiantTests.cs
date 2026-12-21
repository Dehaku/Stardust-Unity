using System;
using System.Collections.Generic;
using NUnit.Framework;

public class GasGiantTests
{
    const long Seed = 20260701;
    static readonly long[] Seeds = { 1, 2, 3, 7, 42, Seed, -5, 987654321012345 };

    static IEnumerable<Long3> Cells(int r)
    {
        for (long x = -r; x <= r; x++)
            for (long y = -r; y <= r; y++)
                for (long z = -r; z <= r; z++)
                    yield return new Long3(x, y, z);
    }

    static GasGiant AnyGiant(GasGiantKind kind)
    {
        foreach (long seed in Seeds)
            foreach (Long3 cell in Cells(4))
            {
                GasGiant g = GasGiantLayout.GiantOfCell(seed, cell);
                if (g != null && g.Kind == kind) return g;
            }
        Assert.Fail("no giant of kind " + kind);
        return null;
    }

    [Test]
    public void PlacementIsDeterministicAndTheCacheAgreesWithTheStaticQuery()
    {
        var layout = new GasGiantLayout(Seed);
        int found = 0;
        foreach (Long3 cell in Cells(3))
        {
            GasGiant a = layout.InCell(cell), b = GasGiantLayout.GiantOfCell(Seed, cell), c = new GasGiantLayout(Seed).InCell(cell);
            Assert.AreEqual(a == null, b == null, cell.ToString());
            Assert.AreEqual(a == null, c == null, cell.ToString());
            if (a == null) continue;
            found++;
            Assert.AreEqual(a.Id, b.Id);
            Assert.IsTrue(a.Centre == b.Centre && a.Centre == c.Centre);
            Assert.AreEqual(a.Radius, b.Radius);
            Assert.AreEqual(a.Kind, b.Kind);
        }
        Assert.Greater(found, 20, "many cells hold a giant");
    }

    [Test]
    public void NeverInTheHomeCell()
    {
        foreach (long seed in Seeds) Assert.IsNull(GasGiantLayout.GiantOfCell(seed, Long3.Zero));
    }

    [Test]
    public void InsideItsCellClearOfEveryStarAndIdsAreUnique()
    {
        var ids = new HashSet<long>();
        foreach (long seed in Seeds)
            foreach (Long3 cell in Cells(3))
            {
                GasGiant g = GasGiantLayout.GiantOfCell(seed, cell);
                if (g == null) continue;
                Assert.IsTrue(ids.Add(seed * 7919 + g.Id) , "unique id");
                Assert.IsTrue(GasGiantLayout.IsGiantId(g.Id));
                Assert.IsFalse(StarLayout.IsStarId(g.Id));
                Assert.AreEqual(cell, StarLayout.CellOf(g.Centre));
                double half = StarLayout.CellSize * 0.5 - g.ClearRadius;
                Double3 o = g.Centre - StarLayout.CellCentre(cell);
                Assert.LessOrEqual(o.MaxAbs, half - StarLayout.EdgeMargin + 1.0, "the clear zone stays inside the cell with the margin");
                Assert.AreEqual(g.Radius + 4000.0 + 1000.0, g.ClearRadius, 1e-6);
                Assert.AreEqual(1.0, g.SpinAxis.Length, 1e-9);
                Assert.IsTrue(g.BandCount >= 8 && g.BandCount <= 12);
                Star star = StarLayout.StarOfCell(seed, cell);
                if (star != null)
                {
                    double d = GalacticPosition.Distance(g.Centre, star.Centre);
                    Assert.Greater(d, star.ClearRadius + g.ClearRadius, "clear zones never overlap");
                    Assert.GreaterOrEqual(d, GasGiantLayout.EdgeMinDistance - 1.0);
                    Assert.LessOrEqual(d, GasGiantLayout.EdgeMaxDistance + 1.0);
                }
            }
    }

    [Test]
    public void FrequenciesAndKindsAreRoughlyAsDesigned()
    {
        int empty = 0, emptyWith = 0, star = 0, starWith = 0, hydrogen = 0, ice = 0;
        foreach (long seed in Seeds)
            foreach (Long3 cell in Cells(4))
            {
                if (cell == Long3.Zero) continue;
                bool hasStar = StarLayout.StarOfCell(seed, cell) != null;
                GasGiant g = GasGiantLayout.GiantOfCell(seed, cell);
                if (hasStar) { star++; if (g != null) starWith++; } else { empty++; if (g != null) emptyWith++; }
                if (g != null) { if (g.Kind == GasGiantKind.Hydrogen) hydrogen++; else ice++; }
            }
        Assert.That(emptyWith / (double)empty, Is.InRange(0.42, 0.58), "empty star cells: about half");
        Assert.That(starWith / (double)star, Is.InRange(0.22, 0.38), "star cells: edge giants a bit under 35% (some directions fail)");
        Assert.That(hydrogen / (double)(hydrogen + ice), Is.InRange(0.55, 0.75), "about 65% Hydrogen");
    }

    [Test]
    public void SizesFollowTheKind()
    {
        foreach (long seed in Seeds)
            foreach (Long3 cell in Cells(3))
            {
                GasGiant g = GasGiantLayout.GiantOfCell(seed, cell);
                if (g == null) continue;
                if (g.Kind == GasGiantKind.Hydrogen) Assert.That(g.Radius, Is.InRange(6000.0, 9000.0));
                else Assert.That(g.Radius, Is.InRange(4000.0, 6000.0));
            }
    }

    [Test]
    public void EnvelopeIsColdDarkAndRichAndNeverGoo()
    {
        foreach (long seed in Seeds)
            foreach (Long3 cell in Cells(3))
            {
                GasGiant g = GasGiantLayout.GiantOfCell(seed, cell);
                if (g == null) continue;
                BodyEnvelope e = g.Envelope;
                Assert.AreEqual(0.0, e.HeatFalloff);
                Assert.AreEqual(PartHeat.AmbientC, e.EnvironmentC(0.0), 1e-9);
                Assert.AreEqual(0.0, e.LightBoost);
                Assert.AreEqual(0.0, e.Starlight(100.0, 0.0));
                Assert.AreEqual(g.Kind == GasGiantKind.Hydrogen ? 12.0 : 10.0, e.ScoopMax);
                double sum = 0; float he3 = 0; bool cryonite = false;
                foreach (var kv in e.Mix)
                {
                    sum += kv.Value;
                    Assert.AreNotEqual(Matter.OrganicGoo, kv.Key);
                    Assert.Greater(kv.Value, 0f);
                    if (kv.Key == Matter.Helium3) he3 = kv.Value;
                    if (kv.Key == Matter.Cryonite) cryonite = true;
                }
                Assert.AreEqual(1.0, sum, 1e-4, "the mix adds up to 1");
                if (g.Kind == GasGiantKind.Hydrogen) Assert.That(he3, Is.InRange(0.002f - 1e-6f, 0.005f + 1e-6f));
                else Assert.IsTrue(cryonite, "Ice giants hold Cryonite");
                Assert.AreEqual(g.Id, g.AsBody.Id);
                Assert.AreEqual(g.Radius, g.AsBody.Radius);
            }
    }

    [Test]
    public void NearFindsGiantsAndNearestAgrees()
    {
        var layout = new GasGiantLayout(Seed);
        GasGiant g = null;
        foreach (Long3 cell in Cells(4)) { g = layout.InCell(cell); if (g != null) break; }
        Assert.IsNotNull(g);
        GalacticPosition at = g.Centre + new Double3(g.Radius + 2000.0, 0, 0);
        var list = new List<EnvelopeBody>();
        layout.Near(at, list);
        Assert.IsTrue(list.Exists(b => b.Id == g.Id), "close to the cloud tops the envelope reaches");
        Assert.AreEqual(g.Id, layout.Nearest(at).Id);
        var giants = new List<GasGiant>();
        layout.GiantsNear(at, 5000.0, giants);
        Assert.IsTrue(giants.Exists(x => x.Id == g.Id));
        var far = new List<EnvelopeBody>();
        layout.Near(g.Centre + new Double3(g.Radius + 30000.0, 0, 0), far);
        Assert.IsFalse(far.Exists(b => b.Id == g.Id), "far outside the scoop reach");
    }

    [Test]
    public void KeepOutRefusesTheClearZoneAndAllowsOutside()
    {
        GasGiant g = AnyGiant(GasGiantKind.Hydrogen);
        // Find the seed this giant is from.
        long seed = 0; bool got = false;
        foreach (long s in Seeds)
        {
            GasGiant x = GasGiantLayout.GiantOfCell(s, g.Cell);
            if (x != null && x.Id == g.Id && x.Centre == g.Centre) { seed = s; got = true; break; }
        }
        Assert.IsTrue(got);
        Assert.IsFalse(StarKeepOut.IsClear(seed, g.Centre, 10.0));
        Assert.IsFalse(StarKeepOut.IsClear(seed, g.Centre + new Double3(g.ClearRadius - 100.0, 0, 0), 10.0));
        Assert.IsFalse(GiantKeepOut.IsClear(seed, g.Centre + new Double3(g.ClearRadius + 50.0, 0, 0), 100.0), "a sphere's reach counts");
        Assert.IsTrue(GiantKeepOut.IsClear(seed, g.Centre + new Double3(g.ClearRadius + 500.0, 0, 0), 100.0));
    }

    [Test]
    public void HyperZoneStopsOutsideTheClearRadius()
    {
        GasGiant g = AnyGiant(GasGiantKind.Ice);
        LockZone z = MassLock.OfGiant(g);
        Assert.AreEqual(LockKind.GasGiant, z.Kind);
        GalacticPosition from = g.Centre + new Double3(-30000.0, 0, 0);
        double entry = z.Entry(from, new Double3(1, 0, 0), 100000.0);
        Assert.AreEqual(30000.0 - g.ClearRadius - MassLock.GiantSafe, entry, 1.0);
    }

    // ---- atmosphere ----

    [Test]
    public void DensityRisesWithDepthAndIsZeroAtAndAboveTheTop()
    {
        Assert.AreEqual(1.0, GasGiantAtmosphere.Density(0.0), 1e-9);
        Assert.Greater(GasGiantAtmosphere.Density(-500.0), GasGiantAtmosphere.Density(0.0));
        Assert.Greater(GasGiantAtmosphere.Density(-1500.0), GasGiantAtmosphere.Density(-500.0));
        Assert.Greater(GasGiantAtmosphere.Density(0.0), GasGiantAtmosphere.Density(1000.0));
        Assert.Greater(GasGiantAtmosphere.Density(1000.0), GasGiantAtmosphere.Density(3000.0));
        Assert.AreEqual(0.0, GasGiantAtmosphere.Density(GasGiant.AtmosphereHeight), 1e-9);
        Assert.AreEqual(0.0, GasGiantAtmosphere.Density(50000.0));
    }

    [Test]
    public void ZeroFarOutside()
    {
        GasGiant g = AnyGiant(GasGiantKind.Hydrogen);
        Double3 far = new Double3(g.Radius + GasGiant.AtmosphereHeight + 10.0, 0, 0);
        Assert.IsFalse(GasGiantAtmosphere.InAtmosphere(g, far));
        Assert.AreEqual(Double3.Zero, GasGiantAtmosphere.Acceleration(g, far, new Double3(0, 30, 0), 12.0));
        Assert.AreEqual(Double3.Zero, GasGiantAtmosphere.Wind(g, far, 12.0));
        Assert.IsTrue(GasGiantAtmosphere.InAtmosphere(g, new Double3(g.Radius + 100.0, 0, 0)));
    }

    // A point at the cloud tops on a latitude (radians) with its unit direction.
    static Double3 AtLatitude(GasGiant g, double latitude, double longitude, double altitude)
    {
        Double3 north = g.SpinAxis;
        Double3 helper = Math.Abs(north.X) < 0.9 ? new Double3(1, 0, 0) : new Double3(0, 1, 0);
        Double3 e1 = (helper - north * helper.Dot(north)).Normalized;
        Double3 e2 = new Double3(north.Y * e1.Z - north.Z * e1.Y, north.Z * e1.X - north.X * e1.Z, north.X * e1.Y - north.Y * e1.X);
        Double3 u = (e1 * Math.Cos(longitude) + e2 * Math.Sin(longitude)) * Math.Cos(latitude) + north * Math.Sin(latitude);
        return u * (g.Radius + altitude);
    }

    [Test]
    public void DragOpposesRelativeMotionAndIsAboutOnePointFiveAtFiftyMetresPerSecond()
    {
        GasGiant g = AnyGiant(GasGiantKind.Hydrogen);
        Double3 p = new Double3(g.Radius, 0, 0);
        // Fast along an axis against a (possibly nonzero) wind: the acceleration points against the relative velocity.
        double time = 100.0;
        Double3 wind = GasGiantAtmosphere.Wind(g, p, time);
        Double3 v = wind + new Double3(0, 50, 0);
        Double3 a = GasGiantAtmosphere.Acceleration(g, p, v, time);
        Double3 rel = v - wind;
        Assert.Less(a.Dot(rel), 0.0);
        Assert.AreEqual(1.5, a.Length, 0.05);
        // Moving with the wind: no drag.
        Assert.AreEqual(0.0, GasGiantAtmosphere.Acceleration(g, p, wind, time).Length, 1e-9);
    }

    [Test]
    public void StillShipIsPushedAlongTheWind()
    {
        GasGiant g = AnyGiant(GasGiantKind.Hydrogen);
        Double3 p = AtLatitude(g, 0.3, 1.0, 0.0);
        Double3 wind = GasGiantAtmosphere.Wind(g, p, 10.0);
        Assert.Greater(wind.Length, 1.0);
        Double3 a = GasGiantAtmosphere.Acceleration(g, p, Double3.Zero, 10.0);
        Assert.Greater(a.Dot(wind), 0.0);
    }

    [Test]
    public void WindAlternatesByBandAndIsInRange()
    {
        GasGiant g = AnyGiant(GasGiantKind.Hydrogen);
        int n = g.BandCount;
        Double3 previous = Double3.Zero;
        for (int band = 0; band < n; band++)
        {
            double latitude = ((band + 0.5) / n - 0.5) * Math.PI;
            Double3 p = AtLatitude(g, latitude, 0.7, 0.0);
            Assert.AreEqual(band, GasGiantAtmosphere.BandOf(g, p.Normalized));
            // Gusts are +-30%, so average two times to read the band's own speed within the range's bounds loosely.
            Double3 w = GasGiantAtmosphere.Wind(g, p, 5.0);
            double speed = w.Length;
            Assert.That(speed, Is.InRange(GasGiantAtmosphere.MinWind * 0.7 - 0.01, GasGiantAtmosphere.MaxWind * 1.3 + 0.01), "band " + band);
            Assert.AreEqual(0.0, w.Dot(p.Normalized), 1e-6, "the wind blows along the surface");
            Assert.AreEqual(0.0, w.Dot(g.SpinAxis), 1e-6, "round the axis, not along it");
            if (band > 0) Assert.Less(w.Dot(previous), 0.0, "neighbouring bands blow opposite ways (band " + band + ")");
            previous = w;
        }
    }

    [Test]
    public void WindIsDeterministicAndCalmerHighUp()
    {
        GasGiant g = AnyGiant(GasGiantKind.Ice);
        Double3 p = AtLatitude(g, 0.1, 2.0, 0.0), high = AtLatitude(g, 0.1, 2.0, 3500.0);
        Assert.AreEqual(GasGiantAtmosphere.Wind(g, p, 33.0), GasGiantAtmosphere.Wind(g, p, 33.0));
        Assert.Less(GasGiantAtmosphere.Wind(g, high, 33.0).Length, GasGiantAtmosphere.Wind(g, p, 33.0).Length);
        // Gusts vary with time but stay within +-30%.
        for (double t = 0; t < 600.0; t += 7.3)
        {
            double gust = GasGiantAtmosphere.Gust(g, p.Normalized, t);
            Assert.That(gust, Is.InRange(0.7 - 1e-9, 1.3 + 1e-9));
        }
    }

    [Test]
    public void SoftFloorPushesOutwardAndGrowsWithDepth()
    {
        GasGiant g = AnyGiant(GasGiantKind.Hydrogen);
        Double3 up = new Double3(1, 0, 0);
        Double3 above = up * (g.Radius - GasGiantAtmosphere.FloorDepth + 100.0); // still above the floor
        Double3 a0 = GasGiantAtmosphere.Acceleration(g, above, Double3.Zero, 1.0);
        double out0 = a0.Dot(up);
        Double3 below1 = up * (g.Radius - GasGiantAtmosphere.FloorDepth - 100.0);
        Double3 below2 = up * (g.Radius - GasGiantAtmosphere.FloorDepth - 400.0);
        double out1 = GasGiantAtmosphere.Acceleration(g, below1, Double3.Zero, 1.0).Dot(up);
        double out2 = GasGiantAtmosphere.Acceleration(g, below2, Double3.Zero, 1.0).Dot(up);
        Assert.Greater(out1, 3.7, "past the floor the push beats a ship's thrust");
        Assert.Greater(out2, out1 * 2.0, "and grows fast");
        Assert.Less(Math.Abs(out0), 3.0, "above the floor only weather");
        // Sinking inward is damped hard.
        Double3 aDown = GasGiantAtmosphere.Acceleration(g, below2, up * -20.0, 1.0);
        Assert.Greater(aDown.Dot(up), out2, "drag fights the sinking");
    }
}
