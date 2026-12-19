using UnityEngine;

/// <summary>
/// Turns the ship the player flies to face a galactic point, with no thrust, then holds that facing. It supplies only the turn (ShipFlight.TurnOverride,
/// the way a fleet autopilot's turn rates are worked out); the translation stays whatever the keys and flight assist make it. It stops when the player
/// steers (arrows, mouse steer, roll), on Stop(), or when this ship is no longer the one flown. The target is a GalacticPosition and the direction is
/// worked out afresh every physics step from doubles, so a floating-origin shift or a hyperdrive jump changes nothing here. Added to the ship on demand.
/// </summary>
[DefaultExecutionOrder(-50)] // its FixedUpdate runs before ShipFlight's, so the turn is ready when the gyroscopes are driven
[RequireComponent(typeof(ShipFlight))]
public sealed class ShipAlign : MonoBehaviour
{
    ShipFlight flight;
    Rigidbody body;
    ShipAssembly assembly;
    Ship ship;
    bool active;

    /// <summary>The ship's align controller (added when missing); null for null or a ship without flight.</summary>
    public static ShipAlign For(Ship ship)
    {
        if (ship == null || ship.GetComponent<ShipFlight>() == null) return null;
        ShipAlign a = ship.GetComponent<ShipAlign>();
        return a != null ? a : ship.gameObject.AddComponent<ShipAlign>();
    }

    public bool IsActive => active;
    public GalacticPosition Target { get; private set; }
    /// <summary>Degrees between the ship's nose and the target (0 when not aligning).</summary>
    public float AngleLeftDegrees { get; private set; }

    void Awake()
    {
        flight = GetComponent<ShipFlight>();
        body = GetComponent<Rigidbody>();
        assembly = GetComponent<ShipAssembly>();
        ship = GetComponent<Ship>();
    }

    /// <summary>Start turning toward the point and hold the facing there. Only the ship the player flies; others ignore it.</summary>
    public void Begin(GalacticPosition target)
    {
        if (ship != null && !ship.IsPiloted) return;
        Target = target;
        active = true;
        AngleLeftDegrees = AlignMath.AngleDegrees(LocalDirection());
    }

    public void Stop()
    {
        active = false;
        AngleLeftDegrees = 0f;
        if (flight != null) flight.TurnOverride = null;
    }

    void OnDisable() => Stop();

    /// <summary>Direction to the target in the ship's own axes (from doubles, exact however far).</summary>
    Vec3 LocalDirection()
    {
        Vector3 world = WorldOrigin.ToVector3(Target - WorldOrigin.ToGalactic(body.worldCenterOfMass));
        return (Quaternion.Inverse(body.rotation) * world).ToVec3();
    }

    void FixedUpdate()
    {
        if (!active) return;
        ShipStats stats = assembly != null ? assembly.Stats : null;
        if (stats == null || (ship != null && !ship.IsPiloted)) { Stop(); return; }
        Vec3 dir = LocalDirection();
        AngleLeftDegrees = AlignMath.AngleDegrees(dir);
        var alpha = new Vec3(stats.MaxAngularAcceleration(0), stats.MaxAngularAcceleration(1), stats.MaxAngularAcceleration(2));
        Vec3 rates = AutopilotMath.TurnRates(AlignMath.FaceError(dir), alpha, AlignMath.MaxRate);
        flight.TurnOverride = rates.ToVector3();
    }

    // After every Update (ShipFlight has read the keys by now): the player steering, or another ship flown, ends it.
    void LateUpdate()
    {
        if (!active) return;
        if ((ship != null && !ship.IsPiloted) || flight.TurnInput.magnitude > 0.01f) Stop();
    }
}
