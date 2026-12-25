using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

/// <summary>Solar systems (SolarSystem, SolarSystems): what is in one, that nothing touches anything else, and that galaxies made before them are left alone.</summary>
public class SolarSystemTests
{
    static readonly long[] Seeds = { SolarSystems.NewSeed(1), SolarSystems.NewSeed(987654321), SolarSystems.NewSeed(-77) };

    static IEnumerable<SolarSystem> Some(long seed, int reach = 1)
    {
        for (long x = -reach; x <= reach; x++)
            for (long y = -reach; y <= reach; y++)
                for (long z = -reach; z <= reach; z++) yield return new SolarSystem(seed, new Long3(x, y, z));
    }

    static double Apart(GalacticPosition a, GalacticPosition b) => GalacticPosition.Distance(a, b);

    [Test]
    public void OnlyMarkedSeedsHaveThem()
    {
        var rng = new Rng(5);
        for (int i = 0; i < 2000; i++)
        {
            long any = unchecked((long)rng.NextULong());
            Assert.IsTrue(SolarSystems.Uses(SolarSystems.NewSeed(any)));
            Assert.AreNotEqual(0L, SolarSystems.NewSeed(any));
            Assert.IsFalse(SolarSystems.Uses(any));
        }
        Assert.AreNotEqual(SolarSystems.NewSeed(1), SolarSystems.NewSeed(2));
        Assert.IsFalse(SolarSystems.Uses(20260701));
    }

    [Test]
    public void HomeIsAsItAlwaysWasAndItsSystemHasEverything()
    {
        for (int i = 0; i < 60; i++)
        {
            long seed = SolarSystems.NewSeed(i * 7919);
            var home = new SolarSystem(seed, Long3.Zero);
            Assert.AreEqual(StarKind.Yellow, home.Star.Kind);
            Assert.AreEqual(Long3.Zero, home.Star.Cell);
            double surface = Apart(home.Star.Centre, GalacticPosition.Zero) - home.Star.Radius;
            Assert.That(surface, Is.InRange(StarLayout.HomeMinSurface - 1.0, StarLayout.HomeMaxSurface + 1.0));

            var layout = new BigBodyLayout(seed);
            Assert.IsTrue(layout.HomePlanet(out GeneratedAsteroid planet), "seed " + i);
            Assert.That((planet.Position - GalacticPosition.Zero).Length, Is.InRange(BigBodyLayout.HomeMinDistance, BigBodyLayout.HomeMaxDistance));
            int moons = 0;
            foreach (GeneratedAsteroid b in layout.BodiesOfCell(Long3.Zero)) if (BigBodyLayout.KindOf(b.Mass) == BigBodyKind.Moon) moons++;
            Assert.AreEqual(1, moons, "the home moon");

            bool belt = false, hydrogen = false, ice = false;
            foreach (SystemLane lane in home.Lanes) if (lane.Belt != null) belt = true;
            foreach (GasGiant g in home.Giants) { if (g.Kind == GasGiantKind.Hydrogen) hydrogen = true; else ice = true; }
            Assert.IsTrue(belt && hydrogen && ice, $"seed {i}: belt {belt}, Hydrogen giant {hydrogen}, Ice giant {ice}");
            Assert.IsNotNull(GalaxyLayout.FieldOfCell(seed, Long3.Zero), "the home field");
        }
    }

    [Test]
    public void LanesNeverOverlapAndEverythingIsInItsLaneAndItsCell()
    {
        foreach (long seed in Seeds)
            foreach (SolarSystem s in Some(seed))
            {
                double half = SolarSystems.CellSize * 0.5;
                GalacticPosition middle = SolarSystems.CentreOf(s.Cell);
                double inside = s.Star != null ? s.Star.ClearRadius : 0.0;
                foreach (SystemLane lane in s.Lanes)
                {
                    bool homes = s.Cell == Long3.Zero && Math.Abs(lane.Radius - Apart(s.Bodies[0].Position, s.Centre)) < 1.0; // home is where it always was, near its sun or not
                    if (!homes) Assert.That(lane.Radius - lane.HalfWidth, Is.GreaterThanOrEqualTo(inside), $"{s.Cell} lane at {lane.Radius:0}");
                    inside = lane.Radius + lane.HalfWidth;
                    if (lane.Belt == null) continue;
                    Double3 up = SolarSystem.Cross(lane.U, lane.V);
                    foreach (FieldLobe lobe in lane.Belt.Lobes)
                    {
                        double high = lobe.Offset.Dot(up), across = (lobe.Offset - up * high).Length;
                        Assert.That(Math.Abs(across - lane.Radius) + lobe.Radius, Is.LessThanOrEqualTo(AsteroidBelt.HalfWidth + 1.0));
                        Assert.That(Math.Abs(high) + lobe.Radius, Is.LessThanOrEqualTo(AsteroidBelt.HalfThickness + 1.0));
                        Assert.That((s.Centre + lobe.Offset - middle).MaxAbs + lobe.Radius, Is.LessThan(half));
                    }
                }
                foreach (GeneratedAsteroid b in s.Bodies)
                {
                    Assert.That((b.Position - middle).MaxAbs + b.BoundingRadius, Is.LessThan(half - 7000.0));
                    if (s.Star == null) continue;
                    double r = Apart(b.Position, s.Centre);
                    Assert.IsTrue(Array.Exists(s.Lanes, l => l.Belt == null && Math.Abs(l.Radius - r) + b.BoundingRadius <= l.HalfWidth), $"{s.Cell}: {b.Id} at {r:0} is in no lane");
                }
                foreach (GasGiant g in s.Giants) Assert.That((g.Centre - middle).MaxAbs + g.ClearRadius, Is.LessThan(half));
            }
    }

    [Test]
    public void NothingTouchesAnythingAndEveryMoonHasItsPlanet()
    {
        int moons = 0, planets = 0, ofGiants = 0;
        foreach (long seed in Seeds)
            foreach (SolarSystem s in Some(seed))
            {
                GeneratedAsteroid[] all = s.Bodies;
                for (int i = 0; i < all.Length; i++)
                {
                    GeneratedAsteroid a = all[i];
                    if (s.Star != null) Assert.That(Apart(a.Position, s.Star.Centre), Is.GreaterThan(s.Star.ClearRadius + a.BoundingRadius));
                    foreach (GasGiant g in s.Giants) Assert.That(Apart(a.Position, g.Centre), Is.GreaterThan(g.ClearRadius + a.BoundingRadius));
                    for (int j = i + 1; j < all.Length; j++)
                        Assert.That(Apart(a.Position, all[j].Position) - a.BoundingRadius - all[j].BoundingRadius, Is.GreaterThan(500.0), $"{s.Cell}: {a.Id} and {all[j].Id}");
                    if (BigBodyLayout.KindOf(a.Mass) == BigBodyKind.Planet) { planets++; continue; }
                    moons++;
                    double nearest = double.MaxValue;
                    foreach (GeneratedAsteroid p in all) if (BigBodyLayout.KindOf(p.Mass) == BigBodyKind.Planet) nearest = Math.Min(nearest, Apart(a.Position, p.Position) - p.BoundingRadius);
                    if (nearest <= SolarSystem.PlanetHalf) continue;
                    foreach (GasGiant g in s.Giants) nearest = Math.Min(nearest, Apart(a.Position, g.Centre) - g.ClearRadius);
                    Assert.That(nearest, Is.LessThanOrEqualTo(SolarSystem.GiantMoonReach), $"{s.Cell}: {a.Id} is round nothing");
                    ofGiants++;
                }
            }
        Assert.That(planets, Is.GreaterThan(81));
        Assert.That(moons, Is.GreaterThan(planets));
        Assert.That(ofGiants, Is.GreaterThan(81));
    }

    [Test]
    public void IdsAreUniqueAndEveryLookupFindsTheSameThings()
    {
        long seed = Seeds[0];
        var stars = new StarLayout(seed);
        var giants = new GasGiantLayout(seed);
        var bodies = new BigBodyLayout(seed);
        var bodyIds = new HashSet<BodyId>();
        var skyIds = new HashSet<long>();
        var found = new List<GasGiant>();
        var near = new List<GeneratedAsteroid>();
        foreach (SolarSystem s in Some(seed))
        {
            foreach (GeneratedAsteroid b in s.Bodies)
            {
                Assert.IsTrue(bodyIds.Add(b.Id), b.Id.Key);
                Assert.IsTrue(BigBodyLayout.IsBigId(b.Id));
                Assert.IsTrue(Array.Exists(bodies.BodiesOfCell(BigBodyLayout.CellOf(b.Position)), o => o.Id == b.Id && o.Position == b.Position && o.Mass == b.Mass));
                near.Clear();
                bodies.Around(b.Position, 2, near);
                Assert.IsTrue(near.Exists(o => o.Id == b.Id));
            }
            if (s.Star != null)
            {
                Assert.IsTrue(skyIds.Add(s.Star.Id));
                Assert.IsTrue(StarLayout.IsStarId(s.Star.Id));
                Assert.AreEqual(StarLayout.CellOf(s.Star.Centre), s.Star.Cell);
                Assert.AreEqual(s.Star, stars.InCell(s.Star.Cell));
                Assert.AreEqual(s.Star, stars.Nearest(s.Centre + new Double3(100000.0, 0, 0)));
                Assert.IsFalse(StarLayout.IsClear(seed, s.Star.Centre, 1.0));
                Assert.IsFalse(StarKeepOut.IsClear(seed, s.Star.Centre + new Double3(s.Star.ClearRadius + 90.0, 0, 0), 100.0));
            }
            foreach (GasGiant g in s.Giants)
            {
                Assert.IsTrue(skyIds.Add(g.Id));
                Assert.IsTrue(GasGiantLayout.IsGiantId(g.Id));
                Assert.AreEqual(g, giants.Nearest(g.Centre));
                Assert.IsFalse(GiantKeepOut.IsClear(seed, g.Centre + new Double3(0, g.ClearRadius + 90.0, 0), 100.0));
                found.Clear();
                giants.GiantsNear(g.Centre + new Double3(0, 0, 50000.0), 50000.0, found);
                Assert.Contains(g, found);
            }
        }
    }

    [Test]
    public void TheSameSeedGivesTheSameSystem()
    {
        var cell = new Long3(1, 0, -1);
        string a = Describe(new SolarSystem(Seeds[1], cell)), b = Describe(new SolarSystem(Seeds[1], cell));
        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, Describe(new SolarSystem(Seeds[2], cell)));
    }

    /// <summary>If this changes, things move in every save made in a galaxy with solar systems.</summary>
    [Test]
    public void TheSystemsAreTheSameAsBefore()
    {
        ulong all = 1;
        foreach (SolarSystem s in Some(Seeds[0]))
            foreach (char c in Describe(s)) all = SeedHash.Combine(all, c);
        Assert.AreEqual("3f7c076f0a9cf35f", all.ToString("x16"));
    }

    [Test]
    public void FieldsKeepClearOfPlanetsAndTheBeltIsMadeOfAsteroids()
    {
        foreach (long seed in Seeds)
        {
            var home = SolarSystems.Of(seed, Long3.Zero);
            int belts = 0, fields = 0;
            for (long x = -9; x <= 9; x++)
                for (long y = -9; y <= 9; y++)
                    for (long z = -9; z <= 9; z++)
                    {
                        var cell = new Long3(x, y, z);
                        GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
                        if (field == null) continue;
                        if (field.IsBelt) belts++; else fields++;
                        foreach (GeneratedAsteroid b in home.Bodies)
                            foreach (FieldLobe lobe in field.Lobes)
                                Assert.That(Apart(field.Centre + lobe.Offset, b.Position), Is.GreaterThan(lobe.Radius + b.BoundingRadius + 100.0), $"{cell} {b.Id}");
                    }
            Assert.That(belts, Is.GreaterThan(15), "field cells with a stretch of the belt");
            Assert.That(fields, Is.InRange(4000, 5200), "scattered fields: about seven cells in ten");
        }
    }

    [Test]
    public void TheBeltGoesOnAcrossCellsWithTheUsualGaps()
    {
        long seed = Seeds[0];
        SolarSystem home = SolarSystems.Of(seed, Long3.Zero);
        AsteroidBelt belt = Array.Find(home.Lanes, l => l.Belt != null).Belt;
        // A clump that lies across two field cells.
        FieldLobe over = Array.Find(belt.Lobes, l =>
        {
            GalacticPosition at = home.Centre + l.Offset;
            return BigBodyLayout.CellOf(at) != BigBodyLayout.CellOf(at + new Double3(l.Radius * 0.4, 0, 0));
        });
        Assert.That(over.Radius, Is.GreaterThan(0.0));
        GalacticPosition middle = home.Centre + over.Offset;
        var generator = new AsteroidGenerator(seed);
        var rocks = new List<GeneratedAsteroid>();
        for (long x = -1; x <= 1; x++)
            for (long y = -1; y <= 1; y++)
                for (long z = -1; z <= 1; z++)
                    foreach (GeneratedAsteroid a in generator.Generate(middle.Sector + new Long3(x, y, z)))
                        if (Apart(a.Position, middle) < over.Radius) rocks.Add(a);
        Assert.That(rocks.Count, Is.GreaterThan(50));
        var cells = new HashSet<Long3>();
        for (int i = 0; i < rocks.Count; i++)
        {
            cells.Add(GalaxyLayout.CellOf(rocks[i].Position.Sector));
            for (int j = i + 1; j < rocks.Count; j++)
                Assert.That(Apart(rocks[i].Position, rocks[j].Position) - rocks[i].BoundingRadius - rocks[j].BoundingRadius, Is.GreaterThanOrEqualTo(GalaxyRules.MinGap - 0.01));
        }
        Assert.That(cells.Count, Is.GreaterThan(1), "rocks on both sides of the wall between the cells");
    }

    [Test]
    public void StationsAreStillFoundAndClearOfEverything()
    {
        long seed = Seeds[0];
        var stations = new List<GeneratedStation>();
        new StationLayout(seed).WithinAll(GalacticPosition.Zero, 250000.0, stations);
        Assert.That(stations.Count, Is.GreaterThan(8));
        foreach (GeneratedStation s in stations)
        {
            Assert.IsTrue(StarKeepOut.IsClear(seed, s.Position, StationLayout.GiantClearance - 1.0));
            foreach (GeneratedAsteroid b in SolarSystems.At(seed, s.Position).Bodies)
                Assert.That(Apart(b.Position, s.Position) - b.BoundingRadius, Is.GreaterThan(StationLayout.BodyClearance - 1.0));
        }
    }

    [Test]
    public void CometsKnowNearStarsEdgesAndEmptySpace()
    {
        SolarSystem home = SolarSystems.Of(Seeds[0], Long3.Zero);
        Double3 way = home.Up;
        Assert.AreEqual(CometPlace.NearStar, CometRules.PlaceAt(Seeds[0], home.Centre + way * (home.Star.Radius + 20000.0)));
        Assert.AreEqual(CometPlace.Between, CometRules.PlaceAt(Seeds[0], home.Centre + way * (home.Edge * 0.5)));
        Assert.AreEqual(CometPlace.SystemEdge, CometRules.PlaceAt(Seeds[0], home.Centre + way * (home.Edge * 0.9)));
    }

    static string Describe(SolarSystem s)
    {
        var sb = new StringBuilder();
        sb.Append(s.Cell).Append(' ').Append(s.Star != null ? $"{s.Star.KindName} r {s.Star.Radius:0} clear {s.Star.ClearRadius / 1000.0:0.0}" : "no star").Append(", edge ").Append((s.Edge / 1000.0).ToString("0"));
        foreach (SystemLane l in s.Lanes) sb.Append($" | {l.Kind} {l.Radius / 1000.0:0.0}{(l.Belt != null ? " x" + l.Belt.Lobes.Length : "")}");
        foreach (GasGiant g in s.Giants) sb.Append($" | {g.KindName} {g.Radius:0} at {g.Centre}");
        foreach (GeneratedAsteroid b in s.Bodies) sb.Append($" | {b.Id} {b.Mass:0} {b.Position}");
        return sb.ToString();
    }
}
