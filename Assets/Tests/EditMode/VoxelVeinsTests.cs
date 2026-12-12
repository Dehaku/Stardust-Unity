using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Veins and element clusters for the Ooze beam and the Vein and Seam charges (VoxelVeins, ChunkFill.FromVoxels).</summary>
public class VoxelVeinsTests
{
    /// <summary>A 10 cube block, 0.5 m voxels, two slots: all rock of slot 0, with a 2x2x6 rod of slot 1 along X from (2,2,2).</summary>
    static VoxelBlock RodBlock()
    {
        var b = new VoxelBlock(Vec3.Zero, 0.5f, 10, 10, 10, 2);
        for (int i = 0; i < b.Count; i++) { b.Density[i] = 255; b.Shares[0][i] = 255; }
        for (int x = 2; x < 8; x++)
        for (int y = 2; y < 4; y++)
        for (int z = 2; z < 4; z++) { int i = b.Index(x, y, z); b.Shares[0][i] = 40; b.Shares[1][i] = 215; }
        return b;
    }

    [Test] public void TheDominantSlotIsTheBiggestShare()
    {
        VoxelBlock b = RodBlock();
        Assert.AreEqual(1, VoxelVeins.DominantSlot(b, b.Index(3, 3, 3)));
        Assert.AreEqual(0, VoxelVeins.DominantSlot(b, b.Index(0, 0, 0)));
        Assert.AreEqual(215f / 255f, VoxelVeins.ShareOf(b, b.Index(3, 3, 3), 1), 1e-4f);
    }

    [Test] public void AFloodFillFollowsOnlyItsElement()
    {
        VoxelBlock b = RodBlock();
        List<int> vein = VoxelVeins.FloodFill(b, b.Index(2, 2, 2), b.Position(2, 2, 2), 100f);
        Assert.AreEqual(6 * 2 * 2, vein.Count);
        foreach (int i in vein) Assert.AreEqual(1, VoxelVeins.DominantSlot(b, i));
    }

    [Test] public void AFloodFillStopsAtItsReach()
    {
        VoxelBlock b = RodBlock();
        // From the rod's end, 1.2 m reaches 2 voxels along it (0, 0.5 and 1.0 m) and their neighbours across.
        List<int> vein = VoxelVeins.FloodFill(b, b.Index(2, 2, 2), b.Position(2, 2, 2), 1.2f);
        foreach (int i in vein) Assert.LessOrEqual((VoxelVeins.CentreOf(b, i) - b.Position(2, 2, 2)).Magnitude, 1.2f + 1e-4f);
        Assert.Less(vein.Count, 24);
        Assert.Greater(vein.Count, 3);
    }

    [Test] public void ClustersSplitTheRockByElement()
    {
        VoxelBlock b = RodBlock();
        // A second rod of slot 1 not touching the first.
        for (int x = 2; x < 5; x++) { int i = b.Index(x, 7, 7); b.Shares[0][i] = 0; b.Shares[1][i] = 255; }
        var rest = new List<int>();
        var soft = new List<int>();
        List<VoxelVeins.Cluster> clusters = VoxelVeins.Clusters(b, s => s == 1, rest, soft);
        Assert.AreEqual(2, clusters.Count);
        Assert.AreEqual(24, clusters[0].Voxels.Count, "biggest first");
        Assert.AreEqual(3, clusters[1].Voxels.Count);
        Assert.AreEqual(1000 - 27, rest.Count);
        Assert.AreEqual(0, soft.Count);
        Assert.AreEqual(24 * VoxelBlock.FullVoxelMass(0.5), clusters[0].Mass, 1e-6);
    }

    [Test] public void TheSphereHoldsTheVeinAndNotItsVoxels()
    {
        VoxelBlock b = RodBlock();
        List<int> vein = VoxelVeins.FloodFill(b, b.Index(2, 2, 2), b.Position(2, 2, 2), 100f);
        VoxelVeins.Enclose(b, vein, out Vec3 centre, out float radius);
        foreach (int i in vein) Assert.Less((VoxelVeins.CentreOf(b, i) - centre).Magnitude, radius);
        List<int> around = VoxelVeins.Sphere(b, centre, radius, new HashSet<int>(vein));
        foreach (int i in around) Assert.AreNotEqual(1, VoxelVeins.DominantSlot(b, i));
        Assert.Greater(around.Count, 0);
    }

    [Test] public void TheNearestRockIsFound()
    {
        var b = new VoxelBlock(Vec3.Zero, 0.5f, 6, 6, 6, 1);
        int rock = b.Index(4, 4, 4);
        b.Density[rock] = 255;
        Assert.AreEqual(rock, VoxelVeins.NearestRock(b, new Vec3(1.9f, 1.9f, 1.9f), 1f));
        Assert.AreEqual(-1, VoxelVeins.NearestRock(b, new Vec3(0f, 0f, 0f), 1f));
    }

    [Test] public void AVeinChunkIsItsVoxelsAndOneElement()
    {
        VoxelBlock b = RodBlock();
        List<int> vein = VoxelVeins.FloodFill(b, b.Index(2, 2, 2), b.Position(2, 2, 2), 100f);
        ChunkFill fill = ChunkFill.FromVoxels(b, vein, 1);
        Assert.AreEqual(24 * VoxelBlock.FullVoxelMass(0.5), fill.Mass, 1e-6);
        Assert.AreEqual(0.5f, fill.Spacing);
        Assert.AreEqual(16, fill.Across, "6 voxels plus two empty each side, up to a power of two");
        int rock = 0;
        for (int i = 0; i < fill.Density.Length; i++)
        {
            if (fill.Density[i] == 0) { Assert.AreEqual(0, fill.Shares[1][i]); continue; }
            rock++;
            Assert.AreEqual(255, fill.Shares[1][i]);
            Assert.AreEqual(0, fill.Shares[0][i]);
        }
        Assert.AreEqual(24, rock);
        // The rod's middle, in the parent's frame: x from 1 to 3.5 m, y and z from 1 to 1.5 m.
        Assert.AreEqual(2.25f, fill.CentreOfMass.X, 1e-4f);
        Assert.AreEqual(1.25f, fill.CentreOfMass.Y, 1e-4f);
        // The cube is placed on the parent's grid: a voxel of the chunk sits on one of the parent's.
        Vec3 o = fill.Origin;
        Assert.AreEqual(0f, o.X / 0.5f - System.MathF.Round(o.X / 0.5f), 1e-4f);
    }
}
