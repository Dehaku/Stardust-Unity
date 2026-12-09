using System;

/// <summary>The saved game, as JSON (JsonUtility): credits, the amount of each kind of matter in storage, the part inventory, creative mode and the crafting settings.</summary>
[Serializable]
public sealed class PlayerSaveData
{
    public int credits;
    /// <summary>Mass per Matter, in enum order.</summary>
    public float[] cargo;
    /// <summary>Count per PartKind, in enum order: the tier 1 parts.</summary>
    public int[] parts;
    /// <summary>The stock of parts of tiers above the first. Saves from before tiers don't have it: all their parts are tier 1.</summary>
    public System.Collections.Generic.List<PartStockData> tierParts;
    /// <summary>Creative mode is on. Saves from before it was added don't have it, so they load as off.</summary>
    public bool creative;
    /// <summary>The crafting machines' switches and stock targets. Saves from before crafting leave it unset (saved false), which loads the defaults.</summary>
    public CraftingSaveData crafting;
    /// <summary>The galaxy seed: made once for a new game, it fixes where every asteroid field is and what it is made of. Saves from before it was added load as 0, and the game makes one.</summary>
    public long galaxySeed;
    /// <summary>The one free Sensor Array (milestone 16) has been added to the part inventory. A save without it gets one on load, and the flag is set.</summary>
    public bool sensorGiven;
}
