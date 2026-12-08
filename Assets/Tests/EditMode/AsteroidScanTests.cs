using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The hyperdrive's look at the generator's asteroids along its path: only what is really in the way stops it.</summary>
public class AsteroidScanTests
{
    const long Seed = 12345L;
    static readonly Double3 Forward = new Double3(0, 0, 1);

    /// <summary>The first asteroid of the home field's sectors, and its sector.</summary>
    static GeneratedAsteroid SampleRock(out Long3 sector)
    {
        GalaxyField field = GalaxyLayout.FieldOfCell(Seed, Long3.Zero);
        var generator = new AsteroidGenerator(Seed);
        for (long dx = -1; dx <= 1; dx++)
            for (long dy = -1; dy <= 1; dy++)
                for (long dz = -1; dz <= 1; dz++)
                {
                    sector = field.Centre.Sector + new Long3(dx, dy, dz);
                    GeneratedAsteroid[] rocks = generator.Generate(sector);
                    if (rocks.Length > 0) return rocks[rocks.Length / 2];
                }
        Assert.Fail("the home field has no asteroids");
        sector = Long3.Zero;
        return default;
    }

    /// <summary>A scan that knows only this one asteroid (everything else is empty), and where the path starts for a straight run at it.</summary>
    static AsteroidScan LoneRock(GeneratedAsteroid rock, Long3 sector, WorldRecords records)
    {
        var scan = new AsteroidScan(Seed, records);
        scan.Supply(sector, new[] { rock });
        return scan;
    }

    static LockVerdict Look(AsteroidScan scan, GalacticPosition from, Double3 dir, double lookahead, List<Long3> missing = null)
        => scan.Look(from, dir, lookahead, 0.0, missing, out double at);

    static void FillEmpty(AsteroidScan scan, GalacticPosition from, Double3 dir, double length, Long3 except)
    {
        var tube = new List<(Long3 sector, double along)>();
        AsteroidScan.SectorsAlong(from, dir, length, AsteroidScan.MaxClearance, tube);
        foreach ((Long3 s, double along) in tube) if (s != except && !scan.Has(s)) scan.Supply(s, new GeneratedAsteroid[0]);
    }

    // ------------------------------------------------------------------ the rule

    [Test]
    public void ClearanceGrowsWithTheAsteroidsSize()
    {
        Assert.AreEqual(AsteroidScan.ClearanceBase + AsteroidScan.ClearanceScale * 10.0, AsteroidScan.Clearance(10.0), 1e-9);
        Assert.Greater(AsteroidScan.Clearance(30.0), AsteroidScan.Clearance(5.0));
    }

    [Test]
    public void AnAsteroidOnTheLineStopsItAtItsClearanceFromTheSurface()
    {
        var rock = new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 2000)), 20.0, AsteroidScan.Clearance(20.0), LockKind.Asteroid);
        double entry = AsteroidScan.PathEntry(rock, GalacticPosition.Zero, Forward, 5000.0);
        Assert.AreEqual(2000.0 - 20.0 - AsteroidScan.Clearance(20.0), entry, 1e-6);
    }

    [Test]
    public void OneJustOffTheLineDoesNotStopIt_AndOneJustInsideTheClearanceDoes()
    {
        double clearance = AsteroidScan.Clearance(20.0), miss = 20.0 + clearance;
        LockZone Rock(double side) => new LockZone(GalacticPosition.FromMetres(new Double3(side, 0, 2000)), 20.0, clearance, LockKind.Asteroid);
        Assert.IsTrue(double.IsPositiveInfinity(AsteroidScan.PathEntry(Rock(miss + 1.0), GalacticPosition.Zero, Forward, 5000.0)), "just wide of the clearance");
        Assert.IsFalse(double.IsPositiveInfinity(AsteroidScan.PathEntry(Rock(miss - 1.0), GalacticPosition.Zero, Forward, 5000.0)), "just inside it");
    }

    [Test]
    public void OneBeyondTheLookaheadOrBehindDoesNotCount()
    {
        var ahead = new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, 2000)), 20.0, 80.0, LockKind.Asteroid);
        var behind = new LockZone(GalacticPosition.FromMetres(new Double3(0, 0, -2000)), 20.0, 80.0, LockKind.Asteroid);
        Assert.IsTrue(double.IsPositiveInfinity(AsteroidScan.PathEntry(ahead, GalacticPosition.Zero, Forward, 1000.0)));
        Assert.IsTrue(double.IsPositiveInfinity(AsteroidScan.PathEntry(behind, GalacticPosition.Zero, Forward, 5000.0)));
    }

    [Test]
    public void InsideTheClearanceYouMayFlyAwayOrPast_ButNotAtIt()
    {
        double clearance = 100.0;
        // The ship is 60 m from the rock's surface (inside the clearance), the rock 80 m to the right.
        var rock = new LockZone(GalacticPosition.FromMetres(new Double3(80, 0, 0)), 20.0, clearance, LockKind.Asteroid);
        Assert.IsTrue(double.IsPositiveInfinity(AsteroidScan.PathEntry(rock, GalacticPosition.Zero, new Double3(-1, 0, 0), 5000.0)), "away");
        Assert.IsTrue(double.IsPositiveInfinity(AsteroidScan.PathEntry(rock, GalacticPosition.Zero, new Double3(0, 0, 1), 5000.0)), "abeam");

        Assert.AreEqual(0.0, AsteroidScan.PathEntry(rock, GalacticPosition.Zero, new Double3(1, 0, 0), 5000.0), "straight at it");
    }

    // ------------------------------------------------------------------ the data

    [Test]
    public void ARealAsteroidOnTheLineStopsItAtTheRightDistance_AndOneBesideTheLineDoesNot()
    {
        GeneratedAsteroid rock = SampleRock(out Long3 sector);
        double clearance = AsteroidScan.Clearance(rock.BoundingRadius);
        Double3 dir = new Double3(1, 2, 3).Normalized;
        GalacticPosition start = rock.Position - dir * 1500.0;
        AsteroidScan scan = LoneRock(rock, sector, null);
        FillEmpty(scan, start, dir, 2000.0, sector);
        LockVerdict hit = Look(scan, start, dir, 2000.0);
        Assert.IsTrue(hit.Locked);
        Assert.AreEqual(LockKind.Asteroid, hit.Kind);
        Assert.AreEqual(1500.0 - rock.BoundingRadius - clearance, hit.Distance, 1e-3);
        Assert.AreEqual(1500.0 - rock.BoundingRadius, hit.Surface, 1e-3, "the player is told the distance to its surface");

        // Aim to pass it to one side, just wider than the clearance.
        Double3 side = dir.Dot(new Double3(0, 1, 0)) > 0.9 ? new Double3(1, 0, 0) : new Double3(0, 1, 0);
        Double3 perp = (side - dir * side.Dot(dir)).Normalized;
        double miss = rock.BoundingRadius + clearance + 2.0;
        GalacticPosition offStart = start + perp * miss;
        Assert.IsFalse(Look(scan, offStart, dir, 2000.0).Locked, "passes clear");
        Assert.IsTrue(Look(scan, start + perp * (miss - 4.0), dir, 2000.0).Locked, "grazes the clearance");
    }

    [Test]
    public void AnAsteroidUsedUpIsGone_AndAMovedOneIsWhereItsRecordSays()
    {
        GeneratedAsteroid rock = SampleRock(out Long3 sector);
        var records = new WorldRecords(Seed);
        AsteroidScan scan = LoneRock(rock, sector, records);
        Double3 dir = new Double3(0, 0, 1);
        GalacticPosition start = rock.Position - dir * 1000.0;
        FillEmpty(scan, start, dir, 1500.0, sector);
        Assert.IsTrue(Look(scan, start, dir, 1500.0).Locked);

        // Moved: the record puts it 500 m aside, so the old line is clear.
        var moved = new BodyRecord { Id = rock.Id, Position = rock.Position + new Double3(500, 0, 0), Spec = rock.ToSpec() };
        records.Put(moved);
        FillEmpty(scan, start, dir, 1500.0, sector);
        FillEmpty(scan, start + new Double3(500, 0, 0), dir, 1500.0, sector);
        Assert.IsFalse(Look(scan, start, dir, 1500.0).Locked, "not where it was generated");
        Assert.IsTrue(Look(scan, start + new Double3(500, 0, 0), dir, 1500.0).Locked, "where the record puts it");

        records.Consume(rock.Id);
        FillEmpty(scan, start, dir, 1500.0, sector);
        Assert.IsFalse(Look(scan, start + new Double3(500, 0, 0), dir, 1500.0).Locked, "used up");
    }

    [Test]
    public void SectorsNotScannedYetAreListedNearestFirst_AndOpenSpaceNeedsNoGenerating()
    {
        var scan = new AsteroidScan(Seed, null);
        var missing = new List<Long3>();
        LockVerdict v = scan.Look(GalacticPosition.Zero, new Double3(1, 0, 0), 3000.0, 6000.0, missing, out double at);
        Assert.IsFalse(v.Locked);
        Assert.Greater(missing.Count, 2);
        Assert.AreEqual(Long3.Zero, missing[0]);
        Assert.Less(at, 1.0, "the sector it starts in is the first");
        for (int i = 1; i < missing.Count; i++) Assert.GreaterOrEqual(missing[i].X, missing[i - 1].X);

        foreach (Long3 s in missing) scan.Supply(s, new GeneratedAsteroid[0]);
        missing.Clear();
        scan.Look(GalacticPosition.Zero, new Double3(1, 0, 0), 3000.0, 6000.0, missing, out at);
        Assert.AreEqual(0, missing.Count);
        Assert.IsTrue(double.IsPositiveInfinity(at));

        // A sector of a void field cell is known without generating.
        var fresh = new AsteroidScan(Seed, null);
        Long3 voidSector = default;
        bool found = false;
        for (long x = 7; x < 400 && !found; x += 7)
            if (GalaxyLayout.FieldOfCell(Seed, GalaxyLayout.CellOf(new Long3(x, 0, 0))) == null) { voidSector = new Long3(x, 0, 0); found = true; }
        Assert.IsTrue(found);
        Assert.IsTrue(fresh.MarkVoid(voidSector));
        Assert.IsTrue(fresh.Has(voidSector));
        Assert.IsFalse(fresh.MarkVoid(GalaxyLayout.FieldOfCell(Seed, Long3.Zero).Centre.Sector), "a field's sector must be generated");
    }

    [Test]
    public void ThePathsSectorsFollowTheLineAndItsThickness()
    {
        var found = new List<(Long3 sector, double along)>();
        AsteroidScan.SectorsAlong(GalacticPosition.Zero, new Double3(1, 0, 0), 5000.0, 200.0, found);
        var xs = new HashSet<long>();
        foreach ((Long3 s, double along) in found)
        {
            Assert.AreEqual(0, s.Y);
            Assert.AreEqual(0, s.Z);
            xs.Add(s.X);
        }
        for (long x = 0; x <= 2; x++) Assert.IsTrue(xs.Contains(x), "sector " + x);
        Assert.IsFalse(xs.Contains(4));
        for (int i = 1; i < found.Count; i++) Assert.GreaterOrEqual(found[i].along, found[i - 1].along);

        // Along a sector's edge the line touches both sides.
        var edge = new List<(Long3 sector, double along)>();
        AsteroidScan.SectorsAlong(GalacticPosition.FromMetres(new Double3(0, 999, 0)), new Double3(1, 0, 0), 100.0, 200.0, edge);
        bool upper = false;
        foreach ((Long3 s, double along) in edge) if (s.Y == 1) upper = true;
        Assert.IsTrue(upper);
    }
}
