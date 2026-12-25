using System;
using System.Collections.Generic;

/// <summary>Where one section of the engine site stands, and the box it fills when it is finished (its base is on the deck; z is away from the middle).</summary>
public readonly struct SiteSpot
{
    public readonly EngineSection Section;
    /// <summary>Round the deck, in degrees, and how far from the middle.</summary>
    public readonly float Angle, Radius;
    public readonly float HalfX, HalfZ, Height;
    public SiteSpot(EngineSection section, float angle, float radius, float halfX, float halfZ, float height)
    {
        Section = section; Angle = angle; Radius = radius; HalfX = halfX; HalfZ = halfZ; Height = height;
    }
    /// <summary>The middle of its base.</summary>
    public Vec3 At => SiteShape.Turned(new Vec3(0f, 0f, Radius), Angle);
}

/// <summary>One ring of grinding wheels round the inside of the ground grinder's hole.</summary>
public readonly struct WheelRow
{
    public readonly int Count, Teeth;
    /// <summary>The wheels' axes: how far from the middle, how high, and how far round the first one is.</summary>
    public readonly float Centre, Y, FirstAngle;
    public readonly float Length, Core, Root, Tip;
    /// <summary>How far back into the wall a wheel stands before the grinder is built.</summary>
    public readonly float Hide;
    /// <summary>The bearing plates between the wheels reach from here (radius) to here.</summary>
    public readonly float PlateIn, PlateOut;
    public WheelRow(int count, int teeth, float centre, float y, float firstAngle, float length, float core, float root, float tip, float hide, float plateIn, float plateOut)
    {
        Count = count; Teeth = teeth; Centre = centre; Y = y; FirstAngle = firstAngle; Length = length; Core = core; Root = root; Tip = tip; Hide = hide; PlateIn = plateIn; PlateOut = plateOut;
    }
    public float AngleOf(int i) => FirstAngle + i * 360f / Count;
}

/// <summary>
/// The sizes of the Celestial Engine's site, in metres in its own frame (the middle of the deck's top is zero, y is up): a round deck with the ground
/// grinder's hole in the middle and the other sections in a ring round it, on a hollow shaft down into the planet. Also how it is shown from far away, and
/// how a section grows. Plain C#: the shapes are built from it by EngineSite.
/// </summary>
public static class SiteLayout
{
    /// <summary>The grinder's hole. Its lip slopes out to LipRadius, and warning stripes go round it to StripeRadius.</summary>
    public const float MouthRadius = 34f, LipRadius = 37f, StripeRadius = 42f;
    public const float DeckRadius = 76f, DeckThick = 6f, RimWidth = 3f;
    /// <summary>
    /// The sections other than the grinder stand on this circle, midway between the stripes and the deck's edge. The ring round the hole is 42 m wide, half of what it
    /// was (the user, 2026-12-24): any narrower and the biggest sections (22 m deep) would hang over its edges.
    /// </summary>
    public const float RingRadius = 59f;
    /// <summary>The hole goes straight down to PitTaper, then narrows to PitRadius at its floor.</summary>
    public const float PitTaper = 32f, PitRadius = 15f, PitDepth = 46f;
    /// <summary>The shaft round the hole, and where it widens to carry the deck.</summary>
    public const float ShaftRadius = 50f, FlareRadius = 64f, FlareDepth = 30f;
    /// <summary>The cover over the hole before the grinder is built: two halves that slide away into the deck.</summary>
    public const float CoverTop = -2f, CoverThick = 2f, CoverSlide = 34.5f;
    public const int Sides = 64;
    /// <summary>The deck's solid pieces, each convex, and the corners of one: together they leave the hole open.</summary>
    public const int Wedges = 16;

    static readonly WheelRow[] wheels =
    {
        new WheelRow(8, 9, 33f, -12f, 0f, 17.4f, 4.4f, 5.6f, 7.4f, 10f, 28f, 38f),
        new WheelRow(8, 8, 27f, -25.5f, 22.5f, 13f, 4.1f, 5.2f, 6.9f, 15f, 22.4f, 37f),
        new WheelRow(6, 7, 19.5f, -37f, 0f, 11.4f, 3.7f, 4.7f, 6.4f, 18f, 15f, 31f),
    };
    public static IReadOnlyList<WheelRow> Wheels => wheels;

    static readonly SiteSpot[] spots = MakeSpots();
    /// <summary>Every section's place, in build order. The ground grinder's is the hole itself.</summary>
    public static SiteSpot Spot(EngineSection section) => spots[(int)section];

    static SiteSpot[] MakeSpots()
    {
        var made = new SiteSpot[EngineRules.Sections.Count];
        int slot = 0;
        for (int i = 0; i < made.Length; i++)
        {
            var section = (EngineSection)i;
            if (section == EngineSection.GroundGrinder) { made[i] = new SiteSpot(section, 0f, 0f, StripeRadius, StripeRadius, 0f); continue; }
            (float x, float z, float height) = SizeOf(section);
            made[i] = new SiteSpot(section, slot++ * 360f / (made.Length - 1), RingRadius, x, z, height);
        }
        return made;
    }

    static (float x, float z, float height) SizeOf(EngineSection section)
    {
        switch (section)
        {
            case EngineSection.SurveyCamp: return (10f, 6f, 14f);
            case EngineSection.Observatory: return (7f, 8.5f, 18f);
            case EngineSection.Vault: return (11f, 11f, 15f);
            case EngineSection.Refinery: return (10f, 3f, 14.6f);
            case EngineSection.VaultFactories: return (11.5f, 7f, 14f);
            case EngineSection.HomeShipyard: return (11f, 7.8f, 20.8f);
            case EngineSection.TractorArray: return (13f, 4f, 12f);
            case EngineSection.MooviumThruster: return (6f, 6f, 13f);
            case EngineSection.MooviumOmniThruster: return (6f, 6f, 14f);
            case EngineSection.PlanetLaser: return (9f, 9f, 40f);
            case EngineSection.Dicing: return (7f, 7f, 18f);
            default: return (8f, 8f, 10f); // a section added later
        }
    }

    // ------------------------------------------------------------------ growing

    /// <summary>How tall a section stands for how far it is built: nothing at 0, then from a low start to its full height at 1.</summary>
    public static float Growth(double progress) => progress > 0.0 ? 0.15f + 0.85f * (float)Math.Min(1.0, progress) : 0f;

    const float GrowRate = 7f;
    /// <summary>
    /// Moves what is shown toward what is there: it starts and stops softly, takes about a second, and is the same at any frame rate (a spring that from
    /// rest never swings past, solved exactly). Ends exactly on the target. Returns whether it is still moving.
    /// </summary>
    public static bool Grow(ref float shown, ref float speed, float target, float dt)
    {
        if (shown == target && speed == 0f) return false;
        if (dt > 0f)
        {
            float away = shown - target, push = speed + GrowRate * away, fade = (float)Math.Exp(-GrowRate * dt);
            shown = target + (away + push * dt) * fade;
            speed = (speed - GrowRate * push * dt) * fade;
        }
        if (Math.Abs(shown - target) > 0.001f || Math.Abs(speed) > 0.01f) return true;
        shown = target;
        speed = 0f;
        return false;
    }

    // ------------------------------------------------------------------ from far away

    /// <summary>Farther than this the site is drawn as its simple far model; nearer than FarBack it is itself again.</summary>
    public const float FarFrom = 1000f, FarBack = 900f;
    /// <summary>How many depth steps apart the far model's layers (shaft, deck, buildings) are drawn.</summary>
    public const float LayerSteps = 3f;

    /// <summary>
    /// The smallest difference in distance that a depth buffer can tell at a distance, in metres: distance² / (near x 2^24). That is WebGL's (24 bits, or 32-bit
    /// floats, which are no finer near 1). Desktop graphics keep depth the other way round and are far finer.
    /// </summary>
    public static double DepthStep(double distance, double near) => distance * distance / (Math.Max(1e-3, near) * 16777216.0);

    /// <summary>
    /// How near the camera to draw a layer of the far model, as a share of its distance: pulled in along the line of sight, and as much smaller, it covers the
    /// same pixels but wins clearly over the layer behind it. Layer 0 is where it really is.
    /// </summary>
    public static double LayerScale(double distance, double near, int layer) =>
        distance > 1.0 ? Math.Max(0.5, 1.0 - layer * LayerSteps * DepthStep(distance, near) / distance) : 1.0;

    /// <summary>Which layers are in front: seen from above, buildings over deck over shaft; from below, the other way round (then even the buildings are pulled clear of the ground).</summary>
    public static (int shaft, int deck, int buildings) Layers(bool fromAbove) => fromAbove ? (0, 1, 2) : (3, 2, 1);

    // ------------------------------------------------------------------ the shapes. Bands of the deck: pale, orange, steel, dark, yellow

    public const int Pale = 0, Orange = 1, Steel = 2, Dark = 3, Yellow = 4;

    /// <summary>The deck, the shaft and the inside of the hole: one closed skin, with no face over another.</summary>
    public static SiteShape Deck(float shaftDepth) => new SiteShape().Lathe(Sides,
            (0f, -shaftDepth, Steel), (ShaftRadius, -shaftDepth, Steel), (ShaftRadius, -FlareDepth, Steel), (FlareRadius, -DeckThick, Steel),
            (DeckRadius, -DeckThick, Orange), (DeckRadius, 0f, Orange), (DeckRadius - RimWidth, 0f, Pale), (StripeRadius, 0f, -1), (LipRadius, 0f, Steel),
            (MouthRadius, CoverTop, Steel), (MouthRadius, -PitTaper, Steel), (PitRadius, -PitDepth + 1f, Dark), (PitRadius - 1f, -PitDepth, Dark), (0f, -PitDepth, Dark))
        .Stripes(Sides, LipRadius, StripeRadius, 0f, Yellow, Dark);

    /// <summary>One convex piece of the deck for ships to stand on; turned round Wedges times it makes the ring. Its inner edge stays outside the hole.</summary>
    public static SiteShape DeckWedge()
    {
        double half = Math.PI / Wedges;
        float inner = (float)(LipRadius / Math.Cos(half));
        (float, float) At(float r, double a) => ((float)(Math.Sin(a) * r), (float)(Math.Cos(a) * r));
        return new SiteShape().Prism(0, -DeckThick, 0f, At(inner, -half), At(DeckRadius, -half), At(DeckRadius, 0.0), At(DeckRadius, half), At(inner, half));
    }

    /// <summary>Half of the cover over the hole, on the +x side.</summary>
    public static SiteShape CoverHalf()
    {
        const int steps = 24;
        var outline = new (float, float)[steps + 1];
        float r = MouthRadius - 0.1f;
        double start = Math.Asin(0.15 / r); // a dark seam between the halves
        for (int i = 0; i <= steps; i++)
        {
            double a = start + (Math.PI - 2.0 * start) * i / steps;
            outline[i] = ((float)(Math.Sin(a) * r), (float)(Math.Cos(a) * r));
        }
        return new SiteShape().Prism(0, CoverTop - CoverThick, CoverTop, outline);
    }

    /// <summary>One wheel of a row, along x.</summary>
    public static SiteShape Wheel(WheelRow row) => new SiteShape { Tile = 5f }.Wheel(row.Length, row.Core, row.Root, row.Tip, row.Teeth, 1.2f, 2.3f);

    /// <summary>The plates that hold every wheel's ends, all in one.</summary>
    public static SiteShape Bearings()
    {
        var shape = new SiteShape { Tile = 5f };
        foreach (WheelRow row in wheels)
            for (int i = 0; i < row.Count; i++)
            {
                shape.Turn = row.AngleOf(i);
                for (int side = -1; side <= 1; side += 2)
                {
                    float a = side * (row.Length * 0.5f + 0.3f), b = a + side * 1f, tall = row.Core + 0.8f;
                    shape.Box(0, new Vec3(Math.Min(a, b), row.Y - tall, row.PlateIn), new Vec3(Math.Max(a, b), row.Y + tall, row.PlateOut));
                }
            }
        return shape;
    }

    // The far model, in three layers that each stand clear of the others (see Layers).

    /// <summary>The deck from far away: a plain disc. Bands: pale, orange, dark, and the hole in the middle (its colour says whether it is open).</summary>
    public static SiteShape FarDeck() => new SiteShape().Lathe(32,
        (0f, -DeckThick, 2), (DeckRadius, -DeckThick, 1), (DeckRadius, 0f, 1), (DeckRadius - 8f, 0f, 0), (StripeRadius, 0f, 1), (MouthRadius, 0f, 3), (0f, 0f, 3));

    /// <summary>The shaft from far away, down to the ground.</summary>
    public static SiteShape FarShaft(float depth) => new SiteShape().Lathe(24, (ShaftRadius, -depth, 0), (ShaftRadius, -FlareDepth, 0), (FlareRadius, -DeckThick, 0));

    /// <summary>Every section but the grinder, of the original look, as one plain block at its full height, tagged with its number. Bands: steel, orange, pale, glass, gold.</summary>
    public static SiteShape FarBuildings()
    {
        var shape = new SiteShape();
        foreach (SiteSpot s in spots)
        {
            if (s.Section == EngineSection.GroundGrinder) continue;
            shape.Turn = s.Angle; shape.Shift = s.At; shape.Tag = (int)s.Section;
            const int round = 10;
            float h = s.Height;
            switch (s.Section)
            {
                case EngineSection.Observatory: shape.Lathe(round, (0f, 0f, 3), (7f, 0f, 3), (7f, 7f, 3), (4.5f, 11.5f, 3), (0f, 13f, 3)); break;
                case EngineSection.Vault: shape.Lathe(round, (0f, 0f, 0), (11f, 0f, 0), (11f, 12f, 0), (8f, h, 4), (0f, h, 4)); break;
                case EngineSection.MooviumThruster: shape.Lathe(round, (0f, 0f, 0), (6f, 0f, 0), (6f, 10f, 0), (0f, h, 0)); break;
                case EngineSection.PlanetLaser: shape.Lathe(round, (0f, 0f, 0), (9f, 0f, 0), (9f, 6f, 0), (5f, 8f, 4), (5f, h, 4), (0f, h, 4)); break;
                case EngineSection.SurveyCamp: shape.Box(1, new Vec3(-9f, 0f, -3f), new Vec3(7f, 5f, 5f)); break;
                default:
                    int band = s.Section == EngineSection.HomeShipyard ? 1 : s.Section == EngineSection.TractorArray ? 3 : s.Section == EngineSection.Dicing ? 4 : s.Section == EngineSection.VaultFactories ? 2 : 0;
                    shape.Box(band, new Vec3(-s.HalfX, 0f, -s.HalfZ), new Vec3(s.HalfX, h, s.HalfZ));
                    break;
            }
        }
        return shape;
    }

    /// <summary>
    /// The same for the open-works industrial models (EngineSiteModels): each building's outline in a few solids. What stands out from another does so by metres, or it
    /// would flicker. Bands: frame grey, orange, dark, blue, bronze, pink.
    /// </summary>
    public static SiteShape FarModels()
    {
        const int Frame = 0, Orange = 1, Dark = 2, Blue = 3, Bronze = 4, Pink = 5, round = 10;
        var shape = new SiteShape();
        void Block(int band, float x0, float y0, float z0, float x1, float y1, float z1) => shape.Box(band, new Vec3(x0, y0, z0), new Vec3(x1, y1, z1));
        foreach (SiteSpot s in spots)
        {
            if (s.Section == EngineSection.GroundGrinder) continue;
            shape.Turn = s.Angle; shape.Shift = s.At; shape.Tag = (int)s.Section;
            float h = s.Height;
            switch (s.Section)
            {
                case EngineSection.SurveyCamp:
                    Block(Orange, -10f, 0f, -3f, -2f, 5f, 3f);
                    Block(Frame, 1f, 0f, 1f, 7f, 5f, 5.5f);
                    Block(Frame, 3f, 0f, -5f, 5f, h, -3f);
                    break;
                case EngineSection.Observatory: shape.Lathe(round, (0f, 0f, Frame), (7f, 0f, Frame), (7f, 6.5f, Blue), (4.5f, 11.5f, Blue), (0f, 13f, Blue)); break;
                case EngineSection.Vault: shape.Lathe(8, (0f, 0f, Frame), (11f, 0f, Frame), (11f, 11f, Frame), (4f, 13.5f, Bronze), (0f, h, Bronze)); break;
                case EngineSection.Refinery:
                    Block(Frame, -9.5f, 0f, -2.5f, -4f, h - 2f, 2.5f);
                    Block(Orange, -3f, 0f, -2.5f, 3f, h, 2.5f);
                    Block(Frame, 4f, 0f, -2.5f, 9.5f, h - 2f, 2.5f);
                    break;
                case EngineSection.VaultFactories:
                    Block(Frame, -s.HalfX, 0f, -s.HalfZ, s.HalfX, 7f, s.HalfZ);
                    Block(Orange, 7f, 7f, -5f, 9f, h, -3f);
                    break;
                case EngineSection.HomeShipyard:
                    Block(Dark, -9f, 0f, -7f, 9f, 9f, 7f);
                    foreach (float z in new[] { -7f, 7f })
                    {
                        Block(Frame, -11f, h - 2f, z - 0.8f, 11f, h, z + 0.8f);
                        foreach (float x in new[] { -10.2f, 10.2f }) Block(Frame, x - 0.7f, 0f, z - 0.7f, x + 0.7f, h - 2f, z + 0.7f);
                    }
                    Block(Orange, -2f, h - 1.5f, -6.2f, 2f, h, 6.2f);
                    break;
                case EngineSection.TractorArray:
                    Block(Frame, -s.HalfX, 0f, -2f, s.HalfX, 3f, 2f);
                    foreach (float x in new[] { -9f, 0f, 9f })
                    {
                        shape.Shift = s.At + SiteShape.Turned(new Vec3(x, 0f, 0f), s.Angle);
                        shape.Lathe(round, (0f, 3f, Frame), (1.2f, 3f, Frame), (3.8f, 9.5f, Blue), (0f, 9.6f, Blue));
                    }
                    break;
                case EngineSection.MooviumThruster: shape.Lathe(round, (0f, 0f, Frame), (6f, 0f, Frame), (5f, h - 1f, Pink), (0f, h, Pink)); break;
                case EngineSection.MooviumOmniThruster:
                    Block(Frame, -5.5f, 0f, -5.5f, 5.5f, 4f, 5.5f);
                    shape.Lathe(8, (0f, 4f, Frame), (4.5f, 4f, Frame), (4.5f, 11f, Pink), (0f, 12f, Pink));
                    break;
                case EngineSection.PlanetLaser: shape.Lathe(8, (0f, 0f, Frame), (9f, 0f, Frame), (9f, 6f, Frame), (5.5f, 7f, Bronze), (2f, h, Bronze), (0f, h, Bronze)); break;
                case EngineSection.Dicing:
                    Block(Frame, -s.HalfX, 0f, -s.HalfZ, s.HalfX, 3f, s.HalfZ);
                    Block(Dark, -4f, 3f, -4f, 4f, 12f, 4f);
                    Block(Bronze, -5.7f, 15f, -5.7f, 5.7f, h, 5.7f);
                    break;
                default: Block(Frame, -s.HalfX, 0f, -s.HalfZ, s.HalfX, h, s.HalfZ); break;
            }
        }
        return shape;
    }
}
