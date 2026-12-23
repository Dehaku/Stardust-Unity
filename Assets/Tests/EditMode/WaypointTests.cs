using System.Collections.Generic;
using NUnit.Framework;

public class WaypointTests
{
    static WaypointRow Row(WaypointKey key, string name, double distance, bool on = true) => new WaypointRow { Key = key, Name = name, Distance = distance, On = on };

    static List<WaypointRow> Build(WaypointBook book, params WaypointRow[] live)
    {
        var rows = new List<WaypointRow>();
        WaypointList.Build(new List<WaypointRow>(live), book, rows);
        return rows;
    }

    [Test]
    public void KeysOfTheSameThingAreEqual()
    {
        var a = new WaypointKey(WaypointKind.Station, 0, "g" + 12);
        var b = new WaypointKey(WaypointKind.Station, 0, "g12");
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsTrue(a != new WaypointKey(WaypointKind.Derelict, 0, "g12"));
        Assert.IsTrue(new WaypointKey(WaypointKind.Star, 0) != new WaypointKey(WaypointKind.Star, 1));
    }

    [Test]
    public void EveryNearestKeyIsNearestAndRememberedByItsOwnName()
    {
        var names = new HashSet<string>();
        foreach (WaypointKey key in WaypointRules.NearestKeys)
        {
            Assert.IsTrue(key.Nearest);
            Assert.IsTrue(names.Add(key.PrefName), key.PrefName);
            Assert.IsNotEmpty(WaypointRules.TypeName(key));
        }
        Assert.IsFalse(WaypointRules.IsNearest(WaypointKind.Station));
        Assert.IsFalse(WaypointRules.IsNearest(WaypointKind.Ship));
        Assert.AreEqual("Nearest star", WaypointRules.TypeName(new WaypointKey(WaypointKind.Star, 0)));
        Assert.AreEqual("2nd nearest star", WaypointRules.TypeName(new WaypointKey(WaypointKind.Star, 1)));
    }

    [Test]
    public void ASingleThingLeavesTheListWhenOffAndANearestTypeStays()
    {
        var book = new WaypointBook();
        var station = new WaypointKey(WaypointKind.Station, 0, "g1");
        var star = new WaypointKey(WaypointKind.Star, 0);
        Assert.IsTrue(book.Set(station, false));
        Assert.IsTrue(book.Set(star, false));
        Assert.IsFalse(book.Set(star, false), "already off");
        List<WaypointRow> rows = Build(book, Row(station, "Trade", 10, false), Row(star, "Sol", 20, false));
        Assert.AreEqual(1, rows.Count);
        Assert.IsTrue(rows[0].Key == star);
        Assert.AreEqual("Sol", rows[0].Name);
        Assert.IsFalse(rows[0].On);
    }

    [Test]
    public void ANearestTypeThatIsOffIsListedEvenWithNothingNear()
    {
        var book = new WaypointBook();
        var giant = new WaypointKey(WaypointKind.Giant, 1);
        Assert.AreEqual(0, Build(book).Count);
        book.Set(giant, false);
        List<WaypointRow> rows = Build(book);
        Assert.AreEqual(1, rows.Count);
        Assert.IsTrue(rows[0].Key == giant);
        Assert.AreEqual("2nd nearest gas giant", rows[0].Name);
        Assert.Less(rows[0].Distance, 0.0);
    }

    [Test]
    public void MarkersOfOneSwitchAreOneLineTheNearest()
    {
        var job = new WaypointKey(WaypointKind.Job, 4);
        List<WaypointRow> rows = Build(new WaypointBook(), Row(job, "Clear", 300), Row(job, "Clear", 100), Row(job, "Clear", 200));
        Assert.AreEqual(1, rows.Count);
        Assert.AreEqual(100.0, rows[0].Distance);
    }

    [Test]
    public void TheListIsOrderedByKindThenSlotOrName()
    {
        List<WaypointRow> rows = Build(new WaypointBook(),
            Row(new WaypointKey(WaypointKind.Moon), "Moon", 1),
            Row(new WaypointKey(WaypointKind.Star, 1), "A", 2),
            Row(new WaypointKey(WaypointKind.Star, 0), "B", 3),
            Row(new WaypointKey(WaypointKind.Ship, 7), "Tug 2", 4),
            Row(new WaypointKey(WaypointKind.Ship, 9), "Tug 1", 5),
            Row(new WaypointKey(WaypointKind.Station, 0, "g1"), "Trade", 6));
        CollectionAssert.AreEqual(new[] { "Trade", "Tug 1", "Tug 2", "B", "A", "Moon" }, rows.ConvertAll(r => r.Name));
    }

    [Test]
    public void ForgettingTheHiddenThingsKeepsTheNearestSwitches()
    {
        var book = new WaypointBook();
        var station = new WaypointKey(WaypointKind.Station, 0, "h:Home");
        var moon = new WaypointKey(WaypointKind.Moon);
        book.Set(station, false);
        book.Set(moon, false);
        var hidden = new List<WaypointKey>();
        book.Hidden(hidden);
        Assert.AreEqual(1, hidden.Count);
        Assert.IsTrue(hidden[0] == station);
        book.ForgetHidden();
        Assert.IsFalse(book.IsOff(station));
        Assert.IsTrue(book.IsOff(moon));
    }
}
