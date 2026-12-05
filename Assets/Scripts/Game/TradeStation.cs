using System.Collections.Generic;
using UnityEngine;

/// <summary>How a ship stands to the nearest station.</summary>
public enum DockStatus { NoStation, Far, TooFast, Ready }

/// <summary>
/// A station that buys matter. Inside Dock Radius and below Max Dock Speed, the ship can sell everything in its storage
/// (PlayerShip reads the key). The prefab keeps the look in a child called "Model", so a model can be swapped without code;
/// its Rigidbody is kinematic so asteroids can't shove it, and so ColliderBaker counts it as something asteroids can touch
/// (it only switches colliders on near Rigidbodies; static colliders aren't sources, see Voxelica Stardust Edits.md 2.13).
/// </summary>
public class TradeStation : MonoBehaviour
{
    static readonly List<TradeStation> all = new List<TradeStation>();
    public static IReadOnlyList<TradeStation> All => all;

    [SerializeField] string stationName = "Trade Station";
    [Tooltip("Distance from the marker point inside which the ship can dock, in metres.")]
    [SerializeField, Min(1f)] float dockRadius = 60f;
    [Tooltip("Fastest the ship may be going to sell, in m/s.")]
    [SerializeField, Min(0.1f)] float maxDockSpeed = 8f;
    [Tooltip("Share of the price the station pays.")]
    [SerializeField, Range(0.1f, 1.5f)] float buyRate = Economy.StationBuyRate;
    [Tooltip("What the HUD marker and the distance are measured to. Empty: this object.")]
    [SerializeField] Transform marker;

    public string StationName => stationName;
    public float DockRadius { get => dockRadius; set => dockRadius = Mathf.Max(1f, value); }
    public float MaxDockSpeed => maxDockSpeed;
    public float BuyRate => buyRate;
    public Vector3 MarkerPosition => marker != null ? marker.position : transform.position;

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    /// <summary>Whether a ship at this place and speed could sell here.</summary>
    public DockStatus Evaluate(Vector3 shipPosition, float shipSpeed, out float distance)
    {
        distance = Vector3.Distance(shipPosition, MarkerPosition);
        if (distance > dockRadius) return DockStatus.Far;
        return shipSpeed > maxDockSpeed ? DockStatus.TooFast : DockStatus.Ready;
    }

    /// <summary>Sells everything in the player's storage at this station's rate.</summary>
    public SaleReceipt Sell(PlayerState state) => state.SellAll(buyRate);

    public static TradeStation Nearest(Vector3 from, out float distance)
    {
        TradeStation best = null;
        distance = float.PositiveInfinity;
        foreach (TradeStation s in all)
        {
            float d = Vector3.Distance(from, s.MarkerPosition);
            if (d < distance) { distance = d; best = s; }
        }
        return best;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
        Gizmos.DrawWireSphere(MarkerPosition, dockRadius);
    }
}
