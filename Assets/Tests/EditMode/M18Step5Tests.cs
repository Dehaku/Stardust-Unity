using NUnit.Framework;

/// <summary>Milestone 18 step 5: the engine-free rules of part switches, the transfer book and the saved door and dampener flags.</summary>
public class M18Step5Tests
{
    static TransferEntry Entry(int fromShip, int fromX, int toShip, int toX, PartState f, PartState t, Transfer tr) => new TransferEntry
    {
        FromShip = fromShip, ToShip = toShip,
        FromKey = new PartKey(new Int3(fromX, 0, 0), PartKind.StorageBay), ToKey = new PartKey(new Int3(toX, 0, 0), PartKind.StorageBay),
        FromState = f, ToState = t, Transfer = tr, What = "all matter",
    };

    static PartState Holding(float iron) { var s = new PartState(); s.SetAmount(Matter.Iron, iron); return s; }

    // ------------------------------------------------------------------ switches

    [Test]
    public void TheSwitchableKindsAreTheOnesTheBriefNames()
    {
        Assert.IsTrue(PartSwitches.IsSwitchable(PartKind.Grinder));
        Assert.IsTrue(PartSwitches.IsSwitchable(PartKind.Radiator));
        Assert.IsTrue(PartSwitches.IsSwitchable(PartKind.Battery));
        Assert.IsTrue(PartSwitches.IsSwitchable(PartKind.BuilderBay));
        Assert.IsFalse(PartSwitches.IsSwitchable(PartKind.MooringClamp));
        Assert.IsFalse(PartSwitches.IsSwitchable(PartKind.StorageBay));
    }

    [Test]
    public void TheRadiatorKeyFlipsTheMajority()
    {
        Assert.IsFalse(PartSwitches.NextForAll(3, 4), "mostly on: all off");
        Assert.IsTrue(PartSwitches.NextForAll(1, 4), "mostly off: all on");
        Assert.IsTrue(PartSwitches.NextForAll(2, 4), "a tie goes on");
        Assert.IsTrue(PartSwitches.NextForAll(0, 0), "no parts says on");
    }

    // ------------------------------------------------------------------ saved flags

    [Test]
    public void DoorAndDampenerFlagsSurviveASave()
    {
        var states = new PartStates();
        var key = new PartKey(new Int3(1, 2, 3), PartKind.CargoBay);
        PartState s = states.Get(key);
        s.DoorOpen = true; s.DampenerOn = false; s.On = false;
        var loaded = new PartStates();
        loaded.FromData(states.ToData());
        PartState l = loaded.Get(key);
        Assert.IsTrue(l.DoorOpen);
        Assert.IsFalse(l.DampenerOn);
        Assert.IsFalse(l.On);
    }

    [Test]
    public void ADoorSnapsFullyOpenAndClosed()
    {
        var d = new CargoDoor();
        d.Snap(true);
        Assert.IsTrue(d.WantsOpen); Assert.IsTrue(d.IsOpen);
        d.Snap(false);
        Assert.IsFalse(d.WantsOpen); Assert.IsTrue(d.IsClosed);
    }

    // ------------------------------------------------------------------ the transfer book

    [Test]
    public void ANewTransferBetweenTheSamePairReplacesTheOldEitherWayRound()
    {
        var book = new TransferBook();
        PartState a = Holding(100f), b = Holding(0f);
        TransferEntry first = book.Start(Entry(1, 0, 1, 5, a, b, Transfer.OfAllMatter(a, b, 500f)));
        TransferEntry second = book.Start(Entry(1, 5, 1, 0, b, a, Transfer.OfAllMatter(b, a, 500f)));
        Assert.AreEqual(1, book.Count);
        Assert.AreEqual(TransferEnd.Stopped, first.Ended);
        Assert.AreEqual(TransferEnd.None, second.Ended);
    }

    [Test]
    public void ATransferMovesAtTheMatterRateAndEndsWhenTheSourceIsEmpty()
    {
        var book = new TransferBook();
        PartState a = Holding(50f), b = Holding(0f);
        TransferEntry e = book.Start(Entry(1, 0, 1, 5, a, b, Transfer.OfAllMatter(a, b, 500f)));
        book.Step(1f, null);
        Assert.AreEqual(Transfer.MatterRate, b.Amount(Matter.Iron), 1e-3f);
        book.Step(1f, null);
        Assert.AreEqual(50f, b.Amount(Matter.Iron), 1e-3f);
        book.Step(1f, null);
        Assert.AreEqual(0, book.Count);
        Assert.AreEqual(TransferEnd.Done, e.Ended);
    }

    [Test]
    public void AnInvalidTransferEndsBrokenAndMovesNothingMore()
    {
        var book = new TransferBook();
        PartState a = Holding(100f), b = Holding(0f);
        TransferEntry e = book.Start(Entry(1, 0, 2, 5, a, b, Transfer.OfAllMatter(a, b, 500f)));
        book.Step(1f, x => true);
        float moved = b.Amount(Matter.Iron);
        book.Step(1f, x => false);
        Assert.AreEqual(TransferEnd.Broken, e.Ended);
        Assert.AreEqual(moved, b.Amount(Matter.Iron), 1e-4f);
        Assert.AreEqual(0, book.Count);
    }

    [Test]
    public void StopEndsOnlyThatTransferAndStopAllOfEndsEveryoneTouchingAPart()
    {
        var book = new TransferBook();
        PartState a = Holding(100f), b = Holding(0f), c = Holding(0f);
        book.Start(Entry(1, 0, 1, 5, a, b, Transfer.OfAllMatter(a, b, 500f)));
        book.Start(Entry(1, 0, 1, 9, a, c, Transfer.OfAllMatter(a, c, 500f)));
        Assert.IsTrue(book.Stop(1, new PartKey(new Int3(0, 0, 0), PartKind.StorageBay), 1, new PartKey(new Int3(5, 0, 0), PartKind.StorageBay)));
        Assert.AreEqual(1, book.Count);
        Assert.AreEqual(1, book.StopAllOf(1, new PartKey(new Int3(9, 0, 0), PartKind.StorageBay)));
        Assert.AreEqual(0, book.Count);
        Assert.IsFalse(book.Stop(1, new PartKey(new Int3(0, 0, 0), PartKind.StorageBay), 1, new PartKey(new Int3(5, 0, 0), PartKind.StorageBay)));
    }

    [Test]
    public void ABatteryTransferMovesChargeAtTheChargeRate()
    {
        var book = new TransferBook();
        var a = new PartState { ChargeKJ = 1000f };
        var b = new PartState { ChargeKJ = 0f };
        var e = new TransferEntry { FromShip = 1, ToShip = 1, FromKey = new PartKey(new Int3(0, 0, 0), PartKind.Battery), ToKey = new PartKey(new Int3(3, 0, 0), PartKind.Battery), FromState = a, ToState = b, Transfer = Transfer.OfCharge(a, 1000f, b, 1000f) };
        book.Start(e);
        book.Step(1f, null);
        Assert.AreEqual(Transfer.ChargeRate, b.ChargeKJ, 1e-2f);
        Assert.AreEqual(1000f - Transfer.ChargeRate, a.ChargeKJ, 1e-2f);
    }
}
