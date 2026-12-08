using NUnit.Framework;
using UnityEngine;

/// <summary>Recipes and prices, the crafting machines' ticks, the min/max auto-production, the matter shop and the saved settings.</summary>
public class CraftingTests
{
    static readonly Rot24 Id = Rot24.Identity;

    sealed class FakePower : IPowerSource
    {
        public bool Grant = true;
        public float Drawn;
        public bool Draw(PowerUser user, float kW)
        {
            Assert.AreEqual(PowerUser.Machines, user);
            if (Grant) Drawn += kW;
            return Grant;
        }
    }

    sealed class FakeHeat : IShipHeat
    {
        public bool Shutdown;
        public float Made;
        public void Produce(ShipPart part, float kW) => Made += kW;
        public bool IsShutdown(ShipPart part) => Shutdown;
        public float Temperature(ShipPart part) => 0f;
    }

    /// <summary>A bay with the given machines side by side along x (each 1 wide, or 5 for the Refinery).</summary>
    static CraftingBay BayWith(params PartKind[] kinds)
    {
        var design = new ShipDesign();
        int x = 0;
        foreach (PartKind kind in kinds)
        {
            Assert.IsNotNull(design.Place(kind, Id, new Int3(x, 0, 0)), kind.ToString());
            x += PartDef.Of(kind).Size.X;
        }
        var bay = new CraftingBay();
        bay.Sync(design.Parts);
        return bay;
    }

    static ShipStorage Cargo(params (Matter, float)[] amounts)
    {
        var storage = new ShipStorage(5000f);
        foreach (var (matter, amount) in amounts) storage.Add(matter, amount);
        return storage;
    }

    // ------------------------------------------------------------------ recipes

    [Test]
    public void EveryRecipeKeepsTheMass_TheSharesAddUpToOne()
    {
        foreach (Recipe r in Recipes.Making) Assert.AreEqual(1f, r.TotalShare, 1e-5f, r.ToString());
        foreach (Recipe r in Recipes.Breaking) Assert.AreEqual(1f, r.TotalShare, 1e-5f, r.ToString());
    }

    [Test]
    public void EveryMadeMaterialHasOneRecipeOnAFabricatorOrAnAssembler()
    {
        foreach (Matter m in System.Enum.GetValues(typeof(Matter)))
        {
            if (MatterInfo.Group(m) != MatterGroup.Material) continue;
            Recipe r = Recipes.For(m);
            Assert.IsNotNull(r, m.ToString());
            Assert.IsFalse(r.Breaks, m.ToString());
        }
    }

    [Test]
    public void FabricatorRecipesUseElementsOnly_AssemblerRecipesUseAMadeMaterial()
    {
        foreach (Recipe r in Recipes.Making)
        {
            bool madeInput = false;
            foreach (RecipePart p in r.Parts) madeInput |= MatterInfo.Group(p.Matter) == MatterGroup.Material || p.Matter == Matter.Regolith;
            if (r.Machine == CraftMachine.Fabricator) Assert.IsFalse(madeInput, r.ToString());
            else Assert.IsTrue(madeInput, r.ToString());
        }
        Assert.AreEqual(CraftMachine.Fabricator, Recipes.For(Matter.Propellant).Machine);
        Assert.AreEqual(CraftMachine.Assembler, Recipes.For(Matter.BuilderDrone).Machine);
    }

    [Test]
    public void TheHandSetSharesAndTheEqualDefault()
    {
        Assert.AreEqual(0.98f, ShareOf(Matter.Steel, Matter.Iron), 1e-6f);
        Assert.AreEqual(0.02f, ShareOf(Matter.Steel, Matter.Carbon), 1e-6f);
        Assert.AreEqual(0.9f, ShareOf(Matter.TitaniumAlloy, Matter.Titanium), 1e-6f);
        Assert.AreEqual(0.1f, ShareOf(Matter.TitaniumAlloy, Matter.Aluminum), 1e-6f);
        Assert.AreEqual(0.6f, ShareOf(Matter.CircuitBoard, Matter.CopperWire), 1e-6f);
        Assert.AreEqual(0.35f, ShareOf(Matter.CircuitBoard, Matter.Silicon), 1e-6f);
        Assert.AreEqual(0.05f, ShareOf(Matter.CircuitBoard, Matter.Gold), 1e-6f);
        Assert.AreEqual(0.5f, ShareOf(Matter.Propellant, Matter.Hydrogen), 1e-6f);
        Assert.AreEqual(1f / 3f, ShareOf(Matter.Glass, Matter.Calcium), 1e-6f);
    }

    static float ShareOf(Matter made, Matter input)
    {
        foreach (RecipePart p in Recipes.For(made).Parts) if (p.Matter == input) return p.Share;
        return -1f;
    }

    [Test]
    public void TheRefineryAndElectrolysisBreakThingsDownByMaterialsMdShares()
    {
        Recipe regolith = null, basalt = null, ice = null, ammonia = null;
        foreach (Recipe r in Recipes.Breaking)
        {
            if (r.Subject == Matter.Regolith) regolith = r;
            if (r.Subject == Matter.Basalt) basalt = r;
            if (r.Subject == Matter.WaterIce) ice = r;
            if (r.Subject == Matter.Ammonia) ammonia = r;
        }
        Assert.AreEqual(CraftMachine.Refinery, regolith.Machine);
        Assert.AreEqual(CraftMachine.Refinery, basalt.Machine);
        Assert.AreEqual(CraftMachine.Electrolysis, ice.Machine);
        Assert.AreEqual(CraftMachine.Electrolysis, ammonia.Machine);
        Assert.AreEqual(6, regolith.Parts.Count);
        Assert.AreEqual(0.89f, ice.Parts[0].Share, 1e-6f);
        Assert.AreEqual(Matter.Oxygen, ice.Parts[0].Matter);
        Assert.AreEqual(0.82f, ammonia.Parts[0].Share, 1e-6f);
        Assert.AreEqual(Matter.Nitrogen, ammonia.Parts[0].Matter);
    }

    // ------------------------------------------------------------------ prices

    [TestCase(Matter.Hydrogen, 1f)]
    [TestCase(Matter.Lithium, 3f)]
    [TestCase(Matter.Fluorine, 10f)]
    [TestCase(Matter.Lead, 3f)]
    [TestCase(Matter.Neodymium, 10f)]
    [TestCase(Matter.Propellant, 1.2f)]
    [TestCase(Matter.Steel, 1.2f)]
    [TestCase(Matter.Graphite, 1.2f)]
    [TestCase(Matter.CopperWire, 3.6f)]
    [TestCase(Matter.TitaniumAlloy, 3.36f)]
    [TestCase(Matter.CarbonFiber, 1.32f)]
    [TestCase(Matter.Actuator, 2.88f)]
    [TestCase(Matter.SuperconductorCoil, 3.184f)]
    [TestCase(Matter.CircuitBoard, 4.812f)]
    [TestCase(Matter.BuilderDrone, 3.6048f)]
    public void PricesFollowEconomyMd(Matter matter, float price)
    {
        Assert.AreEqual(price, Economy.BasePrice(matter), 0.001f);
    }

    [Test]
    public void AMadeMaterialIsItsInputsWeightedAverageTimes1_2()
    {
        foreach (Recipe r in Recipes.Making)
        {
            if (MatterInfo.Group(r.Subject) != MatterGroup.Material) continue; // Water ice and Ammonia keep their natural price
            float sum = 0f;
            foreach (RecipePart p in r.Parts) sum += p.Share * Economy.BasePrice(p.Matter);
            Assert.AreEqual(sum * Economy.MadeMarkup, Economy.BasePrice(r.Subject), 1e-4f, r.Subject.ToString());
        }
    }

    // ------------------------------------------------------------------ machines

    [Test]
    public void AFabricatorTurnsItsInputsIntoOneMassPerSecondAndKeepsTheMass()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings();
        ShipStorage cargo = Cargo((Matter.Hydrogen, 100f), (Matter.Oxygen, 100f));
        var power = new FakePower();
        var heat = new FakeHeat();
        float before = cargo.Used;

        bay.Step(1f, settings, cargo, power, heat);

        Assert.AreEqual(1f, cargo.Amount(Matter.Propellant), 1e-4f);
        Assert.AreEqual(99.5f, cargo.Amount(Matter.Hydrogen), 1e-4f);
        Assert.AreEqual(99.5f, cargo.Amount(Matter.Oxygen), 1e-4f);
        Assert.AreEqual(before, cargo.Used, 1e-3f);
        Assert.AreEqual(MachineStatus.Working, bay.Machines[0].Status);
        Assert.AreEqual(Matter.Propellant, bay.Machines[0].Job.Subject);
        Assert.AreEqual(PartDef.Of(PartKind.Fabricator).PowerUse, power.Drawn, 1e-4f);
        Assert.AreEqual(PartHeat.WorkKW(PartKind.Fabricator), heat.Made, 1e-4f);
    }

    [Test]
    public void ARefineryBreaksRegolithIntoElementsAtTheAssemblersSpeed()
    {
        CraftingBay bay = BayWith(PartKind.Refinery);
        var settings = new CraftingSettings();
        settings.SetMachineOn(CraftMachine.Refinery, true);
        ShipStorage cargo = Cargo((Matter.Regolith, 200f));
        var heat = new FakeHeat();

        bay.Step(100f, settings, cargo, null, heat);

        Assert.AreEqual(1f, bay.Machines[0].Rate, 1e-4f, "a 1 block Assembler's speed, not 5 x 5 x 5 blocks");
        Assert.AreEqual(CraftingMachine.RateOf(CraftMachine.Assembler, PartDef.Of(PartKind.Assembler).Size.Volume), bay.Machines[0].Rate, 1e-4f);
        Assert.AreEqual(100f, cargo.Amount(Matter.Regolith), 1e-3f);
        Assert.AreEqual(40f, cargo.Amount(Matter.Oxygen), 1e-3f);
        Assert.AreEqual(20f, cargo.Amount(Matter.Silicon), 1e-3f);
        Assert.AreEqual(5f, cargo.Amount(Matter.Titanium), 1e-3f);
        Assert.AreEqual(200f, cargo.Used, 1e-3f);
        Assert.AreEqual(PartHeat.WorkKW(PartKind.Refinery), heat.Made, 1e-3f);
    }

    [Test]
    public void ARefineryOnlyWorksWhileSwitchedOn()
    {
        CraftingBay bay = BayWith(PartKind.Refinery);
        var settings = new CraftingSettings(); // the Refinery starts off
        ShipStorage cargo = Cargo((Matter.Basalt, 50f));
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(50f, cargo.Amount(Matter.Basalt), 1e-4f);
        Assert.AreEqual(MachineStatus.Idle, bay.Machines[0].Status);
    }

    [Test]
    public void ElectrolysisSplitsWaterIceAndAmmoniaAndStartsOn()
    {
        CraftingBay bay = BayWith(PartKind.Electrolysis);
        var settings = new CraftingSettings();
        ShipStorage cargo = Cargo((Matter.WaterIce, 0.5f), (Matter.Ammonia, 0.5f));
        bay.Step(1f, settings, cargo, null, null); // 1 Mass a second: the ice goes first, the ammonia next
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(0f, cargo.Amount(Matter.WaterIce), 1e-4f);
        Assert.AreEqual(0f, cargo.Amount(Matter.Ammonia), 1e-4f);
        Assert.AreEqual(0.445f, cargo.Amount(Matter.Oxygen), 1e-4f);
        Assert.AreEqual(0.41f, cargo.Amount(Matter.Nitrogen), 1e-4f);
        Assert.AreEqual(0.055f + 0.09f, cargo.Amount(Matter.Hydrogen), 1e-4f);
        Assert.AreEqual(1f, cargo.Used, 1e-4f);
    }

    [Test]
    public void AMachineStopsWithoutPowerWhenTooHotWithoutInputsAndWhenTheCargoIsOverFull()
    {
        var settings = new CraftingSettings();

        CraftingBay bay = BayWith(PartKind.Fabricator);
        ShipStorage cargo = Cargo((Matter.Hydrogen, 10f), (Matter.Oxygen, 10f));
        bay.Step(1f, settings, cargo, new FakePower { Grant = false }, null);
        Assert.AreEqual(MachineStatus.NoPower, bay.Machines[0].Status);
        Assert.AreEqual(0f, cargo.Amount(Matter.Propellant));

        var heat = new FakeHeat { Shutdown = true };
        bay.Step(1f, settings, cargo, null, heat);
        Assert.AreEqual(MachineStatus.TooHot, bay.Machines[0].Status);
        Assert.AreEqual(0f, cargo.Amount(Matter.Propellant));
        Assert.AreEqual(0f, heat.Made);

        ShipStorage noOxygen = Cargo((Matter.Hydrogen, 10f));
        bay.Step(1f, settings, noOxygen, null, null);
        Assert.AreEqual(MachineStatus.NoInputs, bay.Machines[0].Status);

        ShipStorage over = Cargo((Matter.Hydrogen, 10f), (Matter.Oxygen, 10f));
        over.Capacity = 5f;
        bay.Step(1f, settings, over, null, null);
        Assert.AreEqual(MachineStatus.StorageFull, bay.Machines[0].Status);
        Assert.AreEqual(0f, over.Amount(Matter.Propellant));

        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(MachineStatus.Working, bay.Machines[0].Status, "and it works again once the trouble is gone");
    }

    [Test]
    public void AMachineWithNothingWantedIsIdleAndDrawsNothing()
    {
        CraftingBay bay = BayWith(PartKind.Assembler);
        var power = new FakePower();
        bay.Step(1f, new CraftingSettings(), Cargo((Matter.Steel, 50f), (Matter.Graphite, 50f)), power, null);
        Assert.AreEqual(MachineStatus.Idle, bay.Machines[0].Status);
        Assert.AreEqual(0f, power.Drawn);
    }

    [Test]
    public void TwoFabricatorsTakeDifferentWantedRecipes()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator, PartKind.Fabricator);
        var settings = new CraftingSettings();
        settings.SetOn(Matter.Steel, true);
        settings.SetMin(Matter.Steel, 10f);
        ShipStorage cargo = Cargo((Matter.Hydrogen, 100f), (Matter.Oxygen, 100f), (Matter.Iron, 100f), (Matter.Carbon, 100f));
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreNotSame(bay.Machines[0].Job, bay.Machines[1].Job);
        Assert.AreEqual(1f, cargo.Amount(Matter.Propellant), 1e-4f);
        Assert.AreEqual(1f, cargo.Amount(Matter.Steel), 1e-4f);
    }

    // ------------------------------------------------------------------ auto-production

    [Test]
    public void ARecipeStartsAtTheMinAndMakesUntilTheMax()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings(); // Propellant: on, min 50, max 200
        ShipStorage cargo = Cargo((Matter.Hydrogen, 1000f), (Matter.Oxygen, 1000f), (Matter.Propellant, 60f));

        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(60f, cargo.Amount(Matter.Propellant), 1e-4f, "above the min: it doesn't start");
        Assert.AreEqual(MachineStatus.Idle, bay.Machines[0].Status);

        cargo.Take(Matter.Propellant, 10f); // down to the min
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(51f, cargo.Amount(Matter.Propellant), 1e-4f, "at the min: it starts");

        for (int i = 0; i < 10; i++) bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(61f, cargo.Amount(Matter.Propellant), 1e-3f, "and keeps going between the min and the max");

        for (int i = 0; i < 300; i++) bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(200f, cargo.Amount(Matter.Propellant), 1e-3f, "it stops at the max");
        Assert.AreEqual(MachineStatus.Idle, bay.Machines[0].Status);

        cargo.Take(Matter.Propellant, 100f); // 100: between the two, so it stays stopped
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(100f, cargo.Amount(Matter.Propellant), 1e-3f);
    }

    [Test]
    public void ADisabledRecipeIsNeverMade()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings();
        settings.SetOn(Matter.Propellant, false);
        ShipStorage cargo = Cargo((Matter.Hydrogen, 100f), (Matter.Oxygen, 100f));
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(0f, cargo.Amount(Matter.Propellant));
    }

    [Test]
    public void TheMinCanNotGoAboveTheMaxNorTheMaxBelowTheMin()
    {
        var settings = new CraftingSettings();
        settings.SetMin(Matter.Glass, 500f);
        Assert.AreEqual(settings.Max(Matter.Glass), settings.Min(Matter.Glass));
        settings.SetMax(Matter.Glass, 1f);
        Assert.AreEqual(settings.Min(Matter.Glass), settings.Max(Matter.Glass));
        settings.SetMin(Matter.Glass, -5f);
        Assert.AreEqual(0f, settings.Min(Matter.Glass));
    }

    [Test]
    public void TheDefaultsAreOnlyPropellantAndElectrolysisOn()
    {
        var settings = new CraftingSettings();
        foreach (Recipe r in Recipes.Making) Assert.AreEqual(r.Subject == Matter.Propellant, settings.IsOn(r.Subject), r.ToString());
        Assert.AreEqual(50f, settings.Min(Matter.Propellant));
        Assert.AreEqual(200f, settings.Max(Matter.Propellant));
        Assert.IsTrue(settings.MachineOn(CraftMachine.Electrolysis));
        Assert.IsFalse(settings.MachineOn(CraftMachine.Refinery));
    }

    // ------------------------------------------------------------------ saves and the starting cargo

    [Test]
    public void SettingsSurviveASaveAndALoad()
    {
        var state = new PlayerState();
        state.Crafting.SetOn(Matter.Steel, true);
        state.Crafting.SetMax(Matter.Steel, 300f);
        state.Crafting.SetMin(Matter.Steel, 120f);
        state.Crafting.SetOn(Matter.Propellant, false);
        state.Crafting.SetMachineOn(CraftMachine.Refinery, true);
        state.Crafting.SetMachineOn(CraftMachine.Electrolysis, false);

        var loaded = new PlayerState();
        loaded.Apply(JsonUtility.FromJson<PlayerSaveData>(JsonUtility.ToJson(state.ToData())));

        Assert.IsTrue(loaded.Crafting.IsOn(Matter.Steel));
        Assert.AreEqual(300f, loaded.Crafting.Max(Matter.Steel));
        Assert.AreEqual(120f, loaded.Crafting.Min(Matter.Steel));
        Assert.IsFalse(loaded.Crafting.IsOn(Matter.Propellant));
        Assert.IsTrue(loaded.Crafting.MachineOn(CraftMachine.Refinery));
        Assert.IsFalse(loaded.Crafting.MachineOn(CraftMachine.Electrolysis));
    }

    [Test]
    public void AnOldSaveWithoutCraftingStillLoadsWithTheDefaults()
    {
        const string old = "{\"credits\":42,\"cargo\":[5.0,6.0,7.0],\"parts\":[1,0,2],\"creative\":false}";
        var state = new PlayerState();
        state.Crafting.SetOn(Matter.Glass, true); // left over from before: the load replaces it
        state.Apply(JsonUtility.FromJson<PlayerSaveData>(old));

        Assert.AreEqual(42, state.Credits);
        Assert.AreEqual(5f, state.Storage.Amount(Matter.Regolith), 1e-4f);
        Assert.AreEqual(7f, state.Storage.Amount(Matter.Gold), 1e-4f);
        Assert.IsTrue(state.Crafting.IsOn(Matter.Propellant));
        Assert.AreEqual(50f, state.Crafting.Min(Matter.Propellant));
        Assert.IsFalse(state.Crafting.IsOn(Matter.Glass));
        Assert.IsTrue(state.Crafting.MachineOn(CraftMachine.Electrolysis));
    }

    [Test]
    public void SavedEntriesForUnknownRecipesAreSkipped()
    {
        var data = new PlayerSaveData
        {
            crafting = new CraftingSaveData
            {
                saved = true,
                recipes = new[] { new RecipeSetting { matter = 9999, on = true, min = 1f, max = 2f }, new RecipeSetting { matter = (int)Matter.Iron, on = true, min = 1f, max = 2f } },
            },
        };
        var state = new PlayerState();
        state.Apply(data);
        Assert.IsFalse(state.Crafting.MachineOn(CraftMachine.Electrolysis), "the save said off");
        Assert.IsTrue(state.Crafting.IsOn(Matter.Propellant), "a recipe the save left out keeps its default");
        Assert.IsFalse(state.Crafting.IsOn(Matter.Iron), "an entry for something no machine makes is skipped");
    }

    [Test]
    public void ANewGameStartsWith100PropellantAndTheDefaultSettings()
    {
        var state = new PlayerState();
        state.NewGame();
        Assert.IsTrue(state.Storage.IsEmpty, "NewGame empties the cargo; the game then adds the starter matter");
        state.GiveStarterMatter();
        Assert.AreEqual(100f, state.Storage.Amount(Matter.Propellant));
        Assert.AreEqual(100f, state.Storage.Used);

        state.Crafting.SetOn(Matter.Steel, true);
        state.NewGame();
        Assert.IsFalse(state.Crafting.IsOn(Matter.Steel));
    }

    // ------------------------------------------------------------------ the matter shop

    [Test]
    public void TheStationSellsPropellantAndElementsButNotMadeMaterialsOrNaturalOnes()
    {
        Assert.IsTrue(MatterShop.IsForSale(Matter.Propellant));
        Assert.IsTrue(MatterShop.IsForSale(Matter.Hydrogen));
        Assert.IsTrue(MatterShop.IsForSale(Matter.Iron));
        Assert.IsFalse(MatterShop.IsForSale(Matter.Steel));
        Assert.IsFalse(MatterShop.IsForSale(Matter.Regolith));
        Assert.IsFalse(MatterShop.IsForSale(Matter.WaterIce));
        Assert.AreEqual(Matter.Propellant, MatterShop.ForSale[0]);
        foreach (Matter m in MatterShop.ForSale) Assert.IsTrue(MatterShop.IsForSale(m), m.ToString());
    }

    [Test]
    public void BuyingPaysBasePriceTimesTheMarkupAndStoresTheMatter()
    {
        var state = new PlayerState(credits: 1000);
        Assert.AreEqual(ShopResult.Ok, MatterShop.Buy(state, Matter.Gold, 10f, out float bought));
        Assert.AreEqual(10f, bought);
        Assert.AreEqual(10f, state.Storage.Amount(Matter.Gold));
        Assert.AreEqual(1000 - 375, state.Credits, "10 x 30 x 1.25");
        Assert.AreEqual(15, MatterShop.Cost(Matter.Propellant, 10f, 1.25f), "10 x 1.2 x 1.25");
    }

    [Test]
    public void BuyingIsRefusedWhenPoorWhenFullOrForAMadeMaterial()
    {
        var poor = new PlayerState(credits: 5);
        Assert.AreEqual(ShopResult.CannotAfford, MatterShop.Buy(poor, Matter.Gold, 10f, out _));
        Assert.AreEqual(5, poor.Credits);
        Assert.IsTrue(poor.Storage.IsEmpty);

        var full = new PlayerState(storageCapacity: 10f, credits: 1000);
        full.Storage.Add(Matter.Iron, 10f);
        Assert.AreEqual(ShopResult.NoRoom, MatterShop.Buy(full, Matter.Propellant, 10f, out _));

        Assert.AreEqual(ShopResult.NotForSale, MatterShop.Buy(new PlayerState(credits: 1000), Matter.Steel, 10f, out _));
    }

    [Test]
    public void BuyingTakesOnlyWhatFits()
    {
        var state = new PlayerState(storageCapacity: 25f, credits: 1000);
        Assert.AreEqual(ShopResult.Ok, MatterShop.Buy(state, Matter.Hydrogen, 100f, out float bought));
        Assert.AreEqual(25f, bought);
        Assert.AreEqual(1000 - MatterShop.Cost(Matter.Hydrogen, 25f), state.Credits);
    }

    // ------------------------------------------------------------------ a recipe short of inputs never blocks a machine

    [Test]
    public void AnOnRecipeShortOfInputsDoesNotBlockAnotherOnRecipeThatCanRun()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings(); // Propellant is on and wanted, with no Hydrogen or Oxygen in the cargo
        settings.SetOn(Matter.Steel, true);
        ShipStorage cargo = Cargo((Matter.Iron, 100f), (Matter.Carbon, 100f));

        bay.Step(1f, settings, cargo, null, null);

        Assert.AreEqual(MachineStatus.Working, bay.Machines[0].Status);
        Assert.AreEqual(Matter.Steel, bay.Machines[0].Job.Subject);
        Assert.AreEqual(1f, cargo.Amount(Matter.Steel), 1e-4f);
        Assert.AreEqual(RecipeState.NoIngredients, bay.StateOf(Recipes.For(Matter.Propellant), settings, cargo));
        Assert.AreEqual(RecipeState.Crafting, bay.StateOf(Recipes.For(Matter.Steel), settings, cargo));
    }

    [Test]
    public void AJobThatRunsOutOfInputsMidwayLetsGoOfTheMachineAtOnce()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings();
        settings.SetOn(Matter.Steel, true);
        ShipStorage cargo = Cargo((Matter.Hydrogen, 0.2f), (Matter.Oxygen, 0.2f), (Matter.Iron, 100f), (Matter.Carbon, 100f));

        bay.Step(1f, settings, cargo, null, null); // 1 Mass a second: 0.4 goes into Propellant, the rest into Steel

        Assert.AreEqual(0.4f, cargo.Amount(Matter.Propellant), 1e-4f);
        Assert.AreEqual(0.6f, cargo.Amount(Matter.Steel), 1e-4f);
        Assert.AreEqual(0f, cargo.Amount(Matter.Hydrogen), 1e-4f);

        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(Matter.Steel, bay.Machines[0].Job.Subject, "the empty Propellant job no longer holds it");
        Assert.AreEqual(1.6f, cargo.Amount(Matter.Steel), 1e-4f);
    }

    [Test]
    public void AJobThatReachesItsMaxLetsGoOfTheMachineMidStepToo()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings();
        settings.SetOn(Matter.Steel, true);
        settings.SetMax(Matter.Propellant, 50.7f);
        ShipStorage cargo = Cargo((Matter.Hydrogen, 100f), (Matter.Oxygen, 100f), (Matter.Iron, 100f), (Matter.Carbon, 100f), (Matter.Propellant, 50f)); // at the min: it starts

        bay.Step(1f, settings, cargo, null, null);

        Assert.AreEqual(50.7f, cargo.Amount(Matter.Propellant), 1e-3f);
        Assert.AreEqual(0.3f, cargo.Amount(Matter.Steel), 1e-3f);
    }

    [Test]
    public void ARefineryMovesOnToTheNextMaterialWhenOneRunsOut()
    {
        CraftingBay bay = BayWith(PartKind.Refinery);
        var settings = new CraftingSettings();
        settings.SetMachineOn(CraftMachine.Refinery, true);
        ShipStorage cargo = Cargo((Matter.Regolith, 100f), (Matter.Basalt, 100f));
        bay.Step(125f, settings, cargo, null, null); // 1 Mass a second for 125 s: all the Regolith, then 25 of the Basalt
        Assert.AreEqual(0f, cargo.Amount(Matter.Regolith), 1e-3f);
        Assert.AreEqual(75f, cargo.Amount(Matter.Basalt), 1e-3f);
        Assert.AreEqual(200f, cargo.Used, 1e-3f);
    }

    [Test]
    public void ARecipeStateSaysWhatItIsDoing()
    {
        CraftingBay bay = BayWith(PartKind.Fabricator);
        var settings = new CraftingSettings();
        Recipe propellant = Recipes.For(Matter.Propellant);
        Recipe glass = Recipes.For(Matter.Glass);
        ShipStorage cargo = Cargo((Matter.Hydrogen, 100f), (Matter.Oxygen, 100f));

        Assert.AreEqual(RecipeState.Off, bay.StateOf(glass, settings, cargo));
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(RecipeState.Crafting, bay.StateOf(propellant, settings, cargo));

        cargo.Add(Matter.Propellant, 300f);
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(RecipeState.AtMax, bay.StateOf(propellant, settings, cargo));

        cargo.Take(Matter.Propellant, 250f); // 51: between the min and the max, so it rests
        bay.Step(1f, settings, cargo, null, null);
        Assert.AreEqual(RecipeState.Idle, bay.StateOf(propellant, settings, cargo));

        Assert.AreEqual(RecipeState.NoMachine, BayWith(PartKind.Electrolysis).StateOf(propellant, settings, cargo));
    }

    [Test]
    public void ABreakingMachineSaysNothingToBreakDownWhenTheCargoHoldsNone()
    {
        CraftingBay bay = BayWith(PartKind.Electrolysis);
        var settings = new CraftingSettings();
        var empty = Cargo();
        bay.Step(1f, settings, empty, null, null);
        Assert.AreEqual(RecipeState.NoIngredients, bay.StateOfBreaking(CraftMachine.Electrolysis, settings, empty));
        Assert.AreEqual(RecipeState.Off, bay.StateOfBreaking(CraftMachine.Refinery, settings, empty));

        var ice = Cargo((Matter.WaterIce, 50f));
        bay.Step(1f, settings, ice, null, null);
        Assert.AreEqual(RecipeState.Crafting, bay.StateOfBreaking(CraftMachine.Electrolysis, settings, ice));
    }

    // ------------------------------------------------------------------ fine tuning the targets

    [Test]
    public void TheTargetStepsAre1_10And100()
    {
        Assert.AreEqual(1f, CraftingSettings.FineStep);
        Assert.AreEqual(10f, CraftingSettings.Step);
        Assert.AreEqual(100f, CraftingSettings.BigStep);
        var settings = new CraftingSettings();
        settings.SetMax(Matter.Steel, settings.Max(Matter.Steel) + CraftingSettings.FineStep);
        Assert.AreEqual(101f, settings.Max(Matter.Steel));
        settings.SetMin(Matter.Steel, settings.Min(Matter.Steel) - CraftingSettings.FineStep);
        Assert.AreEqual(9f, settings.Min(Matter.Steel));
        settings.SetMin(Matter.Steel, 500f);
        Assert.AreEqual(101f, settings.Min(Matter.Steel), "the min stops at the max");
    }

    // ------------------------------------------------------------------ the shop caps a purchase by credits and room

    [Test]
    public void BuyingIsCappedByTheCredits()
    {
        var state = new PlayerState(credits: 60);
        Assert.AreEqual(ShopResult.Ok, MatterShop.Buy(state, Matter.Gold, 100f, out float bought)); // 37.5 cr each
        Assert.AreEqual(1f, bought);
        Assert.AreEqual(60 - 38, state.Credits);

        var hydrogen = new PlayerState(credits: 10);
        Assert.AreEqual(ShopResult.Ok, MatterShop.Buy(hydrogen, Matter.Hydrogen, 100f, out bought)); // 1.25 cr each
        Assert.AreEqual(8f, bought);
        Assert.GreaterOrEqual(hydrogen.Credits, 0);
        Assert.AreEqual(MatterShop.Affordable(Matter.Hydrogen, 10), bought);
    }

    [Test]
    public void AffordableIsTheMostWholeMassTheCreditsPayFor()
    {
        foreach (Matter m in MatterShop.ForSale)
            for (int credits = 1; credits < 400; credits += 37)
            {
                float n = MatterShop.Affordable(m, credits);
                if (n >= 1f) Assert.LessOrEqual(MatterShop.Cost(m, n), credits, m + " " + credits);
                Assert.Greater(MatterShop.Cost(m, n + 1f), credits, m + " " + credits);
            }
        Assert.AreEqual(0f, MatterShop.Affordable(Matter.Gold, 0));
    }

    // ------------------------------------------------------------------ the scrolling lists

    [Test]
    public void AListScrollsWithinItsContent()
    {
        var scroll = new ListScroll();
        scroll.Resize(1500f, 650f);
        Assert.IsTrue(scroll.CanScroll);
        Assert.AreEqual(850f, scroll.Max);
        Assert.IsFalse(scroll.By(-50f), "already at the top");
        Assert.IsTrue(scroll.By(100f));
        Assert.AreEqual(100f, scroll.Offset);
        scroll.By(5000f);
        Assert.AreEqual(850f, scroll.Offset, "stops at the bottom");
        scroll.Resize(500f, 650f);
        Assert.AreEqual(0f, scroll.Offset, "a list that fits doesn't scroll");
        Assert.IsFalse(scroll.CanScroll);
    }

    [Test]
    public void TheScrollbarHandleFollowsTheOffsetAndDragsIt()
    {
        var scroll = new ListScroll();
        scroll.Resize(1500f, 600f);
        const float track = 600f;
        Assert.AreEqual(240f, scroll.HandleLength(track), 1e-3f);
        Assert.AreEqual(0f, scroll.HandleStart(track));
        scroll.To(scroll.Max);
        Assert.AreEqual(track - 240f, scroll.HandleStart(track), 1e-3f);

        Assert.IsTrue(scroll.SetHandleStart(0f, track));
        Assert.AreEqual(0f, scroll.Offset);
        scroll.SetHandleStart(180f, track); // half of the 360 travel
        Assert.AreEqual(scroll.Max / 2f, scroll.Offset, 1e-3f);
        scroll.SetHandleStart(9999f, track);
        Assert.AreEqual(scroll.Max, scroll.Offset, 1e-3f);

        scroll.Resize(100000f, 600f);
        Assert.AreEqual(ListScroll.MinHandle, scroll.HandleLength(track), "a long list keeps a handle you can grab");
    }

    [Test]
    public void OnlyRowsInTheViewportAreVisible()
    {
        var scroll = new ListScroll();
        scroll.Resize(1500f, 600f);
        Assert.IsTrue(scroll.IsVisible(0f, 58f));
        Assert.IsTrue(scroll.IsVisible(570f, 58f), "half in view");
        Assert.IsFalse(scroll.IsVisible(600f, 58f));
        scroll.To(700f);
        Assert.IsFalse(scroll.IsVisible(600f, 58f));
        Assert.IsTrue(scroll.IsVisible(680f, 58f));
        Assert.IsFalse(scroll.IsVisible(1300f, 58f));
    }
}
