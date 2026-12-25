using System.Collections.Generic;
using NUnit.Framework;

public class TransportSourceTests
{
    static BayShip Ship(int id, int bays, float load = 100f, float cooldown = 0f) => new BayShip { ShipId = id, Bays = bays, Load = load, Cooldown = cooldown };
    static int Picked(int flown, params BayShip[] ships)
    {
        int i = TransportSource.Pick(new List<BayShip>(ships), flown);
        return i < 0 ? -1 : ships[i].ShipId;
    }

    [Test] public void ALoneShipUsesItsOwnBays()
    {
        Assert.AreEqual(1, Picked(1, Ship(1, 1)));
        Assert.AreEqual(1, Picked(1, Ship(1, 1, 100f, 3f)), "cooling: still its own");
        Assert.AreEqual(-1, Picked(1, Ship(1, 0, 0f)));
        Assert.AreEqual(-1, Picked(1));
    }

    [Test] public void AShipWithNoBayUsesADockedShips() => Assert.AreEqual(1, Picked(2, Ship(1, 1), Ship(2, 0, 0f), Ship(3, 0, 0f)));

    [Test] public void TheFlownShipsBaysGoFirstWhileReady()
    {
        Assert.AreEqual(2, Picked(2, Ship(1, 1, 2835f), Ship(2, 1)));
        Assert.AreEqual(1, Picked(2, Ship(1, 1), Ship(2, 1, 100f, 4f)), "its own cool down: the other's");
    }

    [Test] public void OthersGoByLoadThenIdAndCoolingOnesByTheSoonest()
    {
        Assert.AreEqual(3, Picked(9, Ship(1, 1), Ship(3, 2, 200f)));
        Assert.AreEqual(1, Picked(9, Ship(3, 1), Ship(1, 1)));
        Assert.AreEqual(3, Picked(1, Ship(1, 1, 100f, 4f), Ship(3, 1, 100f, 2f)));
    }

    [Test] public void EveryReasonNamesWhatToDo()
    {
        StringAssert.Contains("Add a Transport bay", TransportSource.WhyNone(NoBayReason.Alone, null, "U"));
        StringAssert.StartsWith("Grinder 1 has a Transport bay. Dock", TransportSource.WhyNone(NoBayReason.Elsewhere, "Grinder 1", "U"));
        StringAssert.Contains("docked", TransportSource.WhyNone(NoBayReason.Docked, null, "U"));
        StringAssert.StartsWith("The Transport bay", TransportSource.WhyNone(NoBayReason.BeingBuilt, null, "U"));
        StringAssert.StartsWith("Grinder 1's Transport bay", TransportSource.WhyNone(NoBayReason.BeingBuilt, "Grinder 1", "U"));
        string off = TransportSource.WhyNone(NoBayReason.NotShared, "Grinder 1", "F9");
        StringAssert.Contains("Sharing", off);
        StringAssert.Contains("(F9)", off);
    }

    [Test] public void NoBatteryIsSaidAsThatNotAsTooFar()
    {
        StringAssert.Contains("No working battery", TransportPlanner.Manual(true, true, 100f, 50f, 100.0, 0f, 0f, 0f).Why);
        StringAssert.StartsWith("Too far", TransportPlanner.Manual(true, true, 100f, 100f, 3000.0, 1000f, 1000f, 0f).Why);
    }
}
