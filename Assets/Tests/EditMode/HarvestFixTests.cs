using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Harvest order's fixes: a stalled drill waits on its rock, a clearly nearer rock met on the way becomes the target, rocks out of reach are never picked.</summary>
public class HarvestFixTests
{
    static HarvestInput Base() => new HarvestInput
    {
        Dt = 0.1f, HasDrill = true, CargoCapacity = 500f, CargoUsed = 0f, CargoFull = false,
        TargetValid = true, TargetName = "asteroid", TargetGap = 100f,
        Unload = UnloadKind.Vessel, UnloadExists = true, UnloadName = "Nomad", UnloadGap = 300f, UnloadRange = 20f, UnloadHasRoom = true,
    };

    static HarvestBrain Approaching(out HarvestInput i)
    {
        var brain = new HarvestBrain();
        i = Base();
        i.CandidateFound = true; i.CandidateKey = 1; i.CandidateGap = 100f;
        HarvestCommand c = brain.Step(i);
        Assert.IsTrue(c.TakeCandidate);
        Assert.AreEqual(HarvestStage.Approaching, brain.Stage);
        return brain;
    }

    [Test]
    public void ADrillWithNoPowerWaitsOnItsRockInsteadOfGivingItUp()
    {
        HarvestBrain brain = Approaching(out HarvestInput i);
        i.CandidateFound = false;
        i.Touching = true; i.TargetGap = 0f;
        i.Stall = DrillStall.NoPower;
        HarvestCommand c = default;
        for (float t = 0f; t < HarvestBrain.NothingComesOutSeconds * 3f; t += i.Dt)
        {
            c = brain.Step(i);
            Assert.IsFalse(c.AbandonTarget, "never given up while it only waits for power");
        }
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage);
        Assert.AreEqual(HarvestMove.PressAsteroid, c.Move, "it stays against the rock");
        StringAssert.Contains("power", c.Status);

        // A drill that can work but takes nothing moves to a fresh spot on the same rock.
        i.Stall = DrillStall.None;
        bool moved = false;
        for (float t = 0f; t < HarvestBrain.RepositionAfterSeconds + 0.5f && !moved; t += i.Dt) moved = brain.Step(i).NewSide;
        Assert.IsTrue(moved);
        Assert.AreEqual(HarvestStage.Repositioning, brain.Stage);
    }

    [Test]
    public void AFreshSpotIsTriedThenItApproachesTheSameRockAgain()
    {
        HarvestBrain brain = Approaching(out HarvestInput i);
        i.CandidateFound = false;
        i.Touching = true; i.TargetGap = 0f;
        HarvestCommand c = default;
        for (float t = 0f; t < HarvestBrain.RepositionAfterSeconds + 0.5f && !c.NewSide; t += i.Dt) c = brain.Step(i);
        Assert.IsTrue(c.NewSide);
        Assert.IsFalse(c.AbandonTarget);
        Assert.AreEqual(HarvestMove.Reposition, c.Move);
        i.Touching = false; i.TargetGap = 6f;
        c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Repositioning, brain.Stage, "still on the way round");
        i.RepositionDone = true;
        c = brain.Step(i);
        Assert.AreEqual(HarvestStage.Approaching, brain.Stage);
        Assert.AreEqual(HarvestMove.ToAsteroid, c.Move);
        Assert.IsFalse(c.TakeCandidate, "the same rock");

        // Mass coming out again: the count of fresh spots starts over.
        i.RepositionDone = false; i.Touching = true; i.TargetGap = 0f; i.DrillTookMass = true;
        for (int n = 0; n < 50; n++) brain.Step(i);
        Assert.AreEqual(HarvestStage.Drilling, brain.Stage);
    }

    [Test]
    public void OnTheWayAClearlyNearerRockBecomesTheTarget()
    {
        HarvestBrain brain = Approaching(out HarvestInput i);
        i.TargetGap = 400f;
        i.CandidateFound = true; i.CandidateIsTarget = false; i.CandidateGap = 300f; // nearer, but not clearly
        Assert.IsFalse(brain.Step(i).TakeCandidate);
        i.CandidateIsTarget = true; i.CandidateGap = 50f; // the target itself
        Assert.IsFalse(brain.Step(i).TakeCandidate);
        i.CandidateIsTarget = false; i.CandidateGap = 120f; // clearly nearer
        HarvestCommand c = brain.Step(i);
        Assert.IsTrue(c.TakeCandidate);
        Assert.AreEqual(HarvestStage.Approaching, brain.Stage);
        Assert.AreEqual(HarvestMove.ToAsteroid, c.Move);
        Assert.IsTrue(HarvestBrain.Nearer(50f, 100f));
        Assert.IsFalse(HarvestBrain.Nearer(65f, 100f));
    }

    [Test]
    public void TheRockNearestTheVesselIsPicked_AndABannedOneIsSkipped()
    {
        var rocks = new List<RockCandidate>
        {
            new RockCandidate { Key = 0, Kind = RockKind.Asteroid, Gap = 400f, Mass = -1f },
            new RockCandidate { Key = 1, Kind = RockKind.Asteroid, Gap = 50f, Mass = -1f },
        };
        Assert.AreEqual(1, AsteroidPicker.Pick(rocks, 100f), "gaps are measured from the vessel");
        rocks[1] = new RockCandidate { Key = 1, Kind = RockKind.Asteroid, Gap = 50f, Mass = -1f, Banned = true };
        Assert.AreEqual(0, AsteroidPicker.Pick(rocks, 100f));
    }
}
