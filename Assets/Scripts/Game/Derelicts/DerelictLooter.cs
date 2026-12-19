using UnityEngine;

/// <summary>
/// Looting a derelict (Interact within Derelict.DockRadius, below Derelict.MaxDockSpeed): its contents (what is left, else its seeded loot) go into
/// the flown ship's cargo, parts as cargo and matter, as much as fits. What doesn't fit stays in the wreck for later, and a wreck emptied stays empty
/// across saves (StationBook.Derelicts).
/// </summary>
public static class DerelictLooter
{
    /// <summary>
    /// Loots a wreck for the player. Returns whether anything was taken; Line says what happened (or why not) either way.
    /// </summary>
    public static bool TryLoot(Player player, Derelict wreck, out string line)
    {
        line = null;
        Ship ship = player != null ? player.Ship : null;
        if (ship == null || wreck == null || player.State == null) { line = "Nothing to loot"; return false; }
        if (ship.Speed > Derelict.MaxDockSpeed) { line = $"Too fast to dock: slow below {Derelict.MaxDockSpeed:0} m/s"; return false; }
        if (ship.Hold == null || ship.Storage == null) { line = "You are not flying a ship"; return false; }

        StationBook book = player.State.Stations;
        System.Collections.Generic.List<DerelictItem> items = book.DerelictContents(wreck.Key, wreck.Kind, wreck.Data.Seed);
        ShipPart cockpit = ship.Assembly != null ? ship.Assembly.Design.Find(PartKind.Cockpit) : null;
        LootResult result = DerelictLoot.Take(items, ship.Hold, ship.Hold, cockpit != null ? cockpit.Center : Vec3.Zero);
        book.MarkDerelictSeen(wreck.Key);
        if (result.Any || items.Count == 0) book.SetDerelictContents(wreck.Key, items);
        line = result.Line();
        return result.Any;
    }
}
