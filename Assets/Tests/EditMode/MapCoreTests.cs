using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class MapCoreTests
{
    const long Seed = 20260701;

    static double Dot(Double3 a, Double3 b) => a.Dot(b);
    static Double3 Cross(Double3 a, Double3 b) => new Double3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    // ---- MapCamera ----

    [Test]
    public void TheCameraStaysOrthonormalAfterManyOrbitsIncludingRoll()
    {
        var cam = new MapCamera();
        var rng = new Random(5);
        for (int i = 0; i < 5000; i++)
            cam.Orbit(rng.NextDouble() * 40 - 20, rng.NextDouble() * 40 - 20, rng.NextDouble() * 20 - 10);
        Assert.AreEqual(1.0, cam.Forward.Length, 1e-9);
        Assert.AreEqual(1.0, cam.Up.Length, 1e-9);
        Assert.AreEqual(1.0, cam.Right.Length, 1e-9);
        Assert.AreEqual(0.0, Dot(cam.Forward, cam.Up), 1e-9);
        Assert.AreEqual(0.0, Dot(cam.Forward, cam.Right), 1e-9);
        Assert.AreEqual(0.0, Dot(cam.Up, cam.Right), 1e-9);
        Double3 r = Cross(cam.Up, cam.Forward);
        Assert.AreEqual(0.0, (r - cam.Right).Length, 1e-9);
    }

    [Test]
    public void ANewCameraLooksAlongZWithYUpAndXRight()
    {
        var cam = new MapCamera();
        Assert.AreEqual(0.0, (cam.Forward - new Double3(0, 0, 1)).Length, 1e-12);
        Assert.AreEqual(0.0, (cam.Up - new Double3(0, 1, 0)).Length, 1e-12);
        Assert.AreEqual(0.0, (cam.Right - new Double3(1, 0, 0)).Length, 1e-12);
        Assert.AreEqual(MapCamera.DefaultDistance, cam.Distance);
        Assert.AreEqual(GalacticPosition.Zero, cam.Centre);
    }

    [Test]
    public void YawTurnsTheViewAboutUpAndRollKeepsForward()
    {
        var cam = new MapCamera();
        cam.Orbit(90, 0);
        Assert.AreEqual(0.0, (cam.Forward - new Double3(1, 0, 0)).Length, 1e-9);
        Assert.AreEqual(0.0, (cam.Up - new Double3(0, 1, 0)).Length, 1e-9);
        Double3 f = cam.Forward;
        cam.Orbit(0, 0, 33);
        Assert.AreEqual(0.0, (cam.Forward - f).Length, 1e-9);
        Assert.AreEqual(Math.Cos(33 * Math.PI / 180), Dot(cam.Up, new Double3(0, 1, 0)), 1e-9);
    }

    [Test]
    public void TheEyeIsTheCentreBackedOffAlongTheView()
    {
        var cam = new MapCamera { Centre = GalacticPosition.FromMetres(new Double3(1234, -5678, 91011)), Distance = 300_000 };
        cam.Orbit(37, -21, 12);
        Double3 expected = new Double3(1234, -5678, 91011) - cam.Forward * 300_000;
        Assert.AreEqual(0.0, (cam.Eye - GalacticPosition.FromMetres(expected)).Length, 1e-6);
        Assert.AreEqual(300_000.0, GalacticPosition.Distance(cam.Eye, cam.Centre), 1e-6);
    }

    [Test]
    public void ZoomScalesDistanceByPointEightFivePerStepAndClamps()
    {
        var cam = new MapCamera();
        cam.Zoom(1);
        Assert.AreEqual(MapCamera.DefaultDistance * 0.85, cam.Distance, 1e-6);
        cam.Zoom(-1);
        Assert.AreEqual(MapCamera.DefaultDistance, cam.Distance, 1e-6);
        cam.Zoom(1000);
        Assert.AreEqual(MapCamera.MinDistance, cam.Distance);
        cam.Zoom(-1000);
        Assert.AreEqual(MapCamera.MaxDistance, cam.Distance);
        cam.Distance = 1;
        Assert.AreEqual(MapCamera.MinDistance, cam.Distance);
        cam.Distance = 1e12;
        Assert.AreEqual(MapCamera.MaxDistance, cam.Distance);
    }

    [Test]
    public void FlyMovesAlongTheViewAxesAtDistanceTimesPointNinePerSecond()
    {
        var cam = new MapCamera { Distance = 100_000 };
        cam.Orbit(30, 20, 10);
        cam.Fly(new Double3(1, 0, 0), 0.5, false);
        Assert.AreEqual(0.0, (cam.Centre - GalacticPosition.FromMetres(cam.Right * (100_000 * 0.9 * 0.5))).Length, 1e-6);

        var cam2 = new MapCamera { Distance = 100_000 };
        cam2.Orbit(-50, 15, 70);
        cam2.Fly(new Double3(0, 1, 1), 2.0, false);
        Double3 expected = (cam2.Up + cam2.Forward) * (100_000 * 0.9 * 2.0);
        Assert.AreEqual(0.0, (cam2.Centre - GalacticPosition.FromMetres(expected)).Length, 1e-6);
    }

    [Test]
    public void FastFlyIsFourTimesQuickerAndNeverUnderOneHundredThirtyKmPerSecond()
    {
        var cam = new MapCamera { Distance = 100_000 };    // 90 km/s slow, 360 km/s fast
        cam.Fly(new Double3(0, 0, 1), 1.0, true);
        Assert.AreEqual(360_000.0, GalacticPosition.Distance(cam.Centre, GalacticPosition.Zero), 1e-6);

        var close = new MapCamera { Distance = 2000 };     // 1.8 km/s slow, 7.2 km/s x4: the 130 km/s floor wins
        close.Fly(new Double3(0, 0, 1), 1.0, true);
        Assert.AreEqual(130_000.0, GalacticPosition.Distance(close.Centre, GalacticPosition.Zero), 1e-6);
    }

    [Test]
    public void FlyCancelsAGlideButAZeroInputDoesNot()
    {
        var cam = new MapCamera();
        cam.GlideTo(GalacticPosition.FromMetres(new Double3(500_000, 0, 0)));
        Assert.IsTrue(cam.Gliding);
        cam.Fly(Double3.Zero, 0.1, false);
        Assert.IsTrue(cam.Gliding);
        cam.Fly(new Double3(0, 0, 1), 0.1, false);
        Assert.IsFalse(cam.Gliding);
        GalacticPosition where = cam.Centre;
        cam.Step(0.5);
        Assert.AreEqual(where, cam.Centre);
    }

    [Test]
    public void AGlideArrivesOnTheGoalWithinAboutASecondAndStops()
    {
        var cam = new MapCamera();
        var goal = new GalacticPosition(new Long3(200, -300, 50), new Double3(10, 20, -30));
        cam.GlideTo(goal);
        double before = GalacticPosition.Distance(cam.Centre, goal);
        cam.Step(1.0 / 60);
        Assert.Less(GalacticPosition.Distance(cam.Centre, goal), before);
        Assert.IsTrue(cam.Gliding);
        int frames = 1;
        while (cam.Gliding && frames < 600) { cam.Step(1.0 / 60); frames++; }
        Assert.IsFalse(cam.Gliding);
        Assert.Less(frames, 120);
        Assert.AreEqual(goal, cam.Centre);
    }

    [Test]
    public void LookSetsTheOrientationNormalisedAndPerpendicular()
    {
        var cam = new MapCamera();
        cam.Look(new Double3(0, 0, 5), new Double3(0, 1, 1));
        Assert.AreEqual(0.0, (cam.Forward - new Double3(0, 0, 1)).Length, 1e-12);
        Assert.AreEqual(0.0, (cam.Up - new Double3(0, 1, 0)).Length, 1e-12);
        cam.Look(new Double3(0, 3, 0), new Double3(0, 9, 0));   // parallel: any perpendicular is fine
        Assert.AreEqual(1.0, cam.Up.Length, 1e-9);
        Assert.AreEqual(0.0, Dot(cam.Forward, cam.Up), 1e-9);
    }

    // ---- MapQuery ----

    [Test]
    public void StarsWithinReturnsEveryStarInRangeNearestFirst()
    {
        var layout = new StarLayout(Seed);
        var at = GalacticPosition.FromMetres(new Double3(30_000, -20_000, 10_000));
        const double range = 400_000;
        var found = new List<Star>();
        MapQuery.StarsWithin(layout, at, range, found);
        Assert.Greater(found.Count, 0);
        foreach (Star s in found) Assert.LessOrEqual(GalacticPosition.Distance(s.Centre, at), range);
        for (int i = 1; i < found.Count; i++)
            Assert.LessOrEqual(GalacticPosition.Distance(found[i - 1].Centre, at), GalacticPosition.Distance(found[i].Centre, at));

        // Brute force over a wider block of cells.
        var reference = new StarLayout(Seed);
        var expected = new HashSet<long>();
        for (long x = -8; x <= 8; x++)
            for (long y = -8; y <= 8; y++)
                for (long z = -8; z <= 8; z++)
                {
                    Star s = reference.InCell(new Long3(x, y, z));
                    if (s != null && GalacticPosition.Distance(s.Centre, at) <= range) expected.Add(s.Id);
                }
        CollectionAssert.AreEquivalent(expected, found.Select(s => s.Id).ToList());
    }

    [Test]
    public void StarsWithinReplacesTheListAndAZeroRangeFindsNothingFar()
    {
        var layout = new StarLayout(Seed);
        var list = new List<Star>();
        MapQuery.StarsWithin(layout, GalacticPosition.Zero, 300_000, list);
        int first = list.Count;
        MapQuery.StarsWithin(layout, GalacticPosition.Zero, 300_000, list);
        Assert.AreEqual(first, list.Count);
        MapQuery.StarsWithin(layout, GalacticPosition.Zero, 0, list);
        Assert.AreEqual(0, list.Count);
    }

    [Test]
    public void LinksHaveNoSelfLinksEachPairOnceAndNoneTooLong()
    {
        var stars = new List<Star>();
        MapQuery.StarsWithin(new StarLayout(Seed), GalacticPosition.Zero, 600_000, stars);
        var links = new List<(int a, int b)>();
        MapQuery.Links(stars, links);
        Assert.Greater(links.Count, 0);
        var seen = new HashSet<(int, int)>();
        foreach (var (a, b) in links)
        {
            Assert.AreNotEqual(a, b);
            Assert.Less(a, b);
            Assert.IsTrue(seen.Add((a, b)), "pair twice");
            Assert.LessOrEqual(GalacticPosition.Distance(stars[a].Centre, stars[b].Centre), MapQuery.LinkMaxLength);
        }
        Assert.LessOrEqual(links.Count, stars.Count * MapQuery.LinksPerStar);
    }

    [Test]
    public void EveryStarLinksToItsThreeNearestWithinTheMaxLength()
    {
        var stars = new List<Star>();
        MapQuery.StarsWithin(new StarLayout(Seed), GalacticPosition.Zero, 600_000, stars);
        var links = new List<(int a, int b)>();
        MapQuery.Links(stars, links);
        var set = new HashSet<(int, int)>(links);
        for (int i = 0; i < stars.Count; i++)
        {
            var nearest = Enumerable.Range(0, stars.Count).Where(j => j != i)
                .Select(j => (j, d: GalacticPosition.Distance(stars[i].Centre, stars[j].Centre)))
                .Where(t => t.d <= MapQuery.LinkMaxLength)
                .OrderBy(t => t.d).Take(MapQuery.LinksPerStar).ToList();
            foreach (var (j, _) in nearest) Assert.IsTrue(set.Contains((Math.Min(i, j), Math.Max(i, j))), $"star {i} to {j}");
        }
    }

    [Test]
    public void LinksOfOneOrNoStarsAreEmpty()
    {
        var links = new List<(int a, int b)> { (0, 1) };
        MapQuery.Links(new List<Star>(), links);
        Assert.AreEqual(0, links.Count);
        var one = new List<Star>();
        MapQuery.StarsWithin(new StarLayout(Seed), GalacticPosition.Zero, 1000, one);   // none or the home star only if within 1 km: none
        MapQuery.Links(one, links);
        Assert.AreEqual(0, links.Count);
    }

    [Test]
    public void StarCellBoundsIsAOneHundredThirtyKmCubeAroundTheCell()
    {
        var cell = new Long3(2, -1, 0);
        MapQuery.StarCellBounds(cell, out GalacticPosition min, out GalacticPosition max);
        Double3 size = max - min;
        Assert.AreEqual(130_000.0, size.X, 1e-6);
        Assert.AreEqual(130_000.0, size.Y, 1e-6);
        Assert.AreEqual(130_000.0, size.Z, 1e-6);
        GalacticPosition p = StarLayout.CellCentre(cell) + new Double3(12_345, -54_321, 64_999);
        Assert.AreEqual(cell, MapQuery.StarCellOf(p));
        Double3 a = p - min, b = max - p;
        Assert.GreaterOrEqual(Math.Min(a.X, Math.Min(a.Y, a.Z)), 0.0);
        Assert.GreaterOrEqual(Math.Min(b.X, Math.Min(b.Y, b.Z)), 0.0);
        // The cell next door starts where this one ends.
        MapQuery.StarCellBounds(new Long3(3, -1, 0), out GalacticPosition nextMin, out _);
        Assert.AreEqual(max.Sector.X * GalacticPosition.SectorSize + max.Offset.X, nextMin.Sector.X * GalacticPosition.SectorSize + nextMin.Offset.X, 1e-6);
    }

    // ---- BodySweep ----

    static double CellGap(Long3 cell, GalacticPosition from)
    {
        const double size = GalacticPosition.SectorSize * GalaxyRules.FieldCellSectors;
        Double3 d = GalacticPosition.CentreOf(new Long3(cell.X * GalaxyRules.FieldCellSectors, cell.Y * GalaxyRules.FieldCellSectors, cell.Z * GalaxyRules.FieldCellSectors)) - from;
        double ex = Math.Max(0, Math.Abs(d.X) - size / 2), ey = Math.Max(0, Math.Abs(d.Y) - size / 2), ez = Math.Max(0, Math.Abs(d.Z) - size / 2);
        return Math.Sqrt(ex * ex + ey * ey + ez * ez);
    }

    static List<GeneratedAsteroid> Sweep(BodySweep sweep, int budget)
    {
        var into = new List<GeneratedAsteroid>();
        for (int guard = 0; guard < 100000; guard++)
            if (sweep.Step(budget, into)) return into;
        Assert.Fail("sweep never completed");
        return into;
    }

    [Test]
    public void ASweepTakesOnlyCellsWithinRangeAndGivesTheSameBodiesAsTheLayout()
    {
        var at = GalacticPosition.FromMetres(new Double3(3000, -2000, 5000));
        const double range = 45_000;
        var sweep = new BodySweep(new BigBodyLayout(Seed));
        sweep.Restart(at, range);
        Assert.Greater(sweep.CellsTotal, 1);
        Assert.AreEqual(0, sweep.CellsDone);
        List<GeneratedAsteroid> got = Sweep(sweep, 7);
        Assert.AreEqual(sweep.CellsTotal, sweep.CellsDone);

        var reference = new BigBodyLayout(Seed);
        var wanted = new List<GeneratedAsteroid>();
        int cells = 0;
        Long3 c0 = BigBodyLayout.CellOf(at);
        for (long x = -8; x <= 8; x++)
            for (long y = -8; y <= 8; y++)
                for (long z = -8; z <= 8; z++)
                {
                    var cell = new Long3(c0.X + x, c0.Y + y, c0.Z + z);
                    if (CellGap(cell, at) > range) continue;
                    cells++;
                    wanted.AddRange(reference.BodiesOfCell(cell));
                }
        Assert.AreEqual(cells, sweep.CellsTotal);
        Assert.AreEqual(wanted.Count, got.Count);
        CollectionAssert.AreEquivalent(wanted.Select(b => b.Id).ToList(), got.Select(b => b.Id).ToList());
    }

    [Test]
    public void ASweepStartsAtTheCentreCellThenItsFaceNeighbours()
    {
        var sweep = new BodySweep(new BigBodyLayout(Seed));
        sweep.Restart(GalacticPosition.Zero, 8000);     // faces are 7 km off, edges 9.9 km
        Assert.AreEqual(7, sweep.CellsTotal);
        var first = new List<GeneratedAsteroid>();
        sweep.Step(1, first);
        var reference = new BigBodyLayout(Seed);
        CollectionAssert.AreEquivalent(reference.BodiesOfCell(new Long3(0, 0, 0)).Select(b => b.Id).ToList(), first.Select(b => b.Id).ToList());

        var more = new List<GeneratedAsteroid>();
        bool done = sweep.Step(100, more);
        Assert.IsTrue(done);
        var faces = new List<GeneratedAsteroid>();
        foreach (var cell in new[] { new Long3(1, 0, 0), new Long3(-1, 0, 0), new Long3(0, 1, 0), new Long3(0, -1, 0), new Long3(0, 0, 1), new Long3(0, 0, -1) })
            faces.AddRange(reference.BodiesOfCell(cell));
        CollectionAssert.AreEquivalent(faces.Select(b => b.Id).ToList(), more.Select(b => b.Id).ToList());
    }

    [Test]
    public void ASmallRangeIsOnlyTheCentreCell()
    {
        var sweep = new BodySweep(new BigBodyLayout(Seed));
        sweep.Restart(GalacticPosition.Zero, 5000);
        Assert.AreEqual(1, sweep.CellsTotal);
        Sweep(sweep, 3);
        Assert.AreEqual(1, sweep.CellsDone);
    }

    [Test]
    public void RestartForgetsProgress()
    {
        var sweep = new BodySweep(new BigBodyLayout(Seed));
        sweep.Restart(GalacticPosition.Zero, 30_000);
        int total = sweep.CellsTotal;
        var a = Sweep(sweep, 10);
        Assert.AreEqual(total, sweep.CellsDone);
        sweep.Restart(GalacticPosition.Zero, 30_000);
        Assert.AreEqual(0, sweep.CellsDone);
        Assert.AreEqual(total, sweep.CellsTotal);
        var b = Sweep(sweep, 10);
        Assert.AreEqual(a.Count, b.Count);
    }

    [Test]
    public void AStepNeverDoesMoreCellsThanItsBudget()
    {
        var sweep = new BodySweep(new BigBodyLayout(Seed));
        sweep.Restart(GalacticPosition.Zero, 40_000);
        var into = new List<GeneratedAsteroid>();
        sweep.Step(4, into);
        Assert.AreEqual(4, sweep.CellsDone);
        sweep.Step(0, into);
        Assert.AreEqual(4, sweep.CellsDone);
    }

    [Test]
    public void KindOfFollowsMass()
    {
        var layout = new BigBodyLayout(Seed);
        var sweep = new BodySweep(layout);
        sweep.Restart(GalacticPosition.Zero, 60_000);
        foreach (GeneratedAsteroid b in Sweep(sweep, 50))
        {
            MapBodyKind k = BodySweep.KindOf(b);
            Assert.AreEqual(b.Mass >= BigBodyLayout.PlanetMinMass ? MapBodyKind.Planet : MapBodyKind.Moon, k);
        }
    }

    // ---- MapPins ----

    const float W = 1000, H = 600;

    [Test]
    public void OnScreenMarkersGetNoPin()
    {
        Assert.IsFalse(MapPins.EdgePin(500, 300, false, 500, 300, 20, 20, W - 20, H - 20, out _, out _, out _));
        Assert.IsFalse(MapPins.EdgePin(21, 21, false, 500, 300, 20, 20, W - 20, H - 20, out _, out _, out _));
    }

    [Test]
    public void OffScreenMarkersPinToTheBorderInTheirDirection()
    {
        // Far to the right on the centre line: right edge, pointing right.
        Assert.IsTrue(MapPins.EdgePin(5000, 300, false, 500, 300, 20, 20, W - 20, H - 20, out float px, out float py, out float angle));
        Assert.AreEqual(W - 20, px, 1e-3);
        Assert.AreEqual(300, py, 1e-3);
        Assert.AreEqual(0f, angle, 1e-4);

        // Straight below (y down): bottom edge, pointing down.
        Assert.IsTrue(MapPins.EdgePin(500, 9000, false, 500, 300, 20, 20, W - 20, H - 20, out px, out py, out angle));
        Assert.AreEqual(500, px, 1e-3);
        Assert.AreEqual(H - 20, py, 1e-3);
        Assert.AreEqual(Math.PI / 2, angle, 1e-4);

        // Up and left on the diagonal 45 degrees: the nearer border is the top (it is 280 off, the left is 480).
        Assert.IsTrue(MapPins.EdgePin(-1000, -1200, false, 500, 300, 20, 20, W - 20, H - 20, out px, out py, out angle));
        Assert.AreEqual(20, py, 1e-3);
        Assert.AreEqual(500 - 280 * (1500f / 1500f), px, 1e-3);   // direction (-1500,-1500): equal steps
        Assert.AreEqual(-3 * Math.PI / 4, angle, 1e-4);
        Assert.GreaterOrEqual(px, 20f);
    }

    [Test]
    public void BehindTheCameraMirrorsThroughTheCentreAndAlwaysPins()
    {
        // A point projected to the right, but behind: it pins on the left.
        Assert.IsTrue(MapPins.EdgePin(800, 300, true, 500, 300, 20, 20, W - 20, H - 20, out float px, out float py, out float angle));
        Assert.AreEqual(20, px, 1e-3);
        Assert.AreEqual(300, py, 1e-3);
        Assert.AreEqual(Math.PI, Math.Abs(angle), 1e-4);

        // Even a point that mirrors to inside the screen gets a pin, on the border.
        Assert.IsTrue(MapPins.EdgePin(500, 350, true, 500, 300, 20, 20, W - 20, H - 20, out px, out py, out angle));
        Assert.AreEqual(20, py, 1e-3);   // mirrored to (500, 250): straight up
        Assert.AreEqual(500, px, 1e-3);
        Assert.AreEqual(-Math.PI / 2, angle, 1e-4);

        // Dead centre and behind still gives a pin.
        Assert.IsTrue(MapPins.EdgePin(500, 300, true, 500, 300, 20, 20, W - 20, H - 20, out px, out py, out angle));
        Assert.AreEqual(H - 20, py, 1e-3);
    }

    // ---- AlignMath ----

    [Test]
    public void FaceErrorIsZeroWhenAlreadyFacingAndForNoDirection()
    {
        Assert.AreEqual(Vec3.Zero, AlignMath.FaceError(new Vec3(0, 0, 5)));
        Assert.AreEqual(Vec3.Zero, AlignMath.FaceError(Vec3.Zero));
        Assert.AreEqual(0f, AlignMath.AngleDegrees(new Vec3(0, 0, 3)), 1e-4);
        Assert.AreEqual(0f, AlignMath.AngleDegrees(Vec3.Zero));
    }

    [Test]
    public void FaceErrorForTheRearIsHalfACircleAboutY()
    {
        Vec3 e = AlignMath.FaceError(new Vec3(0, 0, -1));
        Assert.AreEqual(0f, e.X, 1e-5);
        Assert.AreEqual(Math.PI, e.Y, 1e-5);
        Assert.AreEqual(0f, e.Z, 1e-5);
        Assert.AreEqual(180f, AlignMath.AngleDegrees(new Vec3(0, 0, -1)), 1e-3);
    }

    [Test]
    public void FaceErrorTurnsAboutTheCrossAxisByTheAngleAndNeverRolls()
    {
        // Target to the +X side: turn about +Y by 90 degrees.
        Vec3 e = AlignMath.FaceError(new Vec3(4, 0, 0));
        Assert.AreEqual(0f, e.X, 1e-5);
        Assert.AreEqual(Math.PI / 2, e.Y, 1e-5);
        // Target above (+Y): about -X.
        e = AlignMath.FaceError(new Vec3(0, 2, 0));
        Assert.AreEqual(-Math.PI / 2, e.X, 1e-5);
        Assert.AreEqual(0f, e.Y, 1e-5);

        var rng = new Random(11);
        for (int i = 0; i < 200; i++)
        {
            var d = new Vec3((float)(rng.NextDouble() - 0.5), (float)(rng.NextDouble() - 0.5), (float)(rng.NextDouble() - 0.5)) * 7f;
            if (d.Magnitude < 0.05f) continue;
            Vec3 err = AlignMath.FaceError(d);
            Assert.AreEqual(0f, err.Z, 1e-6f);
            Assert.AreEqual(AlignMath.AngleDegrees(d) * Math.PI / 180.0, err.Magnitude, 1e-4);
        }
    }

    [Test]
    public void AlignAngleMatchesTheDirection()
    {
        Assert.AreEqual(90f, AlignMath.AngleDegrees(new Vec3(0, 9, 0)), 1e-3);
        Assert.AreEqual(45f, AlignMath.AngleDegrees(new Vec3(1, 0, 1)), 1e-3);
        Assert.AreEqual(135f, AlignMath.AngleDegrees(new Vec3(0, 1, -1)), 1e-3);
        Assert.AreEqual(0.5f, AlignMath.DoneDegrees);
        Assert.AreEqual(0.6f, AlignMath.MaxRate);
    }

    // ---- MapStyle ----

    [Test]
    public void StarCoresAreSizedByRadiusAlone()
    {
        Assert.AreEqual(2.625f, MapStyle.StarCorePixels(2500), 1e-3);     // red dwarf
        Assert.AreEqual(4.2f, MapStyle.StarCorePixels(4000), 1e-3);       // yellow
        Assert.AreEqual(10.5f, MapStyle.StarCorePixels(10000), 1e-3);     // blue giant
        Assert.AreEqual(1.5f, MapStyle.StarCorePixels(100), 1e-3);        // never smaller
        Assert.AreEqual(MapStyle.StarCorePixels(4000) * 3.4f, MapStyle.StarGlowPixels(4000), 1e-3);
        Assert.Less(MapStyle.StarCorePixels(StarKindDef.Of(StarKind.RedDwarf).MaxRadius), MapStyle.StarCorePixels(StarKindDef.Of(StarKind.BlueGiant).MinRadius));
    }

    [Test]
    public void StarDimIsOneAtTheCentreAndNeverBelowPointFiveFive()
    {
        Assert.AreEqual(1f, MapStyle.StarDim(0, 330_000), 1e-6);
        Assert.AreEqual(0.55f, MapStyle.StarDim(330_000, 330_000), 1e-6);
        Assert.AreEqual(0.55f, MapStyle.StarDim(5_000_000, 330_000), 1e-6);
        Assert.AreEqual(0.775f, MapStyle.StarDim(165_000, 330_000), 1e-5);
        Assert.AreEqual(1f, MapStyle.StarDim(10, 0));
    }

    [Test]
    public void GridFadeStartsAtThePeakAndEndsAtZero()
    {
        Assert.AreEqual(0.4f, MapStyle.GridFade(0, 300_000, 0.4f), 1e-6);
        Assert.AreEqual(0f, MapStyle.GridFade(300_000, 300_000, 0.4f), 1e-6);
        Assert.AreEqual(0f, MapStyle.GridFade(900_000, 300_000, 0.4f), 1e-6);
        Assert.AreEqual(0.4f * Math.Pow(0.5, 1.3), MapStyle.GridFade(150_000, 300_000, 0.4f), 1e-5);
        float last = 1f;
        for (int i = 0; i <= 10; i++)
        {
            float f = MapStyle.GridFade(i * 30_000.0, 300_000, 1f);
            Assert.LessOrEqual(f, last);
            last = f;
        }
    }
}
