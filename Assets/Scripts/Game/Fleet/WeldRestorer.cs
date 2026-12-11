using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Welds back the bodies a ship held in its cargo bays when the game was saved (milestone 16). The fleet save keeps, per ship, the streamed body's key and where it
/// sat in the ship's frame (WeldRecord); the body itself is saved by the asteroid streamer like any changed body. After a load the streamer makes the body again when
/// the ship is near (a ship that isn't the player's is made a stream focus while it waits), and each physics step this looks for it by key. A body that has been
/// found but whose Mass isn't counted yet is held still beside the ship (no knocks, no contact with the ship), then put at its saved place and welded the moment
/// it can be. An entry whose body never shows up (it was used up, or its record was lost) is dropped after GiveUpSeconds with the ship live.
/// Holds no Unity world position across frames: the saved pose is ship-local and the world pose is made fresh each step.
/// </summary>
public sealed class WeldRestorer
{
    /// <summary>The BayPartId of a weld held by mooring clamps (a cargo bay's is a part Id, 0 or more).</summary>
    public const int ClampedBay = -2;

    /// <summary>Seconds a live ship waits for a body before the entry is dropped.</summary>
    public const float GiveUpSeconds = 120f;

    sealed class Pending : IStreamFocus
    {
        public WeldRestorer Owner;
        public int ShipId;
        public WeldRecord Record;
        /// <summary>Where the body was when the game was saved (the ship's saved pose and the weld's place in it): the streamer loads it there, wherever the ship has flown meanwhile.</summary>
        public GalacticPosition ExpectedAt;
        public float Waited;
        public bool Steadied;
        public LayerMask OriginalExclude;
        public bool WasKinematic;

        /// <summary>A focus for the streamer while the ship is live: at the body's saved place until it is found, then at the ship (so it isn't unloaded before it is welded).</summary>
        public bool TryGetStreamFocus(out GalacticPosition at)
        {
            at = ExpectedAt;
            Rigidbody ship = Owner.fleet.LiveBody(ShipId);
            if (ship == null) return false;
            if (Steadied) at = WorldOrigin.ToGalactic(ship.position);
            else if (AsteroidStreamer.Active != null && BodyId.TryParse(Record.BodyKey, out BodyId id) && AsteroidStreamer.Active.TryGetRock(id, out StreamRock rock)) at = rock.Position; // where the world file really has it (it may differ from the ship's saved place if an earlier load didn't finish)
            return true;
        }
    }

    readonly FleetManager fleet;
    readonly Dictionary<int, List<Pending>> byShip = new Dictionary<int, List<Pending>>();
    readonly List<int> ships = new List<int>();

    public WeldRestorer(FleetManager fleet) { this.fleet = fleet; }

    /// <summary>Bodies still waiting to be welded back.</summary>
    public int Count { get { int n = 0; foreach (List<Pending> l in byShip.Values) n += l.Count; return n; } }

    /// <summary>A ship's saved welds start waiting for their bodies (a copy: the record's own list is rewritten at each save).</summary>
    public void Add(int shipId, IEnumerable<WeldRecord> welds, GalacticPosition shipAt, Quat4 shipRotation)
    {
        var turn = new Quaternion(shipRotation.X, shipRotation.Y, shipRotation.Z, shipRotation.W).normalized;
        foreach (WeldRecord w in welds)
        {
            if (w == null || string.IsNullOrEmpty(w.BodyKey)) continue;
            if (!byShip.TryGetValue(shipId, out List<Pending> list)) byShip[shipId] = list = new List<Pending>();
            Vector3 offset = turn * new Vector3(w.LocalPosition.X, w.LocalPosition.Y, w.LocalPosition.Z);
            var p = new Pending { Owner = this, ShipId = shipId, Record = w, ExpectedAt = shipAt + new Double3(offset.x, offset.y, offset.z) };
            list.Add(p);
            AsteroidStreamer.AddFocus(p);
        }
    }

    /// <summary>The entries of a ship that are still waiting, to keep in its record at a save (so a quit before they are welded loses nothing).</summary>
    public void AppendPending(int shipId, List<WeldRecord> into)
    {
        if (byShip.TryGetValue(shipId, out List<Pending> list)) foreach (Pending p in list) into.Add(p.Record);
    }

    /// <summary>Stops everything (the fleet is going away): bodies held still go back to what they were.</summary>
    public void Clear()
    {
        foreach (List<Pending> list in byShip.Values)
            foreach (Pending p in list) { Unsteady(p, FindBody(p.Record.BodyKey)); AsteroidStreamer.RemoveFocus(p); }
        byShip.Clear();
    }

    /// <summary>Once per physics step.</summary>
    public void Step(float dt)
    {
        if (byShip.Count == 0) return;
        ships.Clear();
        ships.AddRange(byShip.Keys);
        bool placed = false;
        foreach (int shipId in ships)
        {
            List<Pending> list = byShip[shipId];
            Rigidbody ship = fleet.LiveBody(shipId);
            if (ship != null)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                    if (Restore(shipId, ship, list[i], dt, ref placed)) { AsteroidStreamer.RemoveFocus(list[i]); list.RemoveAt(i); }
            }
            if (list.Count == 0) byShip.Remove(shipId);
        }
        if (placed) Physics.SyncTransforms();
    }

    /// <summary>True when the entry is done (welded, or given up).</summary>
    bool Restore(int shipId, Rigidbody ship, Pending p, float dt, ref bool placed)
    {
        AsteroidBody found = FindBody(p.Record.BodyKey);
        if (found == null)
        {
            p.Waited += dt;
            if (p.Waited < GiveUpSeconds) return false;
            Debug.LogWarning($"[Stardust] A welded body ({p.Record.BodyKey}) never came back: dropped from the ship's hold.");
            return true;
        }
        if (BodyWeld.IsHeld(found)) return true; // held already (by this or another ship)
        Rigidbody rb = found.GetComponent<Rigidbody>();
        if (rb == null) return true;

        Transform t = ship.transform;
        var local = p.Record.LocalPosition;
        var spin = p.Record.LocalRotation;
        Vector3 position = t.TransformPoint(new Vector3(local.X, local.Y, local.Z));
        Quaternion rotation = t.rotation * new Quaternion(spin.X, spin.Y, spin.Z, spin.W);

        if (!p.Steadied)
        {
            p.Steadied = true;
            p.OriginalExclude = rb.excludeLayers;
            p.WasKinematic = rb.isKinematic;
            rb.excludeLayers = p.OriginalExclude | (1 << ship.gameObject.layer);
            rb.isKinematic = true;
        }
        found.transform.SetPositionAndRotation(position, rotation);
        rb.position = position;
        rb.rotation = rotation;
        placed = true;
        if (!found.HasComposition) return false; // its Mass isn't counted yet: kept still, beside the ship, until it is

        Physics.SyncTransforms();
        Unsteady(p, found);
        bool ok;
        if (shipId == fleet.Roster.PilotedId)
        {
            if (p.Record.BayPartId == ClampedBay)
            {
                MooringClamps clamps = PlayerShip.Active != null ? PlayerShip.Active.GetComponent<MooringClamps>() : null;
                ok = clamps != null && clamps.WeldBody(found) != null;
            }
            else
            {
                CargoBays bays = PlayerShip.Active != null ? PlayerShip.Active.GetComponent<CargoBays>() : null;
                ok = bays != null && bays.WeldBody(found, p.Record.BayPartId) != null;
            }
        }
        else
        {
            FleetVessel v = fleet.LiveVessel(shipId);
            ok = v != null && v.WeldBody(found, p.Record.BayPartId == ClampedBay);
        }
        if (!ok) Debug.LogWarning($"[Stardust] A welded body ({p.Record.BodyKey}) couldn't be welded back: the ship has no cargo bay for it.");
        return true;
    }

    static void Unsteady(Pending p, AsteroidBody found)
    {
        if (!p.Steadied) return;
        p.Steadied = false;
        if (found == null || !found.TryGetComponent(out Rigidbody rb)) return;
        rb.isKinematic = p.WasKinematic;
        rb.excludeLayers = p.OriginalExclude;
    }

    static AsteroidBody FindBody(string key)
    {
        IReadOnlyList<StreamedBody> all = StreamedBody.All;
        for (int i = 0; i < all.Count; i++)
        {
            StreamedBody s = all[i];
            if (s != null && s.Registered && s.Id.Key == key) return s.TryGetComponent(out AsteroidBody body) ? body : null;
        }
        return null;
    }
}
