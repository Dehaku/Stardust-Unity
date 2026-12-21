using System;
using System.Collections.Generic;
using NUnit.Framework;

public class CometRulesTests
{
    const long Seed = 20260701;

    static double ClosestApproach(Double3 offset, Double3 velocity)
    {
        double t = -offset.Dot(velocity) / velocity.SqrLength; // time of the nearest point
        return (offset + velocity * t).Length;
    }

    // ---- where

    /// <summary>Finds a star cell with a star, away from the home cell, for the place tests.</summary>
    static Star FindStar(long seed)
    {
        for (long x = -3; x <= 3; x++)
            for (long y = -3; y <= 3; y++)
                for (long z = -3; z <= 3; z++)
                {
                    var cell = new Long3(x, y, z);
                    if (cell == Long3.Zero) continue;
                    Star s = StarLayout.StarOfCell(seed, cell);
                    if (s != null) return s;
                }
        return null;
    }

    static bool OtherStarWithin(Star star, GalacticPosition at, double range)
    {
        Long3 c = StarLayout.CellOf(at);
        for (long x = -1; x <= 1; x++)
            for (long y = -1; y <= 1; y++)
                for (long z = -1; z <= 1; z++)
                {
                    Star s = StarLayout.StarOfCell(Seed, new Long3(c.X + x, c.Y + y, c.Z + z));
                    if (s != null && s.Id != star.Id && GalacticPosition.Distance(at, s.Centre) - s.Radius < range) return true;
                }
        return false;
    }

    [Test]
    public void NearAStarIsHighWeight()
    {
        Star star = FindStar(Seed);
        Assert.NotNull(star);
        GalacticPosition at = star.Centre + new Double3(star.Radius + 5000.0, 0, 0);
        Assert.AreEqual(CometPlace.NearStar, CometRules.PlaceAt(Seed, at));
        Assert.AreEqual(1.0, CometRules.WeightAt(Seed, at), 1e-9);
    }

    [Test]
    public void SystemEdgeIsHighAndBetweenIsMedium()
    {
        Star star = FindStar(Seed);
        Assert.NotNull(star);
        // Stand at several distances from the star's centre, along each axis, inside its own cell; every place found must match its weight.
        bool sawEdge = false, sawBetween = false;
        foreach (double d in new[] { 45000.0, 50000.0, 55000.0, 40000.0 })
            foreach (Double3 dir in new[] { new Double3(1, 0, 0), new Double3(-1, 0, 0), new Double3(0, 1, 0), new Double3(0, -1, 0), new Double3(0, 0, 1), new Double3(0, 0, -1) })
            {
                GalacticPosition at = star.Centre + dir * d;
                if (StarLayout.CellOf(at) != star.Cell || OtherStarWithin(star, at, 80000.0)) continue;
                CometPlace place = CometRules.PlaceAt(Seed, at);
                double surface = d - star.Radius;
                if (surface <= CometRules.NearStarRange) { Assert.AreEqual(CometPlace.NearStar, place); continue; }
                if (d >= CometRules.SystemEdge) { Assert.AreEqual(CometPlace.SystemEdge, place); Assert.AreEqual(1.0, CometRules.WeightOf(place), 1e-9); sawEdge = true; }
                else { Assert.AreEqual(CometPlace.Between, place); Assert.AreEqual(0.45, CometRules.WeightOf(place), 1e-9); sawBetween = true; }
            }
        Assert.IsTrue(sawEdge, "no position at the system's edge was found");
    }

    [Test]
    public void BetweenIsMediumForASmallStar()
    {
        // Search for a star whose surface is under 40 km from where a point 40 km out sits: radius under 10 km leaves 30 km to 45 km as "between".
        for (long s = 1; s < 60; s++)
        {
            Star star = FindStar(s);
            if (star == null || star.Radius + CometRules.NearStarRange >= CometRules.SystemEdge - 1000.0) continue;
            GalacticPosition at = star.Centre + new Double3(CometRules.SystemEdge - 500.0, 0, 0);
            if (StarLayout.CellOf(at) != star.Cell) continue;
            // Make sure no other star is near.
            if (CometRules.PlaceAt(s, at) != CometPlace.Between) continue; // another star may be near it
            Assert.AreEqual(0.45, CometRules.WeightAt(s, at), 1e-9);
            return;
        }
        Assert.Fail("no small star with a between zone found in 60 seeds");
    }

    [Test]
    public void EmptyCellIsLowWeight()
    {
        // The first star cell without a star, away from every star within range.
        for (long x = -6; x <= 6; x++)
            for (long y = -6; y <= 6; y++)
            {
                var cell = new Long3(x, y, 5);
                if (StarLayout.StarOfCell(Seed, cell) != null) continue;
                GalacticPosition at = StarLayout.CellCentre(cell);
                if (CometRules.PlaceAt(Seed, at) != CometPlace.Empty) continue; // a neighbour's star reaches it
                Assert.AreEqual(0.25, CometRules.WeightAt(Seed, at), 1e-9);
                return;
            }
        Assert.Fail("no empty cell found");
    }

    [Test]
    public void WeightsRankedNearThenBetweenThenEmpty()
    {
        Assert.Greater(CometRules.WeightOf(CometPlace.NearStar), CometRules.WeightOf(CometPlace.Between));
        Assert.Greater(CometRules.WeightOf(CometPlace.Between), CometRules.WeightOf(CometPlace.Empty));
        Assert.AreEqual(CometRules.WeightOf(CometPlace.NearStar), CometRules.WeightOf(CometPlace.SystemEdge));
    }

    [Test]
    public void IntervalNeverUnderTheMinimumAndAveragesTheBase()
    {
        var rng = new Rng(7);
        foreach (double weight in new[] { 1.0, 0.45, 0.25 })
        {
            double sum = 0, least = double.MaxValue;
            const int n = 20000;
            for (int i = 0; i < n; i++)
            {
                double s = CometRules.NextInterval(weight, ref rng);
                sum += s;
                least = Math.Min(least, s);
            }
            Assert.GreaterOrEqual(least, CometRules.MinIntervalSeconds);
            double expected = CometRules.BaseIntervalSeconds / weight;
            Assert.AreEqual(expected, sum / n, expected * 0.08, $"weight {weight}"); // the exponential's tail is capped at 5 means, so a little under
        }
    }

    [Test]
    public void IntervalGetsLongerWhereWeightIsLower()
    {
        var a = new Rng(5); var b = new Rng(5);
        Assert.Less(CometRules.NextInterval(1.0, ref a), CometRules.NextInterval(0.25, ref b));
    }

    [Test]
    public void TheFirstCometComesSoonAfterLoading()
    {
        var rng = new Rng(11);
        for (int i = 0; i < 500; i++)
        {
            double s = CometRules.FirstInterval(ref rng);
            Assert.GreaterOrEqual(s, CometRules.FirstMinSeconds);
            Assert.LessOrEqual(s, CometRules.FirstMaxSeconds);
            Assert.Less(s, CometRules.BaseIntervalSeconds);
        }
    }

    // ---- paths

    [Test]
    public void PathsKeepToTheBrief()
    {
        for (ulong seed = 1; seed <= 2000; seed++)
        {
            CometPlan p = CometRules.Plan(seed);
            double start = p.Offset.Length;
            Assert.GreaterOrEqual(start, CometRules.SpawnMin - 1e-6);
            Assert.LessOrEqual(start, CometRules.SpawnMax + 1e-6);
            double speed = p.Velocity.Length;
            Assert.GreaterOrEqual(speed, CometRules.SpeedMin - 1e-9);
            Assert.LessOrEqual(speed, CometRules.SpeedMax + 1e-9);
            double closest = ClosestApproach(p.Offset, p.Velocity);
            Assert.GreaterOrEqual(closest, CometRules.ApproachMin - 1e-6);
            Assert.LessOrEqual(closest, CometRules.ApproachMax + 1e-6);
            Assert.AreEqual(p.Closest, closest, 1e-6);
            // It is coming toward the ship, not leaving it.
            Assert.Less(p.Offset.Dot(p.Velocity), 0.0);
            // About fifteen minutes to closest approach at the typical speed: never seconds, never hours.
            Assert.Greater(p.SecondsToClosest, 300.0);
            Assert.Less(p.SecondsToClosest, 2700.0);
        }
    }

    [Test]
    public void SameSeedGivesTheSameComet()
    {
        CometPlan a = CometRules.Plan(1234), b = CometRules.Plan(1234), c = CometRules.Plan(1235);
        Assert.AreEqual(a.Offset, b.Offset);
        Assert.AreEqual(a.Mass, b.Mass);
        Assert.AreEqual(a.Spec.worldSeed, b.Spec.worldSeed);
        Assert.AreNotEqual(a.Offset, c.Offset);
    }

    [Test]
    public void DirectionsAreSpreadAround()
    {
        double sx = 0, sy = 0, sz = 0;
        const int n = 3000;
        for (ulong seed = 1; seed <= n; seed++)
        {
            Double3 d = CometRules.Plan(seed).Velocity.Normalized;
            sx += d.X; sy += d.Y; sz += d.Z;
        }
        Assert.Less(Math.Abs(sx / n), 0.06);
        Assert.Less(Math.Abs(sy / n), 0.06);
        Assert.Less(Math.Abs(sz / n), 0.06);
    }

    // ---- size and matter

    [Test]
    public void MassStaysInRangeAndSkewsSmall()
    {
        int small = 0;
        const int n = 3000;
        double geometricMiddle = Math.Sqrt(CometRules.MassMin * CometRules.MassMax);
        for (ulong seed = 1; seed <= n; seed++)
        {
            double mass = CometRules.Plan(seed).Mass;
            Assert.GreaterOrEqual(mass, CometRules.MassMin * 0.999);
            Assert.LessOrEqual(mass, CometRules.MassMax * 1.001);
            if (mass < geometricMiddle) small++;
        }
        Assert.Greater(small, n * 0.5, "more small comets than big ones");
    }

    [Test]
    public void MakeupSharesAreInTheRanges()
    {
        for (ulong seed = 1; seed <= 3000; seed++)
        {
            CometMakeup m = CometRules.Plan(seed).Makeup;
            Assert.GreaterOrEqual(m.Water, CometRules.WaterMin - 1e-9); Assert.LessOrEqual(m.Water, CometRules.WaterMax + 1e-9);
            Assert.GreaterOrEqual(m.Ammonia, CometRules.AmmoniaMin - 1e-9); Assert.LessOrEqual(m.Ammonia, CometRules.AmmoniaMax + 1e-9);
            Assert.GreaterOrEqual(m.Carbon, CometRules.CarbonMin - 1e-9); Assert.LessOrEqual(m.Carbon, CometRules.CarbonMax + 1e-9);
            foreach (double trace in new[] { m.Iron, m.Magnesium, m.Silicon })
            {
                Assert.GreaterOrEqual(trace, CometRules.TraceMin - 1e-9); Assert.LessOrEqual(trace, CometRules.TraceMax + 1e-9);
            }
            Assert.GreaterOrEqual(m.Cryonite, CometRules.CryoniteMin - 1e-9); Assert.LessOrEqual(m.Cryonite, CometRules.CryoniteMax + 1e-9);
            Assert.AreEqual(1.0, m.Total, 1e-9);
        }
    }

    [Test]
    public void SpecIsAValidBodyAndNeverHoldsGoo()
    {
        for (ulong seed = 1; seed <= 500; seed++)
        {
            CometPlan p = CometRules.Plan(seed);
            BodySpec spec = p.Spec;
            Assert.AreEqual((int)Matter.WaterIce, spec.palette[0], "water ice is the bulk");
            Assert.AreEqual(spec.palette.Length, spec.richness.Length);
            Assert.LessOrEqual(spec.palette.Length, AsteroidOresSlots, "a body palette holds at most 12 slots");
            for (int i = 0; i < spec.palette.Length; i++)
            {
                var matter = (Matter)spec.palette[i];
                Assert.AreNotEqual(Matter.OrganicGoo, matter);
                Assert.IsTrue(MatterInfo.BodySlice(matter) >= 0, matter + " must be something bodies can hold");
                Assert.Greater(spec.richness[i], 0f);
            }
            Assert.Greater(spec.bodySize, 0f);
            Assert.Greater(spec.spacing, 0f);
            Assert.Greater(spec.BoundingRadius, (float)p.Radius * 0.9f);
        }
    }

    const int AsteroidOresSlots = 12;

    [Test]
    public void SpecSharesMatchTheMakeup()
    {
        for (ulong seed = 1; seed <= 500; seed++)
        {
            CometPlan p = CometRules.Plan(seed);
            double[] shares = CometRules.SharesOf(p.Spec);
            double water = shares[0], ammonia = 0, carbon = 0;
            for (int i = 1; i < shares.Length; i++)
            {
                var m = (Matter)p.Spec.palette[i];
                if (m == Matter.Ammonia) ammonia = shares[i];
                if (m == Matter.Carbon) carbon = shares[i];
            }
            Assert.AreEqual(p.Makeup.Ammonia, ammonia, 0.005);
            Assert.AreEqual(p.Makeup.Carbon, carbon, 0.005);
            // Cryonite stays out of the voxels today (no body slice), so the Water ice holds its share too.
            double expectedWater = p.Makeup.Water + (CometRules.CryoniteInVoxels ? 0.0 : p.Makeup.Cryonite);
            Assert.AreEqual(expectedWater, water, 0.005);
            Assert.GreaterOrEqual(water, CometRules.WaterMin - 0.001);
            Assert.LessOrEqual(water, CometRules.WaterMax + CometRules.CryoniteMax + 0.001);
            double sum = 0; foreach (double s in shares) sum += s;
            Assert.AreEqual(1.0, sum, 1e-9);
        }
    }

    [Test]
    public void SpinAndRotationAreSmallAndValid()
    {
        for (ulong seed = 1; seed <= 300; seed++)
        {
            CometPlan p = CometRules.Plan(seed);
            Assert.LessOrEqual(p.SpinDegrees.Length, CometRules.SpinMax + 1e-9);
            Quat4 q = p.Rotation;
            Assert.AreEqual(1.0, q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W, 1e-4);
        }
    }

    // ---- tails

    [Test]
    public void TailPointsAwayFromTheStarNotBehindTheMotion()
    {
        Star star = FindStar(Seed);
        for (ulong seed = 1; seed <= 200; seed++)
        {
            CometPlan p = CometRules.Plan(seed);
            GalacticPosition comet = star.Centre + p.Offset + new Double3(0, 0, 20000);
            Double3 tail = CometRules.TailDirection(comet - star.Centre, seed);
            Assert.AreEqual(1.0, tail.Length, 1e-9);
            Assert.AreEqual(1.0, tail.Dot((comet - star.Centre).Normalized), 1e-9, "away from the star");
        }
    }

    [Test]
    public void TailWithNoStarFallsBackToASeededDirection()
    {
        Double3 a = CometRules.TailDirection(Double3.Zero, 9), b = CometRules.TailDirection(Double3.Zero, 9), c = CometRules.TailDirection(Double3.Zero, 10);
        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
        Assert.AreEqual(1.0, a.Length, 1e-9);
    }

    [Test]
    public void TailLengthGrowsNearAStar()
    {
        Assert.AreEqual(CometRules.TailLengthMin, CometRules.TailLength(double.NaN), 1e-9);
        Assert.AreEqual(CometRules.TailLengthMin, CometRules.TailLength(CometRules.TailFarDistance + 10000), 1e-9);
        Assert.AreEqual(CometRules.TailLengthMax, CometRules.TailLength(0), 1e-9);
        Assert.AreEqual(CometRules.TailLengthMax, CometRules.TailLength(CometRules.TailNearDistance), 1e-9);
        double last = CometRules.TailLengthMax + 1;
        for (double d = 0; d <= 90000; d += 2500)
        {
            double len = CometRules.TailLength(d);
            Assert.LessOrEqual(len, last + 1e-9, "never longer further out");
            Assert.GreaterOrEqual(len, CometRules.TailLengthMin);
            Assert.LessOrEqual(len, CometRules.TailLengthMax);
            last = len;
        }
    }

    [Test]
    public void DustTailCurvesTowardMinusVelocity()
    {
        var tail = new Double3(0, 0, 1);
        var velocity = new Double3(5, 0, 0);
        Double3 tip = CometRules.DustTip(tail, velocity, 1000.0);
        Assert.AreEqual(1000.0, tip.Z, 1e-9);
        Assert.Less(tip.X, 0.0, "bent toward -velocity");
        Assert.AreEqual(1000.0 * CometRules.DustCurve, -tip.X, 1e-9);
        // The velocity along the tail bends nothing.
        Double3 straight = CometRules.DustTip(tail, new Double3(0, 0, 8), 1000.0);
        Assert.AreEqual(0.0, straight.X, 1e-9);
        Assert.AreEqual(1000.0, straight.Z, 1e-9);
    }

    // ---- flight

    [Test]
    public void PassedCometsAreForgotten()
    {
        var velocity = new Double3(6, 0, 0);
        // Moving away and far: forget. Moving away but close: keep. Approaching and far: keep.
        Assert.IsTrue(CometRules.Forget(new Double3(9500, 0, 0), velocity));
        Assert.IsFalse(CometRules.Forget(new Double3(5000, 0, 0), velocity));
        Assert.IsFalse(CometRules.Forget(new Double3(-9500, 0, 0), velocity));
        Assert.IsFalse(CometRules.Forget(new Double3(0, 9500, 0), Double3.Zero));
        // Whatever it does, the ship leaving it behind forgets it.
        Assert.IsTrue(CometRules.Forget(new Double3(-45000, 0, 0), velocity));
    }

    [Test]
    public void LiveRangeHasHysteresis()
    {
        Assert.IsTrue(CometRules.ShouldBeLive(2400, false));
        Assert.IsFalse(CometRules.ShouldBeLive(2600, false));
        Assert.IsTrue(CometRules.ShouldBeLive(2600, true));
        Assert.IsFalse(CometRules.ShouldBeLive(2900, true));
        Assert.Less(CometRules.LiveEnter, CometRules.LiveExit);
        Assert.IsTrue(CometRules.Seen(11999));
        Assert.IsFalse(CometRules.Seen(12001));
    }

    [Test]
    public void FadesInAndOutAfterATouch()
    {
        Assert.AreEqual(0.0, CometRules.Visibility(0, -1), 1e-9);
        Assert.AreEqual(1.0, CometRules.Visibility(100, -1), 1e-9);
        Assert.AreEqual(0.5, CometRules.Visibility(100, CometRules.TouchFadeSeconds * 0.5), 1e-9);
        Assert.AreEqual(0.0, CometRules.Visibility(100, CometRules.TouchFadeSeconds + 1), 1e-9);
    }

    [Test]
    public void SimulatedPassGoesNearThenIsForgotten()
    {
        // A ship that sits still: the comet closes to its closest approach, becomes live in range, then is forgotten once past 9 km.
        CometPlan p = CometRules.Plan(77);
        Double3 at = p.Offset;
        bool live = false, wasLive = false;
        double nearest = double.MaxValue;
        int guard = 0;
        while (!CometRules.Forget(at, p.Velocity) && guard++ < 100000)
        {
            at = at + p.Velocity * 1.0;
            live = CometRules.ShouldBeLive(at.Length, live);
            wasLive |= live;
            nearest = Math.Min(nearest, at.Length);
        }
        Assert.IsTrue(wasLive);
        Assert.AreEqual(p.Closest, nearest, p.Speed); // sampled each second, so within a second's travel
        Assert.Greater(at.Length, CometRules.ForgetRange);
        Assert.Less(guard, 100000);
    }
}
