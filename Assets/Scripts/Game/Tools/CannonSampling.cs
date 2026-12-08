using System.Collections.Generic;
using Fraktalia.VoxelGen;
using UnityEngine;

/// <summary>
/// Reads what a body is made of at a place, for the chips a hit throws off. The voxels know: each palette slot has its own layer, the same
/// ones the grinder reads, and rock near the surface is mostly the natural material, so the first chips of a fresh crater come out that way
/// without any rule saying so. Where the voxels can't be read (a chunk still being updated, no rock under the points) it falls back on the body's
/// ledger, leaning on the natural materials, because chips come off the outside first.
/// </summary>
public static class CannonSampling
{
    /// <summary>How much more the natural materials weigh in the ledger fallback.</summary>
    public const float NaturalBias = 3f;
    /// <summary>How far from the crater's middle the extra sample points are, as a fraction of its radius.</summary>
    const float SpreadFraction = 0.6f;

    static readonly List<Matter> kinds = new List<Matter>();
    static readonly List<float> amounts = new List<float>();

    /// <summary>The makeup of the rock around WorldPoint, within about Radius metres. Call it before cutting there.</summary>
    public static CannonMakeup Makeup(AsteroidBody body, Vector3 worldPoint, float radius)
    {
        if (body == null) return CannonMakeup.Regolith;
        int slots = Mathf.Min(body.SlotCount, AsteroidOres.MaxSlots);
        kinds.Clear();
        amounts.Clear();
        for (int s = 0; s < slots; s++)
        {
            kinds.Add(body.SlotMatter(s));
            amounts.Add(0f);
        }

        float spread = Mathf.Max(0.05f, radius * SpreadFraction);
        bool any = Read(body, worldPoint, slots);
        any |= Read(body, worldPoint + Vector3.right * spread, slots);
        any |= Read(body, worldPoint - Vector3.right * spread, slots);
        any |= Read(body, worldPoint + Vector3.up * spread, slots);
        any |= Read(body, worldPoint - Vector3.up * spread, slots);
        any |= Read(body, worldPoint + Vector3.forward * spread, slots);
        any |= Read(body, worldPoint - Vector3.forward * spread, slots);
        if (any)
        {
            CannonMakeup read = CannonMakeup.FromAmounts(kinds, amounts);
            if (read.Count > 0 && read != CannonMakeup.Regolith) return read;
        }

        amounts.Clear();
        for (int s = 0; s < slots; s++) amounts.Add(body.SlotMass(s));
        return CannonMakeup.FromLedger(kinds, amounts, NaturalBias);
    }

    /// <summary>Adds the ore layers at one world point to the amounts, if it is in readable rock. True if it was.</summary>
    static bool Read(AsteroidBody body, Vector3 point, int slots)
    {
        foreach (VoxelGenerator g in body.Chunks)
        {
            if (g == null || !BodyRaycast.Readable(g)) continue;
            Vector3 local = g.transform.InverseTransformPoint(point);
            float root = g.RootSize;
            if (local.x < 0f || local.y < 0f || local.z < 0f || local.x >= root || local.y >= root || local.z >= root) continue;

            byte depth = (byte)AsteroidCutter.EditDepth(g);
            int x = NativeVoxelTree.ConvertLocalToInner(local.x, root);
            int y = NativeVoxelTree.ConvertLocalToInner(local.y, root);
            int z = NativeVoxelTree.ConvertLocalToInner(local.z, root);
            if (g.Data.Length == 0 || g.Data[0]._PeekVoxelId_InnerCoordinate(x, y, z, depth) <= AsteroidBody.SurfaceLevel) return false; // not rock

            bool found = false;
            for (int s = 0; s < slots; s++)
            {
                int dimension = AsteroidOres.Dimension(s);
                if (dimension >= g.Data.Length) continue;
                float ore = g.Data[dimension]._PeekVoxelId_InnerCoordinate(x, y, z, depth);
                if (!(ore > 0f)) continue;
                amounts[s] += ore;
                found = true;
            }
            return found;
        }
        return false;
    }
}
