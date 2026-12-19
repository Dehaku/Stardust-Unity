using System;

/// <summary>
/// What the player owns, not any ship: credits, the part inventory, creative mode, the galaxy seed and the free sensor. A ship's storage,
/// its crafting settings and its parts' state belong to the ship (milestone 18). Plain C# with no scene references.
/// </summary>
public sealed class PlayerState
{
    public int Credits { get; private set; }
    /// <summary>
    /// Parts waiting to go into the flown ship's cargo: a save from before parts were cargo, and the free Sensor array. Parts are cargo now
    /// (held in storage bays by Mass); the game moves these into the flown ship's bays as soon as it has one, and this is then empty.
    /// </summary>
    public PartInventory Parts { get; } = new PartInventory();
    /// <summary>The part blueprints owned: what a Factory may make.</summary>
    public Blueprints Blueprints { get; } = new Blueprints();
    /// <summary>The jobs accepted from Quest stations and how many each station has had done. Saved with the rest.</summary>
    public JobLog Jobs { get; } = new JobLog();
    /// <summary>Creative mode: parts are free and build at once, and the part shop is closed. Saved with the rest. A new game leaves it as it is.</summary>
    public bool Creative { get; set; }
    /// <summary>The galaxy seed (see PlayerData). 0 means none yet: the asteroid streamer makes one and saves it. A new game clears it, so the next one gets a new galaxy.</summary>
    public long GalaxySeed { get; set; }
    /// <summary>The free Sensor Array has been given (see PlayerData.sensorGiven).</summary>
    public bool SensorGiven { get; private set; }

    public PlayerState(int credits = Economy.StartingCredits)
    {
        Credits = credits;
    }

    /// <summary>The rank of a ship of this hull Mass carrying this cargo.</summary>
    public static RankStatus RankOf(float hullMass, IMatterStore cargo) => Ranks.Evaluate(hullMass + (cargo != null ? cargo.Used : 0f));

    public void AddCredits(int amount) => Credits += amount;

    /// <summary>A new game: starting credits, an empty part inventory, no galaxy seed. The ship's own cargo is the ship's (see GiveStarterMatter).</summary>
    public void NewGame()
    {
        Credits = Economy.StartingCredits;
        Parts.Load(null);
        Blueprints.Reset();
        GalaxySeed = 0;
        SensorGiven = false;
        Jobs.Clear();
    }

    /// <summary>What a new game starts with in cargo: this much Propellant.</summary>
    public const float StarterPropellant = 100f;

    /// <summary>Puts the starting Propellant in a ship's cargo (as much as fits).</summary>
    public static void GiveStarterMatter(IMatterStore cargo) => cargo?.Deposit(Matter.Propellant, StarterPropellant, default);

    /// <summary>Adds the one free Sensor Array (tier 1) to the part inventory, once.</summary>
    public bool GiveStarterSensor()
    {
        if (SensorGiven) return false;
        Parts.Give(PartKind.SensorArray);
        SensorGiven = true;
        return true;
    }

    /// <summary>Credits, part inventory, creative mode, galaxy seed and the free sensor as save data (player.json).</summary>
    public PlayerData ToData() => new PlayerData { credits = Credits, parts = Parts.ToArray(), tierParts = Parts.TierStock(), creative = Creative, galaxySeed = GalaxySeed, sensorGiven = SensorGiven,
        blueprintsSaved = true, blueprints = Blueprints.ToData(), jobs = Jobs.ToData() };

    /// <summary>Restores saved data (null changes nothing).</summary>
    public void Apply(PlayerData data)
    {
        if (data == null) return;
        Credits = Math.Max(0, data.credits);
        Creative = data.creative;
        GalaxySeed = data.galaxySeed;
        Parts.Load(data.parts, data.tierParts);
        Blueprints.Apply(data.blueprintsSaved ? data.blueprints ?? new BlueprintData[0] : null);
        SensorGiven = data.sensorGiven;
        Jobs.Apply(data.jobs);  // a save from before jobs has none
        GiveStarterSensor();   // a save from before the Sensor Array gets one
    }

    /// <summary>Pays out a delivered body's receipt. A null receipt pays nothing.</summary>
    public void Accept(BodyReceipt receipt)
    {
        if (receipt != null && receipt.TotalCredits > 0) Credits += receipt.TotalCredits;
    }

    /// <summary>What selling everything in a ship's cargo at this buy rate would pay.</summary>
    public static int QuoteSellAll(IMatterStore cargo, float buyRate = Economy.StationBuyRate)
    {
        int total = 0;
        for (int i = 0; i < ShipStorage.MatterCount; i++) total += Economy.SaleValue((Matter)i, cargo.Amount((Matter)i), buyRate);
        return total;
    }

    /// <summary>Sells all matter in a ship's cargo: empties it and adds the credits. An empty hold gives an empty receipt.</summary>
    public SaleReceipt SellAll(IMatterStore cargo, float buyRate = Economy.StationBuyRate)
    {
        var receipt = new SaleReceipt { BuyRate = buyRate };
        for (int i = 0; i < ShipStorage.MatterCount; i++)
        {
            Matter matter = (Matter)i;
            float mass = cargo.Amount(matter);
            if (!(mass > 0f)) continue;
            int credits = Economy.SaleValue(matter, mass, buyRate);
            receipt.Lines.Add(new SaleReceipt.Line { Matter = matter, Mass = mass, Credits = credits });
            receipt.TotalMass += mass;
            receipt.TotalCredits += credits;
        }
        // Largest earners first.
        receipt.Lines.Sort((a, b) => b.Credits.CompareTo(a.Credits));
        for (int i = 0; i < ShipStorage.MatterCount; i++) cargo.Take((Matter)i, cargo.Amount((Matter)i));
        Credits += receipt.TotalCredits;
        return receipt;
    }
}
