using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Ships docked together craft as one (CraftingPlan), and finished parts moved from one bay to another (Transfer.OfParts).</summary>
public class CraftingPlanTests
{
    static readonly PartType HullT1 = new PartType(PartKind.Hull, 1);

    /// <summary>One ship with machines, on a cargo it may share.</summary>
    sealed class TestShip
    {
        public readonly CraftingBay Bay = new CraftingBay();
        public readonly CraftingSettings Settings = new CraftingSettings();
        public readonly CraftingMember Member;

        public TestShip(int id, BayNetwork cargo, params PartKind[] kinds)
        {
            var design = new ShipDesign();
            int x = 0;
            foreach (PartKind kind in kinds)
            {
                Assert.IsNotNull(design.Place(kind, Rot24.Identity, new Int3(x, 0, 0)), kind.ToString());
                x += PartDef.Of(kind).Size.X;
            }
            Bay.Sync(design.Parts);
            Member = new CraftingMember(id, Settings, Bay, cargo, null, null);
        }
    }

    static BayNetwork Cargo(float capacity = 100000f)
    {
        var net = new BayNetwork();
        net.Add(new BayRef(1, new PartKey(new Int3(0, 9, 0), PartKind.StorageBay), new PartState(), capacity, Vec3.Zero));
        return net;
    }

    static CraftingPlan Dock(params TestShip[] ships)
    {
        var members = new List<CraftingMember>();
        foreach (TestShip s in ships) members.Add(s.Member);
        return new CraftingPlan(members);
    }

    static void HullMatter(BayNetwork cargo, int parts)
    {
        foreach (RecipePart p in PartRecipes.For(PartKind.Hull)) cargo.Deposit(p.Matter, HullT1.Mass * p.Share * parts, Vec3.Zero);
    }

    static void Run(CraftingPlan plan, int steps) { for (int i = 0; i < steps; i++) plan.Step(1f); }

    // ------------------------------------------------------------------ orders

    [Test]
    public void AShipWithNoFactoryOrdersFromTheOneDockedToIt()
    {
        BayNetwork cargo = Cargo();
        HullMatter(cargo, 3);
        var tug = new TestShip(1, cargo);
        var grinder = new TestShip(2, cargo, PartKind.Factory);
        CraftingPlan plan = Dock(tug, grinder);
        plan.SetOn(Matter.Propellant, false);

        Assert.IsNotNull(plan.AddOrder(HullT1, 2));
        Assert.AreEqual(0, tug.Settings.Orders.Count);
        Assert.AreEqual(1, grinder.Settings.Orders.Count, "kept by the ship that makes it, so it carries on when the Tug leaves");

        Run(plan, 5000);
        Assert.AreEqual(2, cargo.PartCount(HullT1), "the order, once");
        Assert.AreEqual(0, plan.Orders.Count);
    }

    [Test]
    public void AnOrderTheOtherShipAlreadyHadIsWorkedOnWhileDocked()
    {
        BayNetwork cargo = Cargo();
        HullMatter(cargo, 3);
        var clamp = new TestShip(1, cargo);
        clamp.Settings.AddOrder(HullT1, 1);
        var grinder = new TestShip(2, cargo, PartKind.Factory);
        Run(Dock(clamp, grinder), 5000);
        Assert.AreEqual(1, cargo.PartCount(HullT1));
        Assert.AreEqual(0, clamp.Settings.Orders.Count);
    }

    [Test]
    public void TwoShipsFactoriesDoNotBothMakeTheLastPart()
    {
        BayNetwork cargo = Cargo();
        HullMatter(cargo, 5);
        var a = new TestShip(1, cargo, PartKind.Factory);
        var b = new TestShip(2, cargo, PartKind.Factory);
        CraftingPlan plan = Dock(a, b);
        plan.AddOrder(HullT1, 1);
        plan.Step(0.01f);
        int working = 0;
        foreach (TestShip s in new[] { a, b }) foreach (CraftingMachine m in s.Bay.Machines) if (m.HasPartJob) working++;
        Assert.AreEqual(1, working);
        Run(plan, 5000);
        Assert.AreEqual(1, cargo.PartCount(HullT1));
    }

    [Test]
    public void AMaterialForOneShipsOrderIsMadeOnAnother()
    {
        // Steel for a Hull: the Factory is on one ship, the machine that makes its material on the other.
        Recipe steel = Recipes.For(Matter.Steel);
        BayNetwork cargo = Cargo();
        foreach (RecipePart p in steel.Parts) cargo.Deposit(p.Matter, 100f * p.Share, Vec3.Zero);
        PartKind maker = PartKind.Fabricator;
        foreach (PartKind k in new[] { PartKind.Fabricator, PartKind.Assembler }) if (Recipes.TryMachine(k, out CraftMachine kind) && kind == steel.Machine) maker = k;
        var a = new TestShip(1, cargo);
        var b = new TestShip(2, cargo, maker);
        CraftingPlan plan = Dock(a, b);
        plan.SetOn(Matter.Propellant, false);
        plan.AddOrder(Matter.Steel, 30f);
        Run(plan, 500);
        Assert.AreEqual(30f, cargo.Amount(Matter.Steel), 0.05f);
        Assert.AreEqual(0, plan.Orders.Count);
    }

    [Test]
    public void AnOrderMovesPastAnotherShipsOrderAndIsNeverLost()
    {
        BayNetwork cargo = Cargo();
        var a = new TestShip(1, cargo, PartKind.Factory);
        var b = new TestShip(2, cargo);
        CraftOrder first = a.Settings.AddOrder(HullT1, 1), second = a.Settings.AddOrder(HullT1, 2), third = b.Settings.AddOrder(HullT1, 3);
        CraftingPlan plan = Dock(a, b);
        CollectionAssert.AreEqual(new[] { first, second, third }, plan.Orders);
        plan.MoveOrder(third, -2);
        CollectionAssert.AreEqual(new[] { third, first, second }, plan.Orders);
        plan.MoveOrder(third, 1);
        CollectionAssert.AreEqual(new[] { first, third, second }, plan.Orders);
        plan.MoveOrder(first, 5);
        CollectionAssert.AreEqual(new[] { third, second, first }, plan.Orders);
        plan.CancelOrder(second);
        CollectionAssert.AreEqual(new[] { third, first }, plan.Orders);

        b.Settings.AddOrder(HullT1, 4);
        IReadOnlyList<CraftOrder> before = plan.Orders;
        plan.MoveOrder(third, 1);
        plan.MoveOrder(third, 1);
        Assert.AreEqual(3, plan.Orders.Count);
        Assert.AreSame(third, plan.Orders[2]);
        Assert.AreEqual(3, before.Count, "a list being gone through is not changed under it");
    }

    // ------------------------------------------------------------------ stock rules

    [Test]
    public void DockingAShipDoesNotTurnOnARuleThePlayerTurnedOff()
    {
        BayNetwork cargo = Cargo();
        foreach (RecipePart p in Recipes.For(Matter.Propellant).Parts) cargo.Deposit(p.Matter, 500f, Vec3.Zero);
        var grinder = new TestShip(2, cargo, PartKind.Fabricator, PartKind.Assembler);
        grinder.Settings.SetOn(Matter.Propellant, false);
        var tug = new TestShip(1, cargo); // its Propellant rule is on, as every new ship's is
        CraftingPlan plan = Dock(tug, grinder);
        Assert.IsFalse(plan.IsOn(Matter.Propellant));
        Run(plan, 50);
        Assert.AreEqual(0f, cargo.Amount(Matter.Propellant));

        plan.SetOn(Matter.Propellant, true);
        Assert.IsTrue(grinder.Settings.IsOn(Matter.Propellant));
        plan.SetMax(Matter.Propellant, 80f);
        plan.SetMin(Matter.Propellant, 40f);
        Assert.AreEqual(80f, grinder.Settings.Max(Matter.Propellant));
        Assert.AreEqual(200f, tug.Settings.Max(Matter.Propellant), "the Tug's own rule is left alone");
        Run(plan, 500);
        Assert.AreEqual(80f, cargo.Amount(Matter.Propellant), 0.05f);
    }

    [Test]
    public void TwoShipsPartRulesShareTheStock()
    {
        BayNetwork cargo = Cargo();
        HullMatter(cargo, 20);
        var a = new TestShip(1, cargo, PartKind.Factory);
        var b = new TestShip(2, cargo, PartKind.Factory);
        foreach (TestShip s in new[] { a, b }) { s.Settings.SetOn(HullT1, true); s.Settings.SetMax(HullT1, s == a ? 2 : 4); }
        CraftingPlan plan = Dock(a, b);
        int rules = 0;
        foreach (PartType p in plan.PartRuleParts) { Assert.AreEqual(HullT1, p); rules++; }
        Assert.AreEqual(1, rules, "listed once");
        Run(plan, 8000);
        Assert.AreEqual(4, cargo.PartCount(HullT1), "the higher max, not both added up");
        plan.SetOn(HullT1, false);
        Assert.IsFalse(a.Settings.IsOn(HullT1) || b.Settings.IsOn(HullT1));
    }

    [Test]
    public void ARefineryFollowsItsOwnShipsSwitch()
    {
        BayNetwork cargo = Cargo();
        Recipe breaks = Recipes.ForMachine(CraftMachine.Refinery)[0];
        cargo.Deposit(breaks.Subject, 1000f, Vec3.Zero);
        var a = new TestShip(1, cargo, PartKind.Refinery);
        var b = new TestShip(2, cargo, PartKind.Refinery);
        a.Settings.SetMachineOn(CraftMachine.Refinery, true);
        Run(Dock(a, b), 3);
        Assert.AreEqual(MachineStatus.Working, a.Bay.Machines[0].Status);
        Assert.AreEqual(MachineStatus.Idle, b.Bay.Machines[0].Status);
    }

    [Test]
    public void AMachineBuiltLaterIsUsedAtOnce()
    {
        BayNetwork cargo = Cargo();
        var a = new TestShip(1, cargo);
        var b = new TestShip(2, cargo);
        CraftingPlan plan = Dock(a, b);
        var design = new ShipDesign();
        design.Place(PartKind.Factory, Rot24.Identity, new Int3(0, 0, 0));
        b.Bay.Sync(design.Parts);
        plan.AddOrder(HullT1, 1);
        Assert.AreEqual(1, b.Settings.Orders.Count);
        Assert.AreEqual(2, plan.Members[0].ShipId);
    }

    // ------------------------------------------------------------------ moving finished parts

    static void Finish(Transfer t) { for (int i = 0; i < 100000 && !t.Done; i++) t.Step(0.1f); }

    [Test]
    public void PartsMoveWholeAndNoFasterThanMatter()
    {
        PartState from = new PartState(), to = new PartState();
        from.AddParts(HullT1, 3);
        from.SetAmount(Matter.Iron, 5f);
        Transfer t = Transfer.OfParts(from, to, 100000f, HullT1);
        float seconds = HullT1.Mass / Transfer.MatterRate;
        t.Step(seconds * 0.5f);
        Assert.AreEqual(0, t.PartsMoved);
        Assert.IsFalse(t.Done, "still working the first one through");
        t.Step(seconds * 0.51f);
        Assert.AreEqual(1, t.PartsMoved);
        Finish(t);
        Assert.AreEqual(3, t.PartsMoved);
        Assert.AreEqual(3, to.Stock[HullT1.Slot]);
        Assert.AreEqual(0, from.Stock[HullT1.Slot]);
        Assert.AreEqual(5f, from.Amount(Matter.Iron), "the matter stays");
    }

    [Test]
    public void PartsStopWhenThereIsNoRoomForAnother()
    {
        PartState from = new PartState(), to = new PartState();
        from.AddParts(HullT1, 3);
        Transfer t = Transfer.OfParts(from, to, HullT1.Mass * 1.5f, null);
        Finish(t);
        Assert.IsTrue(t.Done);
        Assert.AreEqual(1, to.Stock[HullT1.Slot]);
        Assert.AreEqual(2, from.Stock[HullT1.Slot]);
    }

    [Test]
    public void AllMatterLeavesThePartsAndEnds()
    {
        PartState from = new PartState(), to = new PartState();
        from.AddParts(HullT1, 1);
        from.SetAmount(Matter.Iron, 40f);
        Transfer t = Transfer.OfAllMatter(from, to, 100000f);
        Finish(t);
        Assert.IsTrue(t.Done);
        Assert.AreEqual(40f, to.Amount(Matter.Iron), 0.01f);
        Assert.AreEqual(1, from.Stock[HullT1.Slot]);
    }

    [Test]
    public void ATransferOfPartsRunsInTheBook()
    {
        PartState from = new PartState(), to = new PartState();
        from.AddParts(HullT1, 2);
        var book = new TransferBook();
        book.Start(new TransferEntry
        {
            FromShip = 1, ToShip = 2, FromKey = new PartKey(new Int3(0, 0, 0), PartKind.StorageBay), ToKey = new PartKey(new Int3(5, 0, 0), PartKind.StorageBay),
            FromState = from, ToState = to, Transfer = Transfer.OfParts(from, to, 100000f, null), What = "all parts",
        });
        for (int i = 0; i < 100000 && book.Count > 0; i++) book.Step(0.02f, e => true);
        Assert.AreEqual(0, book.Count);
        Assert.AreEqual(2, to.Stock[HullT1.Slot]);
    }
}
