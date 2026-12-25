using System;

/// <summary>
/// What the player owns, not any ship: credits, the part inventory, creative mode, the galaxy seed and the free sensor. A ship's storage,
/// its crafting settings and its parts' state belong to the ship (milestone 18). Plain C# with no scene references.
/// </summary>
public sealed partial class PlayerState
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
    /// <summary>Each station's state from the player's dealings (credit pools, stock, the cargo intake, looted derelicts). Saved with the rest.</summary>
    public StationBook Stations { get; } = new StationBook();
    /// <summary>The waypoints the player made on the map and the HUD. Saved with the rest.</summary>
    public PlayerWaypoints Waypoints { get; } = new PlayerWaypoints();
    /// <summary>The dying home star: its age in play time and its flares. Saved with the rest.</summary>
    public SunClock Sun { get; } = new SunClock();
    /// <summary>Creative mode: parts are free and build at once, and the part shop is closed. Saved with the rest. A new game leaves it as it is.</summary>
    public bool Creative { get; set; }
    /// <summary>The galaxy seed (see PlayerData). 0 means none yet: the asteroid streamer makes one and saves it. A new game clears it, so the next one gets a new galaxy.</summary>
    public long GalaxySeed { get; set; }
    /// <summary>The free Sensor Array has been given (see PlayerData.sensorGiven).</summary>
    public bool SensorGiven { get; private set; }
    /// <summary>The First Hour questline of a game started from the New Game page's start choice; null in older saves and after a ship reset.</summary>
    public FirstHour FirstHour { get; set; }

    public PlayerState(int credits = Economy.StartingCredits)
    {
        Credits = credits;
        HookQuests();
    }

    /// <summary>The rank of a ship of this hull Mass carrying this cargo.</summary>
    public static RankStatus RankOf(float hullMass, IMatterStore cargo) => Ranks.Evaluate(hullMass + (cargo != null ? cargo.Used : 0f));

    public void AddCredits(int amount) => Credits += amount;

    /// <summary>A new game: starting credits, an empty part inventory, no galaxy seed. The ship's own cargo is the ship's (see GiveStarterMatter).</summary>
    public void NewGame() => NewGame(null);

    /// <summary>A new game (see NewGame()); with a start, the game gets that start's First Hour, if it has one, and no free Sensor Array.</summary>
    public void NewGame(StartKind? start)
    {
        FirstHour = start.HasValue && StartKinds.HasFirstHour(start.Value) ? new FirstHour(start.Value) : null;
        Credits = Economy.StartingCredits;
        Parts.Load(null);
        Blueprints.Reset();
        GalaxySeed = 0;
        SensorGiven = start.HasValue; // the council gives what one is made of, and the challenge start gives nothing
        Jobs.Clear();
        Stations.Clear();
        questNews.Clear();
        Waypoints.Clear();
        Sun.Reset();
    }

    /// <summary>What a new game starts with in cargo: this much Propellant.</summary>
    public const float StarterPropellant = 100f;

    /// <summary>Puts the starting Propellant in a ship's cargo (as much as fits).</summary>
    public static void GiveStarterMatter(IMatterStore cargo) => cargo?.Deposit(Matter.Propellant, StarterPropellant, default);

    /// <summary>Adds the one free Sensor Array (tier 1) to the part inventory, once. Not in a game with a chosen start (NewGame).</summary>
    public bool GiveStarterSensor()
    {
        if (SensorGiven) return false;
        SensorGiven = true;
        if (FirstHour != null) return false;
        Parts.Give(PartKind.SensorArray);
        return true;
    }

    /// <summary>Credits, part inventory, creative mode, galaxy seed and the free sensor as save data (player.json).</summary>
    public PlayerData ToData() => new PlayerData { credits = Credits, parts = Parts.ToArray(), tierParts = Parts.TierStock(), creative = Creative, galaxySeed = GalaxySeed, sensorGiven = SensorGiven,
        blueprintsSaved = true, blueprints = Blueprints.ToData(), jobs = Jobs.ToData(), stations = Stations.ToData(),
        firstHour = FirstHour?.ToData() ?? new FirstHourData(), waypoints = Waypoints.ToData(), sun = Sun.ToData() };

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
        Stations.Apply(data.stations);
        if (data.stations == null || Stations.QuestsMissing) Stations.StandingFromJobs(Jobs); // a save from before standing
        Waypoints.Apply(data.waypoints); // a save from before the player's own waypoints has none
        Sun.Apply(data.sun);
        FirstHour = FirstHour.FromData(data.firstHour); // a save from before the start choice has none
        GiveStarterSensor();   // a save from before the Sensor Array gets one
    }

    /// <summary>Pays out a delivered body's receipt. A null receipt pays nothing.</summary>
    public void Accept(BodyReceipt receipt)
    {
        if (receipt != null && receipt.TotalCredits > 0) Credits += receipt.TotalCredits;
    }

    /// <summary>What selling everything in a ship's cargo at this buy rate would pay (with the station's StationTrade: no more than its credit pool holds).</summary>
    public static int QuoteSellAll(IMatterStore cargo, float buyRate = Economy.StationBuyRate, StationTrade trade = null)
    {
        var amounts = new float[ShipStorage.MatterCount];
        for (int i = 0; i < amounts.Length; i++) amounts[i] = cargo.Amount((Matter)i);
        return CargoSale.Plan(amounts, buyRate, trade != null ? trade.Credits : -1).TotalCredits;
    }

    /// <summary>
    /// Sells all matter in a ship's cargo: takes it out and adds the credits. An empty hold gives an empty receipt. With the station's
    /// StationTrade the sale stops where its credit pool runs out (the rest stays in the cargo; see SaleReceipt.ShortNote).
    /// </summary>
    public SaleReceipt SellAll(IMatterStore cargo, float buyRate = Economy.StationBuyRate, StationTrade trade = null) => CargoSale.SellAll(cargo, this, buyRate, trade);
}
