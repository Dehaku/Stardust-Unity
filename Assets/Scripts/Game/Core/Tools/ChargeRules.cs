using System;

/// <summary>
/// The numbers behind the Charge launcher. Change them here; the launcher, the charges and the tests all read them. A launcher's tier is its
/// block count (1 block at tier 1, 27 at tier 2, 125 at tier 3): the charge it launches carries explosive in proportion, so the volume of the
/// blast follows the block count and its radius follows the cube root.
/// </summary>
public static class ChargeRules
{
    /// <summary>Seconds from sticking to going off (PARTS.md: 10).</summary>
    public const float FuseSeconds = 10f;
    /// <summary>The nominal blast radius of a one-block launcher's charge, in metres. The cluster's lobes reach about twice this at their furthest.</summary>
    public const float TierOneRadius = 2f;
    /// <summary>Explosive charge matter a charge costs per square metre of its nominal radius (the design's sphere version used the radius squared).</summary>
    public const float CostPerSquareMetre = 1.25f;
    /// <summary>A blast cannot carve finer than the body's voxels: its radius is at least this many of them.</summary>
    public const float MinVoxelRadius = 1.5f;
    /// <summary>The share of the Mass a blast removes that is thrown off as loose chips; the rest is the chunk.</summary>
    public const float ChipShare = 0.06f;
    /// <summary>Under this much Mass removed there is no chunk: the rock is just dust and chips.</summary>
    public const float MinChunkMass = 20f;
    /// <summary>How fast a launcher's charge leaves it, in m/s (on top of the ship's own velocity).</summary>
    public const float LaunchSpeed = 40f;
    /// <summary>How far a charge flies before it is lost, in metres.</summary>
    public const float FlightRange = 140f;
    /// <summary>Seconds a charge waits for its body to settle (edits still being applied) before it fizzles.</summary>
    public const float SettleWaitSeconds = 6f;
    /// <summary>Two charges' blasts overlap when they are closer than this times the sum of their radii; they then go off together.</summary>
    public const float ChainFactor = 1.3f;
    /// <summary>A ship part within this many metres of the blast's edge is destroyed (unless it is immune).</summary>
    public const float PartReach = 1.5f;

    /// <summary>The nominal blast radius for a launcher of this many blocks, in metres.</summary>
    public static float RadiusFor(int blocks) => TierOneRadius * (float)Math.Pow(Math.Max(1, blocks), 1.0 / 3.0);

    /// <summary>The explosive a charge from a launcher of this many blocks costs, in Mass of Explosive charge (5 at tier 1).</summary>
    public static float CostFor(int blocks)
    {
        float r = RadiusFor(blocks);
        return (float)Math.Max(1.0, Math.Round(CostPerSquareMetre * r * r));
    }

    /// <summary>
    /// The radius the crater really has on a body whose voxels are this far apart (metres): the charge's own, or at least MinVoxelRadius voxels
    /// (a body can't lose less than its voxels). A charge is never turned away for a body being coarse (see IsCoarse).
    /// </summary>
    public static float EffectiveRadius(float radius, float voxelSpacing) => Math.Max(radius, MinVoxelRadius * Math.Max(0f, voxelSpacing));

    /// <summary>True when the body is so coarse that the crater is bigger than the charge's own blast: the chunk is then only what the charge's own blast would have taken.</summary>
    public static bool IsCoarse(float radius, float voxelSpacing) => MinVoxelRadius * Math.Max(0f, voxelSpacing) > radius;

    /// <summary>
    /// The Mass the charge's own blast takes from a flat face of solid rock: the part of the shape (without its noise) below the surface plane,
    /// at the body's density (BodyResolution.MassPerCubicMetre). The shape's local Y is out of the surface. About 300 for a tier 1 charge.
    /// </summary>
    public static float NominalMass(BlastShape shape)
    {
        const int cells = 24;
        float reach = shape.Reach, step = 2f * reach / cells, cell = step * step * step;
        int inside = 0;
        for (int z = 0; z < cells; z++)
        for (int y = 0; y < cells / 2; y++) // the lower half: below the surface
        for (int x = 0; x < cells; x++)
        {
            var p = new Vec3(-reach + (x + 0.5f) * step, -reach + (y + 0.5f) * step, -reach + (z + 0.5f) * step);
            if (shape.Distance(p) < 0f) inside++;
        }
        return (float)(inside * (double)cell * BodyResolution.MassPerCubicMetre);
    }

    /// <summary>
    /// The Mass that leaves a body in a blast and the chunk and chips it makes: the crater takes removed, but when the body is coarse only the
    /// charge's own blast's rock (nominal) becomes a chunk and chips; the rest is dust. No chunk when under MinChunkMass.
    /// </summary>
    public static void Split(float removed, float nominal, bool coarse, out float chunk, out float chips)
    {
        float usable = coarse ? Math.Min(removed, Math.Max(0f, nominal)) : removed;
        chunk = usable >= MinChunkMass ? usable * (1f - ChipShare) : 0f;
        chips = usable - chunk;
    }

    /// <summary>How fast the chunk is thrown out along the surface normal, in m/s: lighter chunks fly faster, within limits.</summary>
    public static float EjectSpeed(float chunkMass)
    {
        double speed = 5.0 * Math.Pow(500.0 / Math.Max(1.0, chunkMass), 0.25);
        return (float)Math.Min(9.0, Math.Max(1.5, speed));
    }

    /// <summary>Seconds between beeps with this long left on the fuse: a slow tick at the start, nearly a whine at the end.</summary>
    public static float BeepInterval(float secondsLeft)
    {
        float t = Math.Min(1f, Math.Max(0f, secondsLeft / FuseSeconds));
        return 0.1f + 0.9f * t * t;
    }

    /// <summary>The speed the ship is knocked away at, in m/s, by a blast of this radius, this far (metres) from its edge.</summary>
    public static float KnockSpeed(float distance, float radius)
    {
        float reach = 6f * radius + 12f;
        float t = 1f - Math.Max(0f, distance) / reach;
        if (t <= 0f) return 0f;
        return 8f * (float)Math.Sqrt(radius / TierOneRadius) * t * t;
    }

    /// <summary>The most camera shake a blast gives (metres), by its radius.</summary>
    public static float ShakeFor(float radius) => Math.Min(0.6f, 0.12f * radius);

    // ------------------------------------------------------------------ the Vein and Seam charges

    /// <summary>How far from a Vein charge its vein is followed, in metres, for a launcher of this many blocks (6 at tier 1).</summary>
    public static float VeinReach(int blocks) => 6f * (float)Math.Pow(Math.Max(1, blocks), 1.0 / 3.0);

    /// <summary>What a charge of this kind costs in Explosive charge: a Vein charge twice a blast's, a Seam charge four times.</summary>
    public static float CostFor(int blocks, ChargeKind kind) => CostFor(blocks) * (kind == ChargeKind.Seam ? 4f : kind == ChargeKind.Vein ? 2f : 1f);

    /// <summary>Most chips a Vein or Seam charge throws: one per destroyed voxel up to this many.</summary>
    public const int MaxBlastChips = 100;
    /// <summary>The most a chip of a Vein or Seam charge weighs (a destroyed voxel of a coarse body holds far more), in Mass.</summary>
    public const float BlastChipMaxMass = 2.5f;
    /// <summary>Most bodies a Seam charge makes; smaller clusters past these go as chips.</summary>
    public const int MaxSeamBodies = 16;

    /// <summary>A Seam charge works on anything smaller than a planet.</summary>
    public static bool SeamWorksOn(double bodyMass) => bodyMass < BigBodyLayout.PlanetMinMass;

    /// <summary>
    /// How many chips Destroyed voxels make (one each, up to MaxBlastChips), and what each weighs: a voxel's Mass, but no more than
    /// BlastChipMaxMass and no less than a chip's least. Mass is not kept: the blast destroys the rest.
    /// </summary>
    public static int BlastChips(int destroyed, double voxelMass, out float chipMass)
    {
        chipMass = (float)Math.Max(CannonChips.MinMass, Math.Min(BlastChipMaxMass, voxelMass));
        return Math.Max(0, Math.Min(MaxBlastChips, destroyed));
    }
}

/// <summary>What a charge does: a plain blast (a crater and a chunk), a Vein charge (one vein cut free) or a Seam charge (a body split into its elements).</summary>
public enum ChargeKind { Blast, Vein, Seam }

/// <summary>A charge for the chain check: which body it is on, where (any shared frame, metres) and how far its blast reaches.</summary>
public readonly struct ChainNode
{
    public readonly int Host;
    public readonly Vec3 Position;
    public readonly float Radius;
    public ChainNode(int host, Vec3 position, float radius) { Host = host; Position = position; Radius = radius; }
}

/// <summary>Which charges go off together.</summary>
public static class ChargeChains
{
    /// <summary>
    /// The charges that go off with the one at Start: those on the same body whose blasts overlap it, and those that overlap them in turn.
    /// Start is first in the result, the others follow in the order they were reached.
    /// </summary>
    public static System.Collections.Generic.List<int> Group(System.Collections.Generic.IReadOnlyList<ChainNode> nodes, int start)
    {
        var result = new System.Collections.Generic.List<int> { start };
        var seen = new bool[nodes.Count];
        seen[start] = true;
        for (int i = 0; i < result.Count; i++)
        {
            ChainNode a = nodes[result[i]];
            for (int j = 0; j < nodes.Count; j++)
            {
                if (seen[j] || nodes[j].Host != a.Host) continue;
                float reach = ChargeRules.ChainFactor * (a.Radius + nodes[j].Radius);
                if ((nodes[j].Position - a.Position).SqrMagnitude > reach * reach) continue;
                seen[j] = true;
                result.Add(j);
            }
        }
        return result;
    }
}
