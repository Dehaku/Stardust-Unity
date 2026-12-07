using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The player's ship (the grinder with flight controls and a tractor): owns the session's PlayerState (credits and
/// storage), plugs the storage into the grinder, finds the nearest station, and does the station's business when Interact
/// is pressed: sells the cargo at the Trade station, delivers the latched body at the Cargo and Quest stations. HUD, audio
/// and the stations read from here. In build mode at a Trade station, Buy and Sell trade the selected part.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerShip : MonoBehaviour
{
    public static PlayerShip Active { get; private set; }

    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls). Interact sells or delivers at a station. Empty: the T key by raw polling.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Session")]
    [Tooltip("Storage capacity in Mass for a ship with no ShipAssembly. With one, the ship's storage bays set it (500 each).")]
    [SerializeField, Min(1f)] float storageCapacity = ShipStorage.DefaultCapacity;
    [SerializeField, Min(0)] int startingCredits = Economy.StartingCredits;
    [Tooltip("Where creative mode starts: parts are free and build at once (no part inventory is used) and the shop is closed. I toggles it in build mode, and a save file remembers the choice.")]
    [SerializeField] bool creative;
    [Tooltip("Save credits, cargo, the part inventory and creative mode to the save file, and load them at Play.")]
    [SerializeField] bool persist = true;
    [SerializeField] string saveFile = "player_state.json";

    /// <summary>Creative mode is on: parts are free and unlimited, placing and removing are instant, and the part shop is closed.</summary>
    public bool Creative => State != null ? State.Creative : creative;
    public string SavePath => Path.Combine(Application.persistentDataPath, saveFile);

    public PlayerState State { get; private set; }
    public Rigidbody Body { get; private set; }
    public Grinder Grinder { get; private set; }
    public ShipFlight Pilot { get; private set; }
    public ShipAssembly Assembly { get; private set; }
    public ShipBuildMode Build { get; private set; }
    public TractorBeam Tractor { get; private set; }

    /// <summary>The nearest station, its distance, and whether the ship can do business there.</summary>
    public Station Station { get; private set; }
    public float StationDistance { get; private set; } = float.PositiveInfinity;
    public DockStatus Dock { get; private set; }
    public float Speed => Body != null ? Body.linearVelocity.magnitude : 0f;

    /// <summary>What delivering the latched body at the nearest station would do (State None away from the Cargo and Quest stations).</summary>
    public DeliveryQuote Delivery { get; private set; }

    public SaleReceipt LastSale { get; private set; }
    public float LastSaleTime { get; private set; } = -1000f;
    public BodyReceipt LastDelivery { get; private set; }
    public float LastDeliveryTime { get; private set; } = -1000f;

    /// <summary>A sale went through (not raised for an empty bay).</summary>
    public event Action<SaleReceipt> Sold;
    /// <summary>A body was delivered at the Cargo or Quest station.</summary>
    public event Action<BodyReceipt> BodyDelivered;
    /// <summary>A body was delivered for a Quest (raised after BodyDelivered).</summary>
    public event Action<BodyReceipt> QuestCompleted;
    /// <summary>The storage has just filled up.</summary>
    public event Action StorageFilled;
    /// <summary>The ship has just come into dock range at a safe speed.</summary>
    public event Action DockReady;
    /// <summary>A short message for the HUD (a refused sale, for one).</summary>
    public event Action<string> Notice;
    /// <summary>An Interact was refused (too fast, nothing to sell, a quest not met...). The reason went out through Notice.</summary>
    public event Action Refused;

    ShipControls actions;
    InputAction interact;
    ShipControls buildActions;
    InputAction buy, sell;
    bool wasFull;
    DockStatus lastDock;
    readonly BodyContents contents = new BodyContents();

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        Grinder = GetComponent<Grinder>();
        Pilot = GetComponent<ShipFlight>();
        Assembly = GetComponent<ShipAssembly>();
        Build = GetComponent<ShipBuildMode>();
        Tractor = GetComponent<TractorBeam>();
        State = new PlayerState(storageCapacity, startingCredits, Body.mass);
        if (Grinder != null) Grinder.Sink = State.Storage;
        State.Creative = creative;
        if (!Load()) State.GiveStarterMatter();
        ApplyCreative();
        ApplyParts();
    }

    /// <summary>Turns creative mode on or off (saved): the ship draws on no part inventory and builds at once while it is on. The inventory is untouched.</summary>
    public void SetCreative(bool on)
    {
        State.Creative = on;
        ApplyCreative();
        Save();
    }

    /// <summary>Flips creative mode and says so (in build mode, I).</summary>
    public void ToggleCreative()
    {
        SetCreative(!Creative);
        if (Assembly != null) Assembly.Announce(Creative ? "Creative mode on: parts are free and build instantly" : "Creative mode off");
    }

    /// <summary>The ship's Supply and instant building follow the creative flag: no Supply (free, unlimited) and no drones while it is on.</summary>
    void ApplyCreative()
    {
        if (Assembly == null) return;
        Assembly.Supply = Creative ? null : State.Parts;
        Assembly.Instant = Creative;
    }

    void Start() => ApplyParts();

    void OnEnable()
    {
        Active = this;
        if (Tractor != null) Tractor.Notice += OnTractorNotice;
        if (Assembly != null) { Assembly.Changed += ApplyParts; Assembly.WasReset += OnShipReset; }
        State.Parts.Changed += Save;
        State.Crafting.Changed += Save;
        Sold += OnSaleDone;
        BodyDelivered += OnDeliveryDone;
        if (controls == null) return;
        actions = new ShipControls(controls, actionMap);
        interact = actions["Interact"];
        actions.Enable();
        buildActions = new ShipControls(controls, "Build");
        buy = buildActions["Buy"];
        sell = buildActions["Sell"];
        buildActions.Enable();
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        if (Tractor != null) Tractor.Notice -= OnTractorNotice;
        if (Assembly != null) { Assembly.Changed -= ApplyParts; Assembly.WasReset -= OnShipReset; }
        State.Parts.Changed -= Save;
        State.Crafting.Changed -= Save;
        Sold -= OnSaleDone;
        BodyDelivered -= OnDeliveryDone;
        Save();
        actions?.Dispose();
        actions = null;
        buildActions?.Dispose();
        buildActions = null;
        interact = null;
        buy = null;
        sell = null;
    }

    void OnSaleDone(SaleReceipt receipt) => Save();
    void OnDeliveryDone(BodyReceipt receipt) => Save();

    /// <summary>The ship went back to the starter ship: that is a new game too (starting credits and propellant, no other cargo, no parts, default crafting settings).</summary>
    void OnShipReset()
    {
        State.NewGame();
        State.GiveStarterMatter();
        Save();
    }

    /// <summary>Loads the saved game, if there is one. False when there was none (a new game), or it couldn't be read.</summary>
    bool Load()
    {
        if (!persist) return false;
        try
        {
            if (!File.Exists(SavePath)) return false;
            State.Apply(JsonUtility.FromJson<PlayerSaveData>(File.ReadAllText(SavePath)));
            return true;
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't read the saved game ({SavePath}): {e.Message}"); }
        return false;
    }

    void Save()
    {
        if (!persist || State == null) return;
        try { File.WriteAllText(SavePath, JsonUtility.ToJson(State.ToData(), true)); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't save the game: {e.Message}"); }
    }

    /// <summary>Whether the ship is docked at a Trade station (in range and slow enough), which opens the part shop.</summary>
    public bool CanTradeParts => !Creative && Station is TradeStation && Dock == DockStatus.Ready;

    /// <summary>Why the part shop is closed, or null when it is open.</summary>
    string ShopClosedReason() => Creative ? "Creative mode: parts are free" : DockReason("buy or sell parts");

    /// <summary>Whether the ship is docked at a Trade station (in range and slow enough), which lets it buy Propellant and elements.</summary>
    public bool CanBuyMatter => Station is TradeStation && Dock == DockStatus.Ready;

    /// <summary>Why Propellant and elements can't be bought now (not docked at a Trade station, or too fast), or null when they can.</summary>
    public string MatterShopClosedReason => DockReason("buy matter");

    /// <summary>Why the ship can't trade at a station now (not docked at a Trade station, or too fast), or null when it can.</summary>
    string DockReason(string what)
    {
        if (!(Station is TradeStation) || Dock == DockStatus.NoStation || Dock == DockStatus.Far) return $"Dock at a Trade station to {what}";
        if (Dock == DockStatus.TooFast) return $"Too fast to dock: slow below {Station.MaxDockSpeed:0} m/s";
        return null;
    }

    /// <summary>Buys one of the part for full price at the docked Trade station. Says why (Notice, Refused) when it can't.</summary>
    public bool TryBuyPart(PartKind kind)
    {
        string closed = ShopClosedReason();
        if (closed != null) return Refuse(closed);
        PartDef def = PartDef.Of(kind);
        int price = PartShop.BuyPrice(kind);
        if (PartShop.Buy(State, kind) != ShopResult.Ok) return Refuse($"Can't afford {def.Name}: {price:N0} cr (have {State.Credits:N0})");
        Notice?.Invoke($"Bought {def.Name} -{price:N0} cr");
        Save();
        return true;
    }

    /// <summary>Sells one owned part back at the docked Trade station's buy rate. Says why when it can't.</summary>
    public bool TrySellPart(PartKind kind)
    {
        string closed = ShopClosedReason();
        if (closed != null) return Refuse(closed);
        PartDef def = PartDef.Of(kind);
        int value = PartShop.SellValue(kind, ((TradeStation)Station).BuyRate);
        if (PartShop.Sell(State, kind, ((TradeStation)Station).BuyRate) != ShopResult.Ok) return Refuse($"No {def.Name} in the inventory to sell");
        Notice?.Invoke($"Sold {def.Name} +{value:N0} cr");
        Save();
        return true;
    }

    /// <summary>
    /// Buys Mass of Propellant or an element at the docked Trade station, at its price times the markup (as much as the cargo has room
    /// for). Says why (Notice, Refused) when it can't.
    /// </summary>
    public bool TryBuyMatter(Matter matter, float mass)
    {
        string closed = MatterShopClosedReason;
        if (closed != null) return Refuse(closed);
        string name = MatterInfo.DisplayName(matter);
        float markup = ((TradeStation)Station).MatterMarkup;
        switch (MatterShop.Buy(State, matter, mass, out float bought, markup))
        {
            case ShopResult.NotForSale: return Refuse($"The station doesn't sell {name}");
            case ShopResult.NoRoom: return Refuse("No room in the cargo hold");
            case ShopResult.CannotAfford: return Refuse($"Can't afford {name}: {MatterShop.Cost(matter, Math.Min(mass, State.Storage.Free), markup):N0} cr (have {State.Credits:N0})");
        }
        Notice?.Invoke($"Bought {bought:0} {name} -{MatterShop.Cost(matter, bought, markup):N0} cr");
        Save();
        return true;
    }

    void OnTractorNotice(string message) => Notice?.Invoke(message);

    /// <summary>The ship's parts changed: the storage bays set the capacity (no bay, no room: the grinder can't harvest).</summary>
    void ApplyParts()
    {
        if (Assembly == null || Assembly.Stats == null || State == null) return;
        State.Storage.Capacity = Assembly.Stats.StorageCapacity;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.PlayerShip.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        State.HullMass = Body.mass;

        Station = Station.Nearest(transform.position, out float distance);
        StationDistance = distance;
        Dock = Station != null ? Station.Evaluate(transform.position, Speed, out _) : DockStatus.NoStation;
        if (Dock == DockStatus.Ready && lastDock != DockStatus.Ready) DockReady?.Invoke();
        lastDock = Dock;
        RefreshDelivery();

        bool full = State.Storage.IsFull;
        if (full && !wasFull) StorageFilled?.Invoke();
        wasFull = full;

        bool pressed = interact != null ? interact.WasPressedThisFrame() : Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
        bool building = Build != null && Build.Active;
        if (pressed && !building) TryInteract(); // T tips the build ghost in build mode
        if (building && buy != null)
        {
            if (buy.WasPressedThisFrame()) TryBuyPart(Build.Selected);
            if (sell.WasPressedThisFrame()) TrySellPart(Build.Selected);
        }
    }

    /// <summary>Works out what delivering the latched body here would do (the Cargo and Quest stations only).</summary>
    void RefreshDelivery()
    {
        Delivery = default;
        if (Station == null || !Station.BuysBodies || Dock == DockStatus.NoStation || Dock == DockStatus.Far) return;
        AsteroidBody body = Tractor != null ? Tractor.LatchedBody : null;
        if (body == null) { Delivery = new DeliveryQuote { State = DeliveryState.NoBody }; return; }
        Rigidbody rb = body.GetComponent<Rigidbody>();
        Vector3 centre = rb != null ? rb.worldCenterOfMass : body.transform.position;
        if (!Station.Contains(centre))
        {
            Delivery = new DeliveryQuote { State = DeliveryState.BodyFar, BodyName = body.name, Mass = body.VisibleMass };
            return;
        }
        Delivery = Station.QuoteBody(body, contents);
    }

    /// <summary>
    /// What the Interact key does: sells the cargo at the Trade station, delivers the latched body at the Cargo and Quest
    /// stations. Says why (through Notice and Refused) when it can't. Returns whether business was done.
    /// </summary>
    public bool TryInteract()
    {
        switch (Dock)
        {
            case DockStatus.NoStation:
            case DockStatus.Far:
                return Refuse("No station in dock range");
            case DockStatus.TooFast:
                return Refuse($"Too fast to dock: slow below {Station.MaxDockSpeed:0} m/s");
        }
        return Station.Kind == StationKind.Trade ? TrySell() : TryDeliver();
    }

    bool Refuse(string message)
    {
        Notice?.Invoke(message);
        Refused?.Invoke();
        return false;
    }

    /// <summary>Sells everything if a Trade station is in reach and the ship is slow enough; otherwise says why not.</summary>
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
        if (State.Storage.IsEmpty) return Refuse("Storage is empty: nothing to sell");

        SaleReceipt receipt = trade.Sell(State);
        LastSale = receipt;
        LastSaleTime = Time.time;
        Sold?.Invoke(receipt);
        return true;
    }

    /// <summary>Hands the latched body in at the Cargo or Quest station, if it's docked, the body is inside the radius and it's accepted.</summary>
    public bool TryDeliver()
    {
        if (Station == null || !Station.BuysBodies) return Refuse("This station doesn't take bodies");
        RefreshDelivery();
        switch (Delivery.State)
        {
            case DeliveryState.NoBody: return Refuse("Latch a body with the tractor (F) and tow it into the dock radius");
            case DeliveryState.BodyFar: return Refuse($"Tow {Delivery.BodyName} inside the dock radius first");
            case DeliveryState.Scanning: return Refuse("Scanning composition: wait a moment");
            case DeliveryState.Refused: return Refuse(Delivery.Message);
            case DeliveryState.Ready: break;
            default: return Refuse("No station in dock range");
        }

        AsteroidBody body = Tractor.LatchedBody;
        BodyReceipt receipt = Station.PayForBody(State, body, contents);
        if (receipt == null) return Refuse("The station won't take it");

        Tractor.Release("delivered");
        body.Remove($"delivered to {Station.StationName}");
        LastDelivery = receipt;
        LastDeliveryTime = Time.time;
        BodyDelivered?.Invoke(receipt);
        if (receipt.Kind == DeliveryKind.Quest) QuestCompleted?.Invoke(receipt);
        return true;
    }
}
