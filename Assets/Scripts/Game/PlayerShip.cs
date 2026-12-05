using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The player's ship (the grinder with flight controls): owns the session's PlayerState (credits and storage), plugs the
/// storage into the grinder, finds the nearest station, and sells when Interact is pressed. HUD, audio and the station
/// read from here. Nothing is saved yet; PlayerState is plain C# so a save can be added later.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerShip : MonoBehaviour
{
    public static PlayerShip Active { get; private set; }

    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls). Interact sells at a station. Empty: the T key by raw polling.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Session")]
    [Tooltip("Storage bay capacity in Mass. A placeholder: the design doesn't give one yet.")]
    [SerializeField, Min(1f)] float storageCapacity = ShipStorage.DefaultCapacity;
    [SerializeField, Min(0)] int startingCredits = Economy.StartingCredits;

    public PlayerState State { get; private set; }
    public Rigidbody Body { get; private set; }
    public Grinder Grinder { get; private set; }
    public GrinderPilot Pilot { get; private set; }

    /// <summary>The nearest station, its distance, and whether the ship can sell there.</summary>
    public TradeStation Station { get; private set; }
    public float StationDistance { get; private set; } = float.PositiveInfinity;
    public DockStatus Dock { get; private set; }
    public float Speed => Body != null ? Body.linearVelocity.magnitude : 0f;

    public SaleReceipt LastSale { get; private set; }
    public float LastSaleTime { get; private set; } = -1000f;

    /// <summary>A sale went through (not raised for an empty bay).</summary>
    public event Action<SaleReceipt> Sold;
    /// <summary>The storage has just filled up.</summary>
    public event Action StorageFilled;
    /// <summary>The ship has just come into dock range at a safe speed.</summary>
    public event Action DockReady;
    /// <summary>A short message for the HUD (a refused sale, for one).</summary>
    public event Action<string> Notice;

    ShipControls actions;
    InputAction interact;
    bool wasFull;
    DockStatus lastDock;

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        Grinder = GetComponent<Grinder>();
        Pilot = GetComponent<GrinderPilot>();
        State = new PlayerState(storageCapacity, startingCredits, Body.mass);
        if (Grinder != null) Grinder.Sink = State.Storage;
    }

    void OnEnable()
    {
        Active = this;
        if (controls == null) return;
        actions = new ShipControls(controls, actionMap);
        interact = actions["Interact"];
        actions.Enable();
    }

    void OnDisable()
    {
        if (Active == this) Active = null;
        actions?.Dispose();
        actions = null;
        interact = null;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.PlayerShip.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        State.HullMass = Body.mass;

        Station = TradeStation.Nearest(transform.position, out float distance);
        StationDistance = distance;
        Dock = Station != null ? Station.Evaluate(transform.position, Speed, out _) : DockStatus.NoStation;
        if (Dock == DockStatus.Ready && lastDock != DockStatus.Ready) DockReady?.Invoke();
        lastDock = Dock;

        bool full = State.Storage.IsFull;
        if (full && !wasFull) StorageFilled?.Invoke();
        wasFull = full;

        bool pressed = interact != null ? interact.WasPressedThisFrame() : Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
        if (pressed) TrySell();
    }

    /// <summary>Sells everything if a station is in reach and the ship is slow enough; otherwise says why not.</summary>
    public bool TrySell()
    {
        switch (Dock)
        {
            case DockStatus.NoStation:
            case DockStatus.Far:
                Notice?.Invoke("No station in dock range");
                return false;
            case DockStatus.TooFast:
                Notice?.Invoke($"Too fast to dock: slow below {Station.MaxDockSpeed:0} m/s");
                return false;
        }
        if (State.Storage.IsEmpty) { Notice?.Invoke("Storage is empty: nothing to sell"); return false; }

        SaleReceipt receipt = Station.Sell(State);
        LastSale = receipt;
        LastSaleTime = Time.time;
        Sold?.Invoke(receipt);
        return true;
    }
}
