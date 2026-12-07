using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class CreativeTests
{
    static readonly Rot24 Id = BuildTestKit.Id;

    static ShipBuilder Creative(IPartSupply supply = null) => new ShipBuilder(StarterShip.Create(), supply) { Instant = true };

    [Test]
    public void APlacedPartIsBuiltAtOnceWithNoDrone()
    {
        ShipBuilder b = Creative();
        ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out string why);
        Assert.IsNotNull(part, why);
        Assert.IsTrue(part.Built);
        Assert.AreEqual(0, b.Queue.Jobs.Count, "no drone, no timer");
    }

    [Test]
    public void APastedGroupIsBuiltAtOnce()
    {
        ShipBuilder b = Creative();
        List<ShipPart> placed = b.Paste(BuildTestKit.Line(), BuildTestKit.Spot(0), out string why);
        Assert.IsNotNull(placed, why);
        Assert.AreEqual(3, placed.Count);
        foreach (ShipPart p in placed) Assert.IsTrue(p.Built);
        Assert.AreEqual(0, b.Queue.Jobs.Count);
    }

    [Test]
    public void BuildingNeedsNoBayAndNoPower()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0)); // no Builder bay at all
        var b = new ShipBuilder(d) { Instant = true };
        ShipPart part = b.Place(PartKind.Hull, Id, new Int3(1, 0, 0), out string why);
        Assert.IsNotNull(part, why);
        Assert.IsTrue(part.Built);
    }

    [Test]
    public void ARemovedPartIsGoneAtOnceAndDoesNotGoToTheInventory()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = Creative(supply);
        ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);
        Assert.AreEqual(0, supply.Count(PartKind.Hull));

        Assert.AreEqual(RemoveOutcome.Cancelled, b.Remove(part, out string why), why);
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));
        Assert.AreEqual(0, b.Queue.Jobs.Count);
        Assert.AreEqual(0, supply.Count(PartKind.Hull), "not handed back");
    }

    [Test]
    public void ABatchRemovalIsAtOnce()
    {
        ShipBuilder b = Creative();
        b.Paste(BuildTestKit.Line(), BuildTestKit.Spot(0), out _);
        RemovalPlan plan = b.PlanRemoval(new[] { b.Design.PartAt(new Int3(6, 0, 0)), b.Design.PartAt(new Int3(7, 0, 0)) });
        var gone = new List<ShipPart>();
        Assert.AreEqual(0, b.Remove(plan, gone), "none queued for a drone");
        Assert.AreEqual(2, gone.Count);
        Assert.IsNull(b.Design.PartAt(new Int3(7, 0, 0)));
        Assert.AreEqual(StarterShip.Create().Count + 1, b.Design.Count);
    }

    [Test]
    public void RemovingStillRefusesToSplitTheShip()
    {
        ShipBuilder b = Creative();
        b.Paste(BuildTestKit.Line(), BuildTestKit.Spot(0), out _);
        Assert.AreEqual(RemoveOutcome.Refused, b.Remove(b.Design.PartAt(new Int3(6, 0, 0)), out string why));
        StringAssert.Contains("split", why);
    }

    [Test]
    public void PartsAreFreeWithNoSupply()
    {
        ShipBuilder b = Creative(null);
        Assert.IsTrue(b.CanPlace(PartKind.Hull, Id, BuildTestKit.Spot(0), out string why), why);
        for (int y = 0; y < 5; y++) Assert.IsNotNull(b.Place(PartKind.Hull, Id, BuildTestKit.Spot(y), out why), why);
        Assert.IsNull(b.Supply);
    }

    [Test]
    public void UndoAndRedoAreInstantToo()
    {
        ShipBuilder b = Creative();
        ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);

        HistoryResult undone = b.History.Undo();
        Assert.AreEqual(1, undone.Done);
        CollectionAssert.AreEqual(new[] { part }, undone.Gone, "a built part goes at once, no drone");
        Assert.IsNull(b.Design.PartAt(BuildTestKit.Spot(0)));
        Assert.AreEqual(0, b.Queue.Jobs.Count);

        HistoryResult redone = b.History.Redo();
        Assert.AreEqual(1, redone.Placed.Count);
        Assert.IsTrue(redone.Placed[0].Built, "and it comes back built");
        Assert.AreEqual(0, b.Queue.Jobs.Count);
    }

    [Test]
    public void UndoOfARemovalPutsTheBuiltPartBackWithoutAnInventory()
    {
        ShipBuilder b = Creative();
        ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);
        b.Remove(part, out _);
        HistoryResult result = b.History.Undo();
        Assert.AreEqual(1, result.Done);
        Assert.IsTrue(b.Design.PartAt(BuildTestKit.Spot(0)).Built);
    }

    [Test]
    public void LeavingCreativeKeepsBuiltPartsAndScaffoldsStillNeedDrones()
    {
        BuildersFakeSupply supply = BuildTestKit.Hulls(1);
        ShipBuilder b = BuildTestKit.Starter(supply);
        ShipPart scaffold = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _); // placed in survival

        b.Supply = null; // creative on
        b.Instant = true;
        ShipPart instant = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(1), out string why);
        Assert.IsNotNull(instant, why);
        Assert.IsTrue(instant.Built);
        Assert.IsFalse(scaffold.Built, "the survival scaffold is still waiting for a drone");

        b.Supply = supply; // creative off
        b.Instant = false;
        Assert.AreSame(instant, b.Design.PartAt(BuildTestKit.Spot(1)), "what was built in creative stays");
        Assert.AreEqual(0, supply.Count(PartKind.Hull), "the inventory was not touched");
        BuildTestKit.Run(b, () => scaffold.Built);
        Assert.IsTrue(scaffold.Built, "a drone builds it");
    }

    [Test]
    public void ANewPlacementAfterCreativeNeedsADroneAgain()
    {
        ShipBuilder b = Creative();
        b.Instant = false;
        ShipPart part = b.Place(PartKind.Hull, Id, BuildTestKit.Spot(0), out _);
        Assert.IsFalse(part.Built);
        Assert.IsNotNull(b.Queue.JobFor(part));
    }

    [Test]
    public void TheCreativeFlagRoundTripsThroughTheSave()
    {
        var state = new PlayerState { Creative = true };
        string json = JsonUtility.ToJson(state.ToData());
        Assert.IsTrue(JsonUtility.FromJson<PlayerSaveData>(json).creative);

        var loaded = new PlayerState();
        loaded.Apply(JsonUtility.FromJson<PlayerSaveData>(json));
        Assert.IsTrue(loaded.Creative);

        state.Creative = false;
        loaded.Apply(JsonUtility.FromJson<PlayerSaveData>(JsonUtility.ToJson(state.ToData())));
        Assert.IsFalse(loaded.Creative);
    }

    [Test]
    public void AnOldSaveWithoutTheFlagLoadsAsSurvival()
    {
        const string old = "{\"credits\":420,\"cargo\":[0,0,0],\"parts\":[1,0,0]}";
        var state = new PlayerState { Creative = true };
        state.Apply(JsonUtility.FromJson<PlayerSaveData>(old));
        Assert.IsFalse(state.Creative);
        Assert.AreEqual(420, state.Credits);
    }

    [Test]
    public void ANewGameKeepsTheMode()
    {
        var state = new PlayerState { Creative = true };
        state.NewGame();
        Assert.IsTrue(state.Creative);
    }
}
