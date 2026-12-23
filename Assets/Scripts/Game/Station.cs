using System.Collections.Generic;
using UnityEngine;

/// <summary>How a ship stands to the nearest station.</summary>
public enum DockStatus { NoStation, Far, TooFast, Ready }

/// <summary>What a station does for the player.</summary>
public enum StationKind { Trade, Cargo, Quest, Exchange, Engine }

/// <summary>Whether a body inside the dock radius can be delivered at the nearest station right now, and for how much.</summary>
public enum DeliveryState
{
    /// <summary>Not at a station that takes bodies, or not docked yet.</summary>
    None,
    /// <summary>At a body station but no body is inside the dock radius.</summary>
    NoBody,
    /// <summary>No body is inside the dock radius, but the ship holds one (latched, clamped or in a bay) that is outside it.</summary>
    BodyFar,
    /// <summary>The body's composition isn't counted yet (or is being counted again).</summary>
    Scanning,
    /// <summary>The station won't take it (a quest it doesn't meet); Message says why.</summary>
    Refused,
    Ready,
}

/// <summary>What delivering a body at a station would do.</summary>
public struct DeliveryQuote
{
    public DeliveryState State;
    /// <summary>The body this quote is for: the one that would be handed in (Ready), or the one that was refused or is being scanned. Null for NoBody and BodyFar.</summary>
    public AsteroidBody Body;
    public string BodyName;
    public float Mass;
    public float Value;
    /// <summary>What the station would pay (when Ready).</summary>
    public int Credits;
    /// <summary>The reason when it isn't Ready.</summary>
    public string Message;
}

/// <summary>
/// A station: a place with a dock radius (inside it, below Max Dock Speed, the ship can do business) and a marker the HUD
/// points at. What the business is lives in the subclasses: TradeStation buys ground cargo, CargoStation buys whole bodies,
/// QuestStation pays for bodies that meet its request. The prefab keeps the look in a child called "Model", so a model can be
/// swapped without code; its Rigidbody is kinematic so asteroids can't shove it, and so ColliderBaker counts it as something
/// asteroids can touch (it only switches colliders on near Rigidbodies; static colliders aren't sources, see Voxelica Stardust
/// Edits.md 2.13). The model's own colliders stop a towed body going through.
/// </summary>
public abstract class Station : MonoBehaviour
{
    static readonly List<Station> all = new List<Station>();
    public static IReadOnlyList<Station> All => all;

    [SerializeField] string stationName = "Station";
    [Tooltip("Distance from the marker point inside which the ship can dock, in metres.")]
    [SerializeField, Min(1f)] float dockRadius = 60f;
    [Tooltip("Fastest the ship may be going to do business, in m/s.")]
    [SerializeField, Min(0.1f)] float maxDockSpeed = 8f;
    [Tooltip("What the HUD marker and the distance are measured to. Empty: this object.")]
    [SerializeField] Transform marker;
    [Tooltip("Colour of the HUD marker, pointer and label.")]
    [SerializeField] Color markerColor = new Color(0.5f, 0.89f, 1f);

    public abstract StationKind Kind { get; }
    /// <summary>The name on screen.</summary>
    public string StationName => StationNames.Shown(stationName);
    /// <summary>Renames the station (a generated one gets its name from the layout).</summary>
    public void SetName(string value) { if (!string.IsNullOrEmpty(value)) stationName = value; }
    long generatedId;
    /// <summary>The layout id of a generated station (StationLayout), 0 for a hand-placed home station. Setting it lets the station set itself up for that id.</summary>
    public long GeneratedId { get => generatedId; set { generatedId = value; OnGeneratedIdSet(); } }
    /// <summary>The id was set: a subclass can start fresh for this station (a Quest station seeds its requests from it).</summary>
    protected virtual void OnGeneratedIdSet() { }
    public float DockRadius { get => dockRadius; set => dockRadius = Mathf.Max(1f, value); }
    public float MaxDockSpeed => maxDockSpeed;
    public Color MarkerColor => markerColor;
    /// <summary>For a station made in code, with no prefab to set it on.</summary>
    public void SetMarkerColor(Color color) => markerColor = color;
    public Vector3 MarkerPosition => marker != null ? marker.position : transform.position;
    /// <summary>True for the stations that take whole bodies.</summary>
    public virtual bool BuysBodies => false;
    /// <summary>This station's key in StationBook and JobLog: "g" + its layout id, or "h:" + its name for a home station (the name saves know it by, StationNames).</summary>
    public string StationKey => StationBook.StationKey(GeneratedId, StationNames.Saved(stationName));

    protected virtual void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    protected virtual void OnDisable() => all.Remove(this);

    /// <summary>Whether a ship at this place and speed could do business here.</summary>
    public DockStatus Evaluate(Vector3 shipPosition, float shipSpeed, out float distance)
    {
        distance = Vector3.Distance(shipPosition, MarkerPosition);
        if (distance > dockRadius) return DockStatus.Far;
        return shipSpeed > maxDockSpeed ? DockStatus.TooFast : DockStatus.Ready;
    }

    /// <summary>Whether a point (a body's centre of mass) is inside the dock radius. That is all it takes for a body to count as delivered-able here, held or not.</summary>
    public virtual bool Contains(Vector3 point) => (point - MarkerPosition).sqrMagnitude <= dockRadius * dockRadius;

    /// <summary>What this station would pay for a body (stations that don't take bodies return State None). Fills Contents.</summary>
    public virtual DeliveryQuote QuoteBody(AsteroidBody body, BodyContents contents) => default;

    /// <summary>Pays for a body that was quoted Ready: credits the player and returns the receipt. Null if it doesn't take bodies.</summary>
    public virtual BodyReceipt PayForBody(PlayerState state, AsteroidBody body, BodyContents contents) => null;

    /// <summary>The body was paid for and is about to be removed (the tractor and clamps have not let go yet): a station can show what becomes of it.</summary>
    public virtual void OnBodyAccepted(AsteroidBody body) { }

    public static Station Nearest(Vector3 from, out float distance)
    {
        Station best = null;
        distance = float.PositiveInfinity;
        foreach (Station s in all)
        {
            float d = Vector3.Distance(from, s.MarkerPosition);
            if (d < distance) { distance = d; best = s; }
        }
        return best;
    }

    /// <summary>The first station of a kind, or null.</summary>
    public static T First<T>() where T : Station
    {
        foreach (Station s in all) if (s is T t) return t;
        return null;
    }

    /// <summary>Common start of a quote: reads the body's ledger, or says it's still being scanned.</summary>
    protected static DeliveryQuote Begin(AsteroidBody body, BodyContents contents)
    {
        var quote = new DeliveryQuote { State = DeliveryState.Ready };
        if (body == null) { quote.State = DeliveryState.NoBody; return quote; }
        quote.Body = body;
        quote.BodyName = body.name;
        bool ready = BodyLedger.Read(body, contents);
        quote.Mass = contents.TotalMass;
        quote.Value = contents.Value;
        if (!ready) { quote.State = DeliveryState.Scanning; quote.Message = "Scanning composition..."; }
        return quote;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = markerColor;
        Gizmos.DrawWireSphere(MarkerPosition, dockRadius);
    }
}

/// <summary>Reads a body's ledger (what it's made of, counted by AsteroidBody) into BodyContents.</summary>
public static class BodyLedger
{
    /// <summary>Fills Contents from the body's slots. Returns false while the composition isn't counted yet or is being counted again (the numbers may be stale).</summary>
    public static bool Read(AsteroidBody body, BodyContents contents)
    {
        contents.Clear();
        if (body == null) return false;
        if (!body.HasComposition) return false;
        int slots = Mathf.Min(body.SlotCount, AsteroidOres.MaxSlots);
        for (int i = 0; i < slots; i++) contents.Add(body.SlotMatter(i), body.SlotMass(i));
        return !body.Recounting;
    }
}
