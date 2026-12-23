using System.Collections.Generic;
using NUnit.Framework;

public class PlayerWaypointTests
{
    static readonly GalacticPosition Far = new GalacticPosition(new Long3(1L << 40, -7, 3), new Double3(12.5, -999.0, 400.25));

    [Test]
    public void AddingNamesItAndABlankNameTakesTheThings()
    {
        var own = new PlayerWaypoints();
        PlayerWaypoint a = own.Add("  My   <b>rocks</b> ", "Rusty Field", Far, WaypointKind.Field, 2000.0);
        PlayerWaypoint b = own.Add("   ", "Rusty Field", Far, WaypointKind.Field, 2000.0);
        Assert.AreEqual("My brocks/b", a.Name);
        Assert.AreEqual("Rusty Field", b.Name);
        Assert.AreNotEqual(a.Id, b.Id);
        Assert.IsTrue(a.Shown);
        Assert.IsTrue(a.Key == new WaypointKey(WaypointKind.Player, a.Id));
        Assert.IsFalse(a.Key.Nearest);
        Assert.AreEqual(PlayerWaypoints.MaxNameLength, own.Add(new string('x', 90), "", Far, WaypointKind.Star, 0.0).Name.Length);
    }

    [Test]
    public void ThingsThatTravelGetNone()
    {
        var own = new PlayerWaypoints();
        Assert.IsNull(own.Add("a", "a", Far, WaypointKind.Comet, 0.0));
        Assert.IsNull(own.Add("a", "a", Far, WaypointKind.Ship, 0.0));
        Assert.AreEqual(0, own.Count);
    }

    [Test]
    public void ThereIsALimit()
    {
        var own = new PlayerWaypoints();
        for (int i = 0; i < PlayerWaypoints.Max; i++) Assert.IsNotNull(own.Add("w", "w", Far, WaypointKind.Star, 0.0));
        Assert.IsTrue(own.Full);
        Assert.IsNull(own.Add("w", "w", Far, WaypointKind.Star, 0.0));
        own.Remove(own[0].Id);
        Assert.IsNotNull(own.Add("w", "w", Far, WaypointKind.Star, 0.0));
    }

    [Test]
    public void ItIsFoundOnItsOwnThingOnly()
    {
        var own = new PlayerWaypoints();
        PlayerWaypoint w = own.Add("Home", "", Far, WaypointKind.Station, 0.0);
        Assert.AreSame(w, own.On(WaypointKind.Station, Far + new Double3(30, 0, 0)));
        Assert.IsNull(own.On(WaypointKind.Station, Far + new Double3(100, 0, 0)));
        Assert.IsNull(own.On(WaypointKind.Planet, Far), "another sort of thing at the same place");
        own.SetShown(w.Id, false);
        Assert.IsNull(own.On(WaypointKind.Station, Far, true));
        Assert.AreSame(w, own.On(WaypointKind.Station, Far));
    }

    [Test]
    public void ARocksWaypointDoesNotCoverTheRockBesideIt()
    {
        var own = new PlayerWaypoints();
        PlayerWaypoint w = own.Add("Rock", "", Far, WaypointKind.FirstHour, 0.0);
        Assert.AreSame(w, own.On(WaypointKind.Job, Far));
        Assert.IsNull(own.On(WaypointKind.Job, Far + new Double3(20, 0, 0)));
    }

    [Test]
    public void RenamingKeepsTheNameWhenBlankAndCountsAsAChange()
    {
        var own = new PlayerWaypoints();
        PlayerWaypoint w = own.Add("One", "", Far, WaypointKind.Star, 0.0);
        int version = own.Version;
        Assert.IsFalse(own.Rename(w.Id, "  "));
        Assert.IsFalse(own.Rename(99, "Two"));
        Assert.AreEqual(version, own.Version);
        Assert.IsTrue(own.Rename(w.Id, "Two"));
        Assert.AreEqual("Two", w.Name);
        Assert.Greater(own.Version, version);
    }

    [Test]
    public void SavedAndLoadedTheyAreTheSame()
    {
        var own = new PlayerWaypoints();
        own.Add("Gone", "", Far, WaypointKind.Star, 0.0);
        PlayerWaypoint w = own.Add("Iron", "", Far, WaypointKind.Field, 1800.0);
        own.SetShown(w.Id, false);
        own.Remove(1);
        var loaded = new PlayerWaypoints();
        loaded.Apply(own.ToData());
        Assert.AreEqual(1, loaded.Count);
        PlayerWaypoint l = loaded[0];
        Assert.AreEqual(w.Id, l.Id);
        Assert.AreEqual("Iron", l.Name);
        Assert.IsTrue(l.At == Far);
        Assert.AreEqual(WaypointKind.Field, l.Thing);
        Assert.AreEqual(1800.0, l.Radius);
        Assert.AreEqual(w.Colour, l.Colour);
        Assert.IsFalse(l.Shown);
        Assert.Greater(loaded.Add("New", "", Far, WaypointKind.Star, 0.0).Id, w.Id, "an id is never used again");
    }

    [Test]
    public void AnOldSaveHasNoneAndABadEntryIsLeftOut()
    {
        var state = new PlayerState();
        state.Waypoints.Add("One", "", Far, WaypointKind.Star, 0.0);
        PlayerData data = state.ToData();
        data.waypoints = null;
        state.Apply(data);
        Assert.AreEqual(0, state.Waypoints.Count);

        data.waypoints = new PlayerWaypointsData
        {
            list = new[]
            {
                new PlayerWaypointData { id = 3, name = "Good", thing = "Moon" },
                new PlayerWaypointData { id = 3, name = "Same id", thing = "Moon" },
                new PlayerWaypointData { id = 4, name = "Unknown thing", thing = "Teapot" },
                new PlayerWaypointData { id = 5, name = "A number", thing = "77" },
                new PlayerWaypointData { id = 6, name = "Travels", thing = "Comet" },
                null,
            },
        };
        state.Apply(data);
        Assert.AreEqual(1, state.Waypoints.Count);
        Assert.AreEqual("Good", state.Waypoints[0].Name);
        state.NewGame();
        Assert.AreEqual(0, state.Waypoints.Count);
    }

    [Test]
    public void OneThatIsOffStaysInTheList()
    {
        var key = new WaypointKey(WaypointKind.Player, 4);
        var rows = new List<WaypointRow>();
        WaypointList.Build(new List<WaypointRow> { new WaypointRow { Key = key, Name = "Iron", Distance = 10, On = false } }, new WaypointBook(), rows);
        Assert.AreEqual(1, rows.Count);
        Assert.IsFalse(rows[0].On);
        Assert.AreEqual("Your waypoint", WaypointRules.TypeName(key));
    }
}
