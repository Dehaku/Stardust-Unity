using System;

/// <summary>
/// The tools bar's icons as shapes: how far a point is from a tool's drawing (negative inside), on a square from -1 to 1 with y up. ToolsBar turns them
/// into one small texture at start-up. Plain C#.
/// </summary>
public static class ToolIconShapes
{
    public static float Distance(ToolSlot slot, float x, float y)
    {
        switch (slot)
        {
            case ToolSlot.MassCannon: // a breech, a barrel and the slug leaving it
                return Min(Box(x, y, -0.55f, 0f, 0.27f, 0.4f), Box(x, y, -0.05f, 0f, 0.4f, 0.2f), Circle(x, y, 0.68f, 0f, 0.19f));
            case ToolSlot.LaserCutter: // a beam burning a spot
                return Min(Line(x, y, -0.8f, -0.8f, 0.2f, 0.2f, 0.1f),
                    Min(Line(x, y, 0.42f, 0.42f, 0.78f, 0.78f, 0.06f), Line(x, y, 0.42f, 0.02f, 0.76f, -0.18f, 0.06f), Line(x, y, 0.02f, 0.42f, -0.18f, 0.76f, 0.06f)),
                    Circle(x, y, 0.2f, 0.2f, 0.2f));
            case ToolSlot.ChargeLauncher: // a bomb with its fuse lit
                return Min(Circle(x, y, -0.14f, -0.2f, 0.52f), Line(x, y, 0.2f, 0.18f, 0.42f, 0.46f, 0.08f), Circle(x, y, 0.56f, 0.64f, 0.16f));
            case ToolSlot.OozeBeam: // a drop, with a shine in it
                return Math.Max(Taper(x, y, 0f, -0.24f, 0.48f, 0f, 0.82f, 0.03f), -Line(x, y, -0.22f, -0.3f, -0.1f, -0.46f, 0.07f));
            case ToolSlot.VeinCharge: // a charge with veins running from it
                return Min(Circle(x, y, 0f, 0f, 0.28f),
                    Min(Line(x, y, 0f, 0f, 0.3f, 0.5f, 0.08f), Line(x, y, 0.3f, 0.5f, 0.16f, 0.84f, 0.06f), Line(x, y, 0.3f, 0.5f, 0.68f, 0.66f, 0.06f)),
                    Min(Line(x, y, 0f, 0f, -0.52f, 0.2f, 0.08f), Line(x, y, -0.52f, 0.2f, -0.82f, 0.02f, 0.06f), Line(x, y, 0f, 0f, 0.12f, -0.82f, 0.07f)));
            case ToolSlot.SeamCharge: // a body parted into three
                return Math.Max(Math.Max(Circle(x, y, 0f, 0f, 0.8f), 0.09f - Spokes(x, y)), -Circle(x, y, 0f, 0f, 0.14f));
            case ToolSlot.Tether: // a horseshoe magnet, its ends pointing down
            {
                float ring = Math.Abs(Length(x, y - 0.14f) - 0.48f) - 0.17f;
                float arch = Math.Max(ring, 0.14f - y);
                float legs = Box(Math.Abs(x), y, 0.48f, -0.04f, 0.17f, 0.22f), tips = Box(Math.Abs(x), y, 0.48f, -0.54f, 0.17f, 0.16f);
                return Min(arch, legs, tips);
            }
            case ToolSlot.Tractor: // a beam widening down onto a body, with two rings of it showing
            {
                float beam = Math.Max(Math.Abs(Math.Abs(x) - (0.2f + 0.24f * (0.72f - y))) - 0.05f, Math.Max(y - 0.62f, -0.12f - y));
                float rings = Math.Min(Box(x, y, 0f, 0.38f, 0.17f, 0.045f), Box(x, y, 0f, 0.12f, 0.24f, 0.045f));
                return Min(Math.Min(beam, rings), Box(x, y, 0f, 0.74f, 0.32f, 0.12f), Circle(x, y, 0f, -0.48f, 0.34f));
            }
            case ToolSlot.Clamps: // two jaws round a body
            {
                float jaws = Math.Max(Math.Abs(Length(x, y) - 0.7f) - 0.12f, 0.24f - Math.Abs(x));
                return Min(jaws, Circle(x, y, 0f, 0f, 0.32f), Box(Math.Abs(x), y, 0.85f, 0f, 0.09f, 0.16f));
            }
            case ToolSlot.BayDoors: // a bay's frame, its doors parting
            {
                float frame = Math.Max(Box(x, y, 0f, 0f, 0.84f, 0.66f), -Box(x, y, 0f, 0f, 0.68f, 0.5f));
                return Min(frame, Box(Math.Abs(x), y, 0.47f, 0f, 0.23f, 0.52f), Box(x, y, 0f, 0f, 0.05f, 0.12f));
            }
            case ToolSlot.Drills: // a drill bit, point down
            {
                float cone = Math.Max(Taper(x, y, 0f, 0.26f, 0.44f, 0f, -0.82f, 0.02f), y - 0.34f);
                float groove = 0.055f - Math.Abs(Wrap(y - 0.45f * x, 0.36f));
                return Math.Min(Math.Max(cone, groove), Box(x, y, 0f, 0.62f, 0.5f, 0.17f));
            }
            default: // Grinder: a toothed wheel
            {
                float r = Length(x, y), a = (float)Math.Atan2(y, x), step = (float)Math.PI / 4f;
                float turn = a - step * (float)Math.Round(a / step); // the nearest of eight teeth
                float along = r * (float)Math.Cos(turn), across = r * (float)Math.Sin(turn);
                return Math.Max(Math.Min(r - 0.56f, Box(along, across, 0.62f, 0f, 0.2f, 0.13f)), 0.22f - r);
            }
        }
    }

    static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    static float Min(float a, float b, float c) => Math.Min(a, Math.Min(b, c));
    static float Circle(float x, float y, float cx, float cy, float r) => Length(x - cx, y - cy) - r;

    static float Box(float x, float y, float cx, float cy, float halfW, float halfH)
    {
        float dx = Math.Abs(x - cx) - halfW, dy = Math.Abs(y - cy) - halfH;
        return Length(Math.Max(dx, 0f), Math.Max(dy, 0f)) + Math.Min(Math.Max(dx, dy), 0f);
    }

    static float Line(float x, float y, float ax, float ay, float bx, float by, float r) => Taper(x, y, ax, ay, r, bx, by, r);

    /// <summary>A line whose half thickness goes from Ra at A to Rb at B.</summary>
    static float Taper(float x, float y, float ax, float ay, float ra, float bx, float by, float rb)
    {
        float dx = bx - ax, dy = by - ay, t = ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy);
        t = Math.Min(1f, Math.Max(0f, t));
        return Length(x - ax - dx * t, y - ay - dy * t) - (ra + (rb - ra) * t);
    }

    /// <summary>The distance to the nearest of three spokes from the middle: up, and down to either side.</summary>
    static float Spokes(float x, float y) => Min(Line(x, y, 0f, 0f, 0f, 2f, 0f), Line(x, y, 0f, 0f, 1.73f, -1f, 0f), Line(x, y, 0f, 0f, -1.73f, -1f, 0f));

    static float Wrap(float v, float period) => v - period * (float)Math.Round(v / period);
}
