using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The player (milestone 18): a scene singleton that is not on any ship. It owns PlayerState (credits, the part inventory, creative mode, the galaxy
/// seed, the free sensor) and player.json, finds the station nearest the ship the player flies (Pilot.Ship), and does the station's business when Interact is
/// pressed: sells that ship's cargo at the Trade station, delivers a body inside the dock radius at the Mining and Quest stations. Parts are bought and sold in the menus. Everything physical (storage, position, the tractor, the clamps) is the piloted ship's. HUD and audio read
/// from here.
/// </summary>
[DefaultExecutionOrder(-90)]
public class Player : MonoBehaviour
{
    public static Player Active { get; private set; }

    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls). Interact sells or delivers at a station. Empty: the T key by raw polling.")]
    [SerializeField] InputActionAsset controls;

    [Header("Session")]
    [SerializeField, Min(0)] int startingCredits = Economy.StartingCredits;
    [Tooltip("Where creative mode starts: parts are free and build at once (no part inventory is used) and the shop is closed. I toggles it in build mode, and a save file remembers the choice.")]
    [SerializeField] bool creative;
    [Tooltip("Save credits, the part inventory, creative mode and the galaxy seed to player.json, and load them at Play.")]
    [SerializeField] bool persist = true;
    [SerializeField] string saveFile = "player.json";

    [Header("Delivery")]
    [Tooltip("Seconds between looks for bodies inside the dock radius at a Mining or Quest station (the Interact key always looks afresh).")]
    [SerializeField, Range(0.05f, 1f)] float deliveryScanInterval = 0.15f;

    /// <summary>Creative mode is on: parts are free and unlimited, placing and removing are instant, and the part shop is closed.</summary>
    public bool Creative => State != null ? State.Creative : creative;
    /// <summary>player.json of the profile being played (Profiles).</summary>
    public string SavePath => Path.Combine(Profiles.Folder, saveFile);

    public PlayerState State { get; private set; }
    /// <summary>There was no valid player.json: this is a new game (the fleet starts new too).</summary>
    public bool LoadedSave { get; private set; }

    /// <summary>The start the New Game page chose for this new game (null for a loaded save, or a game started without the menu). FleetManager builds that start's fleet.</summary>
    public StartKind? NewGameStart { get; private set; }

    /// <summary>The ship the player flies.</summary>
    public Ship Ship => Pilot.Ship;

    /// <summary>The nearest station, its distance, and whether the ship can do business there.</summary>
    public Station Station { get; private set; }
    public float StationDistance { get; private set; } = float.PositiveInfinity;
    public DockStatus Dock { get; private set; }

    /// <summary>The derelict ship (not looted) within Derelict.DockRadius of the flown ship, or null. Interact loots it.</summary>
    public Derelict Wreck { get; private set; }

    /// <summary>What delivering a body at the nearest station would do (State None away from the Mining and Quest stations): the body is the best one inside the dock radius, see RefreshDelivery.</summary>
    public DeliveryQuote Delivery { get; private set; }

    public SaleReceipt LastSale { get; private set; }
    public float LastSaleTime { get; private set; } = -1000f;
    public BodyReceipt LastDelivery { get; private set; }
    public float LastDeliveryTime { get; private set; } = -1000f;

    /// <summary>A sale went through (not raised for an empty bay).</summary>
    public event Action<SaleReceipt> Sold;
    /// <summary>A body was delivered at the Mining or Quest station.</summary>
    public event Action<BodyReceipt> BodyDelivered;
    /// <summary>A body was delivered for a Quest (raised after BodyDelivered).</summary>
    public event Action<BodyReceipt> QuestCompleted;
    /// <summary>The piloted ship's storage has just filled up.</summary>
    public event Action StorageFilled;
    /// <summary>The ship has just come into dock range at a safe speed.</summary>
    public event Action DockReady;
    /// <summary>A short message for the HUD (a refused sale, for one).</summary>
    public event Action<string> Notice;
    /// <summary>An Interact was refused (too fast, nothing to sell, a quest not met...). The reason went out through Notice.</summary>
    public event Action Refused;

    ShipControls actions;
    InputAction interact;
    bool wasFull;
    Ship lastShip;
    DockStatus lastDock;
    readonly BodyContents contents = new BodyContents();
    // Bodies whose centre of mass is inside the nearest body station's dock radius, found every deliveryScanInterval (and by Interact).
    readonly List<AsteroidBody> inRange = new List<AsteroidBody>();
    readonly List<Rigidbody> inRangeBodies = new List<Rigidbody>();
    readonly List<DeliveryCandidate> candidates = new List<DeliveryCandidate>();
    AsteroidBody heldOutside; // the nearest body the ship holds that is outside the radius, to say so
    Station scanned;
    float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    void Awake()
    {
        Active = this;
        State = new PlayerState(startingCredits) { Creative = creative };
        if (persist) Profiles.Hold();
        if (persist && File.Exists(SavePath)) LoadingStage.Say("Reading your save");
        LoadedSave = Load();
        if (!LoadedSave)
        {
            LoadingStage.Say("Making a new game");
            StartKind? start = Profiles.TakePendingStart(); // the New Game page's Start choice (null: none, no First Hour)
            if (start.HasValue)
            {
                State.NewGame(start);
                State.AddCredits(startingCredits - State.Credits);
                NewGameStart = start;
            }
            State.GiveStarterSensor();
            if (Profiles.TakePendingCreative()) State.Creative = true; // the New Game page's Creative switch
            if (start.HasValue) Save();
        }
    }

    void Start()
    {
        // The HUD isn't listening while the saves load: what went wrong with them (a file copied aside) is said a moment later.
        StartCoroutine(SayWarnings());
    }

    IEnumerator SayWarnings()
    {
        while (LoadingScreen.Showing) yield return null;
        yield return new WaitForSecondsRealtime(1.5f);
        while (true) // some come later: a save that fails, a dug asteroid whose file is damaged
        {
            if (Profiles.HasWarnings)
                foreach (string line in Profiles.TakeWarnings())
                {
                    Notice?.Invoke(line);
                    yield return new WaitForSecondsRealtime(4f);
                }
            yield return null;
        }
    }


    /// <summary>The first ship is made and the fleet is new: the player starts a new game too (starting credits, no parts, a new galaxy).</summary>
    public void StartNewGame()
    {
        Profiles.BackupBeforeNewGame();
        State.NewGame();
        State.GiveStarterSensor();
        ApplyCreative();
        Save();
    }

    /// <summary>Turns creative mode on or off (saved): ships draw on no part inventory and build at once while it is on. The inventory is untouched.</summary>
    public void SetCreative(bool on)
    {
        State.Creative = on;
        ApplyCreative();
        Save();
    }

    /// <summary>Flips creative mode and says so (the Creative key, End).</summary>
    public void ToggleCreative()
    {
        SetCreative(!Creative);
        Ship ship = Ship;
        if (ship != null) ship.Assembly.Announce(Creative ? "Creative mode on: parts are free and build instantly" : "Creative mode off");
    }

    /// <summary>The ships' Supply and instant building follow the creative flag: no Supply (free, unlimited) and no drones while it is on.</summary>
    void ApplyCreative()
    {
        for (int i = 0; i < ShipAll.Count; i++) ApplyCreativeTo(ShipAll[i]);
    }

    static List<Ship> ShipAll => global::Ship.All;

    /// <summary>A ship's Supply and instant building follow the creative flag (called for every ship when it is made and when the flag changes).</summary>
    public static void ApplyCreativeTo(Ship ship)
    {
        if (ship == null || ship.Assembly == null) return;
        Player p = Active;
        if (p == null || p.State == null) return;
        ship.Assembly.Supply = p.Creative ? null : ship.Hold; // parts are cargo: each ship builds from (and gives back to) its own bays
        ship.Assembly.Instant = p.Creative;
    }

    void OnEnable()
    {
        Active = this;
        WebShell.PageHidden += SaveAsHidden; // a closed web tab never quits: the player's save is written as the page hides
        State.Parts.Changed += Save;
        State.Blueprints.Changed += Save;
        Sold += OnSaleDone;
        BodyDelivered += OnDeliveryDone;
        Pilot.Changed += OnPilotChanged;
        if (controls == null) return;
        actions = ShipControls.Shared(controls, ShipControls.DefaultMap);
        interact = actions["Interact"];
    }

    void OnDisable()
    {
        WebShell.PageHidden -= SaveAsHidden;
        if (Active == this) Active = null;
        State.Parts.Changed -= Save;
        State.Blueprints.Changed -= Save;
        Sold -= OnSaleDone;
        BodyDelivered -= OnDeliveryDone;
        Pilot.Changed -= OnPilotChanged;
        SaveNow();
        actions?.Dispose();
        actions = null;
        interact = null;
    }

    void OnSaleDone(SaleReceipt receipt) => Save();
    void OnDeliveryDone(BodyReceipt receipt) => Save();

    void OnPilotChanged(Ship from, Ship to)
    {
        // The business is done with the ship the player flies: what was scanned for the old one is looked at again.
        scanned = null;
        wasFull = to != null && to.Storage != null && to.Storage.IsFull;
    }

    /// <summary>The ship the player flies went back to the starter ship: that is a new game too (starting credits and propellant, no other cargo, no parts, default crafting settings).</summary>
    public void OnShipReset(Ship ship)
    {
        Profiles.BackupBeforeNewGame();
        State.NewGame();
        State.GiveStarterSensor();
        ApplyCreative();
        Save();
    }

    /// <summary>Loads player.json, if there is one of this version. False when there was none (a new game), or it couldn't be read.</summary>
    bool Load()
    {
        if (!persist || !File.Exists(SavePath)) return false;
        string whyNot = Read(SavePath);
        if (whyNot == null) return true;
        // The one from the save before it (Profiles.Repair has put that back already when the file isn't JSON at all; this one reads, but can't be used).
        string backup = SavePath + ".bak";
        if (File.Exists(backup) && Read(backup) == null)
        {
            SaveProfiles.Backup(SavePath, "broken", DateTime.UtcNow);
            Profiles.Warn($"player.json couldn't be used ({whyNot}), so your credits and parts are as they were one save earlier. The damaged file is kept.");
            return true;
        }
        Debug.LogWarning($"[Stardust] Couldn't read the saved game ({SavePath}): {whyNot}");
        Profiles.KeepBroken(SavePath, whyNot); // before the new game's first save writes over it
        return false;
    }

    /// <summary>Reads a player save into State. Null when it did, else why not.</summary>
    string Read(string path)
    {
        try
        {
            PlayerData data = SaveV3.LoadPlayer(File.ReadAllText(path), JsonUtility.FromJson<PlayerData>);
            if (data == null) return "it is empty, damaged or from another save version";
            State.Apply(data);
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    bool saveWanted;

    /// <summary>Asks for the player's save to be written, at the end of this frame: a sale changes several things, and each asks.</summary>
    public void Save()
    {
        if (isActiveAndEnabled) saveWanted = true;
        else SaveNow(); // no more frames for it
    }

    void LateUpdate() { if (saveWanted) SaveNow(); }

    void SaveAsHidden() => SaveNow();

    /// <summary>Writes the player's save now (the game ends, the page hides, an autosave). False when it couldn't be written.</summary>
    public bool SaveNow()
    {
        saveWanted = false;
        if (!persist || State == null) return true;
        try
        {
            HitchLog.Tag("save player");
            SaveProfiles.SafeWrite(SavePath, JsonUtility.ToJson(State.ToData(), false));
            Ship flown = Pilot.Ship;
            string rank = flown != null && flown.Body != null ? PlayerState.RankOf(flown.Body.mass, flown.Storage).Title : null;
            Profiles.NoteSave(State.Credits, rank, State.Creative);
            SaveHealth.Fine("player");
            return true;
        }
        catch (Exception e) { SaveHealth.Failed("player", e); return false; }
    }

    /// <summary>Whether the ship is docked at a Trade station (in range and slow enough), which opens the part shop.</summary>
    public bool CanTradeParts => !Creative && Station is TradeStation && Dock == DockStatus.Ready;

    /// <summary>Why the part shop is closed, or null when it is open.</summary>
    string ShopClosedReason() => Creative ? "Creative mode: parts are free" : DockReason("buy or sell parts");

    /// <summary>Whether the ship is docked at a Trade station (in range and slow enough), which lets it buy Propellant and elements.</summary>
    public bool CanBuyMatter => Station is TradeStation && Dock == DockStatus.Ready;

    /// <summary>Creative mode: any matter can be had free, anywhere, from the Cargo tab (for testing: Uranium, Helium-3 for the reactors).</summary>
    public bool CanGetMatterFree => Creative && Ship != null && Ship.Storage != null;

    /// <summary>Creative mode's free matter: puts Mass of it in the piloted ship's hold (as much as fits), no station and no credits.</summary>
    bool TryGiveCreativeMatter(Matter matter, float mass)
    {
        IMatterStore cargo = Ship != null ? Ship.Storage : null;
        if (cargo == null) return Refuse("You are not flying a ship");
        mass = Math.Min(mass, (float)Math.Floor(cargo.Free));
        if (!(mass >= 1f)) return Refuse("No room in the cargo hold");
        ShipPart cockpit = Ship.Assembly != null ? Ship.Assembly.Design.Find(PartKind.Cockpit) : null;
        float got = cargo.Deposit(matter, mass, cockpit != null ? cockpit.Center : Vec3.Zero);
        Notice?.Invoke($"Added {got:0} {MatterInfo.DisplayName(matter)} (creative: free)");
        Save();
        return true;
    }

    /// <summary>Why Propellant and elements can't be bought now (not docked at a Trade station, or too fast), or null when they can.</summary>
    public string MatterShopClosedReason => DockReason("buy matter");

    /// <summary>Why the ship can't trade at a station now (not docked at a Trade station, or too fast), or null when it can.</summary>
    string DockReason(string what) => DockReason(what, StationKind.Trade);

    string DockReason(string what, StationKind kind)
    {
        if (Station == null || Station.Kind != kind || Dock == DockStatus.NoStation || Dock == DockStatus.Far) return $"Dock at a {kind} station to {what}";
        if (Dock == DockStatus.TooFast) return $"Too fast to dock: slow below {Station.MaxDockSpeed:0} m/s";
        return null;
    }

    /// <summary>
    /// Parts waiting in the player's list (a save from before parts were cargo, the free Sensor array, a part taken off a ship with no bays)
    /// go into the flown ship's bays, even past their room, as soon as it has any.
    /// </summary>
    void MovePendingParts()
    {
        if (State == null || State.Parts.Total == 0) return;
        Ship ship = Ship;
        if (ship == null || ship.Hold == null || ship.Net == null || ship.Net.Bays.Count == 0) return;
        Vec3 at = CargoDoor(ship);
        foreach (PartKind kind in System.Enum.GetValues(typeof(PartKind)))
            for (int tier = 1; tier <= PartDef.Of(kind).MaxTier; tier++)
            {
                int n = State.Parts.Count(kind, tier);
                if (n > 0 && ship.Hold.DepositPart(new PartType(kind, tier), n, at, true)) State.Parts.TryTake(kind, n, tier);
            }
    }

    /// <summary>Where bought cargo comes in: the cockpit (the nearest bay with room takes it).</summary>
    static Vec3 CargoDoor(Ship ship)
    {
        ShipPart cockpit = ship.Assembly != null ? ship.Assembly.Design.Find(PartKind.Cockpit) : null;
        return cockpit != null ? cockpit.Center : Vec3.Zero;
    }

    /// <summary>The docked Trade station's credit pool, stock and trade progress (null when not at a Trade station).</summary>
    public StationTrade Ledger => Station is TradeStation trade ? trade.LedgerFor(State) : null;

    /// <summary>Why the station can't sell something: it doesn't stock it, or it is out and says when it restocks.</summary>
    static string OutOfStock(string name, double secondsToRestock) =>
        secondsToRestock < 0.0 ? $"The station doesn't have {name} for sale" : $"{name} is out of stock: restocks in {TradeRules.Duration(secondsToRestock)}";

    /// <summary>"The station is out of credits" and when it refills, for a sale that was refused.</summary>
    string BrokeText(int asked)
    {
        StationTrade ledger = Ledger;
        return $"The station is out of credits: it has {(ledger != null ? ledger.Credits : 0):N0} of {asked:N0} cr. Refills in {TradeRules.Duration(ledger != null ? ledger.SecondsUntilCredits(asked) : 0.0)}";
    }

    /// <summary>How many of a part the flown ship's cargo holds (with any still waiting to go in).</summary>
    public int OwnedParts(PartKind kind, int tier)
    {
        int n = State != null ? State.Parts.Count(kind, tier) : 0;
        Ship ship = Ship;
        if (ship != null && ship.Hold != null) n += ship.Hold.PartCount(new PartType(kind, tier));
        return n;
    }

    /// <summary>Buys one of the part, of a tier, for full price at the docked Trade station, into the flown ship's cargo. Says why (Notice, Refused) when it can't.</summary>
    public bool TryBuyPart(PartKind kind, int tier = 1)
    {
        string closed = ShopClosedReason();
        if (closed != null) return Refuse(closed);
        Ship ship = Ship;
        if (ship == null || ship.Hold == null) return Refuse("You are not flying a ship");
        PartDef def = PartDef.Of(kind);
        string name = def.NameAt(tier);
        int price = PartShop.BuyPrice(kind, tier);
        switch (PartShop.Buy(State, ship.Hold, kind, tier, CargoDoor(ship), Ledger))
        {
            case ShopResult.Ok: break;
            case ShopResult.OutOfStock: return Refuse(OutOfStock(name, Ledger != null && Ledger.SellsPart(kind, tier) ? Ledger.SecondsToPart(kind, tier) : -1.0));
            case ShopResult.NoRoom: return Refuse($"No room in the cargo for {name} ({new PartType(kind, tier).Mass:0.#} Mass)");
            default: return Refuse($"Can't afford {name}: {price:N0} cr (have {State.Credits:N0})");
        }
        Notice?.Invoke($"Bought {name} -{price:N0} cr");
        GameSounds.Interface(GameSounds.Bought);
        Save();
        return true;
    }

    /// <summary>Sells one part of the flown ship's cargo back at the docked Trade station's buy rate. Says why when it can't.</summary>
    public bool TrySellPart(PartKind kind, int tier = 1) => TrySellParts(kind, tier, 1);

    /// <summary>Sells up to Count of a part (all the cargo holds if fewer) at the docked Trade station, with one notice and one save. Says why when it can't.</summary>
    public bool TrySellParts(PartKind kind, int tier, int count)
    {
        string closed = ShopClosedReason();
        if (closed != null) return Refuse(closed);
        Ship ship = Ship;
        if (ship == null || ship.Hold == null) return Refuse("You are not flying a ship");
        string name = PartDef.Of(kind).NameAt(tier);
        int value = PartShop.SellValue(kind, ((TradeStation)Station).BuyRate, tier);
        int sold = 0;
        ShopResult last = ShopResult.Ok;
        while (sold < count && (last = PartShop.Sell(State, ship.Hold, kind, ((TradeStation)Station).BuyRate, tier, CargoDoor(ship), Ledger)) == ShopResult.Ok) sold++;
        if (sold == 0) return Refuse(last == ShopResult.StationBroke ? BrokeText(value) : $"No {name} in the cargo to sell");
        string more = last == ShopResult.StationBroke && sold < count && ship.Hold.PartCount(new PartType(kind, tier)) > 0 ? $". The station is out of credits: refills in {TradeRules.Duration(Ledger.SecondsUntilCredits(value))}" : "";
        Notice?.Invoke((sold == 1 ? $"Sold {name} +{value:N0} cr" : $"Sold {sold} {name} +{value * sold:N0} cr") + more);
        Save();
        return true;
    }

    /// <summary>Scraps one part of the flown ship's cargo (TryScrapParts).</summary>
    public bool TryScrapPart(PartKind kind, int tier = 1) => TryScrapParts(kind, tier, 1);

    /// <summary>
    /// Scraps up to Count of a part (all the cargo holds if fewer), anywhere: all the matter they are made of goes into the cargo (PartScrap),
    /// with one notice and one save. Says why (Notice, Refused) when it can't, and then nothing has changed.
    /// </summary>
    public bool TryScrapParts(PartKind kind, int tier, int count)
    {
        Ship ship = Ship;
        if (ship == null || ship.Hold == null) return Refuse("You are not flying a ship");
        var part = new PartType(kind, tier);
        int scrapped = 0;
        ScrapResult last = ScrapResult.NoneHeld;
        while (scrapped < count && (last = PartScrap.Scrap(part, ship.Hold, ship.Hold, CargoDoor(ship))) == ScrapResult.Ok) scrapped++;
        if (scrapped == 0) switch (last)
        {
            case ScrapResult.NoRecipe: return Refuse($"{part.Name} can't be scrapped: it has no recipe");
            case ScrapResult.NoRoom: return Refuse($"No room for the matter in {part.Name}: the cargo is {PartScrap.Over(ship.Hold):0.#} Mass over its capacity");
            default: return Refuse($"No {part.Name} in the cargo to scrap");
        }
        Notice?.Invoke($"Scrapped {(scrapped == 1 ? "" : scrapped + " ")}{part.Name}: +{PartScrap.ReturnsText(part, scrapped)}");
        Save();
        return true;
    }

    /// <summary>Why blueprints can't be bought now, or null when they can (docked at a Quest station; in Creative mode every blueprint is owned).</summary>
    public string BlueprintShopClosedReason => Creative ? "Creative mode: every blueprint is owned" : DockReason("buy blueprints", StationKind.Quest);

    /// <summary>The blueprints the Quest station the ship is at sells (null when not at a Quest station).</summary>
    public StationTrade BlueprintShop => Station is QuestStation quest ? quest.BlueprintShop(State) : null;

    /// <summary>Buys the blueprint of a part up to a tier at the docked Quest station. Says why when it can't.</summary>
    public bool TryBuyBlueprint(PartKind kind, int tier)
    {
        string closed = BlueprintShopClosedReason;
        if (closed != null) return Refuse(closed);
        string name = PartDef.Of(kind).NameAt(tier);
        int price = BlueprintShop.BlueprintPrice(kind, tier); // with the standing's discount
        switch (State.Blueprints.Buy(State, kind, tier, BlueprintShop))
        {
            case ShopResult.Ok: break;
            case ShopResult.OutOfStock: return Refuse($"The station doesn't sell the {name} blueprint");
            case ShopResult.NotForSale: return Refuse(PartRecipes.CanMake(kind) ? $"The {name} blueprint is owned already" : $"{PartDef.Of(kind).Name} can't be made: buy it finished");
            default: return Refuse($"Can't afford the {name} blueprint: {price:N0} cr (have {State.Credits:N0})");
        }
        Notice?.Invoke($"Bought the {name} blueprint -{price:N0} cr");
        GameSounds.Interface(GameSounds.Bought);
        Save();
        return true;
    }

    /// <summary>
    /// Buys Mass of Propellant or an element at the docked Trade station, at its price times the markup (as much as the piloted ship's cargo has room
    /// for). Says why (Notice, Refused) when it can't.
    /// </summary>
    public bool TryBuyMatter(Matter matter, float mass)
    {
        if (Creative) return TryGiveCreativeMatter(matter, mass);
        string closed = MatterShopClosedReason;
        if (closed != null) return Refuse(closed);
        IMatterStore cargo = Ship != null ? Ship.Storage : null;
        if (cargo == null) return Refuse("You are not flying a ship");
        string name = MatterInfo.DisplayName(matter);
        float markup = ((TradeStation)Station).MatterMarkup;
        ShipPart cockpit = Ship.Assembly != null ? Ship.Assembly.Design.Find(PartKind.Cockpit) : null; // bought matter comes in at the cockpit: the nearest bay with room takes it
        switch (MatterShop.Buy(State, cargo, matter, mass, out float bought, markup, cockpit != null ? cockpit.Center : Vec3.Zero, Ledger))
        {
            case ShopResult.NotForSale: return Refuse($"The station doesn't sell {name}");
            case ShopResult.OutOfStock: return Refuse(OutOfStock(name, Ledger != null && Ledger.SellsMatter(matter) ? Ledger.SecondsToStock(TradeRules.MatterKey(matter), 1) : -1.0));
            case ShopResult.NoRoom: return Refuse("No room in the cargo hold");
            case ShopResult.CannotAfford: return Refuse($"Can't afford {name}: {MatterShop.Cost(matter, Math.Min(mass, cargo.Free), markup):N0} cr (have {State.Credits:N0})");
        }
        Notice?.Invoke($"Bought {bought:0} {name} -{MatterShop.Cost(matter, bought, markup):N0} cr");
        GameSounds.Interface(GameSounds.Bought);
        Save();
        return true;
    }

    /// <summary>
    /// Sells up to Mass of one kind of matter from the flown ship's cargo (its storage network) at the Trade station it is docked at, at the
    /// station's buy rate. Says why (Notice, Refused) when it can't.
    /// </summary>
    public bool TrySellMatter(Matter matter, float mass)
    {
        string closed = DockReason("sell matter");
        if (closed != null) return Refuse(closed);
        IMatterStore cargo = Ship != null ? Ship.Storage : null;
        if (cargo == null) return Refuse("You are not flying a ship");
        float want = Math.Min(mass, cargo.Amount(matter));
        if (!(want > 0f)) return Refuse($"No {MatterInfo.DisplayName(matter)} to sell");
        var amounts = new float[ShipStorage.MatterCount];
        amounts[(int)matter] = want;
        return SellAmounts(amounts, cargo);
    }

    readonly float[] spare = new float[ShipStorage.MatterCount], reserved = new float[ShipStorage.MatterCount];

    /// <summary>The Mass of a matter kept in reserve in the flown ship's storage: its own reserve and those of the ships that share its storage.</summary>
    public float Reserved(Matter matter)
    {
        ShipNet net = Ship != null ? Ship.Net : null;
        if (net == null) return 0f;
        float t = 0f;
        foreach (Ship s in net.Ships) if (s != null && s.Record != null) t += s.Record.ReserveOf(matter);
        return t;
    }

    /// <summary>Fills Spare with what "Sell all but reserves" may sell. Returns whether there is any.</summary>
    bool FindSpare(IMatterStore cargo)
    {
        for (int i = 0; i < reserved.Length; i++) reserved[i] = Reserved((Matter)i);
        return CargoSale.Spare(cargo, reserved, State.Jobs, spare);
    }

    /// <summary>What "Sell all but reserves" would pay at the docked Trade station now (0 when not docked at one, or nothing is spare).</summary>
    public int QuoteSpare()
    {
        IMatterStore cargo = Ship != null ? Ship.Storage : null;
        if (cargo == null || !CanBuyMatter || !FindSpare(cargo)) return 0;
        return CargoSale.Quote(spare, ((TradeStation)Station).BuyRate, Ledger);
    }

    /// <summary>
    /// Sells each matter in the flown ship's cargo down to the reserves of the ships that share it, and keeps what the accepted jobs still need as well. Says why (Notice,
    /// Refused) when it can't.
    /// </summary>
    public bool TrySellSpare()
    {
        string closed = DockReason("sell matter");
        if (closed != null) return Refuse(closed);
        IMatterStore cargo = Ship != null ? Ship.Storage : null;
        if (cargo == null) return Refuse("You are not flying a ship");
        if (!FindSpare(cargo)) return Refuse("Nothing to sell: what you hold is kept in reserve or needed by a job");
        return SellAmounts(spare, cargo);
    }

    /// <summary>Sets how much of a matter a ship keeps in reserve (saved with the fleet, soon).</summary>
    public void SetReserve(VesselRecord ship, Matter matter, float mass)
    {
        if (ship == null) return;
        ship.Reserves.Set(matter, mass);
        FleetManager.Active?.NoteChanged();
    }

    /// <summary>Sells these amounts out of the cargo at the docked Trade station: the receipt, the notices and the save.</summary>
    bool SellAmounts(float[] amounts, IMatterStore cargo)
    {
        SaleReceipt receipt = CargoSale.Sell(amounts, State, ((TradeStation)Station).BuyRate, Ledger);   // limited by the station's credit pool: what it can't pay for stays in the cargo
        if (receipt.IsEmpty && receipt.PoolShort) return Refuse(receipt.ShortNote);
        foreach (SaleReceipt.Line line in receipt.Lines) cargo.Take(line.Matter, line.Mass);
        LastSale = receipt;
        LastSaleTime = Time.time;
        Sold?.Invoke(receipt);
        if (receipt.PoolShort) Notice?.Invoke(receipt.ShortNote);
        Save();
        return true;
    }

    /// <summary>
    /// Throws up to Mass of one kind of matter out of the flown ship's cargo as chips, just under its hull, drifting away slowly. Anywhere, docked
    /// or not; a grinder can collect them again. Says why (Notice, Refused) when it can't.
    /// </summary>
    public bool TryEjectMatter(Matter matter, float mass)
    {
        Ship ship = Ship;
        IMatterStore cargo = ship != null ? ship.Storage : null;
        if (cargo == null || ship.Body == null) return Refuse("You are not flying a ship");
        string name = MatterInfo.DisplayName(matter);
        float want = Math.Min(mass, cargo.Amount(matter));
        if (!(want >= CannonChips.MinMass)) return Refuse($"No {name} to eject");
        float taken = cargo.Take(matter, want);
        var amounts = new float[ShipStorage.MatterCount];
        amounts[(int)matter] = taken;
        List<MatterSpill.Chip> chips = PartSpill.ChipsOf(amounts);
        float thrown = 0f;
        foreach (MatterSpill.Chip c in chips) thrown += c.Mass;
        if (taken - thrown > 1e-4f) cargo.Deposit(matter, taken - thrown, Vec3.Zero); // too little for a chip: it stays
        if (chips.Count > 0) StartCoroutine(EjectChips(ship, chips));
        Notice?.Invoke($"Ejected {thrown:0.#} {name}");
        Save();
        return true;
    }

    /// <summary>Shows a line on the HUD (the notices strip).</summary>
    public void Say(string message) => Notice?.Invoke(message);

    /// <summary>Seconds between ejected chips, so a big eject is a short stream rather than one burst.</summary>
    const float EjectInterval = 0.12f;
    /// <summary>Ejected chips pass through the ship they came out of this long (and until they are clear of it).</summary>
    const float EjectNoCollideSeconds = 3f;

    /// <summary>Throws the chips one at a time from just under the ship's hull (read again for each, as the ship moves).</summary>
    IEnumerator EjectChips(Ship ship, List<MatterSpill.Chip> chips)
    {
        var random = new System.Random(UnityEngine.Random.Range(int.MinValue, int.MaxValue));
        for (int i = 0; i < chips.Count; i++)
        {
            if (i > 0) yield return new WaitForSeconds(EjectInterval);
            if (ship == null || ship.Body == null) yield break; // the ship is gone: what it still held went with it
            PartSpill.SpawnChip(ship, chips[i], EjectPoint(ship), random, EjectNoCollideSeconds);
            PartSpill.CountSpilled(chips[i].Mass);
        }
    }

    /// <summary>Where ejected cargo comes out: just under the ship's hull, below its centre of mass (read now, never kept).</summary>
    static Vector3 EjectPoint(Ship ship)
    {
        Rigidbody body = ship.Body;
        Vector3 centre = body.worldCenterOfMass, down = -ship.transform.up;
        float reach = 4f;
        foreach (Collider c in ship.GetComponentsInChildren<Collider>())
            if (!c.isTrigger && c.attachedRigidbody == body) reach = Math.Max(reach, (c.bounds.center - centre).magnitude + c.bounds.extents.magnitude);
        // From well below, back up to the hull: the first of the ship's own colliders hit is its underside there.
        var ray = new Ray(centre + down * (reach + 2f), -down);
        float best = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(ray, reach + 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.rigidbody == body && h.distance < best) best = h.distance;
        return best < float.MaxValue ? ray.GetPoint(best) + down * 0.6f : centre + down * (reach + 0.6f);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Player.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        MovePendingParts();
        Ship ship = Ship;
        if (ship == null || ship.Body == null) { Station = null; Dock = DockStatus.NoStation; Delivery = default; Wreck = null; return; }
        Vector3 at = ship.transform.position;
        Wreck = Derelict.InReach(at, out _);

        Station = Station.Nearest(at, out float distance);
        StationDistance = distance;
        Dock = Station != null ? Station.Evaluate(at, ship.Speed, out _) : DockStatus.NoStation;
        if (Dock == DockStatus.Ready && lastDock != DockStatus.Ready) DockReady?.Invoke();
        lastDock = Dock;
        RefreshDelivery();

        bool full = ship.Storage != null && ship.Storage.IsFull;
        if (full && !wasFull && lastShip == ship) StorageFilled?.Invoke();
        wasFull = full;
        lastShip = ship;

        bool pressed = interact != null ? interact.WasPressedThisFrame() : Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
        bool building = ship.Build != null && ship.Build.Active;
        if (pressed && !building) TryInteract(); // T tips the build ghost in build mode
    }

    /// <summary>
    /// Works out what delivering here would do (the Mining and Quest stations only). Any body whose centre of mass is inside the dock radius
    /// counts, whether the tractor has it, a clamp holds it, it is welded in a cargo bay or it just floats there. With several, the ship's
    /// own come first (latched, clamped or in a bay), then the nearest to the ship (DeliveryPick); the first the station would take is the
    /// one. A body that is refused (a quest wants something else) is passed over for the next; one still being scanned waits its turn
    /// rather than being skipped. With none in range, BodyFar names a body the ship holds that is too far away.
    /// </summary>
    void RefreshDelivery(bool lookAgain = false)
    {
        Delivery = default;
        if (Station == null || !Station.BuysBodies || Dock == DockStatus.NoStation || Dock == DockStatus.Far) return;
        if (lookAgain || scanned != Station || Time.time >= nextScan) FindBodiesInRange();

        candidates.Clear();
        Vector3 shipAt = Ship.transform.position;
        for (int i = 0; i < inRange.Count; i++)
        {
            AsteroidBody body = inRange[i];
            if (body == null || !body.isActiveAndEnabled) continue;
            Vector3 centre = inRangeBodies[i].worldCenterOfMass;
            if (!Station.Contains(centre)) continue;
            candidates.Add(new DeliveryCandidate { Id = i, Held = Holds(body), Distance = Vector3.Distance(centre, shipAt) });
        }
        if (candidates.Count == 0)
        {
            Delivery = heldOutside != null
                ? new DeliveryQuote { State = DeliveryState.BodyFar, Body = heldOutside, BodyName = heldOutside.name, Mass = heldOutside.VisibleMass }
                : new DeliveryQuote { State = DeliveryState.NoBody };
            return;
        }

        DeliveryPick.Order(candidates);
        DeliveryQuote refused = default;
        bool anyRefused = false;
        foreach (DeliveryCandidate candidate in candidates)
        {
            DeliveryQuote quote = Station.QuoteBody(inRange[candidate.Id], contents); // fills contents; a Ready body's is what PayForBody uses
            if (quote.State == DeliveryState.Ready || quote.State == DeliveryState.Scanning) { Delivery = quote; return; }
            if (!anyRefused) { refused = quote; anyRefused = true; }
        }
        Delivery = refused;
    }

    /// <summary>The ship holds this body: the tractor has it latched, a clamp holds it, or it is welded in a cargo bay.</summary>
    bool Holds(AsteroidBody body) => (Ship.Tether != null && Ship.Tether.LatchedBody == body) || (Ship.Beam != null && body != null && Ship.Beam.HeldBody == body) || BodyWeld.IsHeld(body);

    /// <summary>Lists the bodies whose centre of mass is inside the station's dock radius, and the nearest held body that isn't.</summary>
    void FindBodiesInRange()
    {
        nextScan = Time.time + deliveryScanInterval;
        scanned = Station;
        inRange.Clear();
        inRangeBodies.Clear();
        heldOutside = null;
        float nearest = float.PositiveInfinity;
        Vector3 shipAt = Ship.transform.position;
        foreach (AsteroidBody body in AsteroidBody.All)
        {
            if (body == null || !body.isActiveAndEnabled || !body.TryGetComponent(out Rigidbody rb)) continue;
            Vector3 centre = rb.worldCenterOfMass;
            if (Station.Contains(centre))
            {
                inRange.Add(body);
                inRangeBodies.Add(rb);
                continue;
            }
            float distance = Vector3.Distance(centre, shipAt);
            if (distance < nearest && Holds(body)) { nearest = distance; heldOutside = body; }
        }
    }

    /// <summary>Lets a body go cleanly before it is handed in: the tractor, the clamps or the bay let go of it and its Mass leaves the ship.</summary>
    void LetGo(AsteroidBody body)
    {
        Ship ship = Ship;
        if (ship.Tether != null && ship.Tether.LatchedBody == body) ship.Tether.Release("delivered");
        if (ship.Beam != null && ship.Beam.HeldBody == body) ship.Beam.Release("delivered");
        if (ship.Clamps != null) ship.Clamps.LetGo(body);
        if (ship.Bays != null) ship.Bays.LetGo(body);
    }

    /// <summary>
    /// What the Interact key does: opens the Crafting window's Cargo tab at the Trade station (to sell and buy there), delivers a body inside
    /// the dock radius at the Mining and Quest stations (with none to deliver, a Quest station opens its window: QuestPanel).
    /// Says why (through Notice and Refused) when it can't. Returns whether business was done.
    /// </summary>
    public bool TryInteract()
    {
        if (Ship == null) return false;
        Derelict wreck = Derelict.InReach(Ship.transform.position, out _);
        if (wreck != null)
        {
            bool looted = DerelictLooter.TryLoot(this, wreck, out string line);
            if (looted) { Notice?.Invoke(line); Save(); return true; }
            return Refuse(line);
        }
        switch (Dock)
        {
            case DockStatus.NoStation:
            case DockStatus.Far:
                return Refuse("No station in dock range");
            case DockStatus.TooFast:
                return Refuse($"Too fast to dock: slow below {Station.MaxDockSpeed:0} m/s");
        }
        if (Station.Kind == StationKind.Trade) { CraftingWindow.OpenCargo(); return true; }
        if (Station is ExchangeStation exchange) { ExchangePanel.Open(exchange); return true; }
        if (Station is QuestStation)
        {
            RefreshDelivery(true);
            if (Delivery.State != DeliveryState.Ready && Delivery.State != DeliveryState.Scanning) { QuestPanel.Open((QuestStation)Station); return true; }
        }
        if (Station is EngineSite && Delivery.State != DeliveryState.Ready) { EnginePanel.Open(); return true; }
        return TryDeliver();
    }

    bool Refuse(string message)
    {
        Notice?.Invoke(message);
        Refused?.Invoke();
        return false;
    }

    /// <summary>Sells everything in the piloted ship's cargo if a Trade station is in reach and the ship is slow enough; otherwise says why not.</summary>
    public bool TrySell()
    {
        switch (Dock)
        {
            case DockStatus.NoStation:
            case DockStatus.Far:
                return Refuse("No station in dock range");
            case DockStatus.TooFast:
                return Refuse($"Too fast to dock: slow below {Station.MaxDockSpeed:0} m/s");
        }
        if (!(Station is TradeStation trade)) return Refuse($"{Station.StationName} doesn't buy cargo: tow a body here instead");
        IMatterStore cargo = Ship != null ? Ship.Storage : null;
        if (cargo == null || cargo.IsEmpty) return Refuse("Storage is empty: nothing to sell");

        SaleReceipt receipt = trade.Sell(State, cargo);
        if (receipt.IsEmpty && receipt.PoolShort) return Refuse(receipt.ShortNote);
        LastSale = receipt;
        LastSaleTime = Time.time;
        Sold?.Invoke(receipt);
        if (receipt.PoolShort) Notice?.Invoke(receipt.ShortNote);
        return true;
    }

    /// <summary>Hands in the best body inside the dock radius (see RefreshDelivery) at the Mining or Quest station, if the ship is docked and the station accepts it.</summary>
    public bool TryDeliver()
    {
        if (Station == null || !Station.BuysBodies) return Refuse("This station doesn't take bodies");
        RefreshDelivery(true);
        switch (Delivery.State)
        {
            case DeliveryState.NoBody: return Refuse(Station.Kind == StationKind.Cargo ? "Bring a body into the green intake sphere" : "Bring a body inside the dock radius");
            case DeliveryState.BodyFar: return Refuse(Station.Kind == StationKind.Cargo ? $"Bring {Delivery.BodyName} into the green intake sphere first" : $"Bring {Delivery.BodyName} inside the dock radius first");
            case DeliveryState.Scanning: return Refuse("Scanning composition: wait a moment");
            case DeliveryState.Refused: return Refuse(Delivery.Message);
            case DeliveryState.Ready: break;
            default: return Refuse("No station in dock range");
        }

        AsteroidBody body = Delivery.Body;
        BodyReceipt receipt = Station.PayForBody(State, body, contents);
        if (receipt == null) return Refuse("The station won't take it");

        Station.OnBodyAccepted(body);
        LetGo(body);
        body.Remove($"delivered to {Station.StationName}");
        LastDelivery = receipt;
        LastDeliveryTime = Time.time;
        BodyDelivered?.Invoke(receipt);
        if (receipt.Kind == DeliveryKind.Quest) QuestCompleted?.Invoke(receipt);
        return true;
    }
}
