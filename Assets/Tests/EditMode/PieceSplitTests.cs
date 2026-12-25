using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>Cutting part models into the pieces Builder drones put together (PieceSplit, PartPieces).</summary>
public class PieceSplitTests
{
    /// <summary>A box as a flat-shaded model has it: four corners of its own to each face.</summary>
    static void Box(List<Vec3> v, List<int> t, Vec3 centre, float size)
    {
        float h = size * 0.5f;
        for (int axis = 0; axis < 3; axis++)
            foreach (float side in new[] { -h, h })
            {
                int first = v.Count;
                foreach ((float a, float b) in new[] { (-h, -h), (h, -h), (h, h), (-h, h) })
                    v.Add(centre + (axis == 0 ? new Vec3(side, a, b) : axis == 1 ? new Vec3(a, side, b) : new Vec3(a, b, side)));
                t.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
    }

    [Test]
    public void EachSolidIsOnePiece()
    {
        var v = new List<Vec3>(); var t = new List<int>();
        Box(v, t, new Vec3(0, 0, 0), 1f);
        Box(v, t, new Vec3(3, 0, 0), 1f);
        int[] piece = PieceSplit.Split(v, t, out int count);
        Assert.AreEqual(2, count);
        Assert.AreEqual(1, piece.Take(12).Distinct().Count());
        Assert.AreNotEqual(piece[0], piece[12]);
    }

    [Test]
    public void ABoltGoesWithThePlateItIsOn()
    {
        var v = new List<Vec3>(); var t = new List<int>();
        Box(v, t, new Vec3(0, 0, 0), 1f);
        Box(v, t, new Vec3(3, 0, 0), 1f);
        Box(v, t, new Vec3(3, 0.55f, 0), 0.1f);
        int[] piece = PieceSplit.Split(v, t, out int count);
        Assert.AreEqual(2, count);
        Assert.AreEqual(piece[12], piece[24]);
    }

    [Test]
    public void NeverMorePiecesThanAsked()
    {
        var v = new List<Vec3>(); var t = new List<int>();
        for (int i = 0; i < 40; i++) Box(v, t, new Vec3(i * 2, 0, 0), 1f);
        int[] piece = PieceSplit.Split(v, t, out int count, 7);
        Assert.LessOrEqual(count, 7);
        Assert.Greater(count, 2);
        Assert.AreEqual(count, piece.Distinct().Count());
        Assert.AreEqual(count - 1, piece.Max());
    }

    [Test]
    public void NothingGivesNothing()
    {
        Assert.AreEqual(0, PieceSplit.Split(new List<Vec3>(), new List<int>(), out int count).Length);
        Assert.AreEqual(0, count);
    }

    [Test]
    public void APieceFliesForPartOfTheJob()
    {
        foreach (float job in new[] { 1f, 5f, 10f, 100f })
        {
            Assert.Greater(PieceSplit.FlySeconds(job), 0f);
            Assert.Less(PieceSplit.FlySeconds(job), job * 0.5f);
        }
    }

    /// <summary>The import step ran: every cut model's pieces are together exactly the whole mesh, and a new part look has enough of them to watch.</summary>
    [Test]
    public void PartModelsAreCutAndWhole()
    {
        int cut = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Prefabs/Stardust/Models" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Mesh mesh in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>())
            {
                if (path.EndsWith("ShredderRotor.fbx")) continue; // two materials of its own
                if (path.Contains("/Site_") || path.Contains("Parts_shredder")) { Assert.AreEqual(1, mesh.subMeshCount, path + " " + mesh.name); continue; }
                if (mesh.subMeshCount == 1) continue; // one solid
                cut++;
                long pieces = 0;
                for (int i = 1; i < mesh.subMeshCount; i++) pieces += mesh.GetIndexCount(i);
                Assert.AreEqual((long)mesh.GetIndexCount(0), pieces, path + " " + mesh.name);
                Assert.LessOrEqual(mesh.subMeshCount - 1, PieceSplit.MostPieces, path + " " + mesh.name);
            }
        }
        Assert.Greater(cut, 150);
    }
}
