using NUnit.Framework;

public class MenuVignetteTests
{
    [Test] public void FadeIsBlackAtTheEndsAndClearInTheMiddle()
    {
        Assert.AreEqual(1f, VignetteTimeline.BlackAlpha(0f));
        Assert.AreEqual(0f, VignetteTimeline.BlackAlpha(VignetteTimeline.Fade), 1e-5f);
        Assert.AreEqual(0f, VignetteTimeline.BlackAlpha(7f));
        Assert.AreEqual(1f, VignetteTimeline.BlackAlpha(VignetteTimeline.Length));
        Assert.Greater(VignetteTimeline.BlackAlpha(VignetteTimeline.Length - 0.2f), 0.5f);
    }

    [Test] public void VignettesLoopInOrder()
    {
        Assert.AreEqual(1, VignetteTimeline.Next(0, 3));
        Assert.AreEqual(0, VignetteTimeline.Next(2, 3));
        Assert.AreEqual(0, VignetteTimeline.Next(0, 0));
    }

    [Test] public void LocateFindsTheSpanAndEasesWithinIt()
    {
        float[] times = { 0f, 5f, 15f };
        VignetteTimeline.Locate(times, -1f, out int i, out float f);
        Assert.AreEqual(0, i); Assert.AreEqual(0f, f);
        VignetteTimeline.Locate(times, 2.5f, out i, out f);
        Assert.AreEqual(0, i); Assert.AreEqual(0.5f, f, 1e-5f);
        VignetteTimeline.Locate(times, 5f, out i, out f);
        Assert.AreEqual(1, i); Assert.AreEqual(0f, f, 1e-5f);
        VignetteTimeline.Locate(times, 10f, out i, out f);
        Assert.AreEqual(1, i); Assert.AreEqual(0.5f, f, 1e-5f);
        VignetteTimeline.Locate(times, 99f, out i, out f);
        Assert.AreEqual(2, i); Assert.AreEqual(0f, f);
    }

    [Test] public void BetweenClamps()
    {
        Assert.AreEqual(0f, VignetteTimeline.Between(1f, 5f, 10f));
        Assert.AreEqual(0.5f, VignetteTimeline.Between(7.5f, 5f, 10f), 1e-5f);
        Assert.AreEqual(1f, VignetteTimeline.Between(12f, 5f, 10f));
    }

    [Test] public void StagesAreApartAndInsideTheBubble()
    {
        for (int i = 0; i < 7; i++)
        {
            Vec3 a = VignetteTimeline.StageOf(i, 7, 600f);
            Assert.AreEqual(600f, (float)System.Math.Sqrt(a.X * a.X + a.Z * a.Z), 0.01f);
            for (int j = i + 1; j < 7; j++)
            {
                Vec3 b = VignetteTimeline.StageOf(j, 7, 600f);
                Assert.Greater((a - b).Magnitude, 300f);
            }
        }
    }

    [Test] public void EveryShowShipIsAValidDesign()
    {
        foreach (ShipDesign d in new[] { ShowShips.Skiff(), ShowShips.Hauler(), ShowShips.Clamper(), ShowShips.Cutter(), ShowShips.BuilderCore(), ShowShips.Scanner() })
        {
            Assert.IsTrue(d.IsConnected());
            Assert.Greater(d.CountOf(PartKind.Battery) + d.CountOf(PartKind.Cockpit), 1);
        }
    }

    [Test] public void BuilderJobsAllPlaceOnTheCoreInOrder()
    {
        ShipDesign d = ShowShips.BuilderCore();
        foreach ((PartKind kind, Rot24 rot, Int3 cell) in ShowShips.BuilderJobs())
        {
            Assert.IsTrue(d.CanPlace(kind, rot, cell, out string why), kind + " at " + cell + ": " + why);
            d.Place(kind, rot, cell);
        }
    }

    [Test] public void SkiffArmsMeetHaulerArmsWithNoTurn()
    {
        ShipPart hauler = ShowShips.Hauler().Find(PartKind.DockingArm);
        ShipPart skiff = null;
        foreach (ShipPart p in ShowShips.Skiff().Parts) if (p.Kind == PartKind.DockingArm && p.Facing == -hauler.Facing) skiff = p;
        Assert.IsNotNull(skiff);
        CollectionAssert.Contains(DockRules.Candidates(hauler.Facing, skiff.Facing), Rot24.Identity);
    }

    [Test] public void ShowBodiesBuildLayoutsLikeTheGalaxy()
    {
        BodySpec rock = ShowBodies.Rock(600, "a");
        Assert.AreEqual(4, rock.palette.Length);
        Assert.AreEqual((int)Matter.Basalt, rock.palette[0]);
        Assert.AreEqual(1f, rock.richness[0]);
        Assert.Greater(rock.bodySize, 2f * rock.Radius);
        BodySpec moon = ShowBodies.Moon(1200000, "m");
        Assert.Greater(moon.Radius, 20f);
        Assert.Less(moon.bodySize / moon.spacing, 140f);
    }

    // ---- the grinder scene (GrinderScene): the numbers its script plays

    static readonly float FedRock = GrinderScene.SticksOut(GrinderScene.RockMass);

    /// <summary>How far a point is from the nearest cell of a ship, in metres (0 inside one).</summary>
    static float Distance(ShipDesign ship, ScenePose pose, Vec3 point)
    {
        Vec3 p = pose.ToLocal(point);
        float best = float.MaxValue;
        foreach (ShipPart part in ship.Parts)
        {
            Vec3 lo = new Vec3(part.Origin), hi = new Vec3(part.End);
            float dx = System.Math.Max(0f, System.Math.Max(lo.X - p.X, p.X - hi.X)), dy = System.Math.Max(0f, System.Math.Max(lo.Y - p.Y, p.Y - hi.Y)), dz = System.Math.Max(0f, System.Math.Max(lo.Z - p.Z, p.Z - hi.Z));
            best = System.Math.Min(best, new Vec3(dx, dy, dz).Magnitude);
        }
        return best;
    }

    /// <summary>The least room between two ships: from the corners and middles of every part of each to the other's parts.</summary>
    static float Room(ShipDesign a, ScenePose poseA, ShipDesign b, ScenePose poseB)
    {
        float best = float.MaxValue;
        for (int swap = 0; swap < 2; swap++)
        {
            foreach (ShipPart part in a.Parts)
                for (int i = 0; i < 27; i++)
                {
                    var share = new Vec3(i % 3 * 0.5f, i / 3 % 3 * 0.5f, i / 9 * 0.5f);
                    var size = new Vec3(part.Footprint);
                    best = System.Math.Min(best, Distance(b, poseB, poseA.ToScene(new Vec3(part.Origin) + new Vec3(share.X * size.X, share.Y * size.Y, share.Z * size.Z))));
                }
            (a, b) = (b, a);
            (poseA, poseB) = (poseB, poseA);
        }
        return best;
    }

    /// <summary>The middle of a ball of this Mass in a ship's clamps.</summary>
    static Vec3 HeldRock(ShipDesign ship, ScenePose pose, float mass)
    {
        Vec3 face = GrinderScene.ClampFace(ship, out Vec3 facing);
        return pose.ToScene(face + facing * ((float)BodyResolution.RadiusOfMass(mass) - GrinderScene.JawBite));
    }

    [Test] public void ScenePosesTurnLikeUnity()
    {
        var pose = new ScenePose(new Vec3(1f, 2f, 3f), 90f);
        Assert.Less((pose.ToScene(new Vec3(0f, 0f, 1f)) - new Vec3(2f, 2f, 3f)).Magnitude, 1e-4f); // forward now points along +X
        Assert.Less((pose.ToScene(new Vec3(1f, 0f, 0f)) - new Vec3(1f, 2f, 2f)).Magnitude, 1e-4f); // and right along -Z
        Assert.Less((pose.ToLocal(pose.ToScene(new Vec3(4f, 5f, 6f))) - new Vec3(4f, 5f, 6f)).Magnitude, 1e-4f);
    }

    [Test] public void GrinderSceneShipsNeverTouch()
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), feeder = StarterFleet.SecondClampVessel(), next = StarterFleet.ClampVessel();
        ScenePose parked = GrinderScene.GrinderPose(grinder);
        float nextRadius = (float)BodyResolution.RadiusOfMass(GrinderScene.NextRockMass) + 0.6f; // and its lumps
        for (float t = 0f; t <= VignetteTimeline.Length; t += 0.5f)
        {
            ScenePose feeds = GrinderScene.Feeder(feeder, FedRock, t), comes = GrinderScene.NextShip(next, t);
            // Clamp 2 stays clear of the grinder's hull and of the teeth in front of it.
            Assert.Greater(Room(grinder, parked, feeder, feeds), GrinderScene.TeethReach + 0.2f, "Clamp 2 and the grinder at " + t);
            Assert.Greater(Room(grinder, parked, next, comes), 1f, "Clamp 1 and the grinder at " + t);
            Assert.Greater(Room(feeder, feeds, next, comes), 1f, "the Clamp ships at " + t);
            Vec3 rock = HeldRock(next, comes, GrinderScene.NextRockMass);
            Assert.Greater(Distance(grinder, parked, rock), nextRadius + 0.5f, "the next rock and the grinder at " + t);
            Assert.Greater(Distance(feeder, feeds, rock), nextRadius + 0.5f, "the next rock and Clamp 2 at " + t);
            foreach (ScenePose pose in new[] { feeds, comes }) Assert.Less(pose.Position.Magnitude, 150f);
        }
    }

    [Test] public void GrinderSceneRockIsEatenAsItIsFed()
    {
        // Held in front of the mouth, no wider than it, and into the zone from the start.
        ShipDesign feeder = StarterFleet.SecondClampVessel();
        float radius = (float)BodyResolution.RadiusOfMass(GrinderScene.RockMass);
        Assert.LessOrEqual(radius, GrinderScene.MouthHalf);
        Vec3 rock = HeldRock(feeder, GrinderScene.Feeder(feeder, FedRock, 0f), GrinderScene.RockMass);
        Assert.AreEqual(0f, rock.X, 1e-3f);
        Assert.AreEqual(0f, rock.Y, 1e-3f);
        Assert.AreEqual(GrinderScene.ZoneDepth - GrinderScene.StartBite, rock.Z - radius, 1e-3f);

        // Slow enough to count as held still; and the drum melts a voxel (10 s at tier 1) before it is through the zone, however lumpy the rock.
        foreach (float sticks in new[] { FedRock - 0.8f, FedRock, FedRock + 0.8f })
        {
            float speed = GrinderScene.FeedSpeed(sticks);
            Assert.Greater(speed, 0.1f);
            Assert.AreEqual(GrindState.Held, GrinderRules.StateOf(true, speed));
            float rate = GrinderRules.RateFactor(GrinderScene.DrumStart, GrindState.Held) * AnchorRules.RateFactor(true);
            Assert.Less(speed * 10f / rate, GrinderScene.ZoneDepth * 0.75f, "metres a voxel goes in before it is gone");
        }

        // Most of it is gone by the end, and it all fits in the hold with what a ship starts with.
        Assert.Less(GrinderScene.FeedEnd - GrinderScene.ZoneDepth, 0.25f * 2f * radius);
        Assert.Less(GrinderScene.RockMass * 1.2f + PlayerState.StarterPropellant, ShipStats.Compute(StarterFleet.GrinderVessel()).StorageCapacity);
    }

    [Test] public void GrinderSceneCameraSeesTheTeethAndTheRock()
    {
        ShipDesign grinder = StarterFleet.GrinderVessel(), feeder = StarterFleet.SecondClampVessel(), next = StarterFleet.ClampVessel();
        ScenePose parked = GrinderScene.GrinderPose(grinder);
        foreach (SceneShot shot in GrinderScene.Camera)
        {
            ScenePose feeds = GrinderScene.Feeder(feeder, FedRock, shot.Time), comes = GrinderScene.NextShip(next, shot.Time);
            // The near end of the teeth, and the edge of the rock's near side where it goes in: nothing in the way.
            foreach (Vec3 point in new[] { new Vec3(GrinderScene.MouthHalf, 0f, 1.5f), new Vec3(1.8f, 0.5f, GrinderScene.TeethReach) })
            {
                Vec3 way = point - shot.Position;
                Assert.Greater(shot.Position.Z, GrinderScene.TeethReach, "the camera is in front of the mouth, not behind the ship");
                for (float along = 0f; along < 0.98f; along += 0.01f)
                {
                    Vec3 p = shot.Position + way * along;
                    Assert.Greater(Distance(feeder, feeds, p), 0f, "Clamp 2 hides the mouth at " + shot.Time);
                    Assert.Greater(Distance(grinder, parked, p), 0f, "the grinder hides its own mouth at " + shot.Time);
                    Assert.Greater(Distance(next, comes, p), 0f, "Clamp 1 hides the mouth at " + shot.Time);
                }
            }
            Assert.Greater(Distance(feeder, feeds, shot.Position), 4f);
            Assert.Greater(Distance(grinder, parked, shot.Position), 4f);
        }
    }
}
