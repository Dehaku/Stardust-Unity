using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The player's ship (the grinder with flight controls and a tractor): owns the session's PlayerState (credits and
/// storage), plugs the storage into the grinder, finds the nearest station, and does the station's business when Interact
/// is pressed: sells the cargo at the Trade station, delivers the latched body at the Cargo and Quest stations. HUD, audio
/// and the stations read from here. Nothing is saved yet; PlayerState is plain C# so a save can be added later.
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
        ApplyParts();
    }

    void Start() => ApplyParts();

    void OnEnable()
    {
        Active = this;
        if (Tractor != null) Tractor.Notice += OnTractorNotice;
        if (Assembly != null) Assembly.Changed += ApplyParts;
        if (controls == null) return;
        actions = new ShipControls(controls, actionMap);
        interact = actions["Interact"];
        actions.Enable();
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        if (Tractor != null) Tractor.Notice -= OnTractorNotice;
        if (Assembly != null) Assembly.Changed -= ApplyParts;
        actions?.Dispose();
        actions = null;
        interact = null;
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
        if (pressed && !(Build != null && Build.Active)) TryInteract(); // T tips the build ghost in build mode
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
