using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A body frozen to the ship, for a cargo bay or a mooring clamp. Welding makes the body kinematic and parents it to the ship where it
/// is, so it moves with the ship exactly (the ship's own transform carries it: no joint to stretch or jitter), and turns off its
/// contacts with the ship that holds it (and the ships docked to that one) so the walls, the clamp jaws and the rest of the ship never push
/// against it: HeldLayers puts that group on a layer of its own, which the body leaves out. Everything else (other ships, rocks) still hits
/// it, and the push of those hits goes on to the holding ship (HeldContacts). Releasing undoes all of that and gives the body the speed the
/// ship has at that point. The load (Mass, centre, size) is what the ship's Mass,
/// centre of mass and inertia count through ShipAssembly.SetCarried. It is read live from the body, which shrinks as it is ground, drilled or cut;
/// ShipAssembly.RefreshCargo looks a few times a second and counts it again. A body is held by at most one weld at a time.
/// </summary>
public sealed class BodyWeld
{
    static readonly HashSet<AsteroidBody> held = new HashSet<AsteroidBody>();
    static readonly Dictionary<AsteroidBody, float> releasedAt = new Dictionary<AsteroidBody, float>();
    static readonly List<BodyWeld> live = new List<BodyWeld>();

    /// <summary>Every weld holding a body now.</summary>
    public static IReadOnlyList<BodyWeld> Live => live;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { held.Clear(); releasedAt.Clear(); live.Clear(); }

    /// <summary>The game (or Play mode) is closing.</summary>
    public static bool Quitting { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void WatchQuit()
    {
        Quitting = false;
        Application.quitting -= OnQuit;
        Application.quitting += OnQuit;
    }

    static void OnQuit() => Quitting = true;

    Rigidbody ship;
    readonly Rigidbody rb;
    readonly Transform oldParent;
    readonly RigidbodyInterpolation oldInterpolation;
    readonly LayerMask oldExclude;
    int excludedLayer = -1;
    HeldContacts contacts;

    public AsteroidBody Body { get; }
    float lastMass, sizedMass;
    readonly float sizedRadius;
    Vector3 lastCentre;
    /// <summary>The Mass the body has left now, in Mass units (the last known once it is gone).</summary>
    public float Mass => Alive && Body.HasComposition ? lastMass = Body.VisibleMass : lastMass;
    /// <summary>Where the body's centre of mass is now, in the ship's frame, in metres.</summary>
    public Vector3 LocalCentre => Alive && ship != null && Body.HasComposition ? lastCentre = ship.transform.InverseTransformPoint(Body.transform.TransformPoint(Body.CentreOfMass)) : lastCentre;
    /// <summary>About how big the body is now, as a ball's radius in metres (for its share of the ship's inertia): measured when it was gripped, then by its Mass.</summary>
    public float Radius
    {
        get
        {
            if (sizedMass <= 0f && Alive && Body.HasComposition) sizedMass = Body.VisibleMass; // it was gripped before its first count
            return HeldLoadRules.Radius(sizedRadius, sizedMass, Mass);
        }
    }
    /// <summary>The body is still there (it hasn't been destroyed).</summary>
    public bool Alive => Body != null;
    /// <summary>Held by mooring clamps (not a cargo bay): it stays held when the player flies another ship, and is let go by the clamp key.</summary>
    public bool Clamped { get; set; }
    /// <summary>How many clamps hold it (each draws power).</summary>
    public int Grips { get; set; } = 1;

    BodyWeld(Rigidbody ship, AsteroidBody body, Rigidbody rb)
    {
        this.ship = ship;
        this.rb = rb;
        Body = body;
        lastMass = body.HasComposition ? body.VisibleMass : rb.mass;
        sizedMass = body.HasComposition ? lastMass : 0f;
        lastCentre = ship.transform.InverseTransformPoint(rb.worldCenterOfMass);
        sizedRadius = RadiusOf(body);
        oldParent = body.transform.parent;
        oldInterpolation = rb.interpolation;
        oldExclude = rb.excludeLayers;
    }

    /// <summary>The ship that holds the body (it may be docked into another, which then carries it).</summary>
    public Ship Holder => ship != null ? ship.GetComponent<Ship>() : null;

    /// <summary>The body leaves out this layer (its holder group's, HeldLayers) on top of what it left out before it was held.</summary>
    public void SetExcluded(int layer)
    {
        if (layer == excludedLayer || rb == null) return;
        excludedLayer = layer;
        rb.excludeLayers = oldExclude | (1 << layer);
    }

    /// <summary>Whether a weld holds this body now.</summary>
    public static bool IsHeld(AsteroidBody body) => body != null && held.Contains(body);

    /// <summary>Whether a weld let this body go less than this many seconds ago (it is still settling, so its knocks don't count as damage).</summary>
    public static bool ReleasedWithin(AsteroidBody body, float seconds) =>
        body != null && releasedAt.TryGetValue(body, out float time) && Time.time - time < seconds;

    /// <summary>Freezes a body to the ship. Null when it can't be held: it is held already, isn't a free body, or the ship has no Rigidbody. Lets go of the tractor if that has it.</summary>
    public static BodyWeld Create(Rigidbody ship, AsteroidBody body)
    {
        if (ship == null || body == null || held.Contains(body)) return null;
        Rigidbody rb = body.GetComponent<Rigidbody>();
        if (rb == null || rb.isKinematic) return null;

        TowingTether tractor = ship.GetComponent<TowingTether>();
        if (tractor != null && tractor.Latched && tractor.LatchedBody == body) tractor.Release("held");

        var weld = new BodyWeld(ship, body, rb);
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.interpolation = RigidbodyInterpolation.None; // the ship's own interpolation moves it, so it stays exactly where it is on the ship
        rb.isKinematic = true;
        body.transform.SetParent(ship.transform, true);
        held.Add(body);
        releasedAt.Remove(body);
        live.Add(weld);
        weld.contacts = body.gameObject.AddComponent<HeldContacts>();
        weld.contacts.Weld = weld;
        HeldLayers.Changed(); // the holder's group on its own layer, and the body leaving out only that, before the next physics step
        return weld;
    }

    /// <summary>Where the body's transform is in the ship's frame (what a save keeps, so the body is welded back at the same place).</summary>
    public void LocalPose(out Vector3 position, out Quaternion rotation)
    {
        Transform s = ship != null ? ship.transform : Body.transform.parent;
        position = s.InverseTransformPoint(Body.transform.position);
        rotation = Quaternion.Inverse(s.rotation) * Body.transform.rotation;
    }

    /// <summary>The weld moves to another ship (a fleet vessel the player has left, or back): the body is parented to it where it is, so it keeps its place on the ship (the ships are at the same pose).</summary>
    public void Rebind(Rigidbody newShip)
    {
        if (newShip == null || Body == null) return;
        ship = newShip;
        Body.transform.SetParent(newShip.transform, true);
        HeldLayers.Changed();
    }

    /// <summary>Lets the body go with the speed the ship has where the body is. If the body was destroyed there is nothing to let go.</summary>
    public void Release()
    {
        held.Remove(Body);
        live.Remove(this);
        if (contacts != null) { Object.Destroy(contacts); contacts = null; }
        if (Body == null) { HeldLayers.Changed(); return; }
        if (Quitting) return; // the game is closing: the ship is being switched off, and a body can't change parent while its parent is deactivating. It stays welded for the save.
        Rigidbody mover = Carrier != null ? Carrier : ship; // a docked holder's own body is kinematic and has no speed: its group's root has
        Body.transform.SetParent(oldParent, true);
        Body.transform.rotation = Body.transform.rotation.normalized; // a held body's drifts from length 1, which would squash it (DockGroups.HoldPoses)
        rb.isKinematic = false;
        Body.SyncRigidbody(); // as heavy as it is now, not as it was when it was gripped
        Vector3 velocity = mover != null ? mover.GetPointVelocity(rb.worldCenterOfMass) : Vector3.zero;
        Vector3 spin = mover != null ? mover.angularVelocity : Vector3.zero;
        rb.interpolation = oldInterpolation;
        rb.excludeLayers = oldExclude;
        excludedLayer = -1;
        rb.linearVelocity = velocity;
        rb.angularVelocity = spin;
        rb.WakeUp();
        releasedAt[Body] = Time.time;
        HeldLayers.Changed();
    }

    /// <summary>
    /// A piece has just come off a body (a split, a crater's chunk) and was made as a copy of it. Off a held body it would be frozen to the ship too, with
    /// nothing holding it, counting it or ever letting it go: so it comes free instead. Gives the speed and spin (rad/s) the ship has there, and the parent a
    /// free body has. False, and nothing done, when no weld holds the source.
    /// </summary>
    public static bool FreePiece(AsteroidBody source, GameObject piece, out Vector3 velocity, out Vector3 spin, out Transform parent)
    {
        velocity = spin = Vector3.zero;
        parent = source.transform.parent;
        if (!IsHeld(source)) return false;
        BodyWeld weld = null;
        for (int i = 0; i < live.Count; i++) if (live[i].Body == source) { weld = live[i]; break; }
        if (weld == null) return false;
        parent = weld.oldParent;
        if (piece.TryGetComponent(out HeldContacts copied)) Object.Destroy(copied);
        if (piece.TryGetComponent(out Rigidbody free))
        {
            free.isKinematic = false;
            free.interpolation = weld.oldInterpolation;
            free.excludeLayers = weld.oldExclude; // the copy still left out the holder's layer: it would drift through the ship
        }
        Rigidbody mover = weld.Carrier != null ? weld.Carrier : weld.ship;
        if (mover == null) return true;
        velocity = mover.GetPointVelocity(piece.transform.position);
        spin = mover.angularVelocity;
        return true;
    }

    /// <summary>The body the ship's push goes to: the dynamic body that carries the holder (its own, or the root's of the group it is docked into).</summary>
    internal Rigidbody Carrier
    {
        get
        {
            Ship root = HeldLayers.RootOf(Holder);
            Rigidbody b = root != null ? root.Body : ship;
            return b != null && !b.isKinematic ? b : null;
        }
    }

    /// <summary>A ball's radius that is as big as the body on average, from the size of its drawn meshes (colliders when there are none).</summary>
    static float RadiusOf(AsteroidBody body)
    {
        Bounds bounds = default;
        bool any = false;
        foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
        {
            if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
        }
        if (!any)
            foreach (Collider c in body.GetComponentsInChildren<Collider>())
            {
                if (any) bounds.Encapsulate(c.bounds); else { bounds = c.bounds; any = true; }
            }
        if (!any) return 1f;
        Vector3 e = bounds.extents;
        return Mathf.Max(0.5f, (e.x + e.y + e.z) / 3f);
    }
}
