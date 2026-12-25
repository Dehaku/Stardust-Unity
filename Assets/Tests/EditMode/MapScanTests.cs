using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>The map's scan range (MapScanRules) and what a sweep of a galaxy with solar systems keeps, and pointing at bodies in flight (SkyPick).</summary>
public class MapScanTests
{
    static readonly long[] Seeds = { SolarSystems.NewSeed(1), SolarSystems.NewSeed(987654321), SolarSystems.NewSeed(-77) };

    static List<GeneratedAsteroid> Sweep(long seed, GalacticPosition at, double range, out int systems)
    {
        var sweep = new BodySweep(new BigBodyLayout(seed));
        sweep.Restart(at, range);
        systems = sweep.CellsTotal;
        var into = new List<GeneratedAsteroid>();
        for (int guard = 0; guard < 10000; guard++) if (sweep.Step(1, into)) return into;
        Assert.Fail("sweep never completed");
        return into;
    }

    // ---- the slider

    [Test]
    public void TheRangeIsKeptOnTheSlider()
    {
        Assert.AreEqual(50f, MapScanRules.Fit(3f, true));
        Assert.AreEqual(1200f, MapScanRules.Fit(9999f, true));
        Assert.AreEqual(800f, MapScanRules.Fit(9999f, false));
        Assert.AreEqual(340f, MapScanRules.Fit(343f, false));
        Assert.AreEqual(400f, MapScanRules.Fit(float.NaN, true));
    }

    [Test]
    public void ASavedRangeIsReadForItsKindOfGalaxy()
    {
        Assert.AreEqual(400f, MapScanRules.FirstKm(true, -1f, -1f), "the default");
        Assert.AreEqual(100f, MapScanRules.FirstKm(false, -1f, -1f), "the default");
        Assert.AreEqual(400f, MapScanRules.FirstKm(true, -1f, 100f), "an older galaxy's range is not one for systems");
        Assert.AreEqual(560f, MapScanRules.FirstKm(true, -1f, 560f), "one picked before the two were apart");
        Assert.AreEqual(50f, MapScanRules.FirstKm(true, 50f, 560f));
        Assert.AreEqual(800f, MapScanRules.FirstKm(false, 1200f, 2000f));
        Assert.AreEqual(100f, MapScanRules.FirstKm(false, 1200f, -1f));
    }

    [Test]
    public void TheGridAndRulersNeverCrowd()
    {
        for (float km = MapScanRules.LeastKm; km <= MapScanRules.MostSystemKm; km += MapScanRules.StepKm)
        {
            Assert.That(2f * km / MapScanRules.GridKm(km), Is.InRange(8f, 27f), km + " km");
            Assert.That(2f * km / MapScanRules.TickKm(km), Is.InRange(2f, 13f), km + " km");
        }
    }

    [Test]
    public void TheWholeRangeFitsTheView()
    {
        // Half the height of what a 50 degree eye sees at the map's centre, from as far off as it goes.
        double half = MapCamera.MaxDistance * Math.Tan(25.0 * Math.PI / 180.0);
        Assert.Greater(half, MapScanRules.MostSystemKm * 1000.0);
    }

    // ---- the system the map is on

    [Test]
    public void TheSystemTheMapIsOnIsAlwaysWhole()
    {
        foreach (long seed in Seeds)
        {
            SolarSystem home = SolarSystems.Of(seed, Long3.Zero);
            foreach (GalacticPosition at in new[] { GalacticPosition.Zero, home.Centre + home.Up * 150000.0 })
            {
                List<GeneratedAsteroid> got = Sweep(seed, at, MapScanRules.LeastKm * 1000.0, out _);
                var ids = new HashSet<BodyId>(got.Select(b => b.Id));
                foreach (GeneratedAsteroid b in home.Bodies) Assert.IsTrue(ids.Contains(b.Id), b.Id + " of the system");
                Assert.AreEqual(got.Count, ids.Count, "none twice");

                var stars = new List<Star>();
                MapQuery.StarsWithin(new StarLayout(seed), at, MapScanRules.LeastKm * 1000.0, stars, true);
                Assert.Contains(home.Star, stars);
                foreach (GasGiant g in home.Giants) Assert.IsTrue(MapScanRules.Shows(g.Centre, at, MapScanRules.LeastKm * 1000.0, true));
            }
        }
        Assert.IsFalse(MapScanRules.Shows(GalacticPosition.Zero + new Double3(60000, 0, 0), GalacticPosition.Zero, 50000.0, false), "an older galaxy has no system to show");
    }

    // ---- what a long range costs

    [Test]
    public void ALongRangeKeepsAFewThousandBodiesAtTheMost()
    {
        foreach (long seed in Seeds)
        {
            double range = MapScanRules.MostSystemKm * 1000.0;
            List<GeneratedAsteroid> got = Sweep(seed, GalacticPosition.Zero, range, out int systems);
            Assert.Less(systems, 300);
            Assert.Less(systems, SolarSystems.MaxKept, "they must all fit in what is kept");
            Assert.That(got.Count, Is.InRange(500, 4000));
            foreach (GeneratedAsteroid b in got)
                Assert.LessOrEqual(GalacticPosition.Distance(b.Position, GalacticPosition.Zero), range);
        }
    }

    [Test]
    public void WithinFindsWhatNearFindsWhereItCounts()
    {
        long seed = Seeds[1];
        var at = GalacticPosition.FromMetres(new Double3(151000, -90000, 20000));
        const double range = 700000.0;
        var near = new List<SolarSystem>(); var within = new List<SolarSystem>();
        SolarSystems.Near(seed, at, range, near);
        SolarSystems.Within(seed, at, range, within);
        Assert.AreEqual(SolarSystems.CellOf(at), within[0].Cell);
        Assert.Less(within.Count, near.Count);
        CollectionAssert.AreEquivalent(near.Where(s => SolarSystems.GapTo(s.Cell, at) <= range).Select(s => s.Cell).ToList(), within.Select(s => s.Cell).ToList());
        foreach (SolarSystem s in near)
            if (!within.Contains(s))
            {
                if (s.Star != null) Assert.Greater(GalacticPosition.Distance(s.Star.Centre, at), range);
                foreach (GasGiant g in s.Giants) Assert.Greater(GalacticPosition.Distance(g.Centre, at) - g.Radius, range);
                foreach (GeneratedAsteroid b in s.Bodies) Assert.Greater(GalacticPosition.Distance(b.Position, at), range);
            }
    }

    [Test]
    public void ABeltIsStrungOnlyWhenAskedFor()
    {
        var system = new SolarSystem(Seeds[2], Long3.Zero);
        AsteroidBelt belt = system.Lanes.First(l => l.Belt != null).Belt;
        Assert.IsFalse(belt.Strung);
        FieldLobe[] first = belt.Lobes;
        Assert.IsTrue(belt.Strung);
        Assert.Greater(first.Length, 100);
        Assert.AreSame(first, belt.Lobes);
        FieldLobe[] again = new SolarSystem(Seeds[2], Long3.Zero).Lanes.First(l => l.Belt != null).Belt.Lobes;
        Assert.AreEqual(first.Length, again.Length);
        for (int i = 0; i < first.Length; i++) { Assert.AreEqual(first[i].Offset, again[i].Offset); Assert.AreEqual(first[i].Radius, again[i].Radius); }
    }

    [Test]
    public void LinksAreTheThreeNearest()
    {
        var stars = new List<Star>();
        MapQuery.StarsWithin(new StarLayout(20260701), GalacticPosition.Zero, 500000.0, stars);
        Assert.Greater(stars.Count, 50);
        var got = new List<(int a, int b)>();
        MapQuery.Links(stars, got);
        var wanted = new HashSet<(int, int)>();
        for (int i = 0; i < stars.Count; i++)
            foreach (int j in Enumerable.Range(0, stars.Count).Where(j => j != i && GalacticPosition.Distance(stars[i].Centre, stars[j].Centre) <= MapQuery.LinkMaxLength)
                         .OrderBy(j => GalacticPosition.Distance(stars[i].Centre, stars[j].Centre)).Take(MapQuery.LinksPerStar))
                wanted.Add((Math.Min(i, j), Math.Max(i, j)));
        CollectionAssert.AreEqual(wanted.OrderBy(p => p.Item1).ThenBy(p => p.Item2).ToList(), got);
    }

    // ---- pointing at bodies in flight

    const double Pixel = 0.001; // a radian over a thousand pixels, about a 60 degree view of 1080

    /// <summary>A SkyPick looking straight ahead that remembers which was best.</summary>
    sealed class Look
    {
        SkyPick pick = new SkyPick(new Double3(0, 0, 1), Pixel);
        public int Best = -1;
        public bool On => pick.On;
        public double Distance => pick.Distance;
        public void Offer(int id, Double3 at, double radius, bool exact = true) { if (pick.Offer(at, radius, exact)) Best = id; }
        public void OfferHit(int id, double distance) { if (pick.OfferHit(distance)) Best = id; }
    }

    static Look Ahead() => new Look();

    [Test]
    public void TheNearestBodyUnderThePointerWins()
    {
        Look pick = Ahead();
        pick.Offer(1, new Double3(0, 0, 100000), 5000);
        pick.Offer(2, new Double3(100, 0, 4000), 300);
        pick.Offer(3, new Double3(0, 0, 900000), 80000);
        Assert.AreEqual(2, pick.Best);
        Assert.IsTrue(pick.On);
        Assert.AreEqual(new Double3(100, 0, 4000).Length - 300, pick.Distance, 1e-6);
    }

    [Test]
    public void ANearMissIsTakenOnlyWhenThePointerIsOnNothing()
    {
        Look pick = Ahead();
        pick.Offer(1, new Double3(5 * Pixel * 10000, 0, 10000), 10);   // five pixels off, a pixel in size
        Assert.AreEqual(1, pick.Best);
        Assert.IsFalse(pick.On);
        pick.Offer(2, new Double3(3 * Pixel * 50000, 0, 50000), 50);   // nearer to the pointer, though further away
        Assert.AreEqual(2, pick.Best);
        pick.Offer(3, new Double3(0, 0, 800000), 90000);               // a planet right behind
        Assert.AreEqual(3, pick.Best);
        pick.Offer(1, new Double3(5 * Pixel * 10000, 0, 10000), 10);
        Assert.AreEqual(3, pick.Best);
        Look wide = Ahead();
        wide.Offer(1, new Double3(20 * Pixel * 10000, 0, 10000), 10);
        Assert.AreEqual(-1, wide.Best, "twenty pixels off is not on it");
    }

    [Test]
    public void WhatCannotBeSeenOrIsRoundTheEyeIsNotPicked()
    {
        Look pick = Ahead();
        pick.Offer(1, new Double3(0, 0, 100000), 10);    // a fifth of a pixel across
        pick.Offer(2, new Double3(0, 0, -5000), 300);    // behind
        pick.Offer(3, new Double3(0, 0, 100), 5000);     // the eye is inside it
        Assert.AreEqual(-1, pick.Best);
    }

    [Test]
    public void ARockARaycastMissedIsNoMoreThanANearMiss()
    {
        Look pick = Ahead();
        pick.Offer(1, new Double3(0, 0, 500), 60, false); // the pointer passes a hollow in it
        Assert.AreEqual(1, pick.Best);
        Assert.IsFalse(pick.On);
        pick.OfferHit(2, 2000);
        Assert.AreEqual(2, pick.Best);
        pick.OfferHit(3, 9000);
        Assert.AreEqual(2, pick.Best);
    }
}
