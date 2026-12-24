using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Feeding a fetched asteroid into the grinder, against a rock of small blocks that melts in the mouth as the grinder melts it.</summary>
public class FetchFeedTests
{
    const float Dt = 0.02f, Block = 0.4f, MouthHalf = 2.5f, MouthDepth = 2f, Rate = 6f; // tier 1 at full drum: 6 m3 a second at best

    /// <summary>A tug with a rock fixed to its nose in front of a tier 1 grinder; the tug follows the wanted velocity with a lag.</summary>
    sealed class Sim
    {
        public readonly List<Vec3> Blocks = new List<Vec3>(); // from the nose: X and Y sideways, Z how far it sticks out toward the face
        public readonly FetchFeed Feed = new FetchFeed();
        public Vec3 Nose, Velocity;
        public int Start;
        public float Reach, NearestOnHull = float.PositiveInfinity, NearestNose = float.PositiveInfinity, Fastest;

        public Sim(float a, float b, float c, float offX, float offY)
        {
            for (float x = -a; x <= a; x += Block)
                for (float y = -b; y <= b; y += Block)
                    for (float z = -c; z <= c; z += Block)
                        if (x * x / (a * a) + y * y / (b * b) + z * z / (c * c) <= 1f) Blocks.Add(new Vec3(x + offX, y + offY, z + c));
            Start = Blocks.Count;
            Reach = Math.Max(a, b) + Math.Max(Math.Abs(offX), Math.Abs(offY)) + 0.5f;
            Nose = new Vec3(0f, 0f, 2f * c + 1f);
            Feed.Reset(Reach);
        }

        float SticksOut(float x, float y)
        {
            float best = float.NaN;
            foreach (Vec3 b in Blocks)
                if (Math.Abs(b.X - x) <= Block * 0.5f && Math.Abs(b.Y - y) <= Block * 0.5f && !(b.Z + Block * 0.5f <= best)) best = b.Z + Block * 0.5f;
            return best;
        }

        public void Step(bool blocked)
        {
            for (int k = 0; k < 9; k++)
            {
                Feed.Next(out float x, out float y);
                Feed.Set(SticksOut(x, y));
            }
            Vec3 want = Feed.Measured ? Feed.Step(Nose.X, Nose.Y, Nose.Z, MouthHalf, blocked) : Vec3.Zero;
            Velocity += (want - Velocity) * (Dt / 0.5f);
            Nose += Velocity * Dt;
            Fastest = Math.Max(Fastest, Velocity.Magnitude);
            NearestNose = Math.Min(NearestNose, Nose.Z);
            float budget = blocked ? 0f : Rate * Dt;
            for (int i = Blocks.Count - 1; i >= 0; i--)
            {
                float x = Blocks[i].X + Nose.X, y = Blocks[i].Y + Nose.Y, z = Nose.Z - Blocks[i].Z;
                bool mouth = Math.Abs(x) <= MouthHalf && Math.Abs(y) <= MouthHalf;
                if (!mouth) { NearestOnHull = Math.Min(NearestOnHull, z); continue; }
                // Blocks melt as the budget allows: a share of a step's budget kills whole blocks at the right pace over time.
                if (z <= MouthDepth && budget > 0f && carried + budget >= Block * Block * Block) { carried -= Block * Block * Block; Blocks.RemoveAt(i); }
            }
            carried = Math.Min(carried + budget, Block * Block * Block * 4f);
        }

        float carried;

        public float Run(float seconds, bool blocked = false)
        {
            float t = 0f;
            for (; t < seconds && Blocks.Count > Start * 0.02f; t += Dt) Step(blocked);
            return t;
        }

        public float Eaten => 1f - Blocks.Count / (float)Start;
    }

    static void Check(Sim sim, float seconds)
    {
        float took = sim.Run(seconds);
        Console.WriteLine($"ate {sim.Eaten:P0} in {took:0} s, nearest on the hull {sim.NearestOnHull:0.00} m, nose {sim.NearestNose:0.00} m, fastest {sim.Fastest:0.00} m/s");
        Assert.GreaterOrEqual(sim.Eaten, 0.97f, "the grinder gets the whole rock");
        Assert.Greater(sim.NearestOnHull, 0.1f, "no rock is pressed on the hull round the mouth");
        Assert.Greater(sim.NearestNose, 0.5f, "the tug keeps off the grinder");
        Assert.Less(sim.Fastest, 0.5f, "slow enough to grind at the full rate");
    }

    [Test] public void ARockThatFitsIsEatenWhole() => Check(new Sim(2f, 2f, 2f, 0f, 0f), 90f);
    [Test] public void ARockSittingToOneSideOfTheNoseIsCentredAndEaten() => Check(new Sim(2f, 1.8f, 2.4f, 1.2f, -0.9f), 90f);
    [Test] public void ARockWiderThanTheMouthIsMilledDownWhole() => Check(new Sim(3.6f, 3.4f, 2.8f, 0f, 0f), 240f);
    [Test] public void ALongRockAcrossTheMouthIsEatenToItsEnds() => Check(new Sim(5f, 2f, 2f, 0.6f, 0f), 240f);

    [Test]
    public void WhileTheGrinderIsStoppedTheRockIsKeptClearAndGoesInAfterwards()
    {
        var sim = new Sim(2f, 2f, 2f, 0f, 0f);
        sim.Run(3f);
        Assert.Greater(sim.Eaten, 0.05f);
        sim.Run(20f, blocked: true);
        Assert.AreEqual(FetchFeed.BlockedOff, sim.Feed.Gap, 0.2f);
        Assert.Less(sim.Velocity.Magnitude, 0.05f, "it holds still");
        sim.Run(90f);
        Assert.GreaterOrEqual(sim.Eaten, 0.97f);
    }

    [Test]
    public void WithNoRockMeasuredTheNoseStopsShortOfTheFace()
    {
        var feed = new FetchFeed();
        for (int i = 0; i < FetchFeed.Samples; i++) { feed.Next(out _, out _); feed.Set(float.NaN); }
        Assert.IsTrue(feed.Measured);
        Assert.Less(feed.Step(0f, 0f, 5f, MouthHalf, false).Z, 0f, "it goes in");
        Assert.AreEqual(0f, feed.Step(0f, 0f, FetchFeed.NoseOff, MouthHalf, false).Z, 1e-4f, "and stops with the nose clear");
    }
}
