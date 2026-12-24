using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class BigBodyTests
{
    const long Seed = 20260701;
    static readonly long[] Seeds = { 1, 2, 3, 7, 42, 99, 123456789, Seed, -5, 987654321012345 };

    static GeneratedAsteroid[] Block(BigBodyLayout layout, int radius)
    {
        var all = new List<GeneratedAsteroid>();
        for (long z = -radius; z <= radius; z++)
            for (long y = -radius; y <= radius; y++)
                for (long x = -radius; x <= radius; x++)
                    all.AddRange(layout.BodiesOfCell(new Long3(x, y, z)));
        return all.ToArray();
    }

    static bool IsPlanet(GeneratedAsteroid b) => BigBodyLayout.KindOf(b.Mass) == BigBodyKind.Planet;

    /// <summary>Whether a star's clear zone reaches into a region's bounding sphere: such a region may go without its forced planet or moon (stars keep bodies out).</summary>
    static bool StarMayFill(long seed, Long3 region)
    {
        double half = BigBodyLayout.RegionCells * BigBodyLayout.CellHalf; // a region is 3 cells wide: its half width
        GalacticPosition centre = GalacticPosition.CentreOf(new Long3(region.X * 21, region.Y * 21, region.Z * 21));
        var stars = new List<Star>();
        StarKeepOut.StarsNear(seed, centre, half * 2.0, stars);
        foreach (Star s in stars)
            if (GalacticPosition.Distance(centre, s.Centre) < s.ClearRadius + half * Math.Sqrt(3.0)) return true;
        return false;
    }

    [Test]
    public void TheSameSeedGivesTheSameBodiesAndAnotherSeedGivesOthers()
    {
        GeneratedAsteroid[] a = Block(new BigBodyLayout(Seed), 2);
        GeneratedAsteroid[] b = Block(new BigBodyLayout(Seed), 2); // a fresh layout: nothing cached
        Assert.AreEqual(a.Length, b.Length);
        for (int i = 0; i < a.Length; i++)
        {
            Assert.AreEqual(a[i].Id, b[i].Id);
            Assert.AreEqual(a[i].Position, b[i].Position);
            Assert.AreEqual(a[i].Mass, b[i].Mass);
            Assert.AreEqual(a[i].ShapeSeed, b[i].ShapeSeed);
            Assert.AreEqual(a[i].ElementMask, b[i].ElementMask);
        }
        GeneratedAsteroid[] other = Block(new BigBodyLayout(Seed + 1), 2);
        Assert.IsFalse(other.Length == a.Length && other.Length > 0 && other[0].Position == a[0].Position && other[0].Mass == a[0].Mass);
    }

    [Test]
    public void TheOrderCellsAreAskedInChangesNothing()
    {
        var forward = new BigBodyLayout(Seed);
        var backward = new BigBodyLayout(Seed);
        var cells = new List<Long3>();
        for (long z = -2; z <= 2; z++) for (long y = -2; y <= 2; y++) for (long x = -2; x <= 2; x++) cells.Add(new Long3(x, y, z));
        var first = new Dictionary<Long3, GeneratedAsteroid[]>();
        foreach (Long3 c in cells) first[c] = forward.BodiesOfCell(c);
        for (int i = cells.Count - 1; i >= 0; i--)
        {
            GeneratedAsteroid[] again = backward.BodiesOfCell(cells[i]);
            GeneratedAsteroid[] was = first[cells[i]];
            Assert.AreEqual(was.Length, again.Length, "cell " + cells[i]);
            for (int k = 0; k < was.Length; k++)
            {
                Assert.AreEqual(was[k].Id, again[k].Id);
                Assert.AreEqual(was[k].Position, again[k].Position);
            }
        }
    }

    [Test]
    public void IdsAreBigNeverAnAsteroidsAndUnique()
    {
        foreach (long seed in Seeds)
        {
            GeneratedAsteroid[] all = Block(new BigBodyLayout(seed), 3);
            Assert.IsNotEmpty(all);
            var seen = new HashSet<BodyId>();
            foreach (GeneratedAsteroid b in all)
            {
                Assert.IsTrue(BigBodyLayout.IsBigId(b.Id));
                Assert.IsTrue(b.Id.IsGenerated);
                Assert.GreaterOrEqual(b.Id.Index, BigBodyLayout.FirstIndex);
                Assert.AreEqual(b.Position.Sector, b.Id.Sector, "the id's sector is the body's");
                Assert.IsTrue(seen.Add(b.Id), "duplicate id " + b.Id);
            }
        }
        // An asteroid's index is below a sector's 8,000 cells, so it is never a big id.
        var generator = new AsteroidGenerator(Seed);
        foreach (GeneratedAsteroid a in generator.Generate(GalaxyLayout.FieldOfCell(Seed, Long3.Zero).Centre.Sector))
            Assert.IsFalse(BigBodyLayout.IsBigId(a.Id));
    }

    [Test]
    public void PlanetsHaveUpTo20SatellitesOfTheirOwnFamilies_ClearOfEachOtherAndOfTheMoons()
    {
        int planets = 0, total = 0, most = 0;
        var families = new HashSet<ulong>();
        foreach (long seed in Seeds)
        {
            var layout = new BigBodyLayout(seed);
            var generator = new AsteroidGenerator(seed);
            for (int x = -2; x <= 2; x++)
                for (int y = -2; y <= 2; y++)
                    for (int z = -2; z <= 2; z++)
                    {
                        var cell = new Long3(x, y, z);
                        GeneratedAsteroid[] bodies = layout.BodiesOfCell(cell);
                        GeneratedAsteroid[] sats = generator.SatellitesOfCell(cell);
                        GeneratedAsteroid planet = bodies.FirstOrDefault(b => BigBodyLayout.KindOf(b.Mass) == BigBodyKind.Planet);
                        if (planet.Family == null) { Assert.AreEqual(0, sats.Length, "no planet, no satellites"); continue; }
                        planets++;
                        total += sats.Length;
                        most = Math.Max(most, sats.Length);
                        Assert.LessOrEqual(sats.Length, AsteroidGenerator.MaxSatellites);
                        for (int i = 0; i < sats.Length; i++)
                        {
                            GeneratedAsteroid s = sats[i];
                            families.Add(s.Family.Id);
                            Assert.IsFalse(BigBodyLayout.IsBigId(s.Id), "an asteroid to everything else");
                            Assert.GreaterOrEqual(s.Id.Index, AsteroidGenerator.SatelliteFirstIndex);
                            Assert.AreEqual(s.Position.Sector, s.Id.Sector);
                            double altitude = GalacticPosition.Distance(s.Position, planet.Position) - planet.BoundingRadius - s.BoundingRadius;
                            Assert.That(altitude, Is.InRange(AsteroidGenerator.SatelliteMinAltitude - 1e-6, AsteroidGenerator.SatelliteMaxAltitude + 1e-6));
                            foreach (GeneratedAsteroid b in bodies)
                                if (b.Id != planet.Id) Assert.Greater(GalacticPosition.Distance(s.Position, b.Position), s.BoundingRadius + b.BoundingRadius + GalaxyRules.MinGap);
                            for (int j = 0; j < i; j++)
                                Assert.Greater(GalacticPosition.Distance(s.Position, sats[j].Position), s.BoundingRadius + sats[j].BoundingRadius + GalaxyRules.MinGap);
                            // It is generated with its sector.
                            if (i == 0) CollectionAssert.Contains(generator.Generate(s.Position.Sector).Select(a => a.Id).ToArray(), s.Id);
                        }
                    }
        }
        Assert.Greater(planets, 10);
        Assert.Greater(total, planets * 5, "about 10 a planet on average");
        Assert.Greater(most, 15);
        Assert.Greater(families.Count, total / 2, "each of its own family, not a field's");
    }

    [Test]
    public void SatellitesAreTheSameEveryTime()
    {
        var a = new AsteroidGenerator(Seed);
        var b = new AsteroidGenerator(Seed);
        for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                GeneratedAsteroid[] sa = a.SatellitesOfCell(new Long3(x, 0, z)), sb = b.SatellitesOfCell(new Long3(x, 0, z));
                Assert.AreEqual(sa.Length, sb.Length);
                for (int i = 0; i < sa.Length; i++)
                {
                    Assert.AreEqual(sa[i].Id, sb[i].Id);
                    Assert.AreEqual(sa[i].Position, sb[i].Position);
                    Assert.AreEqual(sa[i].Mass, sb[i].Mass);
                    CollectionAssert.AreEqual(sa[i].Makeup().Elements, sb[i].Makeup().Elements);
                }
            }
    }

    [Test]
    public void IdsRoundTripThroughTheirKey()
    {
        GeneratedAsteroid b = new BigBodyLayout(Seed).BodiesOfCell(Long3.Zero)[0];
        Assert.IsTrue(BodyId.TryParse(b.Id.Key, out BodyId parsed));
        Assert.AreEqual(b.Id, parsed);
    }

    [Test]
    public void MassesAreInTheDesignRangesAndMatchTheirKind()
    {
        foreach (long seed in Seeds)
            foreach (GeneratedAsteroid b in Block(new BigBodyLayout(seed), 3))
            {
                Assert.GreaterOrEqual(b.Mass, BigBodyLayout.MoonMinMass);
                Assert.LessOrEqual(b.Mass, BigBodyLayout.PlanetMaxMass);
                Assert.AreEqual(BodyResolution.SpacingFor(b.Mass), b.Spacing, 1e-3);
                BodyLayout layout = b.Layout;
                Assert.AreEqual(layout.BoundingRadius, b.BoundingRadius, 1e-2);
                Assert.LessOrEqual(layout.VoxelsAcross, 128, "a big body is at most 2x2x2 chunks: " + b.Id + " " + b.Mass);
            }
    }

    [Test]
    public void ThePlanetIsAlwaysSlotZeroAndMoonsAreAfterIt()
    {
        foreach (GeneratedAsteroid b in Block(new BigBodyLayout(Seed), 4))
        {
            if (IsPlanet(b)) Assert.AreEqual(BigBodyLayout.FirstIndex, b.Id.Index, b.Id.ToString());
            else Assert.That(b.Id.Index, Is.InRange(BigBodyLayout.FirstIndex + 1, BigBodyLayout.FirstIndex + 3), b.Id.ToString());
        }
    }

    [Test]
    public void EveryBodyIsInItsCellAndKeepsTheDistances()
    {
        foreach (long seed in Seeds)
        {
            var layout = new BigBodyLayout(seed);
            for (long z = -3; z <= 3; z++)
                for (long y = -3; y <= 3; y++)
                    for (long x = -3; x <= 3; x++)
                    {
                        var cell = new Long3(x, y, z);
                        GeneratedAsteroid[] bodies = layout.BodiesOfCell(cell);
                        GalacticPosition centre = GalacticPosition.CentreOf(new Long3(x * GalaxyRules.FieldCellSectors, y * GalaxyRules.FieldCellSectors, z * GalaxyRules.FieldCellSectors));
                        GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
                        for (int i = 0; i < bodies.Length; i++)
                        {
                            GeneratedAsteroid b = bodies[i];
                            string name = $"{b.Id} in cell {cell}, seed {seed}";
                            Assert.AreEqual(cell, BigBodyLayout.CellOf(b.Position), name);
                            Double3 local = b.Position - centre;
                            double half = BigBodyLayout.CellHalf - BigBodyLayout.EdgeKeepOut - b.BoundingRadius;
                            Assert.LessOrEqual(local.MaxAbs, half + 1e-6, name + " is too near the cell's edge");
                            if (field != null)
                                foreach (FieldLobe lobe in field.Lobes)
                                {
                                    double gap = (b.Position - (field.Centre + lobe.Offset)).Length - lobe.Radius - b.BoundingRadius;
                                    Assert.GreaterOrEqual(gap, BigBodyLayout.FieldClearance - 1e-6, name + " is too near a field lobe");
                                }
                            for (int j = i + 1; j < bodies.Length; j++)
                            {
                                double gap = (b.Position - bodies[j].Position).Length - b.BoundingRadius - bodies[j].BoundingRadius;
                                Assert.GreaterOrEqual(gap, BigBodyLayout.BodyGap - 1e-6, name + " is too near " + bodies[j].Id);
                            }
                            if (cell == Long3.Zero)
                                Assert.GreaterOrEqual((b.Position - GalacticPosition.Zero).Length - b.BoundingRadius, BigBodyLayout.HomeKeepOut - 1e-6, name + " is too near home");
                        }
                    }
        }
    }

    [Test]
    public void BodiesInNeighbouringCellsAreFarApart()
    {
        var layout = new BigBodyLayout(Seed);
        GeneratedAsteroid[] all = Block(layout, 2);
        for (int i = 0; i < all.Length; i++)
            for (int j = i + 1; j < all.Length; j++)
            {
                double gap = (all[i].Position - all[j].Position).Length - all[i].BoundingRadius - all[j].BoundingRadius;
                Assert.GreaterOrEqual(gap, BigBodyLayout.BodyGap - 1e-6, all[i].Id + " and " + all[j].Id);
            }
    }

    [Test]
    public void EveryRegionHasAPlanetAndAMoon()
    {
        foreach (long seed in Seeds)
        {
            var layout = new BigBodyLayout(seed);
            for (long z = -3; z <= 3; z++)
                for (long y = -3; y <= 3; y++)
                    for (long x = -3; x <= 3; x++)
                    {
                        var region = new Long3(x, y, z);
                        List<GeneratedAsteroid> bodies = layout.BodiesOfRegion(region);
                        bool star = StarMayFill(seed, region); // a star may fill a region, which then goes without
                        Assert.IsTrue(star || bodies.Any(IsPlanet), $"region {region} of seed {seed} has no planet");
                        Assert.IsTrue(star || bodies.Any(b => !IsPlanet(b)), $"region {region} of seed {seed} has no moon");
                        foreach (GeneratedAsteroid b in bodies) Assert.AreEqual(region, BigBodyLayout.RegionOf(BigBodyLayout.CellOf(b.Position)));
                    }
        }
    }

    [Test]
    public void ARegionThatRolledNothingGetsExactlyOneOfEachFromTheGuarantee()
    {
        // With no planets or moons rolled at all, every region is filled by the guarantee alone (the home cell has its own, in region zero).
        int regions = 0;
        foreach (long seed in Seeds)
        {
            var layout = new BigBodyLayout(seed, 0.0, false);
            for (long z = -3; z <= 3; z++)
                for (long y = -3; y <= 3; y++)
                    for (long x = -3; x <= 3; x++)
                    {
                        var region = new Long3(x, y, z);
                        List<GeneratedAsteroid> bodies = layout.BodiesOfRegion(region);
                        string name = $"region {region} of seed {seed}";
                        if (StarMayFill(seed, region)) { Assert.LessOrEqual(bodies.Count(IsPlanet), 1, name); Assert.LessOrEqual(bodies.Count(b => !IsPlanet(b)), 1, name); }
                        else
                        {
                            Assert.AreEqual(1, bodies.Count(IsPlanet), name);
                            Assert.AreEqual(1, bodies.Count(b => !IsPlanet(b)), name);
                        }
                        foreach (GeneratedAsteroid b in bodies)
                        {
                            Assert.AreEqual(region, BigBodyLayout.RegionOf(BigBodyLayout.CellOf(b.Position)), name);
                            Assert.IsTrue(BigBodyLayout.IsBigId(b.Id));
                        }
                        regions++;
                    }
        }
        Assert.AreEqual(Seeds.Length * 343, regions);
    }

    [Test]
    public void ForcedBodiesKeepEveryDistanceAndTheMoonSitsNearAForcedPlanet()
    {
        int moonsNear = 0, moonsWithPlanet = 0;
        foreach (long seed in Seeds)
        {
            var layout = new BigBodyLayout(seed, 0.0, false);
            for (long z = -3; z <= 3; z++)
                for (long y = -3; y <= 3; y++)
                    for (long x = -3; x <= 3; x++)
                    {
                        var cell = new Long3(x, y, z);
                        GeneratedAsteroid[] bodies = layout.BodiesOfCell(cell);
                        GalacticPosition centre = GalacticPosition.CentreOf(new Long3(x * GalaxyRules.FieldCellSectors, y * GalaxyRules.FieldCellSectors, z * GalaxyRules.FieldCellSectors));
                        GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
                        for (int i = 0; i < bodies.Length; i++)
                        {
                            GeneratedAsteroid b = bodies[i];
                            Assert.LessOrEqual((b.Position - centre).MaxAbs, BigBodyLayout.CellHalf - BigBodyLayout.EdgeKeepOut - b.BoundingRadius + 1e-6);
                            if (field != null)
                                foreach (FieldLobe lobe in field.Lobes)
                                    Assert.GreaterOrEqual((b.Position - (field.Centre + lobe.Offset)).Length - lobe.Radius - b.BoundingRadius, BigBodyLayout.FieldClearance - 1e-6);
                            for (int j = i + 1; j < bodies.Length; j++)
                                Assert.GreaterOrEqual((b.Position - bodies[j].Position).Length - b.BoundingRadius - bodies[j].BoundingRadius, BigBodyLayout.BodyGap - 1e-6);
                        }
                        if (bodies.Length == 2)
                        {
                            GeneratedAsteroid planet = bodies.First(IsPlanet), moon = bodies.First(b => !IsPlanet(b));
                            moonsWithPlanet++;
                            if ((moon.Position - planet.Position).Length - planet.BoundingRadius - moon.BoundingRadius <= BigBodyLayout.MoonNearMax + 1e-6) moonsNear++;
                        }
                    }
        }
        Assert.Greater(moonsWithPlanet, 0, "a forced moon and planet sometimes share a cell");
        Assert.Greater(moonsNear, moonsWithPlanet * 0.8, "...and when they do the moon is mostly near the planet");
    }

    [Test]
    public void AFiveByFiveByFiveSearchAlwaysCoversAWholeRegion()
    {
        // A marker search over cells -2..2 around any cell contains the region of that cell: that region's cells are at most 2 away.
        for (long x = -6; x <= 6; x++)
        {
            var cell = new Long3(x, 0, 0);
            Long3 region = BigBodyLayout.RegionOf(cell);
            for (long dx = -1; dx <= 1; dx++)
            {
                long regionCellX = region.X * 3 - 1 + (dx + 1);
                Assert.LessOrEqual(Math.Abs(regionCellX - cell.X), 2);
            }
        }
    }

    [Test]
    public void TheHomeCellHasAPlanetAndAMoonClearOfTheHomeFieldAndThreeToSevenKmOut()
    {
        for (long seed = -60; seed <= 240; seed++)
        {
            var layout = new BigBodyLayout(seed);
            GeneratedAsteroid[] home = layout.BodiesOfCell(Long3.Zero);
            Assert.AreEqual(1, home.Count(IsPlanet), "seed " + seed);
            Assert.AreEqual(1, home.Count(b => !IsPlanet(b)), "seed " + seed);
            GalaxyField field = GalaxyLayout.FieldOfCell(seed, Long3.Zero);
            foreach (GeneratedAsteroid b in home)
            {
                double fromZero = GalacticPosition.Distance(b.Position, GalacticPosition.Zero);
                Assert.That(fromZero, Is.InRange(BigBodyLayout.HomeMinDistance, BigBodyLayout.HomeMaxDistance), $"{b.Id} seed {seed}");
                Assert.GreaterOrEqual(fromZero - b.BoundingRadius, BigBodyLayout.HomeKeepOut - 1e-6, "clear of the start");
                foreach (FieldLobe lobe in field.Lobes)
                    Assert.GreaterOrEqual((b.Position - (field.Centre + lobe.Offset)).Length - lobe.Radius - b.BoundingRadius, BigBodyLayout.FieldClearance - 1e-6);
            }
            GeneratedAsteroid planet = home.First(IsPlanet);
            Assert.That(planet.Mass, Is.InRange(BigBodyLayout.PlanetMinMass, BigBodyLayout.HomePlanetMaxMass));
        }
    }

    [Test]
    public void BodyCountsAreAboutRightAndMostMoonsSitNearAPlanet()
    {
        int cells = 0, planets = 0, noMoons = 0, moons = 0, nearMoons = 0, moonsInCellsWithPlanets = 0;
        foreach (long seed in Seeds)
        {
            var layout = new BigBodyLayout(seed);
            for (long z = -4; z <= 4; z++)
                for (long y = -4; y <= 4; y++)
                    for (long x = -4; x <= 4; x++)
                    {
                        GeneratedAsteroid[] bodies = layout.BodiesOfCell(new Long3(x, y, z));
                        cells++;
                        planets += bodies.Count(IsPlanet);
                        int m = bodies.Count(b => !IsPlanet(b));
                        if (m == 0) noMoons++;
                        moons += m;
                        if (!bodies.Any(IsPlanet)) continue;
                        GeneratedAsteroid planet = bodies.First(IsPlanet);
                        foreach (GeneratedAsteroid moon in bodies.Where(b => !IsPlanet(b)))
                        {
                            moonsInCellsWithPlanets++;
                            double gap = (moon.Position - planet.Position).Length - planet.BoundingRadius - moon.BoundingRadius;
                            if (gap <= BigBodyLayout.MoonNearMax + 1e-6) nearMoons++;
                        }
                    }
        }
        Assert.That(planets / (double)cells, Is.InRange(0.25, 0.4), "planets per cell");
        Assert.That(noMoons / (double)cells, Is.InRange(0.4, 0.6), "cells without a moon");
        Assert.That(moons / (double)cells, Is.InRange(0.5, 1.1), "moons per cell");
        Assert.Greater(nearMoons, moonsInCellsWithPlanets * 0.7, "moons sit near their planet");
    }

    [Test]
    public void PlanetsAreSmoothAndWideAndMoonsAreMadeLikeAsteroids()
    {
        int planets = 0, moons = 0;
        double maxPlanetLump = 0, minWide = 99;
        foreach (long seed in Seeds)
            foreach (GeneratedAsteroid b in Block(new BigBodyLayout(seed), 2))
            {
                AsteroidMakeup makeup = b.Makeup();
                Matter[] palette = makeup.Palette();
                Assert.LessOrEqual(palette.Length, 12);
                Assert.IsTrue(MatterInfo.IsNatural(palette[0]));
                CollectionAssert.AllItemsAreUnique(palette);
                foreach (Matter m in palette) Assert.IsTrue(MatterInfo.IsOre(m) || AsteroidFamily.InRarePool(m), "bodies are made of ores (and the rare pool) only: " + m);
                if (IsPlanet(b))
                {
                    planets++;
                    maxPlanetLump = Math.Max(maxPlanetLump, b.LumpFraction);
                    minWide = Math.Min(minWide, b.Family.Elements.Length);
                    Assert.GreaterOrEqual(b.Family.Elements.Length, 5, "a planet has a wide mix");
                    Assert.LessOrEqual(b.Family.Elements.Length, 8);
                }
                else
                {
                    moons++;
                    Assert.That(makeup.Elements.Length, Is.InRange(2, 7), "a moon is made like an asteroid, maybe with a rare material and a second natural one");
                    Assert.LessOrEqual(makeup.Elements.Count(MatterInfo.IsNatural), 1, "at most a trace of one second natural material");
                }
            }
        Assert.Greater(planets, 5);
        Assert.Greater(moons, 5);
        Assert.LessOrEqual(maxPlanetLump, 0.04 + 1e-6, "planets are smooth");
    }

    [Test]
    public void ABodyBuildsASpecTheStreamerCanUse()
    {
        foreach (GeneratedAsteroid b in Block(new BigBodyLayout(Seed), 2))
        {
            BodySpec spec = b.ToSpec();
            Assert.AreEqual(b.Spacing, spec.spacing, 1e-4);
            Assert.AreEqual(b.BoundingRadius, spec.BoundingRadius, 0.5f + 0.01f * b.BoundingRadius);
            Assert.IsNotEmpty(spec.palette);
            Assert.AreEqual(spec.palette.Length, spec.richness.Length);
            Assert.IsTrue(spec.worldSeed.StartsWith("gen-"));
        }
    }

    [Test]
    public void BigBodiesStayClearOfTheAsteroidFields()
    {
        // An asteroid is inside its field's lobes, a big body at least FieldClearance outside them, so no asteroid is within a kilometre of one.
        var layout = new BigBodyLayout(Seed);
        var generator = new AsteroidGenerator(Seed);
        for (long x = -1; x <= 1; x++)
        {
            var cell = new Long3(x, 0, 0);
            GalaxyField field = GalaxyLayout.FieldOfCell(Seed, cell);
            if (field == null) continue;
            GeneratedAsteroid[] asteroids = generator.Generate(field.Centre.Sector);
            foreach (GeneratedAsteroid big in layout.BodiesOfCell(cell))
                foreach (GeneratedAsteroid a in asteroids)
                    Assert.Greater((big.Position - a.Position).Length - big.BoundingRadius - a.BoundingRadius, 1000.0);
        }
    }

    [Test]
    public void AWidePlanetFamilyIsStableAndDiffersFromPlanetToPlanet()
    {
        AsteroidFamily a = AsteroidFamily.MakeWide(77), again = AsteroidFamily.MakeWide(77);
        CollectionAssert.AreEqual(a.Elements, again.Elements);
        Assert.AreEqual(a.Natural, again.Natural);
        var signatures = new HashSet<string>();
        for (ulong id = 1; id <= 40; id++)
        {
            AsteroidFamily f = AsteroidFamily.MakeWide(id);
            Assert.That(f.Elements.Length, Is.InRange(5, 8));
            Assert.IsFalse(f.Elements.Contains(f.Natural), "the bulk natural material is not repeated");
            signatures.Add(string.Join(",", f.Elements));
        }
        Assert.Greater(signatures.Count, 25);
    }

    [Test]
    public void TrimForgetsTheCacheButNotTheAnswers()
    {
        var layout = new BigBodyLayout(Seed);
        GeneratedAsteroid[] before = layout.BodiesOfCell(new Long3(2, -1, 3));
        Assert.Greater(layout.CachedCells, 0);
        layout.Trim();
        Assert.AreEqual(0, layout.CachedCells);
        GeneratedAsteroid[] after = layout.BodiesOfCell(new Long3(2, -1, 3));
        Assert.AreEqual(before.Length, after.Length);
        for (int i = 0; i < before.Length; i++) Assert.AreEqual(before[i].Position, after[i].Position);
    }

    [Test]
    public void StandInDistanceIsTrueUpToNearThenSqueezedBelowMostWithoutAJump()
    {
        const double near = 5000, most = 8000;
        Assert.AreEqual(1234.0, BigBodyLayout.StandInDistance(1234, near, most), 1e-9);
        Assert.AreEqual(near, BigBodyLayout.StandInDistance(near, near, most), 1e-9);
        double last = near;
        for (double d = near + 1; d < 500000; d *= 1.05)
        {
            double drawn = BigBodyLayout.StandInDistance(d, near, most);
            Assert.Greater(drawn, last - 1e-9, "keeps the order");
            Assert.LessOrEqual(drawn, most, "stays inside the far clip");
            Assert.LessOrEqual(drawn, d + 1e-9, "only ever pulled in");
            last = drawn;
        }
        Assert.AreEqual(near + 1, BigBodyLayout.StandInDistance(near + 1, near, most), 0.01, "no jump where the squeeze starts");
    }

    static void AssertSameBody(GeneratedAsteroid a, GeneratedAsteroid b, string where)
    {
        Assert.AreEqual(a.Id, b.Id, where);
        Assert.AreEqual(a.Position, b.Position, where);
        Assert.AreEqual(a.Mass, b.Mass, where);
        Assert.AreEqual(a.BoundingRadius, b.BoundingRadius, where);
        Assert.AreEqual(a.Spacing, b.Spacing, where);
        Assert.AreEqual(a.ElementMask, b.ElementMask, where);
        Assert.AreEqual(a.ShapeSeed, b.ShapeSeed, where);
        Assert.AreEqual(a.PaletteSeed, b.PaletteSeed, where);
        Assert.AreEqual(a.LumpFraction, b.LumpFraction, where);
        Assert.AreEqual(a.LumpFrequency, b.LumpFrequency, where);
        Assert.IsTrue(a.Rotation.Equals(b.Rotation), where);
        Assert.AreEqual(a.Spin, b.Spin, where);
        Assert.AreEqual(a.Family.Id, b.Family.Id, where);
        Assert.AreEqual(a.Family.Natural, b.Family.Natural, where);
        CollectionAssert.AreEqual(a.Family.Elements, b.Family.Elements, where);
        CollectionAssert.AreEqual(a.Family.Richness, b.Family.Richness, where);
    }

    static List<Long3> CellsAround(Long3 c, int r)
    {
        var cells = new List<Long3>();
        for (long z = -r; z <= r; z++) for (long y = -r; y <= r; y++) for (long x = -r; x <= r; x++) cells.Add(new Long3(c.X + x, c.Y + y, c.Z + z));
        return cells;
    }

    [Test]
    public void EveryFieldOfEveryBodyIsTheSameInAnyOrderAfterTrimAndInABigCacheLayout()
    {
        Long3 centre = new Long3(5, -3, 8);
        List<Long3> cells = CellsAround(centre, 3); // 7x7x7
        var reference = new BigBodyLayout(Seed);
        var expected = new Dictionary<Long3, GeneratedAsteroid[]>();
        foreach (Long3 c in cells) expected[c] = reference.BodiesOfCell(c);

        var backward = new BigBodyLayout(Seed);
        for (int i = cells.Count - 1; i >= 0; i--) Compare(expected[cells[i]], backward.BodiesOfCell(cells[i]), "backward " + cells[i]);

        var trimmed = new BigBodyLayout(Seed);
        for (int i = 0; i < cells.Count; i++)
        {
            if (i % 50 == 0) trimmed.Trim();
            Compare(expected[cells[i]], trimmed.BodiesOfCell(cells[i]), "trimmed " + cells[i]);
        }
        trimmed.Trim();
        foreach (Long3 c in cells) Compare(expected[c], trimmed.BodiesOfCell(c), "after trim " + c);

        // The map's kind of layout (a big cache, trimmed gently): more cells than its limit, so it drops the far ones and makes them again.
        var big = new BigBodyLayout(Seed, BigBodyLayout.MaxCachedCells + 100);
        List<Long3> wide = CellsAround(centre, 8); // 17^3 = 4,913 cells
        foreach (Long3 c in wide) big.BodiesOfCell(c);
        Assert.LessOrEqual(big.CachedCells, BigBodyLayout.MaxCachedCells + 100);
        foreach (Long3 c in cells) Compare(expected[c], big.BodiesOfCell(c), "big " + c);
        foreach (Long3 c in wide) Compare(reference.BodiesOfCell(c), big.BodiesOfCell(c), "wide " + c);
    }

    static void Compare(GeneratedAsteroid[] want, GeneratedAsteroid[] got, string where)
    {
        Assert.AreEqual(want.Length, got.Length, where);
        for (int i = 0; i < want.Length; i++) AssertSameBody(want[i], got[i], where);
    }

    [Test]
    public void RegionsThatForceBodiesAreTheSameWithTheCellsAskedOneByOne()
    {
        // No planets and no moons rolled: every region is filled by the guarantee alone (the forced path, with its shared and scratch buffers).
        var a = new BigBodyLayout(Seed, 0.0, false);
        var b = new BigBodyLayout(Seed, 0.0, false);
        List<Long3> cells = CellsAround(new Long3(-4, 2, 6), 3);
        var first = new Dictionary<Long3, GeneratedAsteroid[]>();
        foreach (Long3 c in cells) first[c] = a.BodiesOfCell(c);
        for (int i = cells.Count - 1; i >= 0; i--) Compare(first[cells[i]], b.BodiesOfCell(cells[i]), "forced " + cells[i]);
        Assert.IsTrue(first.Values.Any(v => v.Length > 0), "something was forced");
    }

    [Test]
    public void DiggingHalvesWideVoxelsToAboutAnAsteroids()
    {
        Assert.AreEqual(0, BodyResolution.HalvingsFor(0.5), "asteroid");
        Assert.AreEqual(0, BodyResolution.HalvingsFor(0.75));
        Assert.AreEqual(1, BodyResolution.HalvingsFor(1.0));
        Assert.AreEqual(1, BodyResolution.HalvingsFor(1.25), "small moon");
        Assert.AreEqual(2, BodyResolution.HalvingsFor(2.0));
        Assert.AreEqual(4, BodyResolution.HalvingsFor(7.1), "small planet");
        Assert.AreEqual(5, BodyResolution.HalvingsFor(15.0), "planet");
        Assert.AreEqual(6, BodyResolution.HalvingsFor(50.0), "the largest planet");
        for (double mass = 10.0; mass < 1e11; mass *= 1.7)
        {
            double spacing = BodyResolution.SpacingFor(mass);
            double dug = spacing / (1 << BodyResolution.HalvingsFor(spacing));
            Assert.GreaterOrEqual(dug, BodyResolution.FinestDug * 0.98, "Mass " + mass);
            Assert.LessOrEqual(dug, BodyResolution.FinestDug * 2.0, "Mass " + mass);
        }
    }
}
