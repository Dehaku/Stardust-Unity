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
        foreach (ShipDesign d in new[] { ShowShips.Skiff(), ShowShips.Hauler(), ShowShips.Clamper(), ShowShips.Cutter(), ShowShips.Grinder(), ShowShips.BuilderCore(), ShowShips.Scanner() })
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
}
