/// <summary>Piloting another ship: what a ship gets back when the player leaves it, and why a swap can't go ahead.</summary>
public static class PilotRules
{
    /// <summary>
    /// The player has just left this ship (the roster's Pilot has already run, so Me and loops resolve against the new piloted ship). It gets the
    /// order it had before the player flew it: a Follow (by name or Me) comes back unless it would make a loop; Maintain Position and Harvest hold
    /// where the ship was left (holdAt, its centre of mass; the old point may be far behind now; Harvest keeps its unload target); a ship that never had an order (the first
    /// ship) holds where it is.
    /// </summary>
    public static void Leave(FleetRoster roster, VesselRecord left, GalacticPosition holdAt)
    {
        VesselOrder o = left.Order;
        if (o.Given && o.Kind == OrderKind.Follow && roster.CanFollow(left.Id, o.FollowTargetId, out _)) return;
        if (o.Given && o.Kind == OrderKind.HarvestNearestAsteroids) o.SetHarvest(holdAt, left.Rotation);
        else if (o.Given && o.Kind == OrderKind.FetchForGrinder) o.SetFetch(o.FollowTargetId, holdAt, left.Rotation);
        else o.SetMaintain(holdAt, left.Rotation);
    }

    /// <summary>
    /// A ship that was docked to the one the player flew, when the player leaves: it was carried along, so its Maintain Position or Harvest hold
    /// moves to where it is now (at, facing) and the group doesn't fly back to where it was docked. Follow, Dock With and Fetch orders are kept.
    /// </summary>
    public static void Carried(VesselRecord ship, GalacticPosition at, Quat4 facing)
    {
        VesselOrder o = ship.Order;
        if (o.Kind == OrderKind.Follow || o.Kind == OrderKind.DockWith || o.Kind == OrderKind.FetchForGrinder) return;
        if (o.Given && o.Kind == OrderKind.HarvestNearestAsteroids) o.SetHarvest(at, facing);
        else o.SetMaintain(at, facing);
    }

    /// <summary>Why a ship can't be flown now (null when it can): there is no such vessel, or it is the one flown already, or the hyperdrive is working.</summary>
    public static string Refusal(FleetRoster roster, int id, bool hyperRunning)
    {
        if (roster.Find(id) == null) return "No such ship";
        if (id == roster.PilotedId) return "You are flying that ship already";
        if (hyperRunning) return "Switch the hyperdrive off first";
        return null;
    }
}
