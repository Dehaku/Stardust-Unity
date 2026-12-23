using UnityEngine;

/// <summary>
/// What the player can do with a waypoint, shared by the HUD's right-click menu and the map: make one of their own on a thing, rename, remove, and fly a
/// fleet ship. The names are asked for with ConfirmDialog, which keeps the game's keys off while it is up. Everything is saved with the player.
/// </summary>
public static class WaypointActions
{
    static void Say(string message) { if (Player.Active != null && message != null) Player.Active.Say(message); }

    /// <summary>Why a thing of this sort can't be given a waypoint now, or null when it can.</summary>
    public static string AddRefusal(WaypointKind thing)
    {
        if (thing == WaypointKind.Comet) return "a comet flies on";
        if (!PlayerWaypoints.CanMark(thing)) return "it moves";
        PlayerWaypoints own = Waypoints.Own;
        return own == null ? "no game" : own.Full ? PlayerWaypoints.Max + " is the most" : null;
    }

    /// <summary>Asks for a name (the thing's own is filled in) and puts the player's waypoint on the thing.</summary>
    public static void AskAdd(string name, GalacticPosition at, WaypointKind thing, double radius)
    {
        if (AddRefusal(thing) != null) return;
        ConfirmDialog.Prompt("Add waypoint", "A name for it. It shows on the HUD and the map until you remove it.", PlayerWaypoints.Clean(name, ""), "Add", text =>
        {
            PlayerWaypoint made = Waypoints.Own?.Add(text, name, at, thing, radius);
            if (made == null) return;
            Player.Active.Save();
            Say("Waypoint added: " + made.Name);
        });
    }

    public static void AskRename(PlayerWaypoint w)
    {
        if (w == null) return;
        int id = w.Id;
        ConfirmDialog.Prompt("Rename waypoint", "A new name for this waypoint.", w.Name, "Rename", text => { if (Waypoints.Own != null && Waypoints.Own.Rename(id, text)) Player.Active.Save(); });
    }

    /// <summary>Renames a ship as the Fleet menu does (FleetRoster.Me for the one flown).</summary>
    public static void AskRenameShip(int id)
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null) return;
        ConfirmDialog.Prompt("Rename ship", "A new name for this ship, up to " + FleetRoster.MaxNameLength + " letters.", fleet.Roster.NameOf(id), "Rename", text =>
        {
            FleetManager now = FleetManager.Active;
            if (now == null) return;
            now.Roster.Rename(id, text);
            now.MarkDirty();
        });
    }

    /// <summary>Why Rename does nothing for a waypoint now, or null.</summary>
    public static string RenameRefusal(Waypoint w) =>
        w.Key.Kind == WaypointKind.Player || w.Key.Kind == WaypointKind.Ship || Waypoints.OwnOn(w) != null ? null : AddRefusal(w.Key.Kind);

    /// <summary>
    /// Rename on any waypoint: the player's own gets the new name, a fleet ship is itself renamed, and anything automatic is left as it is and gets a waypoint of the
    /// player's with the name on the same thing (or that one is renamed, when it has one).
    /// </summary>
    public static void Rename(Waypoint w)
    {
        PlayerWaypoint own = w.Key.Kind == WaypointKind.Player ? Waypoints.Own?.Find(w.Key.Slot) : Waypoints.OwnOn(w);
        if (own != null) AskRename(own);
        else if (w.Key.Kind == WaypointKind.Ship) AskRenameShip(w.Key.Slot);
        else if (w.Key.Kind != WaypointKind.Player) AskAdd(w.Name, w.ThingAt, w.Key.Kind, w.Thing is GalaxyField field ? field.Reach : w.Radius);
    }

    public static void Remove(int id)
    {
        PlayerWaypoint w = Waypoints.Own?.Find(id);
        if (w == null || !Waypoints.Own.Remove(id)) return;
        Player.Active.Save();
        Say("Waypoint removed: " + w.Name);
    }

    /// <summary>Why the player can't fly a fleet ship now (the Fleet menu's Pilot button's reasons), or null.</summary>
    public static string PilotRefusal(int id) => FleetManager.Active != null ? FleetManager.Active.PilotRefusal(id) : "No fleet";

    /// <summary>The Fleet menu's Pilot button. True when the switch is under way.</summary>
    public static bool PilotShip(int id)
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null) return false;
        if (fleet.RequestPilot(id, out string why)) return true;
        Say(why);
        return false;
    }
}
