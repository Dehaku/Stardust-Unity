using System;
using System.Collections.Generic;

/// <summary>fleet.json (JsonUtility): every ship (the one the player flies too) and which it is. Positions are galactic.</summary>
[Serializable]
public sealed class FleetSaveData
{
    /// <summary>2: the ship the player flies is saved as a ship (Piloted), follow and unload targets of 0 mean Me. Older saves have no Piloted.</summary>
    public int version = 2;
    /// <summary>The player's ship name in a save from before piloting (version 1).</summary>
    public string playerName;
    public int nextId = 1;
    public List<VesselSaveData> vessels = new List<VesselSaveData>();
    /// <summary>The ship the player flies: its design, name, cargo, pose and (dormant) order. Null in a version 1 save.</summary>
    public VesselSaveData piloted;
    /// <summary>A ship swap was under way when this was written: if the files of the ship and the player disagree with it, this one is right.</summary>
    public bool pendingSwap;
    /// <summary>The drill ship (milestone 15) has been given to this fleet: a save from before it gets one added, once.</summary>
    public bool drillShipGiven;
    /// <summary>The three docking ships (Grinder 1, Clamp 1, Tug 1, milestone 17) have been given to this fleet: a save from before gets them added, once, already docked.</summary>
    public bool dockShipsGiven;
    /// <summary>Docking arms linked ship to ship: the ships are held together, each at an exact pose in the other's frame. Older saves have none.</summary>
    public List<DockLinkData> links = new List<DockLinkData>();
    /// <summary>Transport bay drones in flight.</summary>
    public List<TransportDroneData> drones = new List<TransportDroneData>();
}

/// <summary>One saved ship. Arrays are x, y, z (w) and, for the cargo, Mass per Matter in enum order.</summary>
[Serializable]
public sealed class VesselSaveData
{
    public int id;
    public string name;
    public ShipDesignData design;
    public GalacticPositionData position;
    public float[] rotation;
    public float[] velocity;
    public float[] cargo;
    public string order;
    public int followTarget;
    public float minFollow = VesselOrder.DefaultMin, maxFollow = VesselOrder.DefaultMax;
    public bool hasHold;
    public GalacticPositionData hold;
    public float[] holdRotation;
    public string unloadKind;
    public int unloadVessel = -1;
    public string unloadStation;
    /// <summary>The order was given (false for the ship the player started in, which had none).</summary>
    public bool orderGiven = true;
    /// <summary>The Marker box is off. Stored this way round so a save from before the box shows every marker.</summary>
    public bool hideMarker;
    /// <summary>"Transport when Mass is above" of a Harvest order; 0 = the default.</summary>
    public float transportAbove;
    /// <summary>Battery charge in kJ; negative = not saved (a save from before: the batteries start full).</summary>
    public float chargeKJ = -1f;
    /// <summary>Bodies welded in this ship's cargo bays (their voxels are in the world save, as every streamed body's).</summary>
    public List<WeldSaveData> welds = new List<WeldSaveData>();
}

/// <summary>Turns a roster into save data and back. A broken save never throws: it gives a null roster and says why.</summary>
public static class FleetSave
{
    public static FleetSaveData ToData(FleetRoster roster)
    {
        var data = new FleetSaveData { playerName = roster.PlayerName, nextId = roster.NextId };
        foreach (VesselRecord v in roster.Vessels) data.vessels.Add(VesselToData(v));
        if (roster.Piloted != null) data.piloted = VesselToData(roster.Piloted);
        return data;
    }

    /// <summary>One ship as save data.</summary>
    public static VesselSaveData VesselToData(VesselRecord v)
    {
        VesselOrder o = v.Order;
        var d = new VesselSaveData
        {
            id = v.Id, name = v.Name, design = v.Design.ToData(), position = v.Position.ToData(),
            rotation = new[] { v.Rotation.X, v.Rotation.Y, v.Rotation.Z, v.Rotation.W },
            velocity = new[] { v.Velocity.X, v.Velocity.Y, v.Velocity.Z },
            cargo = new float[ShipStorage.MatterCount],
            order = o.Kind.ToString(), followTarget = o.FollowTargetId, minFollow = o.MinFollow, maxFollow = o.MaxFollow,
            hasHold = o.HasHold, hold = o.HoldPosition.ToData(),
            holdRotation = new[] { o.HoldRotation.X, o.HoldRotation.Y, o.HoldRotation.Z, o.HoldRotation.W },
            unloadKind = o.Unload.Kind.ToString(), unloadVessel = o.Unload.VesselId, unloadStation = o.Unload.StationName,
            orderGiven = o.Given, hideMarker = !v.ShowMarker,
            transportAbove = o.TransportAbove, chargeKJ = v.ChargeKJ,
        };
        foreach (WeldRecord w in v.Welds) d.welds.Add(WeldSave.ToData(w));
        for (int i = 0; i < d.cargo.Length; i++) d.cargo[i] = v.Cargo.Amount((Matter)i);
        return d;
    }

    /// <summary>
    /// The roster from save data, with its orders made safe (FleetRoster.Repair). A vessel whose design is no good is left out (and its id
    /// stays used). Null, with the reason, when there is no data at all.
    /// </summary>
    public static FleetRoster FromData(FleetSaveData data, out string error)
    {
        error = null;
        if (data == null || data.vessels == null) { error = "No fleet data"; return null; }
        var roster = new FleetRoster();
        roster.Restore(data.playerName, data.nextId);
        var skipped = new List<string>();
        foreach (VesselSaveData d in data.vessels)
        {
            if (d == null) continue;
            VesselRecord v = VesselFromData(d, out string why);
            if (v == null) { skipped.Add($"{d.name}: {why}"); roster.Restore(null, d.id + 1); continue; }
            roster.AddLoaded(v);
        }
        if (data.piloted != null)
        {
            VesselRecord p = VesselFromData(data.piloted, out string why);
            if (p == null) skipped.Add($"{data.piloted.name}: {why}");
            else roster.AdoptPiloted(p);
        }
        roster.Repair();
        if (skipped.Count > 0) error = "Left out: " + string.Join("; ", skipped);
        return roster;
    }

    /// <summary>One ship from save data; null, with the reason, when its design is no good.</summary>
    public static VesselRecord VesselFromData(VesselSaveData d, out string why)
    {
        ShipDesign design = ShipDesign.FromData(d.design, out why);
        if (design == null) return null;
        var v = new VesselRecord(d.id, FleetRoster.Clean(d.name, "Vessel " + d.id), design)
        {
            Position = d.position.ToPosition(),
            Rotation = Quat(d.rotation).Normalized(),
            Velocity = Vector(d.velocity),
            ShowMarker = !d.hideMarker,
            ChargeKJ = d.chargeKJ >= 0f && !float.IsInfinity(d.chargeKJ) ? d.chargeKJ : -1f,
        };
        if (d.welds != null)
            foreach (WeldSaveData w in d.welds) { WeldRecord r = WeldSave.FromData(w); if (r != null) v.Welds.Add(r); }
        LoadCargo(v, d.cargo);
        UnloadTarget unload = UnloadTarget.None;
        if (Enum.TryParse(d.unloadKind, out UnloadKind uk))
            unload = uk == UnloadKind.Vessel ? UnloadTarget.Vessel(d.unloadVessel) : uk == UnloadKind.Station ? UnloadTarget.Station(d.unloadStation) : UnloadTarget.None;
        v.Order.Restore(OrderInfo.Parse(d.order), d.followTarget, d.minFollow, d.maxFollow, d.hasHold, d.hold.ToPosition(), Quat(d.holdRotation).Normalized(), unload, d.orderGiven, d.transportAbove);
        return v;
    }

    /// <summary>Cargo comes back whole even when the design's bays hold less now (like the player's).</summary>
    static void LoadCargo(VesselRecord v, float[] amounts)
    {
        if (amounts == null) return;
        float capacity = v.Cargo.Capacity, total = 0f;
        foreach (float a in amounts) if (a > 0f) total += a;
        v.Cargo.Capacity = Math.Max(capacity, total);
        for (int i = 0; i < amounts.Length && i < ShipStorage.MatterCount; i++) v.Cargo.Add((Matter)i, amounts[i]);
        v.Cargo.Capacity = capacity;
    }

    static Quat4 Quat(float[] a) => a != null && a.Length >= 4 ? new Quat4(Fine(a[0]), Fine(a[1]), Fine(a[2]), Fine(a[3])) : Quat4.Identity;
    static Vec3 Vector(float[] a) => a != null && a.Length >= 3 ? new Vec3(Fine(a[0]), Fine(a[1]), Fine(a[2])) : Vec3.Zero;
    static float Fine(float f) => float.IsNaN(f) || float.IsInfinity(f) ? 0f : f;
}
