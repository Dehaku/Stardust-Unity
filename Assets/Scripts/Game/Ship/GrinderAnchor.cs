using UnityEngine;

/// <summary>
/// The grinder's anchor (AnchorRules): set from the Grinder part's panel, on every ship (it does nothing without a working grinder). Anchored,
/// the ship holds its galactic spot and facing: each physics step its velocity is set to what brings it back (a knock from a rock is undone,
/// and the spot is a GalacticPosition, so an origin shift doesn't move it), its thrusters and gyroscopes stay off (ShipFlight), it can't jump
/// or warp, and its grinder takes rock twice as fast. The anchored state is saved with the ship (VesselRecord.Anchored).
/// </summary>
[DisallowMultipleComponent]
public sealed class GrinderAnchor : MonoBehaviour
{
    Ship ship;
    bool anchored, restored;
    GalacticPosition spot;
    Quaternion facing;

    public bool Anchored => anchored;

    void Awake() => ship = GetComponent<Ship>();

    bool HasGrinder => ship != null && ship.Grinder != null && ship.Grinder.enabled;
    bool Jumping => ship != null && ((ship.Hyper != null && ship.Hyper.Running) || (ship.Warp != null && ship.Warp.Active));

    /// <summary>Why it can't anchor now; null when it can (or is anchored).</summary>
    public string Refusal()
    {
        if (anchored) return null;
        Rigidbody body = ship != null ? ship.Body : null;
        if (body == null) return "No ship";
        return AnchorRules.Refusal(HasGrinder, ship.Docked, Jumping, body.linearVelocity.magnitude, body.angularVelocity.magnitude);
    }

    /// <summary>Anchors the ship where it is, or releases it. False (with the reason) when it can't anchor now.</summary>
    public bool Set(bool on, out string why)
    {
        why = null;
        if (on == anchored) return true;
        if (on)
        {
            why = Refusal();
            if (why != null) return false;
            Engage();
        }
        else anchored = false;
        if (ship != null && ship.Record != null) ship.Record.Anchored = anchored;
        return true;
    }

    void Engage()
    {
        Rigidbody body = ship.Body;
        spot = WorldOrigin.ToGalactic(body.position);
        facing = body.rotation;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        anchored = true;
    }

    void FixedUpdate()
    {
        if (ship == null || ship.Body == null) return;
        if (!restored && ship.Record != null)
        {
            restored = true;
            if (ship.Record.Anchored && !anchored)
            {
                if (HasGrinder && !ship.Docked) Engage();
                else ship.Record.Anchored = false;
            }
        }
        if (!anchored) return;
        if (!HasGrinder || ship.Docked || ship.Body.isKinematic)
        {
            // the grinder was taken off (or is off for good), or the ship was docked to another: the anchor lets go
            anchored = false;
            if (ship.Record != null) ship.Record.Anchored = false;
            return;
        }
        Rigidbody body = ship.Body;
        float dt = Time.fixedDeltaTime;
        Vector3 offset = WorldOrigin.ToUnity(spot) - body.position;
        body.linearVelocity = AnchorRules.Correction(offset.ToVec3(), dt).ToVector3();
        Quaternion turn = facing * Quaternion.Inverse(body.rotation);
        turn.ToAngleAxis(out float degrees, out Vector3 axis);
        if (degrees > 180f) degrees -= 360f;
        Vector3 spin = float.IsFinite(axis.x) && Mathf.Abs(degrees) > 1e-3f ? axis * (degrees * Mathf.Deg2Rad / dt) : Vector3.zero;
        body.angularVelocity = Vector3.ClampMagnitude(spin, 1f);
    }
}
