using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The engine site's sizes and shapes (SiteLayout, SiteShape, SiteMetal), checked without drawing them.</summary>
public class EngineSiteShapeTests
{
    static (long, long, long) Key(Vec3 p) => ((long)Math.Round(p.X * 500.0), (long)Math.Round(p.Y * 500.0), (long)Math.Round(p.Z * 500.0));

    /// <summary>Every triangle faces the way its normals say, and (for a closed solid) the skin has no hole and no face turned in.</summary>
    static double Check(SiteShape s, string name, bool closed = true)
    {
        var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
        double volume = 0.0;
        foreach (List<int> band in s.Bands)
            for (int i = 0; i < band.Count; i += 3)
            {
                Vec3 a = s.Points[band[i]], b = s.Points[band[i + 1]], c = s.Points[band[i + 2]];
                Vec3 face = (b - a).Cross(c - a).Normalized;
                for (int k = 0; k < 3; k++) Assert.Greater(face.Dot(s.Normals[band[i + k]]), 0.5f, name + ": a normal is off its face");
                volume += a.Dot(b.Cross(c)) / 6.0;
                foreach ((Vec3 from, Vec3 to) in new[] { (a, b), (b, c), (c, a) })
                {
                    if (Key(from).Equals(Key(to))) continue;
                    edges.TryGetValue((Key(from), Key(to)), out int n); edges[(Key(from), Key(to))] = n + 1;
                }
            }
        if (!closed) return volume;
        foreach (KeyValuePair<((long, long, long), (long, long, long)), int> e in edges)
        {
            edges.TryGetValue((e.Key.Item2, e.Key.Item1), out int back);
            Assert.AreEqual(e.Value, back, $"{name}: the skin is open or turned over at {e.Key}");
        }
        Assert.Greater(volume, 0.0, name + " is inside out");
        return volume;
    }

    [Test] public void EveryShapeIsClosedAndFacesOut()
    {
        Check(SiteLayout.Deck(120f), "deck");
        Check(SiteLayout.DeckWedge(), "wedge");
        double half = Math.PI * 33.9 * 33.9;
        Assert.AreEqual(half, Check(SiteLayout.CoverHalf(), "cover"), half * 0.03, "half a disc, 2 m thick");
        Check(SiteLayout.Bearings(), "bearings");
        foreach (WheelRow row in SiteLayout.Wheels) Check(SiteLayout.Wheel(row), "wheel");
        Check(SiteLayout.FarDeck(), "far deck");
        Check(SiteLayout.FarBuildings(), "far buildings");
        Check(SiteLayout.FarModels(), "far models");
        Assert.Greater(Check(SiteLayout.FarShaft(100f), "far shaft", false), 0.0);
    }

    [Test] public void EveryBandHasItsColour()
    {
        Assert.AreEqual(5, SiteLayout.Deck(120f).Bands.Count);
        Assert.AreEqual(4, SiteLayout.FarDeck().Bands.Count);
        Assert.AreEqual(5, SiteLayout.FarBuildings().Bands.Count);
        Assert.AreEqual(6, SiteLayout.FarModels().Bands.Count);
        foreach (WheelRow row in SiteLayout.Wheels) Assert.AreEqual(2, SiteLayout.Wheel(row).Bands.Count);
        foreach (SiteShape s in new[] { SiteLayout.Deck(120f), SiteLayout.FarDeck(), SiteLayout.FarBuildings(), SiteLayout.FarModels() })
            foreach (List<int> band in s.Bands) Assert.Greater(band.Count, 0);
    }

    [Test] public void BothFarLooksShowEverySectionInsideItsBox()
    {
        foreach (SiteShape shape in new[] { SiteLayout.FarBuildings(), SiteLayout.FarModels() })
        {
            var tops = new Dictionary<int, float>();
            for (int i = 0; i < shape.Points.Count; i++)
            {
                SiteSpot spot = SiteLayout.Spot((EngineSection)shape.Tags[i]);
                Vec3 p = SiteShape.Turned(shape.Points[i] - spot.At, -spot.Angle);
                Assert.LessOrEqual(Math.Abs(p.X), spot.HalfX + 0.01f, spot.Section + " is too wide");
                Assert.LessOrEqual(Math.Abs(p.Z), spot.HalfZ + 0.01f, spot.Section + " is too deep");
                Assert.That(p.Y, Is.InRange(-0.001f, spot.Height + 0.01f), spot.Section + " is too tall");
                tops.TryGetValue(shape.Tags[i], out float top); tops[shape.Tags[i]] = Math.Max(top, p.Y);
            }
            Assert.AreEqual(EngineRules.Sections.Count - 1, tops.Count);
        }
    }

    [Test] public void SectionsStandClearOfEachOtherAndOfTheHole()
    {
        for (int i = 0; i < EngineRules.Sections.Count; i++)
        {
            SiteSpot a = SiteLayout.Spot((EngineSection)i);
            if (a.Section == EngineSection.GroundGrinder) { Assert.AreEqual(0f, a.Radius); continue; }
            Assert.Greater(a.Radius - a.HalfZ, SiteLayout.StripeRadius + 5f, a.Section + " is at the hole");
            double outer = Math.Sqrt(a.HalfX * a.HalfX + (a.Radius + a.HalfZ) * (a.Radius + a.HalfZ));
            Assert.Less(outer, SiteLayout.DeckRadius - 5f, a.Section + " hangs over the edge");
            for (int j = i + 1; j < EngineRules.Sections.Count; j++)
            {
                SiteSpot b = SiteLayout.Spot((EngineSection)j);
                if (b.Section == EngineSection.GroundGrinder) continue;
                double reachA = Math.Sqrt(a.HalfX * a.HalfX + a.HalfZ * a.HalfZ), reachB = Math.Sqrt(b.HalfX * b.HalfX + b.HalfZ * b.HalfZ);
                Assert.Greater((a.At - b.At).Magnitude - reachA - reachB, 5.0, a.Section + " crowds " + b.Section);
            }
        }
    }

    [Test] public void TheHoleIsOpenAndTheGroundIsUnderIt()
    {
        // No solid piece of the deck reaches into the hole (measured to its edges, not only its corners).
        SiteShape wedge = SiteLayout.DeckWedge();
        for (int i = 0; i < wedge.Points.Count; i++)
            for (int j = i; j < wedge.Points.Count; j++)
                for (float t = 0f; t <= 1f; t += 0.125f)
                {
                    Vec3 p = wedge.Points[i] * (1f - t) + wedge.Points[j] * t;
                    Assert.Greater(Math.Sqrt(p.X * p.X + p.Z * p.Z), SiteLayout.MouthRadius);
                }
        Assert.Greater(EngineRules.DeckHeight, SiteLayout.PitDepth);
        // Open, the cover is wholly behind the wall, and inside the deck.
        foreach (Vec3 p in SiteLayout.CoverHalf().Points)
        {
            double out_ = Math.Sqrt((p.X + SiteLayout.CoverSlide) * (p.X + SiteLayout.CoverSlide) + p.Z * p.Z);
            Assert.Greater(out_, SiteLayout.MouthRadius);
            Assert.Less(out_, SiteLayout.DeckRadius);
            Assert.Greater(p.Y, -SiteLayout.DeckThick);
        }
    }

    [Test] public void WheelsTurnFreeOfEachOther()
    {
        IReadOnlyList<WheelRow> rows = SiteLayout.Wheels;
        for (int r = 0; r < rows.Count; r++)
        {
            WheelRow w = rows[r];
            double half = Math.PI / w.Count;
            Assert.Greater((w.Centre - w.Tip) * Math.Tan(half), w.Length * 0.5f, "neighbours' teeth meet");
            Assert.Greater(w.PlateIn * Math.Tan(half), w.Length * 0.5f + 1.3f, "neighbours' plates meet");
            Assert.Less(w.Y + w.Tip, SiteLayout.CoverTop - SiteLayout.CoverThick, "it cuts into the cover");
            Assert.Greater(w.Y - w.Tip, -SiteLayout.PitDepth, "it cuts into the floor");
            Assert.Less(w.Centre - w.Tip, SiteLayout.MouthRadius, "it is wholly in the wall");
            Assert.Greater(w.Centre - w.Tip, 10f, "nothing could fall through");
            Assert.Greater(w.Centre + w.Hide - w.Tip, w.Centre + 0.5f, "hidden, it still sticks out");
            // Nor out through the shaft's side while it is hidden in the wall.
            double back = Math.Sqrt((w.Centre + w.Hide + w.Tip) * (w.Centre + w.Hide + w.Tip) + w.Length * w.Length * 0.25);
            double low = -(w.Y - w.Tip), wall = low >= SiteLayout.FlareDepth ? SiteLayout.ShaftRadius
                : SiteLayout.FlareRadius + (SiteLayout.ShaftRadius - SiteLayout.FlareRadius) * (low - SiteLayout.DeckThick) / (SiteLayout.FlareDepth - SiteLayout.DeckThick);
            Assert.Less(back, wall, "it sticks out under the deck");
            if (r == 0) continue;
            double across = rows[r - 1].Centre - w.Centre, down = rows[r - 1].Y - w.Y;
            Assert.Greater(Math.Sqrt(across * across + down * down), rows[r - 1].Tip + w.Tip, "the rows' teeth meet");
        }
    }

    [Test] public void TheHooksLeadIntoTheHole()
    {
        // Turned the negative way about x, a point on the side toward the middle (-z) goes down. The hooks' fronts (steep, band 1) must face that way.
        SiteShape wheel = SiteLayout.Wheel(SiteLayout.Wheels[0]);
        List<int> edges = wheel.Bands[1];
        double lead = 0.0;
        for (int i = 0; i < edges.Count; i += 3)
        {
            Vec3 p = wheel.Points[edges[i]], n = wheel.Normals[edges[i]];
            var going = new Vec3(0f, p.Z, -p.Y).Normalized; // where turning negatively about x takes it: from -z to -y
            lead += Math.Max(0f, n.Dot(going) - 0.5f) - Math.Max(0f, -n.Dot(going) - 0.5f);
        }
        Assert.Greater(lead, 0.0);
    }

    [Test] public void GrowthIsSmoothTakesASecondAndEndsExactly()
    {
        foreach (float dt in new[] { 1f / 144f, 1f / 30f, 0.2f })
        {
            float shown = 0f, speed = 0f, before = 0f, time = 0f;
            while (SiteLayout.Grow(ref shown, ref speed, 0.8f, dt))
            {
                Assert.GreaterOrEqual(shown, before);
                Assert.LessOrEqual(shown, 0.8f);
                before = shown;
                Assert.Less(time += dt, 2f);
            }
            Assert.AreEqual(0.8f, shown);
            Assert.AreEqual(0f, speed);
            Assert.Greater(time, 0.7f);
            Assert.IsFalse(SiteLayout.Grow(ref shown, ref speed, 0.8f, dt));
        }
        float slow = 0f, slowSpeed = 0f, fast = 0f, fastSpeed = 0f;
        for (int i = 0; i < 40; i++) SiteLayout.Grow(ref fast, ref fastSpeed, 1f, 0.01f);
        for (int i = 0; i < 4; i++) SiteLayout.Grow(ref slow, ref slowSpeed, 1f, 0.1f);
        Assert.AreEqual(fast, slow, 1e-3f);
        Assert.AreEqual(0f, SiteLayout.Growth(0.0));
        Assert.AreEqual(1f, SiteLayout.Growth(1.0), 1e-6f);
    }

    [Test] public void TheFarLayersAreClearOfEachOther()
    {
        const double near = 0.1;
        Assert.AreEqual(5.36, SiteLayout.DepthStep(3000, near), 0.01);
        Assert.AreEqual(21.46, SiteLayout.DepthStep(6000, near), 0.01);
        foreach (double d in new[] { 900.0, 3000, 6000, 8000 })
            for (int layer = 0; layer < 3; layer++)
            {
                double gap = d * (SiteLayout.LayerScale(d, near, layer) - SiteLayout.LayerScale(d, near, layer + 1));
                Assert.GreaterOrEqual(gap, 2.9 * SiteLayout.DepthStep(d, near));
                Assert.Less(gap, d * 0.02);
            }
        // Where the near model hands over, a step is under half of its thinnest layer.
        Assert.Less(SiteLayout.DepthStep(SiteLayout.FarFrom, near), 0.7);
    }

    [Test] public void TheMetalMeetsItself()
    {
        const int size = 256;
        SiteMetal.Make(size, out byte[] colour, out byte[] bumps);
        Assert.AreEqual(size * size * 4, colour.Length);
        double inside = 0.0, over = 0.0, mean = 0.0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++) mean += colour[(y * size + x) * 4] / 255.0 / (size * size);
            inside += Math.Abs(colour[(y * size + 100) * 4] - colour[(y * size + 101) * 4]);
            over += Math.Abs(colour[(y * size + size - 1) * 4] - colour[y * size * 4]);
            Assert.Greater(bumps[(y * size + 5) * 4 + 2], 200, "the bumps point out of the metal");
        }
        Assert.Less(over, inside * 1.5 + size);
        Assert.Greater(mean, 0.6); Assert.Less(mean, 0.9);
    }
}
