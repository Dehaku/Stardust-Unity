using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Part crafting: part recipes, blueprints, parts held as cargo in the bays, the Factory, part orders and stock rules, and their saves.</summary>
public class PartCraftingTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static BayRef Bay(int x, PartState s, float cap, float posX) =>
        new BayRef(1, new PartKey(new Int3(x, 0, 0), PartKind.StorageBay), s, cap, new Vec3(posX, 0, 0));

    static readonly PartType HullT1 = new PartType(PartKind.Hull, 1);

    // ------------------------------------------------------------------ recipes

    [Test]
    public void EveryPartHasARecipeWhoseSharesAddUpToItsMass()
    {
        foreach (PartKind kind in Enum.GetValues(typeof(PartKind)))
        {
            if (PartDef.Of(kind).Findable) { Assert.IsFalse(PartRecipes.CanMake(kind), kind + " is only found, with no recipe"); continue; }
            Assert.IsTrue(PartRecipes.CanMake(kind), kind + " has a recipe");
            float share = 0f;
            foreach (RecipePart p in PartRecipes.For(kind)) { share += p.Share; Assert.AreNotEqual(Matter.Regolith, p.Matter); }
            Assert.AreEqual(1f, share, 1e-4f, kind + " shares");
            for (int tier = 1; tier <= PartDef.Of(kind).MaxTier; tier++)
            {
                var part = new PartType(kind, tier);
                float mass = 0f;
                foreach (RecipePart p in PartRecipes.For(kind)) mass += PartRecipes.Needs(part, p.Matter);
                Assert.AreEqual(part.Mass, mass, part.Mass * 1e-4f, part.Name + " takes its own Mass of materials");
            }
        }
    }

    [Test]
    public void HullIsTitaniumAlloyAndCarbonFiberHalfEach()
    {
        Assert.AreEqual(10f, HullT1.Mass, 1e-4f);
        Assert.AreEqual(5f, PartRecipes.Needs(HullT1, Matter.TitaniumAlloy), 1e-4f);
        Assert.AreEqual(5f, PartRecipes.Needs(HullT1, Matter.CarbonFiber), 1e-4f);
        Assert.AreEqual(0f, PartRecipes.Needs(HullT1, Matter.Steel));
    }

    [Test]
    public void PartTypeSlotsRoundTrip()
    {
        foreach (PartKind kind in Enum.GetValues(typeof(PartKind)))
            for (int tier = 1; tier <= PartDef.Of(kind).MaxTier; tier++)
            {
                var p = new PartType(kind, tier);
                Assert.IsTrue(PartType.TryFromSlot(p.Slot, out PartType back));
                Assert.AreEqual(p, back);
            }
        Assert.IsFalse(PartType.TryFromSlot(-1, out _));
        Assert.IsFalse(PartType.TryFromSlot(PartType.SlotCount, out _));
    }

    // ------------------------------------------------------------------ blueprints

    [Test]
    public void ANewGameHasTheHullUpToTier3Only()
    {
        var state = new PlayerState(1000);
        Assert.IsTrue(state.Blueprints.Has(PartKind.Hull, 1));
        Assert.IsTrue(state.Blueprints.Has(PartKind.Hull, 3));
        Assert.IsFalse(state.Blueprints.Has(PartKind.Hull, 4));
        Assert.IsFalse(state.Blueprints.Has(PartKind.Thruster, 1));
        state.Blueprints.Unlock(PartKind.Thruster, 4);
        state.NewGame();
        Assert.IsFalse(state.Blueprints.Has(PartKind.Thruster, 1), "a new game resets them");
        Assert.AreEqual(3, state.Blueprints.Top(PartKind.Hull));
    }

    [Test]
    public void ABlueprintUnlocksEveryLowerTier_AndCostsTenTimesThePart()
    {
        var state = new PlayerState(1000000);
        int price = Blueprints.Price(PartKind.Thruster, 3);
        Assert.AreEqual(PartShop.BuyPrice(PartKind.Thruster, 3) * 10, price);
        Assert.AreEqual(ShopResult.Ok, state.Blueprints.Buy(state, PartKind.Thruster, 3));
        Assert.AreEqual(1000000 - price, state.Credits);
        for (int t = 1; t <= 3; t++) Assert.IsTrue(state.Blueprints.Has(PartKind.Thruster, t), "T" + t);
        Assert.IsFalse(state.Blueprints.Has(PartKind.Thruster, 4));
        Assert.AreEqual(ShopResult.NotForSale, state.Blueprints.Buy(state, PartKind.Thruster, 2), "owned already");
        Assert.AreEqual(ShopResult.Ok, state.Blueprints.Buy(state, PartKind.Hyperdrive, 1), "made from Moovium now");
        state.Blueprints.Unlock(PartKind.Thruster, 1);
        Assert.AreEqual(3, state.Blueprints.Top(PartKind.Thruster), "unlocking never lowers it");
    }

    [Test]
    public void ABlueprintNeedsTheCredits()
    {
        var state = new PlayerState(10);
        Assert.AreEqual(ShopResult.CannotAfford, state.Blueprints.Buy(state, PartKind.Gyroscope, 1));
        Assert.IsFalse(state.Blueprints.Has(PartKind.Gyroscope, 1));
        Assert.AreEqual(10, state.Credits);
    }

    [Test]
    public void BlueprintsSaveAndLoad_AndAnOldSaveGetsTheHull()
    {
        var state = new PlayerState(1000);
        state.Blueprints.Unlock(PartKind.Drill, 5);
        PlayerData data = state.ToData();
        var json = UnityEngine.JsonUtility.FromJson<PlayerData>(UnityEngine.JsonUtility.ToJson(data));
        var back = new PlayerState(0);
        back.Apply(json);
        Assert.AreEqual(5, back.Blueprints.Top(PartKind.Drill));
        Assert.AreEqual(3, back.Blueprints.Top(PartKind.Hull));

        var old = new PlayerState(0);
        old.Blueprints.Unlock(PartKind.Drill, 2);
        old.Apply(new PlayerData { credits = 5 });
        Assert.AreEqual(3, old.Blueprints.Top(PartKind.Hull), "a save from before blueprints gets the Hull to T3");
        Assert.AreEqual(0, old.Blueprints.Top(PartKind.Drill));
    }

    // ------------------------------------------------------------------ parts as cargo

    /// <summary>Windows ask for the parts held every frame: it must make no garbage (it once made 700 KB a frame in the Cargo tab).</summary>
    [Test]
    public void ListingThePartsHeldMakesNoGarbage()
    {
        Assert.AreEqual(Enum.GetValues(typeof(PartKind)).Length * PartDef.TierCount, PartType.SlotCount);
        var net = new BayNetwork();
        net.Add(Bay(0, new PartState(), 1000f, 0f));
        net.DepositPart(HullT1, 3, Vec3.Zero);
        var held = new List<KeyValuePair<PartType, int>>(16);
        net.PartsHeld(held);
        Assert.AreEqual(1, held.Count);
        TestDelegate list = () => net.PartsHeld(held);
        Assert.That(list, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
    }

    [Test]
    public void PartsTakeTheirMassInTheBays()
    {
        var a = new PartState();
        var net = new BayNetwork();
        net.Add(Bay(0, a, 100f, 0f));
        Assert.IsTrue(net.DepositPart(HullT1, 3, Vec3.Zero));
        Assert.AreEqual(3, net.PartCount(HullT1));
        Assert.AreEqual(30f, net.Used, 1e-4f);
        Assert.AreEqual(70f, net.Free, 1e-4f);
        Assert.AreEqual(70f, net.Deposit(Matter.Iron, 500f, Vec3.Zero), 1e-3f, "matter fills only the room left");
        Assert.IsFalse(net.HasRoomFor(HullT1));
        Assert.IsFalse(net.DepositPart(HullT1, 1, Vec3.Zero), "no room");
        Assert.IsTrue(net.TakePart(HullT1, 2, Vec3.Zero));
        Assert.AreEqual(1, net.PartCount(HullT1));
        Assert.AreEqual(80f, net.Used, 1e-3f);
        Assert.IsFalse(net.TakePart(HullT1, 2, Vec3.Zero), "only one left: takes none");
        Assert.AreEqual(1, net.PartCount(HullT1));
    }

    [Test]
    public void APartBiggerThanAnyBayStillFitsWhenTheNetworkHasRoom()
    {
        var a = new PartState(); var b = new PartState();
        var big = new PartType(PartKind.Hull, 2);
        float capA = big.Mass * 0.4f, capB = big.Mass * 0.7f, total = capA + capB;
        var net = new BayNetwork();
        net.Add(Bay(0, a, capA, 0f)); net.Add(Bay(1, b, capB, 5f));
        Assert.IsTrue(net.DepositPart(big, 1, Vec3.Zero));
        Assert.AreEqual(1, b.PartCount(big) + a.PartCount(big), "whole, in one bay");
        Assert.AreEqual(1, b.PartCount(big), "the bay with the most room");
        Assert.AreEqual(total - big.Mass, net.Free, 1e-3f);
        Assert.AreEqual(total - big.Mass, net.Deposit(Matter.Iron, 1000f, Vec3.Zero), 1e-3f, "the network's room is what counts");
        Assert.IsTrue(net.IsFull);
    }

    [Test]
    public void AForcedPartIsNeverLost()
    {
        var a = new PartState();
        var net = new BayNetwork();
        net.Add(Bay(0, a, 10f, 0f));
        net.Deposit(Matter.Iron, 10f, Vec3.Zero);
        Assert.IsFalse(net.DepositPart(HullT1, 1, Vec3.Zero));
        Assert.IsTrue(net.DepositPart(HullT1, 1, Vec3.Zero, true));
        Assert.AreEqual(1, net.PartCount(HullT1));
        Assert.AreEqual(0f, net.Free);
        Assert.IsTrue(net.IsFull);
        Assert.IsFalse(new BayNetwork().DepositPart(HullT1, 1, Vec3.Zero, true), "no bays at all: nowhere to put it");
    }

    [Test]
    public void TheBayNetworkIsABuildSupply()
    {
        var net = new BayNetwork();
        net.Add(Bay(0, new PartState(), 100f, 0f));
        IPartSupply supply = net;
        supply.Give(PartKind.Thruster, 2, 1);
        Assert.AreEqual(2, supply.Count(PartKind.Thruster, 1));
        Assert.IsTrue(supply.TryTake(PartKind.Thruster, 1, 1));
        Assert.AreEqual(1, supply.Count(PartKind.Thruster, 1));
        Assert.IsFalse(supply.TryTake(PartKind.Thruster, 1, 2), "no tier 2");
    }

    [Test]
    public void BayPartsAndFactoryProgressSaveAndLoad()
    {
        var design = new ShipDesign();
        ShipPart bay = design.Place(PartKind.StorageBay, Id, new Int3(0, 0, 0));
        ShipPart factory = design.Place(PartKind.Factory, Id, new Int3(1, 0, 0));
        Assert.IsNotNull(bay); Assert.IsNotNull(factory);
        var states = new PartStates();
        states.Get(bay).AddParts(new PartType(PartKind.Drill, 2), 3);
        states.Get(bay).SetAmount(Matter.Iron, 12f);
        PartState f = states.Get(factory);
        f.Machine = new MachineSetup { Manual = true, Recipe = new PartType(PartKind.Thruster, 4).Slot };
        f.JobSlot = new PartType(PartKind.Gyroscope, 1).Slot;
        f.JobDone = 4.5f;

        var back = new PartStates();
        back.FromData(states.ToData());
        PartState b2 = back.Get(bay);
        Assert.AreEqual(3, b2.PartCount(new PartType(PartKind.Drill, 2)));
        Assert.AreEqual(new PartType(PartKind.Drill, 2).Mass * 3f + 12f, b2.Used, 1e-3f);
        PartState f2 = back.Get(factory);
        Assert.IsTrue(f2.Machine.Manual);
        Assert.IsTrue(f2.Machine.TryPart(out PartType made));
        Assert.AreEqual(new PartType(PartKind.Thruster, 4), made);
        Assert.AreEqual(new PartType(PartKind.Gyroscope, 1).Slot, f2.JobSlot);
        Assert.AreEqual(4.5f, f2.JobDone, 1e-4f);
    }

    [Test]
    public void ARemovedBaysPartsGoIntoTheOtherBays_ADestroyedOnesSpillAsMaterials()
    {
        var gone = new PartState();
        gone.AddParts(HullT1, 2);
        var keep = new PartState();
        var net = new BayNetwork();
        net.Add(Bay(1, keep, 15f, 0f));
        NetworkBuild.RehomeParts(gone, net, Vec3.Zero);
        Assert.AreEqual(2, keep.PartCount(HullT1), "moved whole, even past its room");
        Assert.AreEqual(0, gone.PartCount(HullT1));

        var wreck = new PartState();
        wreck.AddParts(HullT1, 2);
        NetworkBuild.ScrapParts(wreck);
        Assert.AreEqual(0, wreck.PartCount(HullT1));
        Assert.AreEqual(10f, wreck.Amount(Matter.TitaniumAlloy), 1e-4f);
        Assert.AreEqual(10f, wreck.Amount(Matter.CarbonFiber), 1e-4f);
        Assert.AreEqual(20f, wreck.Used, 1e-4f);
    }

    [Test]
    public void PartShopBuysIntoTheCargo_WithARoomCheck()
    {
        var state = new PlayerState(100000);
        var net = new BayNetwork();
        net.Add(Bay(0, new PartState(), 15f, 0f));
        Assert.AreEqual(ShopResult.Ok, PartShop.Buy(state, net, PartKind.Hull, 1, Vec3.Zero));
        Assert.AreEqual(1, net.PartCount(HullT1));
        int credits = state.Credits;
        Assert.AreEqual(ShopResult.NoRoom, PartShop.Buy(state, net, PartKind.Hull, 1, Vec3.Zero));
        Assert.AreEqual(credits, state.Credits, "no room: not charged");
        Assert.AreEqual(ShopResult.Ok, PartShop.Sell(state, net, PartKind.Hull, Economy.StationBuyRate, 1, Vec3.Zero));
        Assert.AreEqual(0, net.PartCount(HullT1));
        Assert.AreEqual(ShopResult.NoneOwned, PartShop.Sell(state, net, PartKind.Hull, Economy.StationBuyRate, 1, Vec3.Zero));
    }

    // ------------------------------------------------------------------ the Factory

    sealed class Rig
    {
        public readonly ShipDesign Design = new ShipDesign();
        public readonly CraftingBay Bay = new CraftingBay();
        public readonly Dictionary<ShipPart, MachineSetup> Setups = new Dictionary<ShipPart, MachineSetup>();
        public readonly CraftingSettings Settings = new CraftingSettings();
        public readonly List<ShipPart> Parts = new List<ShipPart>();
        public readonly BayNetwork Cargo = new BayNetwork();
        public readonly HashSet<PartType> Owned = new HashSet<PartType>();

        public Rig(float capacity, params PartKind[] kinds)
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
            Bay.CanBuild = p => Owned.Contains(p);
            Settings.SetOn(Matter.Propellant, false);
            Cargo.Add(new BayRef(1, new PartKey(new Int3(0, 9, 0), PartKind.StorageBay), new PartState(), capacity, Vec3.Zero));
            Owned.Add(HullT1);
        }

        public MachineSetup Manual(int index, PartType part, float min, float max)
        {
            var s = new MachineSetup { Manual = true, Recipe = part.Slot };
            s.SetMin(min); // min first: the default min (10) would hold a smaller max up
            s.SetMax(max);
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
    public void AFactoryIsACraftingMachineAt1MassASecondPerBlock()
    {
        Assert.IsTrue(Recipes.TryMachine(PartKind.Factory, out CraftMachine kind));
        Assert.AreEqual(CraftMachine.Factory, kind);
        Assert.AreEqual(0, Recipes.ForMachine(CraftMachine.Factory).Count, "it makes parts, not matter");
        var rig = new Rig(1000f, PartKind.Factory);
        Assert.AreEqual(1f, rig.Machine(0).Rate, 1e-4f);
    }

    [Test]
    public void AManualFactoryMakesItsPartFromMaterials_TakingThemWhenItIsDone()
    {
        var rig = new Rig(1000f, PartKind.Factory);
        rig.Cargo.Deposit(Matter.TitaniumAlloy, 12f, Vec3.Zero);
        rig.Cargo.Deposit(Matter.CarbonFiber, 12f, Vec3.Zero);
        rig.Manual(0, HullT1, 1f, 2f);

        rig.Run(9);
        Assert.AreEqual(0, rig.Cargo.PartCount(HullT1), "10 Mass of work at 1 a second: not yet");
        Assert.AreEqual(12f, rig.Cargo.Amount(Matter.TitaniumAlloy), 1e-4f, "the materials stay until it is done");
        Assert.AreEqual(MachineStatus.Working, rig.Machine(0).Status);
        Assert.AreEqual(0.9f, rig.Machine(0).PartProgress, 1e-3f);

        rig.Run(1);
        Assert.AreEqual(1, rig.Cargo.PartCount(HullT1));
        Assert.AreEqual(7f, rig.Cargo.Amount(Matter.TitaniumAlloy), 1e-3f);
        Assert.AreEqual(7f, rig.Cargo.Amount(Matter.CarbonFiber), 1e-3f);

        rig.Run(30);
        Assert.AreEqual(2, rig.Cargo.PartCount(HullT1), "keeps up to its max");
        Assert.AreEqual(2f, rig.Cargo.Amount(Matter.TitaniumAlloy), 1e-3f);
        Assert.AreEqual(MachineStatus.Idle, rig.Machine(0).Status);
    }

    [Test]
    public void AFactoryNeedsTheBlueprint()
    {
        var rig = new Rig(1000f, PartKind.Factory);
        var thruster = new PartType(PartKind.Thruster, 1);
        rig.Cargo.Deposit(Matter.TitaniumAlloy, thruster.Mass, Vec3.Zero);
        rig.Cargo.Deposit(Matter.CeramicTile, thruster.Mass, Vec3.Zero);
        rig.Manual(0, thruster, 1f, 2f);
        int seconds = (int)Math.Ceiling(thruster.Mass / rig.Machine(0).Rate) + 2;
        rig.Run(seconds);
        Assert.AreEqual(0, rig.Cargo.PartCount(thruster));
        Assert.AreEqual(MachineStatus.NoBlueprint, rig.Machine(0).Status);
        rig.Owned.Add(thruster);
        rig.Run(seconds);
        Assert.GreaterOrEqual(rig.Cargo.PartCount(thruster), 1, "with the blueprint it is made");
    }

    [Test]
    public void AFactoryWaitsForMaterials_AndForRoom()
    {
        var rig = new Rig(1000f, PartKind.Factory);
        rig.Manual(0, HullT1, 1f, 2f);
        rig.Cargo.Deposit(Matter.TitaniumAlloy, 5f, Vec3.Zero);
        rig.Run(3);
        Assert.AreEqual(MachineStatus.NoInputs, rig.Machine(0).Status, "no Carbon fiber");

        var full = new Rig(10f, PartKind.Factory);
        full.Manual(0, HullT1, 1f, 2f);
        full.Cargo.Deposit(Matter.TitaniumAlloy, 5f, Vec3.Zero);
        full.Cargo.Deposit(Matter.CarbonFiber, 5f, Vec3.Zero);
        full.Run(12);
        Assert.AreEqual(1, full.Cargo.PartCount(HullT1), "the materials' own room takes the part they become");

        var tight = new Rig(20f, PartKind.Factory);
        tight.Manual(0, new PartType(PartKind.Hull, 1), 1f, 2f);
        tight.Cargo.Deposit(Matter.TitaniumAlloy, 5f, Vec3.Zero);
        tight.Cargo.Deposit(Matter.CarbonFiber, 5f, Vec3.Zero);
        tight.Cargo.Deposit(Matter.Iron, 10f, Vec3.Zero);
        tight.Run(12);
        Assert.AreEqual(1, tight.Cargo.PartCount(HullT1), "full cargo: still fits, the part replaces its materials");
    }

    [Test]
    public void APartOrderIsMade_AndItsMaterialsAreMadeFirst()
    {
        var rig = new Rig(1000f, PartKind.Factory, PartKind.Fabricator);
        rig.Cargo.Deposit(Matter.Titanium, 9f, Vec3.Zero);
        rig.Cargo.Deposit(Matter.Aluminum, 1f, Vec3.Zero);
        rig.Cargo.Deposit(Matter.CarbonFiber, 5f, Vec3.Zero);
        CraftOrder order = rig.Settings.AddOrder(HullT1, 1);
        Assert.IsNotNull(order);
        Assert.IsTrue(order.IsPart);

        rig.Run(1);
        Assert.AreEqual(MachineStatus.Working, rig.Machine(1).Status, "the Fabricator makes the Titanium alloy the order lacks");
        Assert.AreEqual(Matter.TitaniumAlloy, rig.Machine(1).Job.Subject);
        Assert.AreEqual(0, rig.Machine(1).ForOrder);

        rig.Run(30);
        Assert.AreEqual(1, rig.Cargo.PartCount(HullT1));
        Assert.AreEqual(0, rig.Settings.Orders.Count, "a finished order is dropped");
    }

    [Test]
    public void ABlockedPartOrderDoesNotHoldUpTheOnesBelowIt()
    {
        var rig = new Rig(1000f, PartKind.Factory);
        var battery = new PartType(PartKind.Battery, 1);
        rig.Owned.Add(battery);
        rig.Cargo.Deposit(Matter.TitaniumAlloy, 12f, Vec3.Zero);
        rig.Cargo.Deposit(Matter.CarbonFiber, 12f, Vec3.Zero);
        rig.Settings.AddOrder(battery, 1); // no Lithium, Copper wire or Polymer: it can't be made
        rig.Settings.AddOrder(HullT1, 1);

        rig.Run(1);
        Assert.AreEqual(HullT1, rig.Machine(0).PartJob, "the Hull below it can be made: the Factory takes it");
        Assert.AreEqual(1, rig.Machine(0).ForOrder);
        rig.Run(12);
        Assert.AreEqual(1, rig.Cargo.PartCount(HullT1));
        Assert.AreEqual(1, rig.Settings.Orders.Count, "the Battery order still waits");
        Assert.AreEqual(battery, rig.Machine(0).PartJob);
        Assert.AreEqual(MachineStatus.NoInputs, rig.Machine(0).Status);
    }

    [Test]
    public void MovingAnOrderUpChangesWhatTheFactoryMakesNext()
    {
        var rig = new Rig(100000f, PartKind.Factory);
        var hullT2 = new PartType(PartKind.Hull, 2);
        rig.Owned.Add(hullT2);
        float each = hullT2.Mass + 40f; // enough for the T2 and the T1s
        rig.Cargo.Deposit(Matter.TitaniumAlloy, each, Vec3.Zero);
        rig.Cargo.Deposit(Matter.CarbonFiber, each, Vec3.Zero);
        rig.Settings.AddOrder(HullT1, 3);
        CraftOrder second = rig.Settings.AddOrder(hullT2, 1);
        rig.Run(1);
        Assert.AreEqual(HullT1, rig.Machine(0).PartJob);
        rig.Run(9); // the first Hull is done
        Assert.AreEqual(1, rig.Cargo.PartCount(HullT1));
        rig.Settings.MoveOrder(second, -1);
        rig.Run(1);
        Assert.AreEqual(hullT2, rig.Machine(0).PartJob, "the order moved to the top is next");
    }

    [Test]
    public void AnAutoFactoryKeepsAPartRuleBetweenItsLimits()
    {
        var rig = new Rig(1000f, PartKind.Factory);
        rig.Cargo.Deposit(Matter.TitaniumAlloy, 50f, Vec3.Zero);
        rig.Cargo.Deposit(Matter.CarbonFiber, 50f, Vec3.Zero);
        rig.Settings.SetOn(HullT1, true);
        rig.Settings.SetMax(HullT1, 3);
        rig.Settings.SetMin(HullT1, 1);
        rig.Run(60);
        Assert.AreEqual(3, rig.Cargo.PartCount(HullT1));
        rig.Cargo.TakePart(HullT1, 1, Vec3.Zero);
        rig.Run(20);
        Assert.AreEqual(2, rig.Cargo.PartCount(HullT1), "above its min: waits");
        rig.Cargo.TakePart(HullT1, 1, Vec3.Zero);
        rig.Run(40);
        Assert.AreEqual(3, rig.Cargo.PartCount(HullT1), "at its min it makes them back up to its max");
    }

    [Test]
    public void PartOrdersAndRulesSaveAndLoad()
    {
        var s = new CraftingSettings();
        s.AddOrder(Matter.Steel, 20f);
        s.AddOrder(new PartType(PartKind.Gyroscope, 2), 4);
        s.SetOn(HullT1, true);
        s.SetMax(HullT1, 7);
        s.SetMin(HullT1, 3);
        s.SetOn(new PartType(PartKind.Drill, 1), true);
        s.SetOn(new PartType(PartKind.Drill, 1), false);

        var json = UnityEngine.JsonUtility.FromJson<CraftingSaveData>(UnityEngine.JsonUtility.ToJson(s.ToData()));
        var back = new CraftingSettings();
        back.Apply(json);
        Assert.AreEqual(2, back.Orders.Count);
        Assert.IsFalse(back.Orders[0].IsPart);
        Assert.AreEqual(Matter.Steel, back.Orders[0].Subject);
        Assert.IsTrue(back.Orders[1].IsPart);
        Assert.AreEqual(new PartType(PartKind.Gyroscope, 2), back.Orders[1].Part);
        Assert.AreEqual(4f, back.Orders[1].Amount);
        Assert.IsTrue(back.IsOn(HullT1));
        Assert.AreEqual(3, back.RuleOf(HullT1).Min);
        Assert.AreEqual(7, back.RuleOf(HullT1).Max);
        Assert.IsNotNull(back.RuleOf(new PartType(PartKind.Drill, 1)), "an off rule is kept");
        Assert.IsFalse(back.IsOn(new PartType(PartKind.Drill, 1)));
    }
}
