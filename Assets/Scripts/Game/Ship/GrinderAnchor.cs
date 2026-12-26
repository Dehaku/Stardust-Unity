using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The grinder's anchor (AnchorRules): set from the Grinder part's panel, on every ship, flown or not, docked or not (it does nothing without a working
/// grinder). Anchored, its grinder takes rock twice as fast and its whole docked group is held: no ship of it uses its thrusters or gyroscopes
/// (ShipFlight), jumps or warps (Holds), and the body that carries the group gets heavy linear and angular drag, so light bumps barely move it and a
/// spin dies quickly. It does not hold its place: a hard enough push still moves it, as normal physics. The drag is taken off the speed here each step,
/// not set on the Rigidbody: which body carries the group changes as ships dock, undock and are piloted. Undocked, the anchor stays with the grinder's
/// ship and the others are free. The anchored state is saved with the ship (VesselRecord.Anchored).
/// </summary>
[DisallowMultipleComponent]
public sealed class GrinderAnchor : MonoBehaviour
{
    static readonly List<GrinderAnchor> anchors = new List<GrinderAnchor>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => anchors.Clear();

    Ship ship;
    bool anchored, restored;

    public bool Anchored => anchored;

    /// <summary>A grinder of this ship, or of a ship docked to it, is anchored: it can't fly, turn or jump.</summary>
    public static bool Holds(Ship ship) => ship != null && First(ship) != null;

    /// <summary>Lets go of every anchor in this ship's docked group.</summary>
    public static void ReleaseGroup(Ship ship)
    {
        for (GrinderAnchor a = First(ship); a != null; a = First(ship)) a.Set(false, out _);
    }

    static GrinderAnchor First(Ship ship)
    {
        if (ship == null || anchors.Count == 0) return null;
        Ship root = HeldLayers.RootOf(ship);
        foreach (GrinderAnchor a in anchors) if (a != null && (a.ship == ship || HeldLayers.RootOf(a.ship) == root)) return a;
        return null;
    }

    void Awake() => ship = GetComponent<Ship>();

    void OnDisable() => Release();
    void OnDestroy() => Release();

    bool HasGrinder => ship != null && ship.Grinder != null && ship.Grinder.enabled;
    static bool Jumping(Ship s) => s != null && ((s.Hyper != null && s.Hyper.Running) || (s.Warp != null && s.Warp.Active));

    /// <summary>Why it can't anchor now; null when it can (or is anchored).</summary>
    public string Refusal()
    {
        if (anchored) return null;
        Ship root = HeldLayers.RootOf(ship); // a docked ship moves with the one that carries its group
        Rigidbody body = root != null ? root.Body : null;
        if (body == null) return "No ship";
        return AnchorRules.Refusal(HasGrinder, Jumping(ship) || Jumping(root), body.linearVelocity.magnitude, body.angularVelocity.magnitude);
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
        anchored = true;
        if (!anchors.Contains(this)) anchors.Add(this);
    }

    void Release()
    {
        anchored = false;
        anchors.Remove(this);
    }

    void FixedUpdate()
    {
        if (ship == null || ship.Body == null) return;
        if (!restored && ship.Record != null)
        {
            restored = true;
            if (ship.Record.Anchored && !anchored)
            {
                if (HasGrinder) Engage();
                else ship.Record.Anchored = false;
            }
        }
        if (!anchored) return;
        if (!HasGrinder)
        {
            // the grinder was taken off (or is off for good): the anchor lets go
            Release();
            if (ship.Record != null) ship.Record.Anchored = false;
            return;
        }
        if (First(ship) != this) return; // two anchored grinders in one group: the drag counts once
        Ship root = HeldLayers.RootOf(ship);
        Rigidbody body = root != null ? root.Body : null;
        if (body == null || body.isKinematic || body.IsSleeping()) return;
        float dt = Time.fixedDeltaTime;
        body.linearVelocity *= Mathf.Clamp01(1f - AnchorRules.LinearDrag * dt);
        body.angularVelocity *= Mathf.Clamp01(1f - AnchorRules.AngularDrag * dt);
    }
}
