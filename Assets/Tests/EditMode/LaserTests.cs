using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Laser cutter: its plane, its rate, the cross-section and the scar's growth, finding an old cut again, and saving cuts with a body.</summary>
public class LaserTests
{
    // ------------------------------------------------------------------ the plane

    [Test]
    public void ThePlaneHoldsTheBeamAndThePartsXAxis()
    {
        // A part mounted straight: the beam along +Z, local X along +X, so the plane's normal is up.
        var part = new ShipPart(1, PartKind.LaserCutter, new Int3(0, 0, 0), Rot24.Identity);
        Vec3 beam = new Vec3(part.Facing), x = new Vec3(part.Rotation.ColumnX);
        Vec3 normal = LaserCutting.PlaneNormal(beam, x);
        Assert.AreEqual(1f, normal.Magnitude, 1e-5f);
        Assert.AreEqual(0f, normal.Dot(beam), 1e-5f);
        Assert.AreEqual(0f, normal.Dot(x), 1e-5f);
        Assert.AreEqual(1f, Math.Abs(normal.Y), 1e-5f, "an unturned part cuts a level slice");
    }

    [Test]
    public void RollingThePartTurnsThePlaneAboutTheBeam()
    {
        Rot24 rolled = Rot24.Identity.Turned(Int3.Forward); // a quarter turn about the beam
        var part = new ShipPart(1, PartKind.LaserCutter, new Int3(0, 0, 0), rolled);
        Vec3 beam = new Vec3(part.Facing), x = new Vec3(part.Rotation.ColumnX);
        Vec3 normal = LaserCutting.PlaneNormal(beam, x);
        Assert.AreEqual(0f, normal.Dot(beam), 1e-5f);
        Assert.AreEqual(1f, Math.Abs(normal.X), 1e-5f, "a quarter roll turns the level slice into an upright one");
    }

    [Test]
    public void EveryMountingOfThePartGivesAPlaneThroughTheBeam()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            var part = new ShipPart(1, PartKind.LaserCutter, new Int3(0, 0, 0), Rot24.FromIndex(i));
            Vec3 beam = new Vec3(part.Facing), x = new Vec3(part.Rotation.ColumnX);
            Vec3 normal = LaserCutting.PlaneNormal(beam, x);
            Assert.AreEqual(1f, normal.Magnitude, 1e-5f, $"rotation {i}");
            Assert.AreEqual(0f, normal.Dot(beam), 1e-5f, $"rotation {i}");
        }
    }

    // ------------------------------------------------------------------ the rate

    [Test]
    public void ALaserBurnsFiveSquareMetresASecondPerBlock()
    {
        Assert.AreEqual(5f, LaserCutting.AreaRate(1), 1e-6f);
        Assert.AreEqual(135f, LaserCutting.AreaRate(27), 1e-4f, "a tier 2 part is 27 blocks");
        Assert.AreEqual(625f, LaserCutting.AreaRate(125), 1e-3f, "a tier 3 part is 125 blocks");
        Assert.AreEqual(0f, LaserCutting.AreaRate(0));
        Assert.AreEqual(10f, LaserCutting.AreaRate(1, 10f), 1e-6f, "the rate is tunable");
    }

    [Test]
    public void TheTimeLeftFollowsTheAreaLeftAndTheRate()
    {
        Assert.AreEqual(20f, LaserCutting.SecondsLeft(0f, 100f, 5f), 1e-4f);
        Assert.AreEqual(10f, LaserCutting.SecondsLeft(50f, 100f, 5f), 1e-4f);
        Assert.AreEqual(0f, LaserCutting.SecondsLeft(100f, 100f, 5f));
        Assert.IsTrue(float.IsPositiveInfinity(LaserCutting.SecondsLeft(0f, 100f, 0f)));
    }

    [Test]
    public void TimesReadAsPlainText()
    {
        Assert.AreEqual("12 s", LaserCutting.FormatSeconds(11.2f));
        Assert.AreEqual("3 min 05 s", LaserCutting.FormatSeconds(185f));
        Assert.AreEqual("1 h 20 min", LaserCutting.FormatSeconds(4800f));
        Assert.AreEqual("0 s", LaserCutting.FormatSeconds(0f));
    }

    [Test]
    public void ACutIsThroughWhenItsDoneAreaReachesItsNeededArea()
    {
        var cut = new LaserCut(Vec3.Zero, new Vec3(0, 1, 0)) { needed = 0f };
        Assert.IsFalse(cut.IsThrough, "a cut with no measured cross-section is not through");
        cut.needed = 50f;
        cut.done = 49.5f;
        Assert.IsFalse(cut.IsThrough);
        Assert.AreEqual(0.99f, cut.Fraction, 1e-5f);
        cut.done = 50f;
        Assert.IsTrue(cut.IsThrough);
    }

    // ------------------------------------------------------------------ the cross-section

    /// <summary>A round section: a disc of this radius, sampled at this cell size, centred on the starting point unless moved.</summary>
    static LaserSection Disc(float radius, float cell, float centreX = 0f, float centreY = 0f, float margin = 2f)
    {
        int n = (int)Math.Ceiling((radius + margin + Math.Max(Math.Abs(centreX), Math.Abs(centreY))) * 2f / cell);
        float lo = -n * cell * 0.5f;
        var rock = new bool[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = lo + (i + 0.5f) * cell - centreX, y = lo + (j + 0.5f) * cell - centreY;
                rock[j * n + i] = x * x + y * y <= radius * radius;
            }
        return new LaserSection(rock, n, n, cell, lo, lo);
    }

    [Test]
    public void ADiscsAreaIsAboutPiRSquared()
    {
        LaserSection s = Disc(10f, 0.5f);
        Assert.AreEqual(Math.PI * 100.0, s.Area, Math.PI * 100.0 * 0.01, "within 1 percent at 20 cells across");
        LaserSection coarse = Disc(10f, 2f);
        Assert.AreEqual(Math.PI * 100.0, coarse.Area, Math.PI * 100.0 * 0.1, "a coarse grid is still within a few percent");
    }

    [Test]
    public void AnEmptySectionHasNothingToCut()
    {
        Assert.AreEqual(0f, LaserSection.Empty.Area);
        Assert.AreEqual(0f, LaserSection.Empty.RadiusForArea(10f));
        Assert.AreEqual(0f, LaserSection.Empty.AreaWithin(100f));
        Assert.AreEqual(0, LaserSection.Empty.Outline(10f, new List<float>(), new List<float>(), 100));
    }

    [Test]
    public void TheBurnSpreadsOutwardFromTheStartingPoint()
    {
        LaserSection s = Disc(10f, 0.5f);
        float half = s.Area * 0.5f;
        // Half the area of a disc lies within r / sqrt(2) of its middle.
        Assert.AreEqual(10f / Math.Sqrt(2.0), s.RadiusForArea(half), 0.3);
        Assert.AreEqual(half, s.AreaWithin(s.RadiusForArea(half)), s.Cell * s.Cell * 8f, "the radius and the area within it agree");
        Assert.Greater(s.RadiusForArea(s.Area), 9.9f, "the whole area done covers every cell");
        Assert.AreEqual(0f, s.RadiusForArea(0f));
    }

    [Test]
    public void TheRadiusGrowsSteadilyWithTheAreaDone()
    {
        LaserSection s = Disc(8f, 0.5f);
        float last = -1f;
        for (float done = 0f; done <= s.Area; done += s.Area / 50f)
        {
            float r = s.RadiusForArea(done);
            Assert.GreaterOrEqual(r, last, $"at {done}");
            last = r;
        }
    }

    [Test]
    public void ABurnFromTheEdgeIsClippedToTheBody()
    {
        // The start is near the rim: the burned area (the part of the disc within the radius) is the rock inside the radius only.
        LaserSection s = Disc(10f, 0.5f, centreX: 8f);
        float r = s.RadiusForArea(s.Area * 0.25f);
        Assert.AreEqual(s.Area * 0.25f, s.AreaWithin(r), s.Cell * s.Cell * 8f);
        Assert.Greater(s.Reach, 15f, "the far side of the body is further from the start");
    }

    [Test]
    public void TheOutlineIsTheRingWherePlaneMeetsSurface()
    {
        LaserSection s = Disc(10f, 0.5f);
        var burned = new List<float>();
        var rest = new List<float>();
        int total = s.Outline(5f, burned, rest, 100000);
        Assert.AreEqual(total, (burned.Count + rest.Count) / 2);
        Assert.AreEqual(0, burned.Count, "no outline within 5 m of the middle of a 10 m disc");
        burned.Clear();
        rest.Clear();
        s.Outline(100f, burned, rest, 100000);
        Assert.AreEqual(0, rest.Count, "everything is burned past the reach");
        for (int i = 0; i < burned.Count; i += 2)
        {
            float d = (float)Math.Sqrt(burned[i] * burned[i] + burned[i + 1] * burned[i + 1]);
            Assert.AreEqual(10f, d, 0.8f, "every outline point lies on the rim");
        }
    }

    [Test]
    public void TheOutlineStopsAtItsLimit()
    {
        LaserSection s = Disc(10f, 0.5f);
        int added = s.Outline(100f, new List<float>(), new List<float>(), 50);
        Assert.LessOrEqual(added, 54, "a few cells over the limit at most, for the cell it was in");
        Assert.GreaterOrEqual(added, 50);
    }

    [Test]
    public void TheExtentWrapsTheRock()
    {
        LaserSection s = Disc(10f, 0.5f, centreX: 3f, centreY: -2f);
        float r = s.Extent(out float cx, out float cy);
        Assert.AreEqual(3f, cx, 0.6f);
        Assert.AreEqual(-2f, cy, 0.6f);
        Assert.GreaterOrEqual(r, 10f);
    }

    // ------------------------------------------------------------------ finding an old cut again

    static LaserCut Cut(Vec3 point, Vec3 normal, float done = 10f) => new LaserCut(point, normal) { done = done, needed = 100f };
    static Vec3 Tilted(float degrees)
    {
        double a = degrees * Math.PI / 180.0;
        return new Vec3(0f, (float)Math.Cos(a), (float)Math.Sin(a));
    }

    const float Angle = LaserCutting.MatchAngleDegrees;

    [Test]
    public void AnExactAimSnapsToTheOldCut()
    {
        var cuts = new List<LaserCut> { Cut(new Vec3(1, 2, 3), new Vec3(0, 1, 0)) };
        Assert.AreEqual(0, LaserCutting.Match(cuts, new Vec3(5, 2, -4), new Vec3(0, 1, 0), Angle, 2f), "any point on the plane");
    }

    [Test]
    public void TheToleranceIsGenerousInAngleAndOffset()
    {
        var cuts = new List<LaserCut> { Cut(Vec3.Zero, new Vec3(0, 1, 0)) };
        Assert.AreEqual(0, LaserCutting.Match(cuts, new Vec3(0, 1.5f, 0), Tilted(20f), Angle, 2f), "20 degrees and 1.5 m off still snaps");
        Assert.AreEqual(-1, LaserCutting.Match(cuts, Vec3.Zero, Tilted(30f), Angle, 2f), "30 degrees is a different cut");
        Assert.AreEqual(-1, LaserCutting.Match(cuts, new Vec3(0, 2.5f, 0), new Vec3(0, 1, 0), Angle, 2f), "2.5 m off is a different cut");
    }

    [Test]
    public void AnOppositeNormalIsTheSamePlane()
    {
        var cuts = new List<LaserCut> { Cut(Vec3.Zero, new Vec3(0, 1, 0)) };
        Assert.AreEqual(0, LaserCutting.Match(cuts, Vec3.Zero, new Vec3(0, -1, 0), Angle, 2f));
        Assert.AreEqual(0f, LaserCutting.AngleDegrees(new Vec3(0, 1, 0), new Vec3(0, -1, 0)), 1e-3f);
        Assert.AreEqual(90f, LaserCutting.AngleDegrees(new Vec3(0, 1, 0), new Vec3(1, 0, 0)), 1e-3f);
    }

    [Test]
    public void TheOffsetToleranceGrowsWithTheBodyWithinLimits()
    {
        Assert.AreEqual(2f, LaserCutting.MatchOffset(3f), "a small body: the least");
        Assert.AreEqual(5f, LaserCutting.MatchOffset(20f), 1e-5f, "a quarter of the radius");
        Assert.AreEqual(8f, LaserCutting.MatchOffset(100f), "a big body: the most");
        Assert.Greater(LaserCutting.MatchAngleDegrees, 15f, "clearly wider than a careful player would hold");
        Assert.Greater(LaserCutting.MatchOffsetMin, 1f);
    }

    [Test]
    public void TheNearestOfSeveralCutsWins()
    {
        var cuts = new List<LaserCut>
        {
            Cut(Vec3.Zero, new Vec3(0, 1, 0)),
            Cut(new Vec3(0, 1f, 0), new Vec3(0, 1, 0)),
            Cut(new Vec3(0, 3f, 0), new Vec3(0, 1, 0)),
        };
        Assert.AreEqual(1, LaserCutting.Match(cuts, new Vec3(0, 1.2f, 0), new Vec3(0, 1, 0), Angle, 2f));
        Assert.AreEqual(2, LaserCutting.Match(cuts, new Vec3(0, 3.5f, 0), new Vec3(0, 1, 0), Angle, 2f));
    }

    [Test]
    public void ACutTheBeamIsOnIsKeptThroughAWobble()
    {
        var cuts = new List<LaserCut> { Cut(Vec3.Zero, new Vec3(0, 1, 0)), Cut(new Vec3(0, 3f, 0), new Vec3(0, 1, 0)) };
        // Closer to cut 1, but the beam is on cut 0 and still within the sticky margin of it.
        Assert.AreEqual(1, LaserCutting.Match(cuts, new Vec3(0, 2.2f, 0), new Vec3(0, 1, 0), Angle, 2f));
        Assert.AreEqual(0, LaserCutting.Match(cuts, new Vec3(0, 2.2f, 0), new Vec3(0, 1, 0), Angle, 2f, current: 0));
        Assert.AreEqual(1, LaserCutting.Match(cuts, new Vec3(0, 2.9f, 0), new Vec3(0, 1, 0), Angle, 2f, current: 0), "too far from the current cut: it lets go");
    }

    [Test]
    public void NothingMatchesWithNoCuts()
    {
        Assert.AreEqual(-1, LaserCutting.Match(new List<LaserCut>(), Vec3.Zero, new Vec3(0, 1, 0), Angle, 2f));
        Assert.AreEqual(-1, LaserCutting.Match(null, Vec3.Zero, new Vec3(0, 1, 0), Angle, 2f));
    }

    [Test]
    public void MakingRoomDropsTheCutWithTheLeastProgress()
    {
        var cuts = new List<LaserCut> { Cut(Vec3.Zero, new Vec3(0, 1, 0), 30f), Cut(Vec3.Zero, new Vec3(1, 0, 0), 2f), Cut(Vec3.Zero, new Vec3(0, 0, 1), 9f) };
        Assert.AreEqual(1, LaserCutting.LeastDone(cuts));
        Assert.AreEqual(-1, LaserCutting.LeastDone(new List<LaserCut>()));
    }

    // ------------------------------------------------------------------ saving a cut with its body

    static BodyRecord RecordWith(params LaserCut[] cuts) => new BodyRecord
    {
        Id = new BodyId(new Long3(1, 2, 3), 10), Position = new GalacticPosition(new Long3(1, 2, 3), new Double3(1, 2, 3)),
        Spec = new BodySpec { mass = 100, spacing = 0.5f, bodySize = 8, palette = new[] { 0 }, richness = new[] { 1f }, worldSeed = "x" },
        Cuts = cuts,
    };

    [Test]
    public void ACutSurvivesASaveAndLoad()
    {
        var cut = new LaserCut(new Vec3(1.5f, -2f, 3f), new Vec3(0, 0.6f, 0.8f)) { done = 12.5f, needed = 80f };
        BodyRecordData data = RecordWith(cut).ToData();
        BodyRecord back = BodyRecord.FromData(UnityEngine.JsonUtility.FromJson<BodyRecordData>(UnityEngine.JsonUtility.ToJson(data)));
        Assert.AreEqual(1, back.Cuts.Length);
        LaserCut c = back.Cuts[0];
        Assert.AreEqual(1.5f, c.Point.X, 1e-6f);
        Assert.AreEqual(-2f, c.Point.Y, 1e-6f);
        Assert.AreEqual(0.8f, c.Normal.Z, 1e-6f);
        Assert.AreEqual(12.5f, c.done, 1e-6f);
        Assert.AreEqual(80f, c.needed, 1e-6f);
    }

    [Test]
    public void ARecordDoesNotShareItsCutsWithTheLiveBody()
    {
        var cut = new LaserCut(Vec3.Zero, new Vec3(0, 1, 0)) { done = 5f, needed = 50f };
        BodyRecord back = BodyRecord.FromData(RecordWith(cut).ToData());
        cut.done = 40f; // the live body goes on cutting
        Assert.AreEqual(5f, back.Cuts[0].done, "the saved copy keeps the progress it was saved with");
    }

    [Test]
    public void AWorldFileFromBeforeTheLaserStillLoads()
    {
        // A body record written before cuts existed has no "cuts" key at all.
        const string old = "{\"id\":\"1_2_3_10\",\"position\":{},\"rx\":0,\"ry\":0,\"rz\":0,\"rw\":1,\"vx\":0,\"vy\":0,\"vz\":0,\"ax\":0,\"ay\":0,\"az\":0,\"hasVoxels\":false}";
        BodyRecord record = BodyRecord.FromData(UnityEngine.JsonUtility.FromJson<BodyRecordData>(old));
        Assert.IsNotNull(record);
        Assert.IsTrue(record.Cuts == null || record.Cuts.Length == 0);
    }

    [Test]
    public void ABodyWithNoCutsSavesNoCutList()
    {
        Assert.IsNull(BodyRecord.FromData(RecordWith().ToData()).Cuts);
        Assert.IsNull(BodyRecord.FromData(RecordWith((LaserCut[])null).ToData()).Cuts);
    }

    [Test]
    public void CutsRideThroughTheWholeWorldFile()
    {
        var world = new WorldRecords(7);
        var cut = new LaserCut(new Vec3(4, 5, 6), new Vec3(1, 0, 0)) { done = 3f, needed = 9f };
        BodyRecord record = RecordWith(cut);
        world.Put(record);
        string json = UnityEngine.JsonUtility.ToJson(world.ToData());
        WorldRecords back = WorldRecords.FromData(UnityEngine.JsonUtility.FromJson<WorldSaveData>(json), 7);
        BodyRecord loaded = back.Get(record.Id);
        Assert.AreEqual(1, loaded.Cuts.Length);
        Assert.AreEqual(3f, loaded.Cuts[0].done, 1e-6f);
    }

    // ------------------------------------------------------------------ the heat

    /// <summary>A laser on the starter ship's kit (two radiators on, nothing else hot), cutting steadily: how many seconds until it shuts down (or the test's limit).</summary>
    static float SecondsToShutdown(float kW, ShipDesign design, ShipPart laser, float limit)
    {
        var thermal = new ShipThermal();
        thermal.Rebuild(design);
        const float dt = 0.05f;
        for (float t = 0f; t < limit; t += dt)
        {
            if (thermal.IsShutdown(laser)) return t;
            thermal.AddHeat(laser, kW * dt);
            thermal.Step(dt);
        }
        return limit;
    }

    [Test]
    public void ALaserWithHeatSinksAroundItCutsForAUsefulTime()
    {
        // A laser with a heat sink on each of three sides and a radiator on the fourth: a sensible mounting.
        var d = new ShipDesign();
        ShipPart laser = d.Place(PartKind.LaserCutter, Rot24.Identity, new Int3(0, 0, 0));
        d.Place(PartKind.HeatSink, Rot24.Identity, new Int3(-1, 0, 0));
        d.Place(PartKind.HeatSink, Rot24.Identity, new Int3(1, 0, 0));
        d.Place(PartKind.HeatSink, Rot24.Identity, new Int3(0, 1, 0));
        d.Place(PartKind.Radiator, Rot24.Facing(new Int3(0, -1, 0)), new Int3(0, -1, 0));
        float seconds = SecondsToShutdown(PartHeat.LaserKW, d, laser, 600f);
        Console.WriteLine($"Laser at {PartHeat.LaserKW} kW with 3 heat sinks and a radiator: {seconds:0.0} s to shutdown");
        Assert.Greater(seconds, 25f, "a full battery gives about 40 s of cutting: the heat shouldn't end it before most of that");
    }
}
