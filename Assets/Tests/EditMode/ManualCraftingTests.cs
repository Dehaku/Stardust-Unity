using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Manual and Auto crafting machines (MachineSetup), orders and what they need of their ingredients, and saving both.</summary>
public class ManualCraftingTests
{
    static readonly Rot24 Id = Rot24.Identity;

    sealed class Rig
    {
        public readonly ShipDesign Design = new ShipDesign();
        public readonly CraftingBay Bay = new CraftingBay();
        public readonly Dictionary<ShipPart, MachineSetup> Setups = new Dictionary<ShipPart, MachineSetup>();
        public readonly CraftingSettings Settings = new CraftingSettings();
        public readonly List<ShipPart> Parts = new List<ShipPart>();
        public ShipStorage Cargo = new ShipStorage(5000f);

        public Rig(params PartKind[] kinds)
        {
            int x = 0;
            foreach (PartKind kind in kinds)
            {
                ShipPart p = Design.Place(kind, Id, new Int3(x, 0, 0));
                Assert.IsNotNull(p, kind.ToString());
                Parts.Add(p);
                x += PartDef.Of(kind).Size.X;
            }
            Bay.Sync(Design.Parts);
            Bay.SetupOf = p => Setups.TryGetValue(p, out MachineSetup s) ? s : null;
            Settings.SetOn(Matter.Propellant, false); // no stock rules unless a test sets one
        }

        public MachineSetup Manual(int index, Matter recipe, float min = 10f, float max = 100f)
        {
            var s = new MachineSetup { Manual = true, Recipe = (int)recipe };
            s.SetMax(max);
            s.SetMin(min);
            Setups[Parts[index]] = s;
            return s;
        }

        public void Run(int steps) { for (int i = 0; i < steps; i++) Bay.Step(1f, Settings, Cargo, null, null); }

        public CraftingMachine Machine(int index)
        {
            foreach (CraftingMachine m in Bay.Machines) if (m.Part == Parts[index]) return m;
            return null;
        }
    }

    [Test]
    public void ManualMachine_KeepsItsOwnRecipeUpToItsMax_IgnoringTheShipRules()
    {
        var rig = new Rig(PartKind.Fabricator);
        rig.Settings.SetOn(Matter.Propellant, true); // an Auto rule the Manual machine must not follow
        rig.Cargo.Add(Matter.Iron, 100f); rig.Cargo.Add(Matter.Carbon, 10f);
        rig.Cargo.Add(Matter.Hydrogen, 50f); rig.Cargo.Add(Matter.Oxygen, 50f);
        rig.Manual(0, Matter.Steel, 5f, 12f);

        rig.Run(30);

        Assert.AreEqual(12f, rig.Cargo.Amount(Matter.Steel), 0.01f, "made Steel up to its own max");
        Assert.AreEqual(0f, rig.Cargo.Amount(Matter.Propellant), 1e-4f, "the ship's Propellant rule is for Auto machines");
        Assert.IsTrue(rig.Machine(0).Manual);
        Assert.AreEqual(MachineStatus.Idle, rig.Machine(0).Status, "at its max it waits");
    }

    [Test]
    public void ManualMachine_StartsOnlyWhenTheStockFallsToItsMin()
    {
        var rig = new Rig(PartKind.Fabricator);
        rig.Cargo.Add(Matter.Copper, 100f);
        rig.Cargo.Add(Matter.CopperWire, 15f);
        MachineSetup setup = rig.Manual(0, Matter.CopperWire, 10f, 20f);

        rig.Run(3);
        Assert.AreEqual(15f, rig.Cargo.Amount(Matter.CopperWire), 1e-4f, "between min and max, not started: it waits");

        rig.Cargo.Take(Matter.CopperWire, 6f, default);
        rig.Run(1);
        Assert.IsTrue(setup.Making, "at or below the min it starts");
        rig.Run(20);
        Assert.AreEqual(20f, rig.Cargo.Amount(Matter.CopperWire), 0.01f, "and runs up to the max");
        Assert.IsFalse(setup.Making);
    }

    [Test]
    public void ManualMachine_WithNoRecipe_SaysSo()
    {
        var rig = new Rig(PartKind.Fabricator);
        rig.Setups[rig.Parts[0]] = new MachineSetup { Manual = true };
        rig.Run(1);
        Assert.AreEqual(MachineStatus.NoRecipe, rig.Machine(0).Status);
    }

    [Test]
    public void ManualRefinery_BreaksDownOnlyItsMatter_EvenWithTheShipsRefinerySwitchOff()
    {
        var rig = new Rig(PartKind.Refinery);
        Assert.IsFalse(rig.Settings.MachineOn(CraftMachine.Refinery));
        rig.Cargo.Add(Matter.Basalt, 3f); rig.Cargo.Add(Matter.Regolith, 3f);
        rig.Manual(0, Matter.Basalt);

        rig.Run(10);

        Assert.AreEqual(0f, rig.Cargo.Amount(Matter.Basalt), 1e-4f);
        Assert.AreEqual(3f, rig.Cargo.Amount(Matter.Regolith), 1e-4f, "Regolith is not its recipe");
        Assert.AreEqual(MachineStatus.NoInputs, rig.Machine(0).Status, "nothing left of its matter");
    }

    [Test]
    public void AutoMachine_MakesAnOrder_ThenTheOrderIsGone()
    {
        var rig = new Rig(PartKind.Fabricator);
        rig.Cargo.Add(Matter.Copper, 100f);
        CraftOrder order = rig.Settings.AddOrder(Matter.CopperWire, 7f);
        Assert.IsNotNull(order);

        rig.Run(3);
        Assert.AreEqual(0, rig.Machine(0).ForOrder, "working for the first order");
        Assert.AreEqual(3f, order.Done, 0.01f);
        rig.Run(10);

        Assert.AreEqual(7f, rig.Cargo.Amount(Matter.CopperWire), 0.01f, "made just what was ordered");
        Assert.AreEqual(0, rig.Settings.Orders.Count);
    }

    [Test]
    public void Order_MakesWhatItsIngredientsLack_OnTheAutoMachines()
    {
        // Actuator = Copper wire + Steel. Neither is in the cargo: the Fabricator makes them, the Assembler makes the Actuators.
        var rig = new Rig(PartKind.Fabricator, PartKind.Assembler);
        rig.Cargo.Add(Matter.Copper, 100f); rig.Cargo.Add(Matter.Iron, 100f); rig.Cargo.Add(Matter.Carbon, 10f);
        rig.Settings.AddOrder(Matter.Actuator, 6f);

        rig.Run(60);

        Assert.AreEqual(6f, rig.Cargo.Amount(Matter.Actuator), 0.02f);
        Assert.AreEqual(0, rig.Settings.Orders.Count);
        Assert.Less(rig.Cargo.Amount(Matter.Steel) + rig.Cargo.Amount(Matter.CopperWire), 0.5f, "no more of the ingredients than the order needed");
    }

    [Test]
    public void Orders_TheFirstIsWorkedFirst_AndManualMachinesStayOnTheirOwnJob()
    {
        var rig = new Rig(PartKind.Fabricator, PartKind.Fabricator);
        rig.Cargo.Add(Matter.Copper, 100f); rig.Cargo.Add(Matter.Carbon, 100f);
        rig.Cargo.Add(Matter.Hydrogen, 100f); rig.Cargo.Add(Matter.Oxygen, 100f);
        rig.Manual(1, Matter.Propellant, 10f, 30f);
        CraftOrder graphite = rig.Settings.AddOrder(Matter.Graphite, 4f);
        CraftOrder wire = rig.Settings.AddOrder(Matter.CopperWire, 4f);

        rig.Run(4);

        Assert.AreEqual(4f, graphite.Done, 0.01f, "the first order first");
        Assert.AreEqual(0f, wire.Done, 0.01f);
        Assert.AreEqual(4f, rig.Cargo.Amount(Matter.Propellant), 0.01f, "the Manual machine made its Propellant all along");

        rig.Settings.MoveOrder(wire, -1);
        Assert.AreSame(wire, rig.Settings.Orders[0]);
    }

    [Test]
    public void AddOrder_RefusesWhatNoMachineMakes_AndNothing()
    {
        var settings = new CraftingSettings();
        Assert.IsNull(settings.AddOrder(Matter.Iron, 10f), "an element isn't made");
        Assert.IsNull(settings.AddOrder(Matter.Steel, 0f));
        for (int i = 0; i < CraftingSettings.MaxOrders; i++) Assert.IsNotNull(settings.AddOrder(Matter.Steel, 1f));
        Assert.IsNull(settings.AddOrder(Matter.Steel, 1f), "full");
    }

    [Test]
    public void OrdersAndMachineSetups_SurviveSaveAndLoad()
    {
        var settings = new CraftingSettings();
        CraftOrder o = settings.AddOrder(Matter.Glass, 20f);
        settings.Credit(Matter.Glass, 5f);
        var loaded = new CraftingSettings();
        loaded.Apply(UnityEngine.JsonUtility.FromJson<CraftingSaveData>(UnityEngine.JsonUtility.ToJson(settings.ToData())));
        Assert.AreEqual(1, loaded.Orders.Count);
        Assert.AreEqual(Matter.Glass, loaded.Orders[0].Subject);
        Assert.AreEqual(20f, loaded.Orders[0].Amount, 1e-4f);
        Assert.AreEqual(5f, loaded.Orders[0].Done, 1e-4f);

        var design = new ShipDesign();
        ShipPart fab = design.Place(PartKind.Fabricator, Id, new Int3(2, 0, 0));
        var states = new PartStates();
        states.Sync(design);
        states.Get(fab).Machine = new MachineSetup { Manual = true, Recipe = (int)Matter.Propellant, Min = 10f, Max = 100f };
        var back = new PartStates();
        back.FromData(states.ToData());
        MachineSetup s = back.Get(fab).Machine;
        Assert.IsNotNull(s);
        Assert.IsTrue(s.Manual);
        Assert.AreEqual(Matter.Propellant, s.Subject);
        Assert.AreEqual(10f, s.Min, 1e-4f);
        Assert.AreEqual(100f, s.Max, 1e-4f);
        Assert.IsNull(new PartStates().Get(fab).Machine, "a machine never set is Auto");
    }
}
