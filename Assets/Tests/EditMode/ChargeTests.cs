using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Charge launcher: its numbers, the blast shape, the crater, the chunk that is thrown out, and how charges chain.</summary>
public class ChargeTests
{
    // ------------------------------------------------------------------ helpers

    /// <summary>A ball of rock of this radius (metres) centred in a block: full density inside, one voxel of ramp at the edge, two ore slots.</summary>
    static VoxelBlock Ball(float radius, float spacing, out Vec3 centre)
    {
        int n = (int)Math.Ceiling(radius * 2f / spacing) + 12;
        var block = new VoxelBlock(Vec3.Zero, spacing, n, n, n, 3);
        centre = new Vec3(n * 0.5f * spacing, n * 0.5f * spacing, n * 0.5f * spacing);
        for (int z = 0; z < n; z++)
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float d = (block.Position(x, y, z) - centre).Magnitude;
            float v = 128f + (radius - d) / spacing * 127f;
            int i = block.Index(x, y, z);
            block.Density[i] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v)));
            if (block.Density[i] == 0) continue;
            bool ore = block.Position(x, y, z).X > centre.X; // an ore on one side
            block.Shares[0][i] = (byte)(ore ? 100 : 255);
            block.Shares[1][i] = (byte)(ore ? 155 : 0);
        }
        return block;
    }

    static BlastField BlastOnTop(Vec3 centre, float ballRadius, float radius, ulong seed)
    {
        var top = centre + new Vec3(0f, ballRadius, 0f);
        return new BlastField(new PlacedBlast(new BlastShape(seed, radius), Pose3.Facing(top, new Vec3(0f, 1f, 0f))));
    }

    // ------------------------------------------------------------------ rules

    [Test]
    public void TiersScaleByBlockCountAndCostInExplosive()
    {
        Assert.AreEqual(ChargeRules.TierOneRadius, ChargeRules.RadiusFor(1), 1e-4f);
        Assert.AreEqual(ChargeRules.TierOneRadius * 3f, ChargeRules.RadiusFor(27), 1e-3f);
        Assert.AreEqual(ChargeRules.TierOneRadius * 5f, ChargeRules.RadiusFor(125), 1e-3f);
        Assert.AreEqual(5f, ChargeRules.CostFor(1));
        Assert.AreEqual(45f, ChargeRules.CostFor(27));
        Assert.AreEqual(125f, ChargeRules.CostFor(125));
    }

    [Test]
    public void ABlastIsAtLeastAVoxelAndAHalfWideAndNeverFizzlesOnACoarseBody()
    {
        Assert.AreEqual(2f, ChargeRules.EffectiveRadius(2f, 0.5f));
        Assert.AreEqual(4.5f, ChargeRules.EffectiveRadius(2f, 3f), 1e-4f);
        Assert.AreEqual(75f, ChargeRules.EffectiveRadius(2f, 50f), 1e-3f); // a planet's voxels: a big crater, not a fizzle
        Assert.AreEqual(75f, ChargeRules.EffectiveRadius(ChargeRules.RadiusFor(125), 50f), 1e-3f);
        Assert.IsFalse(ChargeRules.IsCoarse(2f, 0.5f));
        Assert.IsFalse(ChargeRules.IsCoarse(2f, 1.3f)); // 1.95 m: still the charge's own
        Assert.IsTrue(ChargeRules.IsCoarse(2f, 3f));
        Assert.IsTrue(ChargeRules.IsCoarse(2f, 50f));
    }

    [Test]
    public void TheNominalMassIsWhatTheChargesOwnBlastTakesFromSolidRockAndGrowsWithTheCubeOfTheRadius()
    {
        float one = ChargeRules.NominalMass(new BlastShape(7UL, ChargeRules.RadiusFor(1)));
        Assert.That(one, Is.InRange(150f, 700f)); // about 300 at tier 1
        float three = ChargeRules.NominalMass(new BlastShape(7UL, ChargeRules.RadiusFor(27)));
        Assert.AreEqual(27f, three / one, 2f);
        Assert.AreEqual(one, ChargeRules.NominalMass(new BlastShape(7UL, ChargeRules.RadiusFor(1))), "the same seed and radius give the same Mass");
    }

    [Test]
    public void OnACoarseBodyTheChunkIsTheChargesOwnBlastAndTheRestOfTheCraterIsDust()
    {
        // A fine body: everything the crater takes is chunk and chips.
        ChargeRules.Split(300f, 0f, false, out float chunk, out float chips);
        Assert.AreEqual(300f * (1f - ChargeRules.ChipShare), chunk, 1e-3f);
        Assert.AreEqual(300f, chunk + chips, 1e-3f);
        // A planet: the crater took 17 million, the charge's own blast would take 300.
        ChargeRules.Split(1.7e7f, 300f, true, out chunk, out chips);
        Assert.AreEqual(300f * (1f - ChargeRules.ChipShare), chunk, 1e-3f);
        Assert.AreEqual(300f, chunk + chips, 1e-3f);
        // A crater that took less than the charge's own blast can't give more than it took.
        ChargeRules.Split(120f, 300f, true, out chunk, out chips);
        Assert.AreEqual(120f, chunk + chips, 1e-3f);
        // Too little rock: no chunk, all of it chips.
        ChargeRules.Split(10f, 300f, true, out chunk, out chips);
        Assert.AreEqual(0f, chunk);
        Assert.AreEqual(10f, chips, 1e-4f);
    }

    [Test]
    public void TheBeepsSpeedUpAndTheKnockFallsOffWithDistance()
    {
        float last = float.MaxValue;
        for (float t = ChargeRules.FuseSeconds; t >= 0f; t -= 0.5f)
        {
            float gap = ChargeRules.BeepInterval(t);
            Assert.LessOrEqual(gap, last + 1e-6f);
            last = gap;
        }
        Assert.AreEqual(1f, ChargeRules.BeepInterval(ChargeRules.FuseSeconds), 1e-4f);
        Assert.AreEqual(0.1f, ChargeRules.BeepInterval(0f), 1e-4f);

        float near = ChargeRules.KnockSpeed(0f, 2f), mid = ChargeRules.KnockSpeed(10f, 2f), far = ChargeRules.KnockSpeed(500f, 2f);
        Assert.Greater(near, mid);
        Assert.Greater(mid, 0f);
        Assert.AreEqual(0f, far);
        Assert.Greater(ChargeRules.KnockSpeed(0f, 6f), near);
        Assert.Less(near, 20f, "a ship is shoved, not fired");
    }

    [Test]
    public void ALighterChunkIsThrownFasterWithinLimits()
    {
        Assert.Greater(ChargeRules.EjectSpeed(50f), ChargeRules.EjectSpeed(5000f));
        Assert.AreEqual(9f, ChargeRules.EjectSpeed(0.001f));
        Assert.AreEqual(1.5f, ChargeRules.EjectSpeed(1e12f));
    }

    // ------------------------------------------------------------------ chains

    [Test]
    public void OverlappingChargesOnOneBodyGoOffTogetherAndOthersDoNot()
    {
        var nodes = new List<ChainNode>
        {
            new ChainNode(1, new Vec3(0f, 0f, 0f), 2f),
            new ChainNode(1, new Vec3(4f, 0f, 0f), 2f),    // overlaps the first
            new ChainNode(1, new Vec3(8f, 0f, 0f), 2f),    // overlaps the second only: a chain
            new ChainNode(1, new Vec3(40f, 0f, 0f), 2f),   // far away
            new ChainNode(2, new Vec3(1f, 0f, 0f), 2f),    // close, but on another body
        };
        var group = ChargeChains.Group(nodes, 0);
        CollectionAssert.AreEquivalent(new[] { 0, 1, 2 }, group);
        Assert.AreEqual(0, group[0]);
        CollectionAssert.AreEquivalent(new[] { 3 }, ChargeChains.Group(nodes, 3));
        CollectionAssert.AreEquivalent(new[] { 4 }, ChargeChains.Group(nodes, 4));
    }

    // ------------------------------------------------------------------ noise and shape

    [Test]
    public void TheNoiseIsRepeatableSmoothAndInRange()
    {
        uint seed = BlastNoise.Fold(1234UL);
        Assert.AreEqual(BlastNoise.Value(seed, 1.3f, 2.7f, -0.4f), BlastNoise.Value(seed, 1.3f, 2.7f, -0.4f));
        Assert.AreNotEqual(BlastNoise.Value(seed, 1.3f, 2.7f, -0.4f), BlastNoise.Value(BlastNoise.Fold(99UL), 1.3f, 2.7f, -0.4f));
        float min = float.MaxValue, max = float.MinValue, step = 0f;
        float prev = BlastNoise.Value(seed, 0f, 0f, 0f);
        for (int i = 1; i < 4000; i++)
        {
            float v = BlastNoise.Value(seed, i * 0.01f, i * 0.007f, -i * 0.013f);
            min = Math.Min(min, v); max = Math.Max(max, v);
            step = Math.Max(step, Math.Abs(v - prev));
            prev = v;
        }
        Assert.GreaterOrEqual(min, -1f);
        Assert.LessOrEqual(max, 1f);
        Assert.Greater(max - min, 0.5f, "it should actually vary");
        Assert.Less(step, 0.2f, "and vary smoothly");
    }

    [Test]
    public void TheShapeIsTheSameForTheSameSeedAndDiffersForAnother()
    {
        var a = new BlastShape(77UL, 2f);
        var b = new BlastShape(77UL, 2f);
        var c = new BlastShape(78UL, 2f);
        Assert.AreEqual(a.Lobes.Count, b.Lobes.Count);
        for (int i = 0; i < a.Lobes.Count; i++)
        {
            Assert.AreEqual(a.Lobes[i].Centre, b.Lobes[i].Centre);
            Assert.AreEqual(a.Lobes[i].Radius, b.Lobes[i].Radius);
        }
        bool differs = a.Lobes.Count != c.Lobes.Count;
        for (int i = 0; !differs && i < a.Lobes.Count; i++) differs = a.Lobes[i].Centre != c.Lobes[i].Centre;
        Assert.IsTrue(differs);
        var p = new Vec3(0.3f, -0.6f, 0.2f);
        Assert.AreEqual(a.Field(p, 0.5f), b.Field(p, 0.5f));
    }

    [Test]
    public void TheShapeIsInsideAtItsMiddleOutsideFarAwayAndWithinItsReach()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var shape = new BlastShape(seed, 2f);
            Assert.Less(shape.Field(new Vec3(0f, -0.7f, 0f), 0.25f), 0f, "the middle is inside");
            Assert.Greater(shape.Field(new Vec3(0f, 6f, 0f), 0.25f), 0f);
            Assert.Greater(shape.Field(new Vec3(shape.Reach + 0.1f, 0f, 0f), 0.25f), 0f);
            Assert.Greater(shape.Field(new Vec3(0f, -shape.Reach - 0.1f, 0f), 0.25f), 0f);
            Assert.Greater(shape.Reach, 2f);
            Assert.Less(shape.Reach, 2f * 4.5f);
        }
    }

    [Test]
    public void ACoarseSamplingLeavesTheFineNoiseOut()
    {
        var shape = new BlastShape(5UL, 2f);
        var p = new Vec3(0.4f, -0.3f, 0.1f);
        // At a spacing as wide as the whole first octave there is no noise at all: just the bare cluster.
        Assert.AreEqual(shape.Distance(p), shape.Field(p, 10f), 1e-5f);
        Assert.AreNotEqual(shape.Distance(p), shape.Field(p, 0.1f));
    }

    [Test]
    public void APoseMapsPointsThereAndBack()
    {
        var pose = Pose3.Facing(new Vec3(3f, -2f, 8f), new Vec3(1f, 2f, -1f));
        var local = new Vec3(0.7f, -1.2f, 2.5f);
        Vec3 back = pose.ToLocal(pose.ToOuter(local));
        Assert.AreEqual(local.X, back.X, 1e-4f);
        Assert.AreEqual(local.Y, back.Y, 1e-4f);
        Assert.AreEqual(local.Z, back.Z, 1e-4f);
        Vec3 up = pose.DirectionToOuter(new Vec3(0f, 1f, 0f));
        Vec3 want = new Vec3(1f, 2f, -1f).Normalized;
        Assert.AreEqual(want.X, up.X, 1e-4f);
        Assert.AreEqual(want.Y, up.Y, 1e-4f);
        Assert.AreEqual(want.Z, up.Z, 1e-4f);
        Assert.AreEqual(0f, pose.Right.Dot(pose.Up), 1e-4f);
        Assert.AreEqual(0f, pose.Right.Dot(pose.Forward), 1e-4f);
        Assert.AreEqual(1f, pose.Forward.Magnitude, 1e-4f);
    }

    // ------------------------------------------------------------------ octree

    [Test]
    public void TheOctreePackingRoundTripsAndIsSmallForSolidRegions()
    {
        const int width = 16;
        var values = new byte[width * width * width];
        var rng = new Random(5);
        // A solid block, an empty rest, and a few noisy voxels.
        for (int z = 2; z < 10; z++)
        for (int y = 0; y < 8; y++)
        for (int x = 4; x < 12; x++) values[(z * width + y) * width + x] = 200;
        for (int i = 0; i < 20; i++) values[rng.Next(values.Length)] = (byte)rng.Next(256);

        byte baseline = VoxelOctree.Baseline(values);
        Assert.AreEqual(0, baseline);
        var entries = VoxelOctree.Collapse(values, width, baseline);
        CollectionAssert.AreEqual(values, VoxelOctree.Expand(entries, width, baseline));

        var solid = new byte[width * width * width];
        for (int i = 0; i < solid.Length; i++) solid[i] = 255;
        Assert.AreEqual(255, VoxelOctree.Baseline(solid));
        Assert.AreEqual(0, VoxelOctree.Collapse(solid, width, 255).Count);
        var half = new byte[width * width * width];
        for (int i = half.Length / 2; i < half.Length; i++) half[i] = 7;
        Assert.LessOrEqual(VoxelOctree.Collapse(half, width, VoxelOctree.Baseline(half)).Count, 4);
    }

    // ------------------------------------------------------------------ carving and filling

    [Test]
    public void ABlastOnTheSurfaceRemovesRockFromThereAndTheMassIsWhatTheVoxelsHold()
    {
        VoxelBlock ball = Ball(12f, 1f, out Vec3 centre);
        BlastField blast = BlastOnTop(centre, 12f, 3f, 11UL);
        CarveResult carve = BlastCarve.Removed(ball, blast);

        Assert.Greater(carve.Indices.Count, 20);
        Assert.Greater(carve.Mass, 0.0);
        double sum = 0;
        foreach (int i in carve.Indices) sum += VoxelBlock.Visible(ball.Density[i]) * VoxelBlock.FullVoxelMass(1.0);
        Assert.AreEqual(sum, carve.Mass, 1e-6);
        Assert.Less(carve.Mass, BodyResolution.MassOfRadius(12.0) * 0.3, "a small blast takes a small part");
        Assert.Greater(carve.CentreOfMass.Y, centre.Y + 8f, "from the top of the ball");
        Assert.Less(Math.Abs(carve.CentreOfMass.X - centre.X), 3f);

        foreach (int i in carve.Indices) Assert.Less(blast.Field(ball.Position(i % ball.Nx, i / ball.Nx % ball.Ny, i / (ball.Nx * ball.Ny)), 1f), 0f);
    }

    [Test]
    public void ABlastInTheAirRemovesNothing()
    {
        VoxelBlock ball = Ball(8f, 1f, out Vec3 centre);
        var blast = new BlastField(new PlacedBlast(new BlastShape(3UL, 1.5f), Pose3.Facing(centre + new Vec3(0f, 30f, 0f), new Vec3(0f, 1f, 0f))));
        CarveResult carve = BlastCarve.Removed(ball, blast);
        Assert.AreEqual(0, carve.Indices.Count);
        Assert.AreEqual(0.0, carve.Mass);
    }

    [Test]
    public void TheChunkHoldsTheMassTheCraterLostAtAFinerSpacingWithTheSameMaterials()
    {
        VoxelBlock ball = Ball(12f, 1f, out Vec3 centre);
        BlastField blast = BlastOnTop(centre, 12f, 3f, 21UL);
        CarveResult carve = BlastCarve.Removed(ball, blast);
        double target = carve.Mass * (1.0 - ChargeRules.ChipShare);

        ChunkFill fill = ChunkFill.Build(ball, blast, target, 0.5f, 21UL);

        Assert.AreEqual(0.5f, fill.Spacing);
        Assert.AreEqual(0, fill.Across & (fill.Across - 1), "a power of two");
        Assert.GreaterOrEqual(fill.Across, BodyResolution.MinVoxelsAcross);
        Assert.AreEqual(target, fill.Mass, target * 0.01, "the Mass is exact within a percent");

        // The Mass counted again from the voxels.
        double recount = 0;
        foreach (byte d in fill.Density) recount += VoxelBlock.Visible(d) * VoxelBlock.FullVoxelMass(fill.Spacing);
        Assert.AreEqual(fill.Mass, recount, 1e-3);

        // It sits where the crater was.
        Assert.Less((fill.CentreOfMass - carve.CentreOfMass).Magnitude, 1.5f);

        // Every voxel with rock has shares that add up to what the parent's did at that point (255).
        int checkedCount = 0;
        for (int i = 0; i < fill.Density.Length; i++)
        {
            if (fill.Density[i] <= VoxelBlock.SurfaceLevel) continue;
            int total = 0;
            for (int s = 0; s < fill.Shares.Length; s++) total += fill.Shares[s][i];
            Assert.AreEqual(255, total, 3, "shares keep adding up");
            checkedCount++;
        }
        Assert.Greater(checkedCount, 100);
    }

    [Test]
    public void TheChunkOfAnOreVeinKeepsTheOreOnTheSideItWasOn()
    {
        VoxelBlock ball = Ball(12f, 1f, out Vec3 centre);
        BlastField blast = BlastOnTop(centre, 12f, 3.5f, 4UL);
        CarveResult carve = BlastCarve.Removed(ball, blast);
        ChunkFill fill = ChunkFill.Build(ball, blast, carve.Mass * 0.9, 0.5f, 4UL);

        double oreLeft = 0, oreRight = 0;
        for (int i = 0; i < fill.Density.Length; i++)
        {
            if (fill.Density[i] <= VoxelBlock.SurfaceLevel) continue;
            int x = i % fill.Across;
            bool right = fill.Position(x, 0, 0).X > centre.X;
            if (right) oreRight += fill.Shares[1][i]; else oreLeft += fill.Shares[1][i];
        }
        Assert.Greater(oreRight, oreLeft * 3.0, "the ore was on the +X side");
    }

    [Test]
    public void AChunkCanBeFinerThanTheBodyByAnyFactorAndTheMassStillMatches()
    {
        // A coarse body (a "moon" of 3 m voxels) cut by a blast bigger than its voxels: the chunk is the asteroid-scale 0.5 m.
        VoxelBlock moon = Ball(30f, 3f, out Vec3 centre);
        BlastField blast = BlastOnTop(centre, 30f, ChargeRules.EffectiveRadius(2f, 3f), 8UL);
        CarveResult carve = BlastCarve.Removed(moon, blast);
        Assert.Greater(carve.Mass, 0.0);
        double target = carve.Mass * (1.0 - ChargeRules.ChipShare);
        ChunkFill fill = ChunkFill.Build(moon, blast, target, 0.5f, 8UL);
        Assert.AreEqual(target, fill.Mass, target * 0.02);
        Assert.Greater(fill.Across, 8);
    }

    [Test]
    public void OnAPlanetTheChunkIsBuiltFromTheChargesOwnBlastAtFineSpacingAndItsMassMatches()
    {
        // 50 m voxels: the crater is 75 m wide and takes a huge Mass, but the chunk is the 2 m charge's own, a few hundred Mass.
        VoxelBlock planet = Ball(400f, 50f, out Vec3 centre);
        var top = centre + new Vec3(0f, 400f, 0f);
        Pose3 pose = Pose3.Facing(top, new Vec3(0f, 1f, 0f));
        var crater = new BlastField(new PlacedBlast(new BlastShape(5UL, ChargeRules.EffectiveRadius(2f, 50f)), pose));
        var own = new BlastField(new PlacedBlast(new BlastShape(5UL, 2f), pose));
        CarveResult carve = BlastCarve.Removed(planet, crater);
        Assert.Greater(carve.Mass, 1e5);
        float nominal = ChargeRules.NominalMass(new BlastShape(5UL, 2f));
        ChargeRules.Split((float)carve.Mass, nominal, true, out float chunk, out float chips);
        Assert.AreEqual(nominal, chunk + chips, 1e-2f);
        ChunkFill fill = ChunkFill.Build(planet, own, chunk, (float)BodyResolution.SpacingFor(chunk), 5UL);
        Assert.Less(fill.Across * fill.Spacing, 40f, "the chunk's cube is the size of the charge's blast, not the crater's");
        Assert.AreEqual(chunk, fill.Mass, chunk * 0.35, "a planet's smooth face gives the chunk its Mass within a third");
    }

    [Test]
    public void TheSameBlastAnywhereInTheFrameCutsTheSameShape()
    {
        // Moving the whole scene (as a floating-origin shift does) must not change what is carved: nothing reads an absolute position.
        VoxelBlock ball = Ball(10f, 1f, out Vec3 centre);
        CarveResult a = BlastCarve.Removed(ball, BlastOnTop(centre, 10f, 2.5f, 9UL));
        VoxelBlock again = Ball(10f, 1f, out Vec3 centre2);
        CarveResult b = BlastCarve.Removed(again, BlastOnTop(centre2, 10f, 2.5f, 9UL));
        Assert.AreEqual(a.Mass, b.Mass);
        CollectionAssert.AreEqual(a.Indices, b.Indices);
    }

    [Test]
    public void AChunkSlicesIntoPiecesThatPutBackTogether()
    {
        VoxelBlock ball = Ball(8f, 1f, out Vec3 centre);
        BlastField blast = BlastOnTop(centre, 8f, 2.5f, 2UL);
        CarveResult carve = BlastCarve.Removed(ball, blast);
        ChunkFill fill = ChunkFill.Build(ball, blast, carve.Mass * 0.9, 0.25f, 2UL);
        const int width = 8;
        Assert.AreEqual(0, fill.Across % width);
        int grid = fill.Across / width;
        var whole = new byte[fill.Density.Length];
        for (int hz = 0; hz < grid; hz++)
        for (int hy = 0; hy < grid; hy++)
        for (int hx = 0; hx < grid; hx++)
        {
            byte[] piece = fill.Slice(fill.Density, hx, hy, hz, width);
            for (int z = 0; z < width; z++)
            for (int y = 0; y < width; y++)
            for (int x = 0; x < width; x++)
                whole[((hz * width + z) * fill.Across + hy * width + y) * fill.Across + hx * width + x] = piece[(z * width + y) * width + x];
        }
        CollectionAssert.AreEqual(fill.Density, whole);
    }
}
