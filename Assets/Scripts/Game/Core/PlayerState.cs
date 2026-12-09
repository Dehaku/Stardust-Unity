using System;

/// <summary>
/// What the player owns this session: credits and the ship's storage. Plain C# with no scene references, so a
/// save system can read and write it later.
/// </summary>
public sealed class PlayerState
{
    public int Credits { get; private set; }
    public ShipStorage Storage { get; }
    /// <summary>Parts owned but not built into the ship. The starter ship's installed parts aren't counted here.</summary>
    public PartInventory Parts { get; } = new PartInventory();
    /// <summary>The auto-production switches and stock targets of the ship's crafting machines. Saved with the rest.</summary>
    public CraftingSettings Crafting { get; } = new CraftingSettings();
    /// <summary>Creative mode: parts are free and build at once, and the part shop is closed. Saved with the rest. A new game leaves it as it is.</summary>
    public bool Creative { get; set; }
    /// <summary>The galaxy seed (see PlayerSaveData). 0 means none yet: the asteroid streamer makes one and saves it. A new game clears it, so the next one gets a new galaxy.</summary>
    public long GalaxySeed { get; set; }
    /// <summary>The free Sensor Array has been given (see PlayerSaveData.sensorGiven).</summary>
    public bool SensorGiven { get; private set; }
    /// <summary>The ship's own Mass (without cargo).</summary>
    public float HullMass { get; set; }
    /// <summary>Hull plus cargo: what the rank follows.</summary>
    public float ShipMass => HullMass + Storage.Used;
    public RankStatus Rank => Ranks.Evaluate(ShipMass);

    public PlayerState(float storageCapacity = ShipStorage.DefaultCapacity, int credits = Economy.StartingCredits, float hullMass = 0f)
    {
        Storage = new ShipStorage(storageCapacity);
        Credits = credits;
        HullMass = hullMass;
    }

    public void AddCredits(int amount) => Credits += amount;

    /// <summary>A new game: starting credits, empty storage, an empty part inventory and the default crafting settings. See GiveStarterMatter.</summary>
    public void NewGame()
    {
        Credits = Economy.StartingCredits;
        Storage.Clear();
        Parts.Load(null);
        Crafting.Reset();
        GalaxySeed = 0;
        SensorGiven = false;
    }

    /// <summary>What a new game starts with in cargo: this much Propellant. The game adds it after NewGame, or when there is no saved game.</summary>
    public const float StarterPropellant = 100f;

    /// <summary>Puts the starting Propellant in cargo (as much as fits).</summary>
    public void GiveStarterMatter() => Storage.Add(Matter.Propellant, StarterPropellant);

    /// <summary>Adds the one free Sensor Array (tier 1) to the part inventory, once.</summary>
    public bool GiveStarterSensor()
    {
        if (SensorGiven) return false;
        Parts.Give(PartKind.SensorArray);
        SensorGiven = true;
        return true;
    }

    /// <summary>Credits, cargo, part inventory, creative mode and crafting settings as save data.</summary>
    public PlayerSaveData ToData()
    {
        var data = new PlayerSaveData { credits = Credits, cargo = new float[ShipStorage.MatterCount], parts = Parts.ToArray(), tierParts = Parts.TierStock(), creative = Creative, crafting = Crafting.ToData(), galaxySeed = GalaxySeed, sensorGiven = SensorGiven };
        for (int i = 0; i < data.cargo.Length; i++) data.cargo[i] = Storage.Amount((Matter)i);
        return data;
    }

    /// <summary>Restores saved data (null changes nothing). Cargo is kept even if it is more than the capacity.</summary>
    public void Apply(PlayerSaveData data)
    {
        if (data == null) return;
        Credits = Math.Max(0, data.credits);
        Creative = data.creative;
        GalaxySeed = data.galaxySeed;
        float capacity = Storage.Capacity;
        Storage.Clear();
        if (data.cargo != null)
        {
            float total = 0f;
            foreach (float amount in data.cargo) if (amount > 0f) total += amount;
            Storage.Capacity = Math.Max(capacity, total);
            for (int i = 0; i < data.cargo.Length && i < ShipStorage.MatterCount; i++) Storage.Add((Matter)i, data.cargo[i]);
        }
        Storage.Capacity = capacity;
        Parts.Load(data.parts, data.tierParts);
        Crafting.Apply(data.crafting);
        SensorGiven = data.sensorGiven;
        GiveStarterSensor();   // a save from before the Sensor Array gets one
    }

    /// <summary>Pays out a delivered body's receipt. A null receipt pays nothing.</summary>
    public void Accept(BodyReceipt receipt)
    {
        if (receipt != null && receipt.TotalCredits > 0) Credits += receipt.TotalCredits;
    }

    /// <summary>What selling everything in storage at this buy rate would pay.</summary>
    public int QuoteSellAll(float buyRate = Economy.StationBuyRate)
    {
        int total = 0;
        for (int i = 0; i < ShipStorage.MatterCount; i++) total += Economy.SaleValue((Matter)i, Storage.Amount((Matter)i), buyRate);
        return total;
    }

    /// <summary>Sells all stored matter: empties the storage and adds the credits. An empty bay gives an empty receipt.</summary>
    public SaleReceipt SellAll(float buyRate = Economy.StationBuyRate)
    {
        var receipt = new SaleReceipt { BuyRate = buyRate };
        for (int i = 0; i < ShipStorage.MatterCount; i++)
        {
            Matter matter = (Matter)i;
            float mass = Storage.Amount(matter);
            if (!(mass > 0f)) continue;
            int credits = Economy.SaleValue(matter, mass, buyRate);
            receipt.Lines.Add(new SaleReceipt.Line { Matter = matter, Mass = mass, Credits = credits });
            receipt.TotalMass += mass;
            receipt.TotalCredits += credits;
        }
        // Largest earners first.
        receipt.Lines.Sort((a, b) => b.Credits.CompareTo(a.Credits));
        Storage.Clear();
        Credits += receipt.TotalCredits;
        return receipt;
    }
}
