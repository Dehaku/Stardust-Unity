using NUnit.Framework;

/// <summary>Helpers for the undo and creative tests: a starter ship with a hull cell next to the grinder, and a way to run the drones.</summary>
static class BuildTestKit
{
    public static readonly Rot24 Id = Rot24.Identity;

    /// <summary>A spot touching the grinder's right face: free on the starter ship (x 5, y 0 to 4, z 0).</summary>
    public static Int3 Spot(int y) => new Int3(5, y, 0);

    public static ShipBuilder Starter(IPartSupply supply = null) => new ShipBuilder(StarterShip.Create(), supply);

    /// <summary>Runs the drones in 0.05 s steps until done returns true or 300 s pass.</summary>
    public static void Run(ShipBuilder b, System.Func<bool> done)
    {
        for (float t = 0f; t < 300f && !done(); t += 0.05f) b.Queue.Update(0.05f, true);
    }

    /// <summary>Places a hull and lets the drones build it.</summary>
    public static ShipPart BuiltHull(ShipBuilder b, int y)
    {
        ShipPart part = b.Place(PartKind.Hull, Id, Spot(y), out string why);
        Assert.IsNotNull(part, why);
        Run(b, () => part.Built);
        Assert.IsTrue(part.Built);
        return part;
    }

    /// <summary>A line of three hulls along +X, as a group to paste at Spot(0).</summary>
    public static PartGroup Line()
    {
        var d = new ShipDesign();
        for (int x = 0; x < 3; x++) d.Place(PartKind.Hull, Id, new Int3(x, 0, 0));
        return PartGroup.FromParts(d.Parts);
    }

    public static BuildersFakeSupply Hulls(int count)
    {
        var supply = new BuildersFakeSupply();
        supply.Give(PartKind.Hull, count);
        return supply;
    }
}

public class UndoTests
{
    static readonly Rot24 Id = BuildTestKit.Id;

    [Test]
    public void UndoOfAPlacedScaffoldCancelsAndRefundsIt()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);
        Assert.AreEqual(0, supply.Count(PartKind.Hull));

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(1, result.Done);
        CollectionAssert.AreEqual(new[] { part }, result.Gone);
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));
        Assert.AreEqual(1, supply.Count(PartKind.Hull), "refunded at once");
        Assert.AreEqual(0, b.Queue.Jobs.Count, "its building job is gone");
        StringAssert.Contains("Undid placement", result.Message);
    }

    [Test]
    public void UndoOfABuiltPartQueuesItsRemoval()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = BuildTestKit.BuiltHull(b, 0);

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(1, result.Done);
        CollectionAssert.AreEqual(new[] { part }, result.Marked);
        Assert.AreSame(part, b.Design.PartAt(BuildTestKit.Spot(0)), "it stays until a drone takes it off");
        Assert.IsTrue(b.Queue.IsRemovalQueued(part));

        BuildTestKit.Run(b, () => supply.Count(PartKind.Hull) == 1);
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));
        Assert.AreEqual(1, supply.Count(PartKind.Hull), "home again when the drone docks");
    }

    [Test]
    public void UndoOfAQueuedRemovalCancelsItAndTheDroneTurnsBack()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        Assert.AreEqual(RemoveOutcome.Queued, b.Remove(part, out _));
        for (int i = 0; i < 20; i++) b.Queue.Update(0.05f, true); // the drone is out
        Assert.AreEqual(1, b.Queue.DronesBusy);

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(1, result.Done);
        CollectionAssert.AreEqual(new[] { part }, result.Kept);
        Assert.IsFalse(b.Queue.IsRemovalQueued(part));
        BuildTestKit.Run(b, () => b.Queue.Jobs.Count == 0);
        Assert.AreEqual(0, b.Queue.DronesBusy, "the drone flew home");
        Assert.AreSame(part, b.Design.PartAt(BuildTestKit.Spot(0)), "the part stays");
        Assert.AreEqual(0, supply.Count(PartKind.Hull), "nothing came back");
        StringAssert.Contains("Undid removal", result.Message);
    }

    [Test]
    public void UndoOfABatchThatHadAScaffoldTakenOffByADroneBuildsItAgain()
    {
        // A scaffold with a built part beyond it can't be cancelled at once: the batch has a drone take it off. Undoing cancels that and
        // its building job comes back.
        ShipBuilder b = BuildTestKit.Starter(BuildTestKit.Hulls(2));
        ShipPart inner = b.Place(PartKind.Hull, Id, new Int3(5, 0, 0), out _);
        ShipPart outer = b.Place(PartKind.Hull, Id, new Int3(6, 0, 0), out _);
        b.Queue.Drop(outer);
        outer.Built = true; // built beyond the scaffold
        RemovalPlan plan = b.PlanRemoval(new[] { inner, outer });
        Assert.IsTrue(plan.Allowed, plan.Reason);
        b.Remove(plan, new System.Collections.Generic.List<ShipPart>());
        Assert.IsTrue(b.Queue.IsRemovalQueued(inner), "a drone takes the scaffold off, its building job dropped");

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(2, result.Done);
        Assert.IsFalse(b.Queue.IsRemovalQueued(inner));
        Assert.IsFalse(b.Queue.IsRemovalQueued(outer));
        BuildJob rebuild = b.Queue.JobFor(inner);
        Assert.IsNotNull(rebuild, "the scaffold waits for a drone again");
        Assert.IsFalse(rebuild.IsRemoval);
        BuildTestKit.Run(b, () => inner.Built && b.Queue.Jobs.Count == 0);
        Assert.IsTrue(inner.Built, "built in the end");
    }

    [Test]
    public void UndoOfAFinishedRemovalPlacesAScaffoldAndTakesItFromTheSupply()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        b.Remove(part, out _);
        BuildTestKit.Run(b, () => supply.Count(PartKind.Hull) == 1);
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(1, result.Done);
        Assert.AreEqual(1, result.Placed.Count);
        ShipPart again = b.Design.PartAt(BuildTestKit.Spot(0));
        Assert.IsNotNull(again);
        Assert.IsFalse(again.Built, "a scaffold, built again by a drone");
        Assert.AreEqual(0, supply.Count(PartKind.Hull), "taken from the supply");
        Assert.IsNotNull(b.Queue.JobFor(again));
    }

    [Test]
    public void APartStillBeingCarriedHomeCanBeUndoneOnceItDocks()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        b.Remove(part, out _);
        BuildTestKit.Run(b, () => b.Design.PartAt(BuildTestKit.Spot(0)) == null);
        Assert.AreEqual(0, supply.Count(PartKind.Hull), "the drone is still carrying it");

        HistoryResult early = b.History.Undo();
        Assert.AreEqual(0, early.Done);
        Assert.AreEqual(1, early.Skipped);
        StringAssert.Contains("carrying", early.Message);
        Assert.AreEqual(2, b.History.UndoCount, "kept, to try again");

        BuildTestKit.Run(b, () => supply.Count(PartKind.Hull) == 1);
        Assert.AreEqual(1, b.History.Undo().Done);
    }

    [Test]
    public void UndoOfAPasteIsOneStep()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(3);
        ShipBuilder b = BuildTestKit.Starter(supply);
        Assert.IsNotNull(b.Paste(BuildTestKit.Line(), BuildTestKit.Spot(0), out string why), why);
        Assert.AreEqual(1, b.History.UndoCount, "one step for the whole group");
        Assert.AreEqual(0, supply.Count(PartKind.Hull));

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(3, result.Done);
        Assert.AreEqual(3, result.Gone.Count);
        Assert.AreEqual(3, supply.Count(PartKind.Hull));
        Assert.AreEqual(StarterShip.Create().Count, b.Design.Count);
        Assert.AreEqual("Undid paste: 3 parts", result.Message);
        Assert.AreEqual(0, b.History.UndoCount);
        Assert.AreEqual(1, b.History.RedoCount);
    }

    [Test]
    public void AWholeRemovalBatchIsOneStepAndUndoPutsItBack()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(3);
        ShipBuilder b = BuildTestKit.Starter(supply);
        b.Paste(BuildTestKit.Line(), BuildTestKit.Spot(0), out _);
        RemovalPlan plan = b.PlanRemoval(new[] { b.Design.PartAt(new Int3(6, 0, 0)), b.Design.PartAt(new Int3(7, 0, 0)) });
        b.Remove(plan, new System.Collections.Generic.List<ShipPart>());
        Assert.AreEqual(2, b.History.UndoCount, "the paste, and the batch as one step");
        Assert.AreEqual(2, supply.Count(PartKind.Hull));

        Assert.AreEqual(2, b.History.Undo().Done);
        Assert.AreEqual(0, supply.Count(PartKind.Hull));
        Assert.AreEqual(StarterShip.Create().Count + 3, b.Design.Count);
    }

    [Test]
    public void RedoRepeatsTheStep()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);
        b.History.Undo();
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));

        HistoryResult result = b.History.Redo();
        Assert.AreEqual(1, result.Done);
        Assert.AreEqual(1, result.Placed.Count);
        Assert.IsNotNull(b.Design.PartAt(BuildTestKit.Spot(0)));
        Assert.AreEqual(0, supply.Count(PartKind.Hull));
        StringAssert.Contains("Redid placement", result.Message);
        Assert.AreEqual(1, b.History.UndoCount);
        Assert.AreEqual(0, b.History.RedoCount);
        b.History.Undo();
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)), "and it can be undone again");
    }

    [Test]
    public void RedoOfARemovalRemovesAgain()
    {
        ShipBuilder b = BuildTestKit.Starter(BuildTestKit.Hulls(1));
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        b.Remove(part, out _);
        b.History.Undo(); // the removal is cancelled
        Assert.IsFalse(b.Queue.IsRemovalQueued(part));
        Assert.AreEqual(1, b.History.Redo().Done);
        Assert.IsTrue(b.Queue.IsRemovalQueued(part));
    }

    [Test]
    public void ANewActionClearsTheRedoList()
    {
        ShipBuilder b = BuildTestKit.Starter(BuildTestKit.Hulls(2));
        b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);
        b.History.Undo();
        Assert.AreEqual(1, b.History.RedoCount);

        b.Place(PartKind.Hull, Id, BuildTestKit.Spot(1), out _);
        Assert.AreEqual(0, b.History.RedoCount);
        HistoryResult result = b.History.Redo();
        Assert.AreEqual(0, result.Done);
        Assert.AreEqual("Nothing to redo", result.Message);
    }

    [Test]
    public void NothingToUndoIsSaid()
    {
        HistoryResult result = BuildTestKit.Starter().History.Undo();
        Assert.AreEqual(0, result.Done);
        Assert.AreEqual("Nothing to undo", result.Message);
    }

    [Test]
    public void TheHistoryHoldsFiftySteps()
    {
        ShipBuilder b = BuildTestKit.Starter(); // free parts
        for (int i = 0; i < 60; i++)
        {
            ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out string why);
            Assert.IsNotNull(part, why);
            b.Remove(part, out _); // a scaffold: cancelled at once
        }
        Assert.AreEqual(BuildHistory.Capacity, 50);
        Assert.AreEqual(50, b.History.UndoCount);
        int undone = 0;
        while (b.History.Undo().Done > 0) undone++;
        Assert.AreEqual(50, undone);
    }

    [Test]
    public void SkippedPartsAreReportedWithTheReason()
    {
        // A pasted line of three, the outer one destroyed afterwards: undoing the paste skips it as already gone.
        BuildersFakeSupply supply = BuildTestKit.Hulls(3);
        ShipBuilder b = BuildTestKit.Starter(supply);
        b.Paste(BuildTestKit.Line(), BuildTestKit.Spot(0), out _);
        Assert.IsNotNull(b.Destroy(b.Design.PartAt(new Int3(7, 0, 0))));

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(2, result.Done);
        Assert.AreEqual(1, result.Skipped);
        StringAssert.Contains("1 skipped", result.Message);
        StringAssert.Contains("already gone", result.Message);
        Assert.AreEqual(2, supply.Count(PartKind.Hull), "the two scaffolds went back");
        Assert.AreEqual(1, b.History.RedoCount, "the redo step holds only what was undone");
    }

    [Test]
    public void ARemovalThatCannotBeUndoneForWantOfThePartIsSkipped()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        b.Remove(part, out _);
        BuildTestKit.Run(b, () => supply.Count(PartKind.Hull) == 1);
        supply.TryTake(PartKind.Hull); // sold at the station meanwhile

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(0, result.Done);
        Assert.AreEqual(1, result.Skipped);
        StringAssert.Contains("None owned", result.Message);
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));
    }

    [Test]
    public void ARemovalIntoACellThatIsTakenIsSkipped()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(2);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        b.Remove(part, out _);
        BuildTestKit.Run(b, () => supply.Count(PartKind.Hull) == 2);
        b.Design.Place(PartKind.Thruster, Id, BuildTestKit.Spot(0)); // something else is built there now (not recorded)

        HistoryResult result = b.History.Undo();
        Assert.AreEqual(0, result.Done);
        StringAssert.Contains("Overlaps the thruster", result.Message);
        Assert.AreEqual(2, supply.Count(PartKind.Hull), "nothing was taken");
    }

    [Test]
    public void DamageIsNotRecorded()
    {
        ShipBuilder b = BuildTestKit.Starter(BuildTestKit.Hulls(1));
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        int steps = b.History.UndoCount;
        Assert.IsNotNull(b.Destroy(part));
        Assert.AreEqual(steps, b.History.UndoCount);
    }

    [Test]
    public void AStepForAPartDestroyedSinceIsSkipped()
    {
        ShipBuilder b = BuildTestKit.Starter(BuildTestKit.Hulls(1));
        ShipPart part = BuildTestKit.BuiltHull(b, 0);
        b.Destroy(part);
        HistoryResult result = b.History.Undo();
        Assert.AreEqual(0, result.Done);
        StringAssert.Contains("already gone", result.Message);
    }
}
