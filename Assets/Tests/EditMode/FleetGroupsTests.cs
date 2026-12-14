using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The groups the player makes (FleetGroups) and the Transport tab's launches by hand (one matter, the mix a launch carries).</summary>
public class FleetGroupsTests
{
    [Test] public void ANewGroupGetsTheFirstFreeNameAndItsFirstShipLeads()
    {
        var groups = new FleetGroups();
        FleetGroup a = groups.Create(null, new[] { 4, 7 });
        FleetGroup b = groups.Create();
        Assert.AreEqual("Group 1", a.Name);
        Assert.AreEqual("Group 2", b.Name);
        Assert.AreEqual(4, a.LeadId);
    }

    [Test] public void AShipIsInOneGroupAtMostAndAGroupLeftEmptyGoes()
    {
        var groups = new FleetGroups();
        FleetGroup a = groups.Create("Miners", new[] { 4 });
        FleetGroup b = groups.Create("Haulers", new[] { 7 });
        groups.Add(b, 4);
        Assert.AreSame(b, groups.Of(4));
        Assert.IsNull(groups.Find(a.Id), "Miners lost its only ship");
        CollectionAssert.AreEqual(new[] { 7, 4 }, b.Members);
    }

    [Test] public void MakeLeadMovesAShipFirst()
    {
        var groups = new FleetGroups();
        FleetGroup g = groups.Create("Miners", new[] { 4, 7, 9 });
        groups.MakeLead(g, 9);
        CollectionAssert.AreEqual(new[] { 9, 4, 7 }, g.Members);
    }

    [Test] public void PruneDropsGoneShipsAndEmptyGroups()
    {
        var groups = new FleetGroups();
        groups.Create("A", new[] { 4, 7 });
        groups.Create("B", new[] { 9 });
        int dropped = groups.Prune(id => id != 9 && id != 7);
        Assert.AreEqual(2, dropped);
        Assert.AreEqual(1, groups.All.Count);
        CollectionAssert.AreEqual(new[] { 4 }, groups.All[0].Members);
    }

    [Test] public void GroupsSurviveASaveAndAShipSavedTwiceStaysInTheFirst()
    {
        var groups = new FleetGroups();
        groups.Create("Miners", new[] { 4, 7 });
        List<FleetGroupData> data = groups.ToData();
        data.Add(new FleetGroupData { id = 9, name = "Copy", members = new List<int> { 7, 11 } });
        var loaded = new FleetGroups();
        loaded.Load(data);
        Assert.AreEqual(2, loaded.All.Count);
        CollectionAssert.AreEqual(new[] { 4, 7 }, loaded.All[0].Members);
        CollectionAssert.AreEqual(new[] { 11 }, loaded.All[1].Members);
        Assert.AreEqual("Group 1", loaded.Create().Name, "a new group after a load gets the first free name");
        Assert.Greater(loaded.Create().Id, 9, "new ids come after the saved ones");
    }

    [Test] public void GroupsRideInTheShipsSave()
    {
        var roster = new FleetRoster();
        VesselRecord me = roster.EnsurePiloted(StarterFleet.TestVessel(), GalacticPosition.Zero, Quat4.Identity);
        VesselRecord tug = roster.Add("Tug", StarterFleet.TestVessel(), GalacticPosition.Zero, Quat4.Identity);
        roster.Groups.Create("Pair", new[] { me.Id, tug.Id });
        FleetRoster back = ShipsSave.FromData(ShipsSave.ToData(roster), out string note);
        Assert.IsNull(note);
        Assert.AreEqual(1, back.Groups.All.Count);
        CollectionAssert.AreEqual(new[] { me.Id, tug.Id }, back.Groups.All[0].Members);
    }

    [Test] public void ALaunchOfOneMatterTakesOnlyThatMatter()
    {
        var hold = new ShipStorage();
        hold.Deposit(Matter.Iron, 60f);
        hold.Deposit(Matter.Nickel, 40f);
        var drone = new TransportDrone();
        Assert.AreEqual(40f, drone.LoadOne(hold, Matter.Nickel, 100f), 1e-4f);
        Assert.AreEqual(60f, hold.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(0f, hold.Amount(Matter.Nickel), 1e-4f);
        Assert.AreEqual(40f, drone.Mass, 1e-4f);
    }

    [Test] public void TheMixIsWhatALoadWouldTake()
    {
        var hold = new ShipStorage();
        hold.Deposit(Matter.Iron, 60f);
        hold.Deposit(Matter.Nickel, 40f);
        float[] mix = TransportDrone.Mix(hold, 50f);
        Assert.AreEqual(30f, mix[(int)Matter.Iron], 1e-4f);
        Assert.AreEqual(20f, mix[(int)Matter.Nickel], 1e-4f);
        float[] only = TransportDrone.Mix(hold, 50f, (int)Matter.Iron);
        Assert.AreEqual(50f, only[(int)Matter.Iron], 1e-4f);
        Assert.AreEqual(0f, only[(int)Matter.Nickel], 1e-4f);
        Assert.AreEqual(100f, hold.Used, 1e-4f, "a mix takes nothing");
    }
}
