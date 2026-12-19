using UnityEngine;

/// <summary>The HUD's dock prompt for a derelict in reach.</summary>
public static class DerelictPrompt
{
    /// <summary>Fills the prompt for the wreck in reach of the player's ship (Player.Wreck). Returns false when there is none.</summary>
    public static bool Describe(Player player, Ship ship, out string main, out string sub, out Color color)
    {
        main = sub = null;
        color = Ui.Accent;
        Derelict wreck = player != null ? player.Wreck : null;
        if (wreck == null || ship == null) return false;
        if (ship.Speed > Derelict.MaxDockSpeed)
        {
            main = "SLOW DOWN TO LOOT";
            sub = $"{wreck.WreckName}     {ship.Speed:0.0} / {Derelict.MaxDockSpeed:0} m/s     [X] brake";
            color = Ui.Amber;
            return true;
        }
        main = "[T]  LOOT " + wreck.WreckName.ToUpperInvariant();
        sub = wreck.Kind == DerelictKind.Freighter ? "Common parts and materials, as much as your hold takes"
            : wreck.Kind == DerelictKind.MiningBarge ? "Mining tool parts and kinetic ammo, as much as your hold takes"
            : "Survey ship: something rare may be aboard";
        color = Ui.Good;
        return true;
    }
}
