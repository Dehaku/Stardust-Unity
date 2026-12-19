using System;
using System.Collections.Generic;

/// <summary>
/// How clear a part's face is of the ship's own parts (PARTS.md, IDEAS.md "Exposure"). A face casts rays out along a direction:
/// one from each corner-most block of the face and one from its centre block (5 rays; 1 for a face of one block, fewer where
/// corners coincide). A ray gets out if it leaves the ship's grid without crossing another part's cell, and the exposure is the
/// fraction of the rays that do, 0 to 1. Only the ship's own cells block this milestone (scaffolds included: they fill their cells).
/// A thruster's nozzle looks out along its exhaust; a solar generator's face looks toward the stars: toward each of them in turn (LightRay),
/// each adding its own strength. Plain C#, tested in EditMode.
/// </summary>
public static class ShipExposure
{
    /// <summary>One light on a ship: the unit direction toward it in the ship's frame and how strong it is (a multiple of a panel's output).</summary>
    public readonly struct LightRay
    {
        public readonly Vec3 Toward;
        public readonly float Strength;
        public LightRay(Vec3 toward, float strength) { Toward = toward; Strength = strength; }
    }

    /// <summary>
    /// The fraction of a part's rays that get out. The rays start on the part's face with this outward Normal (a unit axis
    /// vector) and run along Direction (any length): 0 when Direction doesn't point out of the face at all.
    /// </summary>
    public static float OfFace(ShipDesign design, ShipPart part, Int3 normal, Vec3 direction)
    {
        Vec3 dir = direction.Normalized;
        if (dir.Dot(new Vec3(normal)) <= 1e-6f) return 0f;

        int axis = normal.X != 0 ? 0 : normal.Y != 0 ? 1 : 2;
        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        int plane = normal[axis] > 0 ? part.End[axis] - 1 : part.Origin[axis];
        Bounds(design, out Int3 min, out Int3 max);

        // The face's corner blocks and its centre block, each once.
        // Scratch space on the stack: solar panels are measured every few frames on every ship, so no garbage here.
        Span<int> us = stackalloc int[3];
        us[0] = part.Origin[u]; us[1] = part.End[u] - 1; us[2] = part.Origin[u] + (part.Footprint[u] - 1) / 2;
        Span<int> vs = stackalloc int[3];
        vs[0] = part.Origin[v]; vs[1] = part.End[v] - 1; vs[2] = part.Origin[v] + (part.Footprint[v] - 1) / 2;
        Span<Int3> seenBlocks = stackalloc Int3[5];
        int seenCount = 0;
        int total = 0, clear = 0;
        for (int k = 0; k < 5; k++)
        {
            int cu = k < 4 ? us[k & 1] : us[2], cv = k < 4 ? vs[k >> 1] : vs[2];
            Int3 block = new Int3(0, 0, 0).With(axis, plane).With(u, cu).With(v, cv);
            bool already = false;
            for (int s = 0; s < seenCount; s++) if (seenBlocks[s].Equals(block)) { already = true; break; }
            if (already) continue;
            seenBlocks[seenCount++] = block;
            total++;
            if (Escapes(design, part, block, normal, dir, min, max)) clear++;
        }
        return total > 0 ? (float)clear / total : 0f;
    }

    /// <summary>A thruster's exposure: its nozzle, on the side away from where it pushes, looking straight out.</summary>
    public static float Thruster(ShipDesign design, ShipPart part)
    {
        Int3 nozzle = -part.Facing;
        return OfFace(design, part, nozzle, new Vec3(nozzle));
    }

    /// <summary>A radiator's exposure: its facing face (the part's +Z, turned), looking straight out along the facing.</summary>
    public static float Radiator(ShipDesign design, ShipPart part) => OfFace(design, part, part.Facing, new Vec3(part.Facing));

    /// <summary>A solar generator's exposure to the star: rays from its face (the part's +Z, turned) toward the star (a direction in the ship's frame).</summary>
    public static float Star(ShipDesign design, ShipPart part, Vec3 towardStar) => OfFace(design, part, part.Facing, towardStar);

    /// <summary>
    /// What a solar generator makes, in kW: its full output x exposure x max(0, dot(its face's normal, the direction to the star)).
    /// </summary>
    public static float SolarOutput(ShipDesign design, ShipPart part, Vec3 towardStar)
    {
        float cosine = Math.Max(0f, new Vec3(part.Facing).Dot(towardStar.Normalized));
        return cosine > 0f ? part.PowerOutput * Star(design, part, towardStar) * cosine : 0f;
    }

    /// <summary>What a solar generator makes under several lights, in kW: the sum over the lights of its output toward each x that light's strength.</summary>
    public static float SolarOutput(ShipDesign design, ShipPart part, IReadOnlyList<LightRay> lights)
    {
        float sum = 0f;
        for (int i = 0; i < lights.Count; i++) sum += SolarOutput(design, part, lights[i].Toward) * lights[i].Strength;
        return sum;
    }

    /// <summary>A solar generator's exposure under several lights: the average of its exposure to each, weighted by strength (0 with no light).</summary>
    public static float Star(ShipDesign design, ShipPart part, IReadOnlyList<LightRay> lights)
    {
        float sum = 0f, weight = 0f;
        for (int i = 0; i < lights.Count; i++)
        {
            sum += Star(design, part, lights[i].Toward) * lights[i].Strength;
            weight += lights[i].Strength;
        }
        return weight > 0f ? sum / weight : 0f;
    }

    static void Bounds(ShipDesign design, out Int3 min, out Int3 max)
    {
        min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        max = new Int3(int.MinValue, int.MinValue, int.MinValue);
        foreach (ShipPart p in design.Parts)
        {
            min = Int3.Min(min, p.Origin);
            max = Int3.Max(max, p.End);
        }
    }

    /// <summary>Walks the grid cell by cell from the middle of a block's face along Dir; true if it leaves the ship's bounds without meeting another part.</summary>
    static bool Escapes(ShipDesign design, ShipPart part, Int3 block, Int3 normal, Vec3 dir, Int3 min, Int3 max)
    {
        const double Nudge = 1e-4; // starts just outside the face, so the first cell is the one in front of the block
        Span<double> p = stackalloc double[3], d = stackalloc double[3], tMax = stackalloc double[3], tDelta = stackalloc double[3];
        Span<int> cell = stackalloc int[3], step = stackalloc int[3];
        d[0] = dir.X; d[1] = dir.Y; d[2] = dir.Z;
        for (int a = 0; a < 3; a++)
        {
            p[a] = block[a] + 0.5 + normal[a] * 0.5 + d[a] * Nudge;
            cell[a] = (int)Math.Floor(p[a]);
            step[a] = d[a] > 1e-9 ? 1 : d[a] < -1e-9 ? -1 : 0;
            tDelta[a] = step[a] != 0 ? 1.0 / Math.Abs(d[a]) : double.PositiveInfinity;
            double edge = step[a] > 0 ? cell[a] + 1 : cell[a];
            tMax[a] = step[a] != 0 ? (edge - p[a]) / d[a] : double.PositiveInfinity;
        }

        int limit = 3 * ((max.X - min.X) + (max.Y - min.Y) + (max.Z - min.Z)) + 8;
        for (int i = 0; i < limit; i++)
        {
            // Out of the bounds on an axis and not heading back in: nothing more can block it.
            for (int a = 0; a < 3; a++)
            {
                if (cell[a] < min[a] && step[a] <= 0) return true;
                if (cell[a] >= max[a] && step[a] >= 0) return true;
            }
            ShipPart other = design.PartAt(new Int3(cell[0], cell[1], cell[2]));
            if (other != null && other != part) return false;

            int next = tMax[0] <= tMax[1] && tMax[0] <= tMax[2] ? 0 : tMax[1] <= tMax[2] ? 1 : 2;
            cell[next] += step[next];
            tMax[next] += tDelta[next];
        }
        return true;
    }
}
