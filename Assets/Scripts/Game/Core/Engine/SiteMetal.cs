using System;

/// <summary>
/// The engine site's metal: a square picture of brushed, worn steel and its bumps, worked out in code (no store texture may be in this repo). It meets itself
/// at every edge, so it can be laid side by side. Four bytes a pixel, rows from the bottom. Plain C#.
/// </summary>
public static class SiteMetal
{
    /// <summary>Colour is a light grey to be multiplied by a material's own; Bumps is a normal map (x, y, z, opaque).</summary>
    public static void Make(int size, out byte[] colour, out byte[] bumps)
    {
        var rng = new Random(20261223);
        var high = new float[size * size];
        // Brushed: every row a little higher or lower, with long scratches along the rows.
        for (int y = 0; y < size; y++)
        {
            float row = (float)rng.NextDouble() - 0.5f;
            for (int x = 0; x < size; x++) high[y * size + x] = row * 0.5f + ((float)rng.NextDouble() - 0.5f) * 0.12f;
        }
        for (int i = 0; i < size * 4; i++)
        {
            int x = rng.Next(size), y = rng.Next(size), length = size / 12 + rng.Next(size / 3);
            float deep = ((float)rng.NextDouble() - 0.6f) * 0.7f;
            for (int k = 0; k < length; k++) high[y * size + (x + k) % size] += deep * (float)Math.Sin(Math.PI * (k + 0.5) / length);
        }
        // Worn spots and grime: soft blotches of two sizes.
        float[] wide = Blotches(rng, size, 4), small = Blotches(rng, size, 16);
        colour = new byte[size * size * 4];
        bumps = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                float grime = wide[i] * 0.65f + small[i] * 0.35f;
                float light = 0.80f + high[i] * 0.17f - Math.Max(0f, grime - 0.45f) * 0.75f + Math.Max(0f, 0.35f - grime) * 0.5f;
                byte grey = Byte(light);
                colour[i * 4] = grey; colour[i * 4 + 1] = Byte(light * 0.99f); colour[i * 4 + 2] = Byte(light * 0.965f); colour[i * 4 + 3] = 255;
                float dx = high[y * size + (x + 1) % size] - high[y * size + (x + size - 1) % size];
                float dy = high[(y + 1) % size * size + x] - high[(y + size - 1) % size * size + x];
                float nx = -dx * 0.35f, ny = -dy * 0.35f, scale = 1f / (float)Math.Sqrt(nx * nx + ny * ny + 1f);
                bumps[i * 4] = Byte(nx * scale * 0.5f + 0.5f); bumps[i * 4 + 1] = Byte(ny * scale * 0.5f + 0.5f); bumps[i * 4 + 2] = Byte(scale * 0.5f + 0.5f); bumps[i * 4 + 3] = 255;
            }
    }

    static byte Byte(float v) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v * 255f)));

    /// <summary>Smooth noise from 0 to 1 with this many cells across, the last meeting the first.</summary>
    static float[] Blotches(Random rng, int size, int cells)
    {
        var knots = new float[cells * cells];
        for (int i = 0; i < knots.Length; i++) knots[i] = (float)rng.NextDouble();
        var made = new float[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y * cells / size; int y0 = (int)v; float ty = Soft(v - y0);
            for (int x = 0; x < size; x++)
            {
                float u = (float)x * cells / size; int x0 = (int)u; float tx = Soft(u - x0);
                int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
                float a = knots[y0 * cells + x0] * (1f - tx) + knots[y0 * cells + x1] * tx, b = knots[y1 * cells + x0] * (1f - tx) + knots[y1 * cells + x1] * tx;
                made[y * size + x] = a * (1f - ty) + b * ty;
            }
        }
        return made;
    }

    static float Soft(float t) => t * t * (3f - 2f * t);
}
