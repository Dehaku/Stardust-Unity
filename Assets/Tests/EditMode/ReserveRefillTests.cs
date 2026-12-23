using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Docked ships fill their reserves from each other's surplus (ReserveRefill), and only through links with crossfeed on.</summary>
public class ReserveRefillTests
{
    readonly Dictionary<(int, Matter), float> keep = new Dictionary<(int, Matter), float>();
    float Keep(int ship, Matter m) => keep.TryGetValue((ship, m), out float k) ? k : 0f;

    [SetUp] public void Clear() => keep.Clear();

    static PartState Bay(BayNetwork net, int ship, float capacity, params (Matter m, float amount)[] holds)
    {
        var s = new PartState { Matter = new float[ShipStorage.MatterCount] };
        foreach ((Matter m, float amount) in holds) s.Matter[(int)m] = amount;
        int n = net.Count;
        net.Add(ship, new PartKey(new Int3(n, 0, 0), PartKind.StorageBay), s, capacity, new Vec3(n, 0f, 0f));
        return s;
    }

    float Run(BayNetwork net, int steps = 200, float perStep = 2.5f)
    {
        var refill = new ReserveRefill();
        float t = 0f;
        for (int i = 0; i < steps; i++) t += refill.Step(net, Keep, perStep);
        return t;
    }

    [Test]
    public void AShipFillsItsReserve_FromWhatAnotherHoldsAboveItsOwn()
    {
        var net = new BayNetwork();
        PartState clamp = Bay(net, 1, 1000f, (Matter.Propellant, 20f)), grinder = Bay(net, 2, 1000f, (Matter.Propellant, 500f));
        keep[(1, Matter.Propellant)] = 100f; keep[(2, Matter.Propellant)] = 100f;
        Assert.AreEqual(80f, Run(net), 0.02f);
        Assert.AreEqual(100f, clamp.Amount(Matter.Propellant), 0.02f);
        Assert.AreEqual(420f, grinder.Amount(Matter.Propellant), 0.02f);
    }

    [Test]
    public void NobodyIsTakenBelowTheirReserve_AndNothingGoesBackAndForth()
    {
        var net = new BayNetwork();
        PartState a = Bay(net, 1, 1000f), b = Bay(net, 2, 1000f, (Matter.Propellant, 130f)), c = Bay(net, 3, 1000f, (Matter.Propellant, 40f));
        keep[(1, Matter.Propellant)] = 100f; keep[(2, Matter.Propellant)] = 100f; keep[(3, Matter.Propellant)] = 100f;
        Assert.AreEqual(30f, Run(net), 0.03f, "only the 30 spare");
        Assert.AreEqual(100f, b.Amount(Matter.Propellant), 0.02f);
        Assert.AreEqual(0f, Run(net), 0.03f, "then it rests");
        Assert.AreEqual(170f, a.Amount(Matter.Propellant) + b.Amount(Matter.Propellant) + c.Amount(Matter.Propellant), 0.01f);
    }

    [Test]
    public void ItMovesAtItsRate_AndNothingWithoutAReserve()
    {
        var net = new BayNetwork();
        PartState a = Bay(net, 1, 1000f);
        Bay(net, 2, 1000f, (Matter.Propellant, 500f), (Matter.Iron, 500f));
        Assert.AreEqual(0f, Run(net), "no reserve, no pull");
        keep[(1, Matter.Propellant)] = 100f; keep[(1, Matter.Iron)] = 100f;
        Assert.AreEqual(2.5f, new ReserveRefill().Step(net, Keep, 2.5f), 1e-3f, "in all, not of each matter");
        Run(net);
        Assert.AreEqual(100f, a.Amount(Matter.Propellant), 0.02f);
        Assert.AreEqual(100f, a.Amount(Matter.Iron), 0.02f);
    }

    [Test]
    public void AFullShipSwapsWhatItCanSpare()
    {
        var net = new BayNetwork();
        PartState clamp = Bay(net, 1, 200f, (Matter.Iron, 150f), (Matter.Gold, 50f)), grinder = Bay(net, 2, 500f, (Matter.Propellant, 500f));
        keep[(1, Matter.Propellant)] = 100f; keep[(1, Matter.Gold)] = 50f;
        Assert.AreEqual(100f, Run(net), 0.02f);
        Assert.AreEqual(100f, clamp.Amount(Matter.Propellant), 0.02f);
        Assert.AreEqual(50f, clamp.Amount(Matter.Gold), 1e-3f, "its own reserve stays");
        Assert.AreEqual(100f, grinder.Amount(Matter.Iron), 0.02f);
        Assert.AreEqual(200f, clamp.Used, 0.02f);
        Assert.AreEqual(500f, grinder.Used, 0.02f);
    }

    [Test]
    public void AShipWithNothingToSwapStaysAsItIs()
    {
        var net = new BayNetwork();
        PartState clamp = Bay(net, 1, 100f, (Matter.Iron, 100f));
        Bay(net, 2, 500f, (Matter.Propellant, 300f));
        keep[(1, Matter.Propellant)] = 100f; keep[(1, Matter.Iron)] = 100f;
        Assert.AreEqual(0f, Run(net), 1e-3f);
        Assert.AreEqual(100f, clamp.Amount(Matter.Iron), 1e-3f);
    }

    [Test]
    public void WithCrossfeedOffAtEitherEnd_TheShipsShareNoNetworkToRefillIn()
    {
        var a = new PartStates(); var b = new PartStates();
        var arm = new Int3(0, 0, 0);
        var g = new DockGraph();
        g.Add(1, arm, 2, arm, DockPose.Identity);
        var ids = new List<int>();
        ShipNetworks.NetworkOf(g, 1, id => id == 1 ? a : b, ids);
        Assert.AreEqual(2, ids.Count, "on by default");
        b.Get(new PartKey(arm, PartKind.DockingArm)).Crossfeed = false;
        ShipNetworks.NetworkOf(g, 1, id => id == 1 ? a : b, ids);
        CollectionAssert.AreEqual(new[] { 1 }, ids);
        var net = new BayNetwork();
        PartState alone = Bay(net, 1, 1000f);
        keep[(1, Matter.Propellant)] = 100f;
        Assert.AreEqual(0f, Run(net));
        Assert.AreEqual(0f, alone.Amount(Matter.Propellant));
    }
}
