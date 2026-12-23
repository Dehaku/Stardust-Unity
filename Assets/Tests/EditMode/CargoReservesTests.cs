using NUnit.Framework;
using UnityEngine;

/// <summary>Keep in Reserve and "Sell all but reserves": what may be sold given the reserve and the jobs, the slider's end, and the save.</summary>
public class CargoReservesTests
{
    static ActiveJob TakeDelivery(JobLog log, string station, Matter m, int goal)
    {
        var offer = new JobOffer { Kind = JobKind.Delivery, Wanted = m, GoalMass = goal, Reward = JobRules.DeliveryReward(m, goal) };
        ActiveJob job = log.Accept(offer, station, station, null, out string why);
        Assert.IsNotNull(job, why);
        return job;
    }

    [Test]
    public void Spare_IsWhatIsHeldAboveTheReserveAndTheJobs()
    {
        Assert.AreEqual(500f, CargoSale.Spare(500f, 0f, 0f), 1e-4f);
        Assert.AreEqual(400f, CargoSale.Spare(500f, 100f, 0f), 1e-4f);
        Assert.AreEqual(300f, CargoSale.Spare(500f, 0f, 200f), 1e-4f);
        Assert.AreEqual(200f, CargoSale.Spare(500f, 100f, 200f), 1e-4f, "both are kept");
        Assert.AreEqual(0f, CargoSale.Spare(100f, 100f, 0f));
        Assert.AreEqual(0f, CargoSale.Spare(50f, 100f, 200f), "never negative");
        Assert.AreEqual(0f, CargoSale.Spare(100.002f, 100f, 0f), "a crumb stays");
        Assert.AreEqual(100f, CargoSale.Spare(100f, -5f, -5f), 1e-4f);
    }

    [Test]
    public void StillWanted_AddsUpTheDeliveryJobs_LessWhatWasHandedIn()
    {
        var log = new JobLog();
        Assert.AreEqual(0f, log.StillWanted(Matter.Iron, out int jobs));
        Assert.AreEqual(0, jobs);
        ActiveJob first = TakeDelivery(log, "a", Matter.Iron, 50);
        TakeDelivery(log, "b", Matter.Iron, 30);
        TakeDelivery(log, "c", Matter.Copper, 10);
        Assert.AreEqual(80f, log.StillWanted(Matter.Iron, out jobs), 1e-4f);
        Assert.AreEqual(2, jobs);
        var hold = new ShipStorage(100f);
        hold.Deposit(Matter.Iron, 20f);
        log.Deliver(first, hold, out _);
        Assert.AreEqual(60f, log.StillWanted(Matter.Iron, out jobs), 1e-4f);
        log.Abandon(first.Id);
        Assert.AreEqual(30f, log.StillWanted(Matter.Iron, out jobs), 1e-4f);
        Assert.AreEqual(1, jobs);
    }

    [Test]
    public void SellingTheSpare_LeavesTheReservesAndWhatJobsNeed()
    {
        var state = new PlayerState(0);
        var hold = new ShipStorage(1000f);
        hold.Deposit(Matter.Iron, 300f);
        hold.Deposit(Matter.Copper, 80f);
        hold.Deposit(Matter.Propellant, 100f);
        hold.Deposit(Matter.OrganicGoo, 5f);
        var reserves = new float[ShipStorage.MatterCount];
        reserves[(int)Matter.Iron] = 100f;
        reserves[(int)Matter.Propellant] = 250f;
        TakeDelivery(state.Jobs, "a", Matter.Iron, 50);

        var amounts = new float[ShipStorage.MatterCount];
        Assert.IsTrue(CargoSale.Spare(hold, reserves, state.Jobs, amounts));
        Assert.AreEqual(150f, amounts[(int)Matter.Iron], 1e-3f);
        Assert.AreEqual(80f, amounts[(int)Matter.Copper], 1e-3f);
        Assert.AreEqual(0f, amounts[(int)Matter.Propellant], "less held than the reserve");
        Assert.AreEqual(0f, amounts[(int)Matter.OrganicGoo], "no one buys it");

        SaleReceipt receipt = CargoSale.Sell(amounts, state);
        foreach (SaleReceipt.Line line in receipt.Lines) hold.Take(line.Matter, line.Mass);
        Assert.AreEqual(150f, hold.Amount(Matter.Iron), 1e-3f);
        Assert.AreEqual(0f, hold.Amount(Matter.Copper), 1e-3f);
        Assert.AreEqual(100f, hold.Amount(Matter.Propellant), 1e-3f);
        Assert.AreEqual(Economy.SaleValue(Matter.Iron, 150f) + Economy.SaleValue(Matter.Copper, 80f), state.Credits);
        Assert.IsFalse(CargoSale.Spare(hold, reserves, state.Jobs, amounts), "nothing is left to sell");
    }

    [Test]
    public void Set_KeepsToItsLimits()
    {
        var r = new CargoReserves();
        r.Set(Matter.Iron, 37.5f);
        Assert.AreEqual(37.5f, r.Of(Matter.Iron), "any amount, not only tens");
        r.Set(Matter.Iron, -1f);
        Assert.AreEqual(0f, r.Of(Matter.Iron));
        r.Set(Matter.Iron, float.NaN);
        Assert.AreEqual(0f, r.Of(Matter.Iron));
        r.Set(Matter.Iron, float.PositiveInfinity);
        Assert.AreEqual(CargoReserves.Max, r.Of(Matter.Iron));
    }

    [Test]
    public void SliderTop_FollowsTheHold()
    {
        Assert.AreEqual(500f, CargoReserves.SliderTop(500f, 20f, 0f), "a small hold: all of it");
        Assert.AreEqual(1000f, CargoReserves.SliderTop(20000f, 20f, 0f), "a big one ends at 1,000");
        Assert.AreEqual(4400f, CargoReserves.SliderTop(20000f, 4321f, 0f), "unless more is held");
        Assert.AreEqual(3000f, CargoReserves.SliderTop(500f, 20f, 3000f), "or kept");
        Assert.AreEqual(CargoReserves.Step, CargoReserves.SliderTop(0f, 0f, 0f), "never empty");
    }

    static VesselRecord NewShip(int id, params PartKind[] kinds)
    {
        var d = new ShipDesign();
        for (int i = 0; i < kinds.Length; i++) Assert.IsNotNull(d.Place(kinds[i], Rot24.Identity, new Int3(0, 0, i), out string why), kinds[i] + ": " + why);
        foreach (ShipPart p in d.Parts) p.Built = true;
        return new VesselRecord(id, "Ship " + id, d);
    }

    [Test]
    public void AShipThatBurnsPropellantKeepsSome_UntilThePlayerSaysOtherwise()
    {
        VesselRecord burner = NewShip(1, PartKind.StorageBay, PartKind.Thruster);
        Assert.AreEqual(CargoReserves.DefaultPropellant, burner.ReserveOf(Matter.Propellant));
        Assert.AreEqual(0f, burner.ReserveOf(Matter.Iron));
        burner.Reserves.Set(Matter.Propellant, 0f);
        Assert.AreEqual(0f, burner.ReserveOf(Matter.Propellant), "none is a choice too");
        Assert.AreEqual(0f, NewShip(2, PartKind.StorageBay, PartKind.PhotonThruster).ReserveOf(Matter.Propellant), "burns none");
        Assert.AreEqual(0f, NewShip(3, PartKind.Thruster).ReserveOf(Matter.Propellant), "nowhere to keep it");
    }

    [Test]
    public void ReservesSaveWithTheShip_AndAnOldSaveHasTheDefaults()
    {
        VesselRecord ship = NewShip(1, PartKind.StorageBay, PartKind.Thruster);
        ship.Reserves.Set(Matter.Iron, 120f);
        ship.Reserves.Set(Matter.Helium3, 2.5f);
        ship.Reserves.Set(Matter.Propellant, 0f);
        ShipSaveData saved = JsonUtility.FromJson<ShipSaveData>(JsonUtility.ToJson(ShipsSave.ShipToData(ship)));
        VesselRecord back = ShipsSave.ShipFromData(saved, out string why);
        Assert.IsNotNull(back, why);
        Assert.AreEqual(120f, back.ReserveOf(Matter.Iron), 1e-4f);
        Assert.AreEqual(2.5f, back.ReserveOf(Matter.Helium3), 1e-4f);
        Assert.AreEqual(0f, back.ReserveOf(Matter.Propellant), "a chosen 0 is saved");
        Assert.AreEqual(120f, ShipsSave.ShipFromData(ShipCatalog.Blueprint(saved), out _).ReserveOf(Matter.Iron), 1e-4f, "a catalog ship keeps them");

        saved.reserves = null;
        back = ShipsSave.ShipFromData(saved, out _);
        Assert.AreEqual(0f, back.ReserveOf(Matter.Iron));
        Assert.AreEqual(CargoReserves.DefaultPropellant, back.ReserveOf(Matter.Propellant));

        back.Reserves.Apply(new[] { new ReserveData { matter = "NoSuchMatter", keep = 5f }, new ReserveData { matter = null, keep = 5f }, new ReserveData { matter = "Iron", keep = 7f } });
        Assert.AreEqual(7f, back.ReserveOf(Matter.Iron), "an unknown name is passed over");
    }
}
