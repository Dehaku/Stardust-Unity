using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class GenerationTests
{
    const long Seed = 20260701;

    /// <summary>The sector at the middle of the home field, where asteroids are densest.</summary>
    static Long3 DenseSector(long seed)
    {
        GalaxyField field = GalaxyLayout.FieldOfCell(seed, Long3.Zero);
        return field.Centre.Sector;
    }

    static GeneratedAsteroid[] Around(AsteroidGenerator generator, Long3 centre, int radius)
    {
        var all = new List<GeneratedAsteroid>();
        for (long z = -radius; z <= radius; z++)
            for (long y = -radius; y <= radius; y++)
                for (long x = -radius; x <= radius; x++)
                    all.AddRange(generator.Generate(new Long3(centre.X + x, centre.Y + y, centre.Z + z)));
        return all.ToArray();
    }

    static bool IsAsteroidNatural(Matter m) => m == Matter.Regolith || m == Matter.Basalt || m == Matter.WaterIce;

    static double SurfaceGap(GeneratedAsteroid a, GeneratedAsteroid b) => (a.Position - b.Position).Length - a.BoundingRadius - b.BoundingRadius;

    // ---------------------------------------------------------------- hashing

    [Test]
    public void HashesAreStableAndSpreadOut()
    {
        Assert.AreEqual(SeedHash.Hash(7, 1, 2, 3), SeedHash.Hash(7, 1, 2, 3));
        Assert.AreNotEqual(SeedHash.Hash(7, 1, 2, 3), SeedHash.Hash(7, 1, 2, 4));
        Assert.AreNotEqual(SeedHash.Hash(7, 1, 2, 3), SeedHash.Hash(8, 1, 2, 3));
        Assert.AreNotEqual(SeedHash.Hash(7, 1, 2, 3), SeedHash.Hash(7, 3, 2, 1));
        var rng = new Rng(SeedHash.Hash(1, 2));
        double sum = 0;
        for (int i = 0; i < 10000; i++) { double v = rng.NextDouble(); Assert.That(v, Is.InRange(0.0, 1.0)); sum += v; }
        Assert.AreEqual(0.5, sum / 10000, 0.02);
    }

    [Test]
    public void FloorDivRoundsTowardMinusInfinity()
    {
        Assert.AreEqual(-1, SeedHash.FloorDiv(-1, 20));
        Assert.AreEqual(19, SeedHash.FloorMod(-1, 20));
        Assert.AreEqual(-2, SeedHash.FloorDiv(-21, 20));
        Assert.AreEqual(1, SeedHash.FloorDiv(20, 20));
        Assert.AreEqual(0, SeedHash.FloorDiv(19, 20));
        Assert.AreEqual(-1, SeedHash.FloorDiv(-1, 7));
    }

    [Test]
    public void BodyIdsRoundTripThroughTheirKey()
    {
        var id = new BodyId(new Long3(3, -12, 9_000_000_000_000), 217);
        Assert.IsTrue(BodyId.TryParse(id.Key, out BodyId back));
        Assert.AreEqual(id, back);
        var made = new BodyId(new Long3(-1, 0, 4), -3);
        Assert.IsTrue(BodyId.TryParse(made.Key, out back));
        Assert.AreEqual(made, back);
        Assert.IsFalse(made.IsGenerated);
        Assert.IsFalse(BodyId.TryParse("nonsense", out _));
    }

    // ---------------------------------------------------------------- the rule from Mass to voxels

    [Test]
    public void EveryAsteroidGetsHalfAMetreOfSpacing()
    {
        for (double mass = GalaxyRules.MinMass; mass <= GalaxyRules.MaxMass; mass *= 1.3)
            Assert.AreEqual(0.5, BodyResolution.SpacingFor(mass), 1e-9, $"Mass {mass:0}");
    }

    [Test]
    public void BiggerBodiesGetWiderSpacing()
    {
        Assert.That(BodyResolution.SpacingFor(1e8), Is.InRange(3.0, 8.0), "a moon is a few metres");
        Assert.That(BodyResolution.SpacingFor(1e11), Is.InRange(20.0, 100.0), "a planet is tens of metres");
        double last = 0;
        for (double mass = 10; mass < 1e14; mass *= 1.5)
        {
            double spacing = BodyResolution.SpacingFor(mass);
            Assert.GreaterOrEqual(spacing, last, $"Mass {mass:0}");
            last = spacing;
        }
    }

    [Test]
    public void TheVoxelCountStaysBoundedWhateverTheMass()
    {
        for (double mass = 10; mass < 1e14; mass *= 3)
        {
            double spacing = BodyResolution.SpacingFor(mass);
            double radiusInVoxels = BodyResolution.RadiusOfMass(mass) / spacing;
            Assert.LessOrEqual(radiusInVoxels, 30.0, $"Mass {mass:0}");
            double solidVoxels = 4.0 / 3.0 * Math.PI * Math.Pow(radiusInVoxels, 3);
            Assert.LessOrEqual(solidVoxels, 120000.0, $"Mass {mass:0}");
        }
    }

    [Test]
    public void ALayoutHoldsTheWholeShapeInAPowerOfTwoVolume()
    {
        foreach (double mass in new[] { 10.0, 100.0, 1000.0, 10000.0, 100000.0, 1e8, 1e11 })
            foreach (double lump in new[] { 0.0, 0.1, 0.175 })
            {
                double spacing = BodyResolution.SpacingFor(mass);
                BodyLayout layout = BodyResolution.LayoutFor(mass, lump, spacing);
                Assert.AreEqual(0, layout.VoxelsAcross & (layout.VoxelsAcross - 1), "a power of two");
                Assert.GreaterOrEqual(layout.VoxelsAcross, BodyResolution.MinVoxelsAcross);
                Assert.Less(layout.BoundingRadius * 2.0, layout.BodySize, $"Mass {mass:0} lump {lump}");
                Assert.That(layout.RadiusFraction, Is.InRange(0.01, 0.48));
                Assert.GreaterOrEqual(layout.BoundingRadius, layout.Radius);
                Assert.AreEqual(Math.Pow(2, Math.Round(Math.Log(layout.BodySize / spacing, 2))), layout.VoxelsAcross, "Asteroid Poly snaps to spacing x 2^n");
                int chunks = layout.ChunksPerAxis;
                Assert.AreEqual(Math.Max(1, layout.VoxelsAcross / 64), chunks);
            }
    }

    [Test]
    public void ARadiusFollowsTheMassRule()
    {
        // BODIES.md: 100 Mass is 1.3 m, 10,000 is 6.2 m, a million is 29 m.
        Assert.AreEqual(1.3, BodyResolution.RadiusOfMass(100), 0.1);
        Assert.AreEqual(6.2, BodyResolution.RadiusOfMass(10000), 0.1);
        Assert.AreEqual(29.0, BodyResolution.RadiusOfMass(1e6), 0.5);
        Assert.AreEqual(1000.0, BodyResolution.MassOfRadius(BodyResolution.RadiusOfMass(1000.0)), 1e-6);
    }

    // ---------------------------------------------------------------- layout: fields and voids

    [Test]
    public void FieldsAreFarApartAndNeverLeaveTheirCell()
    {
        foreach (long seed in new[] { 1L, 99L, Seed, -5L })
        {
            var fields = new List<GalaxyField>();
            for (long z = -3; z <= 3; z++)
                for (long y = -3; y <= 3; y++)
                    for (long x = -3; x <= 3; x++)
                    {
                        GalaxyField field = GalaxyLayout.FieldOfCell(seed, new Long3(x, y, z));
                        if (field != null) fields.Add(field);
                    }
            Assert.Greater(fields.Count, 100, "about 7 in 10 cells hold a field");
            Assert.Less(fields.Count, 343);
            foreach (GalaxyField a in fields)
            {
                Assert.LessOrEqual(a.Reach, GalaxyLayout.MaxReach + 1e-6);
                // Inside its own cell with the keep-out margin to spare.
                Double3 fromCellCentre = a.Centre - GalacticPosition.CentreOf(new Long3(a.Cell.X * 7, a.Cell.Y * 7, a.Cell.Z * 7));
                Assert.LessOrEqual(fromCellCentre.MaxAbs + a.Reach, 7000.0 - GalaxyRules.FieldKeepOut + 1e-6, $"cell {a.Cell}");
            }
            // Any two fields' nearest edges are at least twice the keep-out apart: a void of several km.
            double nearest = double.MaxValue;
            for (int i = 0; i < fields.Count; i++)
                for (int j = i + 1; j < fields.Count; j++)
                {
                    double gap = (fields[i].Centre - fields[j].Centre).Length - fields[i].Reach - fields[j].Reach;
                    nearest = Math.Min(nearest, gap);
                }
            Assert.GreaterOrEqual(nearest, 2.0 * GalaxyRules.FieldKeepOut - 1e-6, $"seed {seed}");
        }
    }

    [Test]
    public void TheHomeFieldIsAroundTheStart()
    {
        foreach (long seed in new[] { 1L, 2L, 3L, 50L, Seed, 123456789L })
        {
            GalaxyField home = GalaxyLayout.FieldOfCell(seed, Long3.Zero);
            Assert.IsNotNull(home);
            Assert.IsTrue(home.IsHome);
            double distance = (home.Centre - GalacticPosition.Zero).Length;
            Assert.LessOrEqual(distance, GalaxyLayout.HomeCentreOffset * Math.Sqrt(3.0) + 1e-6, $"seed {seed}");
            Assert.LessOrEqual(home.Reach, GalaxyLayout.HomeReach + 1e-6, $"seed {seed}");
            Assert.Greater(home.DensityAt(GalacticPosition.Zero), 0.0, $"seed {seed}: the start is inside the field");
        }
    }

    [Test]
    public void DensityFallsFromTheCoreToTheEdge()
    {
        GalaxyField field = GalaxyLayout.FieldOfCell(Seed, new Long3(2, 1, -1));
        Assert.IsNotNull(field);
        Assert.AreEqual(1.0, field.DensityAt(field.Centre), 1e-9);
        double r = field.Lobes[0].Radius;
        Assert.AreEqual(1.0, field.DensityAt(field.Centre + new Double3(r * 0.4, 0, 0)), 1e-9);
        double mid = field.DensityAt(field.Centre + new Double3(r * 0.75, 0, 0));
        Assert.That(mid, Is.InRange(0.2, 0.8).Or.GreaterThan(0.99), "falling (or inside another lobe)");
        Assert.AreEqual(0.0, field.DensityAt(field.Centre + new Double3(0, 20000, 0)), 1e-9);
    }

    [Test]
    public void SectorsInAVoidAreEmpty()
    {
        var generator = new AsteroidGenerator(Seed);
        // Cells with no field: find one, check a sector of it.
        for (long x = -6; x <= 6; x++)
        {
            Long3 cell = new Long3(x, 5, 0);
            if (GalaxyLayout.FieldOfCell(Seed, cell) != null) continue;
            Assert.AreEqual(0, generator.Generate(new Long3(x * 7, 5 * 7, 0)).Length);
            return;
        }
        Assert.Inconclusive("no void cell found in the scanned row");
    }

    // ---------------------------------------------------------------- generation

    [Test]
    public void TheSameSeedAndSectorGiveTheSameAsteroids()
    {
        Long3 sector = DenseSector(Seed);
        GeneratedAsteroid[] a = new AsteroidGenerator(Seed).Generate(sector);
        GeneratedAsteroid[] b = new AsteroidGenerator(Seed).Generate(sector);
        Assert.Greater(a.Length, 500, "the middle of a field is dense");
        Assert.AreEqual(a.Length, b.Length);
        for (int i = 0; i < a.Length; i++)
        {
            Assert.AreEqual(a[i].Id, b[i].Id);
            Assert.AreEqual(a[i].Position, b[i].Position);
            Assert.AreEqual(a[i].Mass, b[i].Mass);
            Assert.AreEqual(a[i].ShapeSeed, b[i].ShapeSeed);
            Assert.AreEqual(a[i].PaletteSeed, b[i].PaletteSeed);
            Assert.AreEqual(a[i].Spin, b[i].Spin);
        }
    }

    [Test]
    public void ASectorDoesNotDependOnWhichWereGeneratedBeforeIt()
    {
        Long3 sector = DenseSector(Seed);
        GeneratedAsteroid[] alone = new AsteroidGenerator(Seed).Generate(sector);

        var generator = new AsteroidGenerator(Seed);
        // Every neighbour first, in a scrambled order, from the same generator.
        var neighbours = new List<Long3>();
        for (long z = -1; z <= 1; z++) for (long y = -1; y <= 1; y++) for (long x = -1; x <= 1; x++)
            if (x != 0 || y != 0 || z != 0) neighbours.Add(new Long3(sector.X + x, sector.Y + y, sector.Z + z));
        neighbours.Reverse();
        foreach (Long3 n in neighbours) generator.Generate(n);
        GeneratedAsteroid[] after = generator.Generate(sector);

        Assert.AreEqual(alone.Length, after.Length);
        for (int i = 0; i < alone.Length; i++)
        {
            Assert.AreEqual(alone[i].Id, after[i].Id);
            Assert.AreEqual(alone[i].Position, after[i].Position);
        }
    }

    [Test]
    public void DifferentSeedsGiveDifferentGalaxies()
    {
        GeneratedAsteroid[] a = new AsteroidGenerator(1).Generate(DenseSector(1));
        GeneratedAsteroid[] b = new AsteroidGenerator(2).Generate(DenseSector(2));
        Assert.AreNotEqual(a.Select(x => x.Mass).Sum(), b.Select(x => x.Mass).Sum());
        GalaxyField fa = GalaxyLayout.FieldOfCell(1, Long3.Zero), fb = GalaxyLayout.FieldOfCell(2, Long3.Zero);
        Assert.AreNotEqual(fa.Centre, fb.Centre);
    }

    [Test]
    public void SurfacesAreAtLeast25MetresApartInsideASectorAndAcrossItsBorders()
    {
        var generator = new AsteroidGenerator(Seed);
        Long3 centre = DenseSector(Seed);
        GeneratedAsteroid[] all = Around(generator, centre, 1); // a sector and its 26 neighbours
        Assert.Greater(all.Length, 1500); // the home field is small (GalaxyLayout.HomeReach), but this is plenty of pairs

        // Grid the asteroids by 200 m so the pairwise check is quick.
        var grid = new Dictionary<(long, long, long), List<int>>();
        for (int i = 0; i < all.Length; i++)
        {
            Double3 p = all[i].Position - GalacticPosition.CentreOf(centre);
            var key = ((long)Math.Floor(p.X / 200), (long)Math.Floor(p.Y / 200), (long)Math.Floor(p.Z / 200));
            if (!grid.TryGetValue(key, out List<int> list)) grid[key] = list = new List<int>();
            list.Add(i);
        }
        int checkedPairs = 0, acrossBorders = 0;
        double worst = double.MaxValue;
        foreach (var entry in grid)
            for (int dz = -1; dz <= 1; dz++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                if (!grid.TryGetValue((entry.Key.Item1 + dx, entry.Key.Item2 + dy, entry.Key.Item3 + dz), out List<int> others)) continue;
                foreach (int i in entry.Value)
                    foreach (int j in others)
                    {
                        if (j <= i) continue;
                        double gap = SurfaceGap(all[i], all[j]);
                        worst = Math.Min(worst, gap);
                        checkedPairs++;
                        if (all[i].Id.Sector != all[j].Id.Sector) acrossBorders++;
                    }
            }
        Assert.Greater(checkedPairs, 1000);
        Assert.Greater(acrossBorders, 0, "some neighbours are in different sectors");
        Assert.GreaterOrEqual(worst, GalaxyRules.MinGap - 1e-3, "the closest two surfaces");
    }

    [Test]
    public void InsideAFieldTheNearestSurfaceIsMostlyBetween25And100Metres()
    {
        var generator = new AsteroidGenerator(Seed);
        Long3 centre = DenseSector(Seed);
        GeneratedAsteroid[] all = Around(generator, centre, 1);
        // Only asteroids well inside the sector (so every neighbour that matters is in the list).
        var inner = new List<GeneratedAsteroid>();
        foreach (GeneratedAsteroid a in all)
        {
            Double3 p = a.Position - GalacticPosition.CentreOf(centre);
            if (a.Id.Sector == centre && p.MaxAbs < 800.0 && a.Family != null) inner.Add(a);
        }
        Assert.Greater(inner.Count, 300);

        int within = 0, below = 0, total = 0;
        foreach (GeneratedAsteroid a in inner)
        {
            double nearest = double.MaxValue;
            foreach (GeneratedAsteroid b in all)
            {
                if (b.Id == a.Id) continue;
                double d = (a.Position - b.Position).Length;
                if (d > 400.0) continue;
                nearest = Math.Min(nearest, d - a.BoundingRadius - b.BoundingRadius);
            }
            total++;
            if (nearest < GalaxyRules.MinGap - 1e-3) below++;
            else if (nearest <= 100.0) within++;
        }
        Assert.AreEqual(0, below);
        Assert.GreaterOrEqual(within / (double)total, 0.8, $"{within} of {total} nearest gaps are 25-100 m");
    }

    [Test]
    public void SizesRunFrom10To100000WithManySmallAndFewBig()
    {
        var masses = new List<double>();
        var generator = new AsteroidGenerator(Seed);
        // A few fields' worth: the home field and some others.
        foreach (long cx in new long[] { 0, 1, -1 })
            foreach (long cy in new long[] { 0, 1 })
            {
                GalaxyField field = GalaxyLayout.FieldOfCell(Seed, new Long3(cx, cy, 0));
                if (field == null) continue;
                foreach (GeneratedAsteroid a in generator.Generate(field.Centre.Sector)) masses.Add(a.Mass);
            }
        Assert.Greater(masses.Count, 1500);
        Assert.GreaterOrEqual(masses.Min(), GalaxyRules.MinMass);
        Assert.LessOrEqual(masses.Max(), GalaxyRules.MaxMass);
        masses.Sort();
        double median = masses[masses.Count / 2];
        Assert.Less(median, 500.0, "most rocks are small");
        double bigShare = masses.Count(m => m > 5000.0) / (double)masses.Count;
        Assert.Less(bigShare, 0.12, "few are big");
        Assert.Greater(masses.Max(), 1000.0);
    }

    [Test]
    public void AboutOneInTenSpinsAndOnlySlowly()
    {
        var generator = new AsteroidGenerator(Seed);
        GeneratedAsteroid[] all = Around(generator, DenseSector(Seed), 1);
        int spinning = 0;
        foreach (GeneratedAsteroid a in all)
        {
            if (!a.Spins) continue;
            spinning++;
            Assert.That(a.Spin.Length, Is.InRange(GalaxyRules.MinSpin - 1e-9, GalaxyRules.MaxSpin + 1e-9));
        }
        double share = spinning / (double)all.Length;
        Assert.That(share, Is.InRange(0.07, 0.13));
    }

    [Test]
    public void EveryAsteroidIsMadeOfAFamilyMemberMakeup()
    {
        var generator = new AsteroidGenerator(Seed);
        GeneratedAsteroid[] all = Around(generator, DenseSector(Seed), 1);
        var families = new HashSet<ulong>();
        foreach (GeneratedAsteroid a in all)
        {
            families.Add(a.Family.Id);
            AsteroidMakeup makeup = a.Makeup();
            Assert.AreEqual(a.Family.Natural, makeup.Natural);
            Assert.IsTrue(IsAsteroidNatural(makeup.Natural));
            Assert.That(makeup.Elements.Length, Is.InRange(4, 6)); // the signature, the second ore, 2 or 3 traces and maybe a second natural material
            Assert.AreEqual(a.Family.Signature, makeup.Elements[0], "the signature is in every asteroid");
            Assert.AreEqual(makeup.Elements.Length, makeup.Richness.Length);
            Assert.AreEqual(makeup.Elements.Length, new HashSet<Matter>(makeup.Elements).Count, "no element twice");
            Assert.That(makeup.Richness[0], Is.InRange(1.3f, 3.2f), "the signature is rich");
            Assert.AreEqual(a.Family.Second, makeup.Elements[1], "the second ore is in every asteroid");
            for (int i = 2; i < makeup.Richness.Length; i++)
            {
                if (MatterInfo.IsNatural(makeup.Elements[i]))
                    Assert.That(makeup.Richness[i], Is.InRange(AsteroidFamily.CoverTraceMin, AsteroidFamily.CoverTraceMax), "a little of a second natural material");
                else Assert.That(makeup.Richness[i], Is.InRange(AsteroidFamily.TraceMin, AsteroidFamily.TraceMax), "the rest are traces");
                if (!MatterInfo.IsNatural(makeup.Elements[i])) Assert.AreEqual(MatterGroup.Element, MatterInfo.Group(makeup.Elements[i]));
            }
            Matter[] palette = makeup.Palette();
            Assert.AreEqual(makeup.Elements.Length + 1, palette.Length);
            Assert.LessOrEqual(palette.Length, AsteroidMakeupLimits.MaxSlots);
            Assert.IsTrue(IsAsteroidNatural(palette[0]));
        }
        // One field is one family, and the three fields around its centre sector's neighbours stay in it.
        Assert.AreEqual(1, families.Count, "the home field's sectors all belong to one family");
    }

    [Test]
    public void AFieldsTraceElementsAreRandomPerAsteroid_SoAFieldHasALittleOfMuch()
    {
        var generator = new AsteroidGenerator(Seed);
        GeneratedAsteroid[] all = Around(generator, DenseSector(Seed), 1);
        var traces = new HashSet<Matter>();
        foreach (GeneratedAsteroid a in all)
        {
            AsteroidMakeup mk = a.Makeup();
            Assert.AreEqual(a.Family.Natural, mk.Natural, "the family's natural material is every rock's bulk");
            for (int i = 1; i < mk.Elements.Length; i++) traces.Add(mk.Elements[i]);
        }
        Assert.GreaterOrEqual(traces.Count, 6, "across a field the trace elements cover most of the elements");
    }

    [Test]
    public void AFieldHasThreeMattersOfItsOwn_AboutHalfAQuarterAndATenth()
    {
        double natural = 0, signature = 0, second = 0, traces = 0;
        int n = 0;
        for (ulong id = 1; id <= 400; id++)
        {
            AsteroidFamily f = AsteroidFamily.Make(id * 7919UL);
            Assert.AreNotEqual(f.Signature, f.Second);
            Assert.IsFalse(MatterInfo.IsNatural(f.Second));
            double own = 0;
            for (ulong rock = 1; rock <= 20; rock++)
            {
                AsteroidMakeup m = f.MakeupFor(rock * 104729UL + id);
                float[] s = m.Shares();
                double total = 0, rest = 0;
                for (int i = 0; i < s.Length; i++) { total += s[i]; if (i > 2) rest += s[i]; }
                Assert.AreEqual(1.0, total, 1e-4);
                natural += s[0]; signature += s[1]; second += s[2]; traces += rest;
                own += s[2]; n++;
            }
            Assert.That(own / 20, Is.InRange(0.05, 0.14), f.Name + ": enough of the second ore to mine for");
        }
        Assert.That(natural / n, Is.InRange(0.42, 0.58));
        Assert.That(signature / n, Is.InRange(0.24, 0.36));
        Assert.That(second / n, Is.InRange(0.08, 0.12));
        Assert.That(traces / n, Is.InRange(0.04, 0.16));
    }

    [Test]
    public void AsteroidsOfAFieldVaryALittle()
    {
        var generator = new AsteroidGenerator(Seed);
        GeneratedAsteroid[] all = generator.Generate(DenseSector(Seed));
        var seen = new HashSet<string>();
        foreach (GeneratedAsteroid a in all) seen.Add(string.Join(",", a.Makeup().Elements));
        Assert.Greater(seen.Count, 1, "some leave an element out");
        // The family's richest element is richer than the rest, on average.
        double sig = 0, other = 0; int n = 0, m = 0;
        foreach (GeneratedAsteroid a in all)
        {
            AsteroidMakeup mk = a.Makeup();
            sig += mk.Richness[0]; n++;
            for (int i = 1; i < mk.Richness.Length; i++) { other += mk.Richness[i]; m++; }
        }
        Assert.Greater(sig / n, other / m);
    }

    [Test]
    public void FamiliesAreStablePerIdAndDifferBetweenIds()
    {
        AsteroidFamily a = AsteroidFamily.Make(42), b = AsteroidFamily.Make(42), c = AsteroidFamily.Make(43);
        Assert.AreEqual(a.Natural, b.Natural);
        CollectionAssert.AreEqual(a.Elements, b.Elements);
        var kinds = new HashSet<Matter>();
        for (ulong i = 0; i < 300; i++) kinds.Add(AsteroidFamily.Make(i).Signature);
        Assert.Greater(kinds.Count, 6, "many different fields are known for different things");
        int titanium = 0, iron = 0;
        for (ulong i = 0; i < 2000; i++)
        {
            Matter s = AsteroidFamily.Make(i).Signature;
            if (s == Matter.Titanium) titanium++;
            if (s == Matter.Iron) iron++;
        }
        Assert.Greater(iron, titanium * 2, "a titanium field is rarer than an iron one");
        Assert.Greater(titanium, 20);
        Assert.IsNotNull(c.Name);
    }

    [Test]
    public void FamiliesFollowTheMakeupRules()
    {
        for (ulong i = 0; i < 500; i++)
        {
            AsteroidFamily f = AsteroidFamily.Make(i);
            Assert.That(f.Elements.Length, Is.InRange(2, 5));
            Assert.IsTrue(IsAsteroidNatural(f.Natural));
            Assert.AreEqual(f.Elements.Length, new HashSet<Matter>(f.Elements).Count);
            for (int k = 2; k < f.Elements.Length; k++)
                Assert.LessOrEqual(AsteroidFamily.Rarity(f.Elements[k - 1]), AsteroidFamily.Rarity(f.Elements[k]), "after the signature, rarest first");
            Assert.Greater(f.Richness[0], 1.7f);
            Assert.That(f.MassAt(0.0), Is.EqualTo(f.MinMass).Within(1e-6));
            Assert.That(f.MinMass, Is.InRange(GalaxyRules.MinMass - 1e-9, 80.0));
            Assert.That(f.MassAt(0.999999), Is.LessThanOrEqualTo(GalaxyRules.MaxMass + 1e-6));
            Assert.Less(f.MassAt(0.5), f.MassAt(0.9));
        }
    }

    [Test]
    public void NothingIsGeneratedOnTheStartOrTheHomeStations()
    {
        for (long seed = Seed; seed < Seed + 6; seed++)
        {
            var generator = new AsteroidGenerator(seed);
            for (long z = -1; z <= 1; z++) for (long y = -1; y <= 1; y++) for (long x = -1; x <= 1; x++)
                foreach (GeneratedAsteroid a in generator.Generate(new Long3(x, y, z)))
                {
                    Double3 p = a.Position - GalacticPosition.Zero;
                    Assert.GreaterOrEqual(p.Length - a.BoundingRadius, GalaxyRules.StartClearance - 1e-6, "clear of the start");
                    foreach (Double3 s in GalaxyRules.HomeStations)
                        Assert.GreaterOrEqual((p - s).Length - a.BoundingRadius, GalaxyRules.StationClearance - 1e-6, "clear of a station");
                }
        }
    }

    [Test]
    public void TheShipStartsAmongTheHomeFieldsAsteroids()
    {
        // Every seed's home field is around the start: there are generated asteroids within a few hundred metres of it.
        for (long seed = Seed; seed < Seed + 6; seed++)
        {
            var generator = new AsteroidGenerator(seed);
            int near = 0;
            for (long z = -1; z <= 1; z++) for (long y = -1; y <= 1; y++) for (long x = -1; x <= 1; x++)
                foreach (GeneratedAsteroid a in generator.Generate(new Long3(x, y, z)))
                    if ((a.Position - GalacticPosition.Zero).Length < 400.0) near++;
            Assert.Greater(near, 3, "seed " + seed + ": asteroids near the start");
        }
    }

    [Test]
    public void AsteroidsStayInsideTheirSectorAndHaveUniqueIds()
    {
        var generator = new AsteroidGenerator(Seed);
        Long3 sector = DenseSector(Seed);
        GeneratedAsteroid[] all = generator.Generate(sector);
        var ids = new HashSet<BodyId>();
        foreach (GeneratedAsteroid a in all)
        {
            Assert.AreEqual(sector, a.Position.Sector);
            Assert.AreEqual(sector, a.Id.Sector);
            Assert.IsTrue(ids.Add(a.Id), "unique");
            Assert.That(a.Id.Index, Is.InRange(0, 7999));
            Assert.IsTrue(a.Id.IsGenerated);
            Assert.LessOrEqual(a.BoundingRadius, GalaxyRules.MaxBoundingRadius);
            Assert.GreaterOrEqual(a.BoundingRadius, BodyResolution.RadiusOfMass(a.Mass) * 0.99);
            Assert.That(a.Mass, Is.InRange(GalaxyRules.MinMass, GalaxyRules.MaxMass));
            Assert.AreEqual(0.5, a.Spacing, 1e-6);
        }
    }

    [Test]
    public void TwoCellsApartCanNeverConflict()
    {
        // The generator only checks adjacent cells; that is enough while this holds.
        double closest = 2.0 * GalaxyRules.CellSize - GalaxyRules.Jitter * GalaxyRules.CellSize;
        Assert.Less(2.0 * GalaxyRules.MaxBoundingRadius + GalaxyRules.MinGap, closest);
        Assert.AreEqual(GalacticPosition.SectorSize, GalaxyRules.CellSize * GalaxyRules.CellsPerSector);
    }

    [Test]
    public void ASpecBuildsTheBodyTheAsteroidStandsFor()
    {
        var generator = new AsteroidGenerator(Seed);
        GeneratedAsteroid[] all = generator.Generate(DenseSector(Seed));
        foreach (GeneratedAsteroid a in all.Take(200))
        {
            BodySpec spec = a.ToSpec();
            Assert.AreEqual(a.Spacing, spec.spacing, 1e-6);
            Assert.AreEqual(spec.palette.Length, spec.richness.Length);
            Assert.AreEqual((int)a.Family.Natural, spec.palette[0]);
            Assert.That(spec.palette.Length, Is.InRange(3, 7)); // natural, signature, 1 to 4 traces, maybe a second natural material
            Assert.That(spec.radiusFraction, Is.InRange(0.01f, 0.48f));
            Assert.That(spec.lumpiness, Is.InRange(0f, 0.2f));
            double voxels = spec.bodySize / spec.spacing;
            Assert.AreEqual(0, ((int)Math.Round(voxels)) & ((int)Math.Round(voxels) - 1));
            Assert.IsFalse(string.IsNullOrEmpty(spec.worldSeed));
        }
        // Two asteroids never share a world seed (so no two have the same shape).
        Assert.AreEqual(all.Length, all.Select(a => a.ToSpec().worldSeed).Distinct().Count());
    }

    [Test]
    public void GeneratingADenseSectorIsFastEnoughForAWorkerThread()
    {
        var generator = new AsteroidGenerator(Seed);
        Long3 sector = DenseSector(Seed);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        GeneratedAsteroid[] all = generator.Generate(sector);
        clock.Stop();
        Assert.Greater(all.Length, 500);
        Assert.Less(clock.ElapsedMilliseconds, 3000, $"{all.Length} asteroids in {clock.ElapsedMilliseconds} ms");
    }

    // ---------------------------------------------------------------- what the player changed

    static BodyRecord Record(BodyId id, Long3 sector, bool voxels = false) => new BodyRecord
    {
        Id = id, Position = new GalacticPosition(sector, new Double3(10, -20, 30.5)), Rotation = new Quat4(0, 0, 0.7f, 0.7f),
        Velocity = new Double3(1, 0, -2), AngularVelocity = new Double3(0, 0.1, 0), HasVoxels = voxels,
        Spec = new BodySpec { mass = 123, spacing = 0.5f, bodySize = 8, radiusFraction = 0.2f, lumpiness = 0.05f, lumpFrequency = 3, detailLayers = 3, palette = new[] { 0, 5, 1 }, richness = new[] { 1f, 2f, 1f }, worldSeed = "x" },
    };

    [Test]
    public void AReplacedBodyIsNotGeneratedAgain()
    {
        var world = new WorldRecords(Seed);
        var a = new BodyId(new Long3(1, 2, 3), 10);
        var b = new BodyId(new Long3(1, 2, 3), 11);
        var c = new BodyId(new Long3(1, 2, 3), 12);
        Assert.IsFalse(world.Replaced(a));
        world.Put(Record(a, new Long3(1, 2, 3)));
        world.Consume(b);
        Assert.IsTrue(world.Replaced(a));
        Assert.IsTrue(world.Replaced(b));
        Assert.IsFalse(world.Replaced(c));
        Assert.IsTrue(world.IsConsumed(b));
        Assert.IsFalse(world.IsConsumed(a));
        world.Consume(a); // a changed body then used up: no record, never again
        Assert.IsTrue(world.IsConsumed(a));
        Assert.IsFalse(world.HasRecord(a));
        Assert.AreEqual(0, world.RecordCount);
        Assert.AreEqual(2, world.ConsumedCount);
    }

    [Test]
    public void ARecordIsFoundByTheSectorItIsInNow()
    {
        var world = new WorldRecords(Seed);
        var id = new BodyId(new Long3(0, 0, 0), 5);
        world.Put(Record(id, new Long3(0, 0, 0)));
        Assert.AreEqual(1, world.InSector(new Long3(0, 0, 0)).Count);
        world.Put(Record(id, new Long3(4, 0, 0))); // towed away
        Assert.AreEqual(0, world.InSector(new Long3(0, 0, 0)).Count);
        Assert.AreEqual(1, world.InSector(new Long3(4, 0, 0)).Count);
        Assert.AreEqual(1, world.RecordCount);
        world.Forget(id);
        Assert.AreEqual(0, world.InSector(new Long3(4, 0, 0)).Count);
        Assert.IsFalse(world.Replaced(id), "forgetting is not consuming");
    }

    [Test]
    public void NewBodiesGetNewIdsCountingDown()
    {
        var world = new WorldRecords(Seed);
        var sector = new Long3(2, 2, 2);
        BodyId first = world.NewId(sector), second = world.NewId(sector);
        Assert.AreEqual(-1, first.Index);
        Assert.AreEqual(-2, second.Index);
        Assert.AreNotEqual(first, second);
        Assert.IsFalse(first.IsGenerated);
        world.Consume(first); // a made body used up leaves no entry: its id is never reused
        Assert.AreEqual(0, world.ConsumedCount);
        Assert.AreEqual(-3, world.NewId(sector).Index);
    }

    [Test]
    public void TheWorldRecordsSurviveASaveAndLoad()
    {
        var world = new WorldRecords(Seed);
        var a = new BodyId(new Long3(1, 2, 3), 10);
        var b = new BodyId(new Long3(-1, 0, 3), 99);
        world.Put(Record(a, new Long3(1, 2, 3), voxels: true));
        world.Consume(b);
        world.NewId(new Long3(0, 0, 0));
        WorldSaveData data = world.ToData();

        WorldRecords back = WorldRecords.FromData(data, Seed);
        Assert.AreEqual(1, back.CreatedCount);
        Assert.IsTrue(back.IsConsumed(b));
        BodyRecord r = back.Get(a);
        Assert.IsNotNull(r);
        Assert.AreEqual(new GalacticPosition(new Long3(1, 2, 3), new Double3(10, -20, 30.5)), r.Position);
        Assert.AreEqual(0.7f, r.Rotation.Z, 1e-6);
        Assert.AreEqual(-2.0, r.Velocity.Z, 1e-6);
        Assert.IsTrue(r.HasVoxels);
        Assert.AreEqual("1_2_3_10.bytes", r.VoxelFile);
        CollectionAssert.AreEqual(new[] { 0, 5, 1 }, r.Spec.palette);
        Assert.AreEqual(1, back.InSector(new Long3(1, 2, 3)).Count);

        // Through JSON text as the game saves it.
        string json = UnityEngine.JsonUtility.ToJson(data);
        WorldRecords viaJson = WorldRecords.FromData(UnityEngine.JsonUtility.FromJson<WorldSaveData>(json), Seed);
        Assert.IsTrue(viaJson.IsConsumed(b));
        Assert.AreEqual(a, viaJson.Get(a).Id);
    }

    [Test]
    public void ASaveFromAnotherGalaxyIsIgnored()
    {
        var world = new WorldRecords(Seed);
        world.Consume(new BodyId(Long3.Zero, 1));
        WorldRecords other = WorldRecords.FromData(world.ToData(), Seed + 1);
        Assert.AreEqual(0, other.ConsumedCount);
        Assert.AreEqual(Seed + 1, other.GalaxySeed);
        Assert.AreEqual(0, WorldRecords.FromData(null, Seed).ConsumedCount);
    }

    [Test]
    public void TheGalaxySeedIsSavedWithThePlayerAndClearedByANewGame()
    {
        var state = new PlayerState();
        Assert.AreEqual(0, state.GalaxySeed);
        state.GalaxySeed = 777000111222L;
        PlayerData data = state.ToData();
        Assert.AreEqual(777000111222L, data.galaxySeed);
        var other = new PlayerState();
        other.Apply(UnityEngine.JsonUtility.FromJson<PlayerData>(UnityEngine.JsonUtility.ToJson(data)));
        Assert.AreEqual(777000111222L, other.GalaxySeed);
        other.NewGame();
        Assert.AreEqual(0, other.GalaxySeed, "a new game gets a new galaxy");
        // A save from before the seed existed loads as no seed.
        var old = new PlayerState();
        old.Apply(new PlayerData { credits = 5, parts = new int[0] });
        Assert.AreEqual(0, old.GalaxySeed);
    }
}

/// <summary>Limits of what the voxel bodies can hold, repeated for the tests (AsteroidOres.MaxAsteroidSlots).</summary>
static class AsteroidMakeupLimits
{
    public const int MaxSlots = 7; // natural, signature, up to 4 traces, and maybe a second natural material
}
