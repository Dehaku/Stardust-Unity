using System;
using System.Collections.Generic;

/// <summary>
/// A body's cross-section on a cut plane: a grid of square cells lying in the plane, each marked as rock or empty. Lengths are in whatever
/// unit the caller sampled in (the game uses the body's own units); the cut starts at the plane coordinates (0, 0) and burns outward.
///
/// How exact it is: a cell is rock when the voxel nearest its centre is above the surface level, so the area is the count of rock cells times
/// the cell's area. The edge of the section is as blocky as the voxels (a cell is never finer than the body's voxel spacing, and is 1 to 2
/// voxels for most bodies), so the area is within about half a voxel along the whole outline: a few percent for a body more than ten voxels
/// across, and more on a sliver that is only a voxel or two thick. A big body is sampled at a coarser cell (its grid is capped), which keeps the
/// cost to a few thousand voxel reads.
///
/// From it the cut works out what it needs: the whole Area (the work to cut through), how far the burn has spread for the area done so far
/// (RadiusForArea: cells are burned nearest to the starting point first, so the scar grows outward as a disc clipped to the body), and the
/// outline cells to draw as the glowing scar. Plain C#, tested in EditMode; LaserSampler fills it in from a body's voxels.
/// </summary>
public sealed class LaserSection
{
    /// <summary>A section with no rock (the plane misses the body).</summary>
    public static readonly LaserSection Empty = new LaserSection(new bool[0], 0, 0, 1f, 0f, 0f);

    public readonly int Width, Height;
    /// <summary>Side of a cell.</summary>
    public readonly float Cell;
    /// <summary>Plane coordinates of the grid's lower corner: cell (i, j) spans X0 + i * Cell to X0 + (i + 1) * Cell.</summary>
    public readonly float X0, Y0;

    readonly bool[] rock;
    readonly float[] distances; // of each rock cell's centre from (0, 0), sorted

    /// <param name="rock">Width x Height cells, row by row (index j * Width + i).</param>
    public LaserSection(bool[] rock, int width, int height, float cell, float x0, float y0)
    {
        this.rock = rock; Width = width; Height = height; Cell = cell; X0 = x0; Y0 = y0;
        int n = 0;
        for (int i = 0; i < rock.Length; i++) if (rock[i]) n++;
        distances = new float[n];
        n = 0;
        for (int j = 0; j < height; j++)
            for (int i = 0; i < width; i++)
                if (rock[j * width + i]) distances[n++] = Distance(i, j);
        Array.Sort(distances);
    }

    /// <summary>How many cells are rock.</summary>
    public int RockCells => distances.Length;
    /// <summary>The cross-section's area.</summary>
    public float Area => distances.Length * Cell * Cell;
    /// <summary>The distance from the starting point to the furthest rock cell's centre (0 with no rock).</summary>
    public float Reach => distances.Length > 0 ? distances[distances.Length - 1] : 0f;

    public bool IsRock(int i, int j) => i >= 0 && j >= 0 && i < Width && j < Height && rock[j * Width + i];

    float CentreX(int i) => X0 + (i + 0.5f) * Cell;
    float CentreY(int j) => Y0 + (j + 0.5f) * Cell;
    float Distance(int i, int j)
    {
        float x = CentreX(i), y = CentreY(j);
        return (float)Math.Sqrt(x * x + y * y);
    }

    /// <summary>The area of the rock within this distance of the starting point.</summary>
    public float AreaWithin(float radius)
    {
        int lo = 0, hi = distances.Length; // first index whose distance is past the radius
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (distances[mid] <= radius) lo = mid + 1; else hi = mid;
        }
        return lo * Cell * Cell;
    }

    /// <summary>
    /// How far the burn has spread when this much area is done: the distance within which that much rock lies (smoothed between cells).
    /// At or past the whole area it is just beyond the furthest cell, so the whole section counts as burned.
    /// </summary>
    public float RadiusForArea(float area)
    {
        if (distances.Length == 0 || area <= 0f) return 0f;
        float cells = area / (Cell * Cell);
        if (cells >= distances.Length) return Reach + Cell;
        int k = (int)cells;
        float frac = cells - k;
        float next = distances[k];
        float before = k > 0 ? distances[k - 1] : 0f;
        return before + (next - before) * frac;
    }

    /// <summary>The smallest circle round the rock cells' bounding box: its centre in plane coordinates and its radius (0 with no rock).</summary>
    public float Extent(out float centreX, out float centreY)
    {
        centreX = centreY = 0f;
        int minI = int.MaxValue, minJ = int.MaxValue, maxI = -1, maxJ = -1;
        for (int j = 0; j < Height; j++)
            for (int i = 0; i < Width; i++)
            {
                if (!rock[j * Width + i]) continue;
                if (i < minI) minI = i;
                if (i > maxI) maxI = i;
                if (j < minJ) minJ = j;
                if (j > maxJ) maxJ = j;
            }
        if (maxI < 0) return 0f;
        centreX = X0 + (minI + maxI + 1) * 0.5f * Cell;
        centreY = Y0 + (minJ + maxJ + 1) * 0.5f * Cell;
        float halfX = (maxI - minI + 1) * 0.5f * Cell, halfY = (maxJ - minJ + 1) * 0.5f * Cell;
        return (float)Math.Sqrt(halfX * halfX + halfY * halfY);
    }

    /// <summary>
    /// The outline of the section: the middle of each edge between a rock cell and an empty one (or the edge of the grid), as plane
    /// coordinate pairs. Those whose rock cell is within Radius of the starting point go to Burned, the rest to Rest. Stops adding at Limit
    /// points in all. Returns how many it added.
    /// </summary>
    public int Outline(float radius, List<float> burned, List<float> rest, int limit)
    {
        int added = 0;
        float half = Cell * 0.5f;
        for (int j = 0; j < Height && added < limit; j++)
            for (int i = 0; i < Width && added < limit; i++)
            {
                if (!rock[j * Width + i]) continue;
                float x = CentreX(i), y = CentreY(j);
                List<float> into = Math.Sqrt(x * x + y * y) <= radius ? burned : rest;
                if (!IsRock(i - 1, j)) { into.Add(x - half); into.Add(y); added++; }
                if (!IsRock(i + 1, j)) { into.Add(x + half); into.Add(y); added++; }
                if (!IsRock(i, j - 1)) { into.Add(x); into.Add(y - half); added++; }
                if (!IsRock(i, j + 1)) { into.Add(x); into.Add(y + half); added++; }
            }
        return added;
    }
}
