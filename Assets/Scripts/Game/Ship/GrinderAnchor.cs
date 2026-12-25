using UnityEngine;

/// <summary>
/// The grinder's anchor (AnchorRules): set from the Grinder part's panel, on every ship (it does nothing without a working grinder). Anchored,
/// the ship's thrusters and gyroscopes stay off (ShipFlight), it can't jump or warp, its grinder takes rock twice as fast, and its Rigidbody gets
/// heavy linear and angular drag, so light bumps barely move it and a spin dies quickly. It does not hold its place: a hard enough push still
/// moves it, as normal physics. The Rigidbody's own drag is put back exactly when the anchor lets go (released, grinder gone, docked, or the
/// component removed). The anchored state is saved with the ship (VesselRecord.Anchored).
/// </summary>
[DisallowMultipleComponent]
public sealed class GrinderAnchor : MonoBehaviour
{
    Ship ship;
    bool anchored, restored, dragged;
    float savedLinear, savedAngular;

    public bool Anchored => anchored;

    void Awake() => ship = GetComponent<Ship>();

    void OnDisable() => Release();
    void OnDestroy() => Release();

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
        else Release();
        if (ship != null) Juice.Anchored(ship, anchored);
        if (ship != null && ship.Record != null) ship.Record.Anchored = anchored;
        return true;
    }

    void Engage()
    {
        Rigidbody body = ship.Body;
        if (!dragged)
        {
            savedLinear = body.linearDamping;
            savedAngular = body.angularDamping;
            dragged = true;
        }
        body.linearDamping = AnchorRules.LinearDrag;
        body.angularDamping = AnchorRules.AngularDrag;
        anchored = true;
    }

    /// <summary>Lets go: the anchored flag off and the Rigidbody's own drag back.</summary>
    void Release()
    {
        anchored = false;
        if (!dragged) return;
        dragged = false;
        Rigidbody body = ship != null ? ship.Body : null;
        if (body == null) return;
        body.linearDamping = savedLinear;
        body.angularDamping = savedAngular;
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
            Release();
            if (ship.Record != null) ship.Record.Anchored = false;
        }
    }
}
