using System;
using System.Collections.Generic;

/// <summary>Turns a roster into ships.json data and back (version 3, milestone 18). A broken save never throws: it gives a null roster and says why.</summary>
public static class ShipsSave
{
    public static ShipsSaveData ToData(FleetRoster roster)
    {
        var data = new ShipsSaveData { nextId = roster.NextId, pilotedId = roster.Piloted != null ? roster.Piloted.Id : 0 };
        foreach (VesselRecord v in roster.AllShips()) data.ships.Add(ShipToData(v));
        data.groups = roster.Groups.ToData();
        return data;
    }

    /// <summary>One ship as save data. Its part states are synced with its design first (parts that are gone drop out).</summary>
    public static ShipSaveData ShipToData(VesselRecord v)
    {
        VesselOrder o = v.Order;
        v.Parts.Sync(v.Design);
        var d = new ShipSaveData
        {
            id = v.Id, name = v.Name, design = v.Design.ToData(), position = v.Position.ToData(),
            rotation = new[] { v.Rotation.X, v.Rotation.Y, v.Rotation.Z, v.Rotation.W },
            velocity = new[] { v.Velocity.X, v.Velocity.Y, v.Velocity.Z },
            order = o.Kind.ToString(), followTarget = o.FollowTargetId, minFollow = o.MinFollow, maxFollow = o.MaxFollow,
            hasHold = o.HasHold, hold = o.HoldPosition.ToData(),
            holdRotation = new[] { o.HoldRotation.X, o.HoldRotation.Y, o.HoldRotation.Z, o.HoldRotation.W },
            unloadKind = o.Unload.Kind.ToString(), unloadVessel = o.Unload.VesselId, unloadStation = o.Unload.StationName,
            orderGiven = o.Given, hideMarker = !v.ShowMarker, autopilot = v.Autopilot,
            transportAbove = o.TransportAbove, anchored = v.Anchored,
            parts = v.Parts.ToData(), crafting = v.Crafting.ToData(), reserves = v.Reserves.ToData(),
        };
        foreach (WeldRecord w in v.Welds) d.welds.Add(WeldSave.ToData(w));
        return d;
    }

    /// <summary>
    /// The roster from save data, with its orders made safe (FleetRoster.Repair). A ship whose design is no good is left out (and its id stays
    /// used). Null, with the reason, when there is no data at all.
    /// </summary>
    public static FleetRoster FromData(ShipsSaveData data, out string error)
    {
        error = null;
        if (data == null || data.ships == null) { error = "No ship data"; return null; }
        var roster = new FleetRoster();
        roster.Restore(null, data.nextId);
        var skipped = new List<string>();
        foreach (ShipSaveData d in data.ships)
        {
            if (d == null) continue;
            VesselRecord v = ShipFromData(d, out string why);
            if (v == null) { skipped.Add($"{d.name}: {why}"); roster.Restore(null, d.id + 1); continue; }
            if (d.id == data.pilotedId) roster.AdoptPiloted(v); else roster.AddLoaded(v);
        }
        roster.Repair();
        roster.Groups.Load(data.groups);
        roster.Groups.Prune(id => roster.Find(id) != null);
        if (skipped.Count > 0) error = "Left out: " + string.Join("; ", skipped);
        return roster;
    }


    /// <summary>One ship from save data; null, with the reason, when its design is no good.</summary>
    public static VesselRecord ShipFromData(ShipSaveData d, out string why)
    {
        ShipDesign design = ShipDesign.FromData(d.design, out why);
        if (design == null) return null;
        var v = new VesselRecord(d.id, FleetRoster.Clean(d.name, "Ship " + d.id), design)
        {
            Position = d.position.ToPosition(),
            Rotation = Quat(d.rotation).Normalized(),
            Velocity = Vector(d.velocity),
            ShowMarker = !d.hideMarker,
            Autopilot = d.autopilot,
            Anchored = d.anchored,
        };
        if (d.welds != null)
            foreach (WeldSaveData w in d.welds) { WeldRecord r = WeldSave.FromData(w); if (r != null) v.Welds.Add(r); }
        v.Parts.FromData(d.parts);
        v.Crafting.Apply(d.crafting);
        v.Reserves.Apply(d.reserves);
        UnloadTarget unload = UnloadTarget.None;
        if (Enum.TryParse(d.unloadKind, out UnloadKind uk))
            unload = uk == UnloadKind.Vessel ? UnloadTarget.Vessel(d.unloadVessel) : uk == UnloadKind.Station ? UnloadTarget.Station(d.unloadStation) : UnloadTarget.None;
        v.Order.Restore(OrderInfo.Parse(d.order), d.followTarget, d.minFollow, d.maxFollow, d.hasHold, d.hold.ToPosition(), Quat(d.holdRotation).Normalized(), unload, d.orderGiven, d.transportAbove);
        return v;
    }


    static Quat4 Quat(float[] a) => a != null && a.Length >= 4 ? new Quat4(Fine(a[0]), Fine(a[1]), Fine(a[2]), Fine(a[3])) : Quat4.Identity;
    static Vec3 Vector(float[] a) => a != null && a.Length >= 3 ? new Vec3(Fine(a[0]), Fine(a[1]), Fine(a[2])) : Vec3.Zero;
    static float Fine(float f) => float.IsNaN(f) || float.IsInfinity(f) ? 0f : f;
}
