using System;
using System.Collections.Generic;

/// <summary>
/// One ship in ships.json (version 3, milestone 18): every ship is saved the same way, the one the player flies included (PilotedId says which).
/// Positions are galactic. Parts hold each part's own state: battery charge, bay matter, switches.
/// </summary>
[Serializable]
public sealed class ShipSaveData
{
    public int id;
    public string name;
    public ShipDesignData design;
    public GalacticPositionData position;
    public float[] rotation;
    public float[] velocity;
    public string order;
    public int followTarget;
    public float minFollow = VesselOrder.DefaultMin, maxFollow = VesselOrder.DefaultMax;
    public bool hasHold;
    public GalacticPositionData hold;
    public float[] holdRotation;
    public string unloadKind;
    public int unloadVessel = -1;
    public string unloadStation;
    public bool orderGiven = true;
    public bool hideMarker;
    public bool autopilot;
    public float transportAbove;
    public bool anchored;
    /// <summary>Each part's state (PartStates.ToData).</summary>
    public PartStateData[] parts;
    /// <summary>This ship's crafting machines' settings. Null: the defaults.</summary>
    public CraftingSaveData crafting;
    /// <summary>How much of each matter the ship keeps in reserve (absent in a save from before reserves: the defaults).</summary>
    public ReserveData[] reserves;
    public List<WeldSaveData> welds = new List<WeldSaveData>();
}

/// <summary>ships.json: every ship, the docking links between them and the fleet's drones.</summary>
[Serializable]
public sealed class ShipsSaveData
{
    public const int CurrentVersion = 3;
    public int version = CurrentVersion;
    public int nextId = 1;
    /// <summary>The id of the ship the player flies (0: none).</summary>
    public int pilotedId;
    public List<ShipSaveData> ships = new List<ShipSaveData>();
    public List<DockLinkData> links = new List<DockLinkData>();
    public List<TransportDroneData> drones = new List<TransportDroneData>();
    /// <summary>The groups the player made (none in a save from before groups).</summary>
    public List<FleetGroupData> groups = new List<FleetGroupData>();
    public bool drillShipGiven;
    public bool dockShipsGiven;
}

/// <summary>player.json (version 3): what belongs to the player, not to a ship.</summary>
[Serializable]
public sealed class PlayerData
{
    public const int CurrentVersion = 3;
    public int version = CurrentVersion;
    public int credits;
    /// <summary>Count per PartKind, in enum order: the tier 1 parts.</summary>
    public int[] parts;
    public List<PartStockData> tierParts;
    public bool creative;
    public long galaxySeed;
    public bool sensorGiven;
    /// <summary>The blueprints (false: a save from before them, which gets a new game's).</summary>
    public bool blueprintsSaved;
    public BlueprintData[] blueprints;
    /// <summary>The accepted jobs (absent in a save from before jobs).</summary>
    public JobLogData jobs;
    /// <summary>Each station's state (absent in a save from before stations kept any).</summary>
    public StationBookData stations;
    /// <summary>The First Hour questline (inactive in a save from before the start choice).</summary>
    public FirstHourData firstHour;
    /// <summary>The waypoints the player made (absent in a save from before them).</summary>
    public PlayerWaypointsData waypoints;
    /// <summary>The dying sun's age and flares (absent in a save from before it: that sun starts healthy).</summary>
    public SunClockData sun;
}

/// <summary>Reads the version 3 save files from their text. A file of another version or one that can't be parsed gives null (the game starts new); it never throws.</summary>
public static class SaveV3
{
    /// <summary>Tries to read the text with the given parser (JsonUtility.FromJson in the game); null on any failure or a version other than 3.</summary>
    public static ShipsSaveData LoadShips(string json, Func<string, ShipsSaveData> parse)
    {
        ShipsSaveData d = Parse(json, parse);
        return d != null && d.version == ShipsSaveData.CurrentVersion && d.ships != null ? d : null;
    }

    public static PlayerData LoadPlayer(string json, Func<string, PlayerData> parse)
    {
        PlayerData d = Parse(json, parse);
        return d != null && d.version == PlayerData.CurrentVersion ? d : null;
    }

    static T Parse<T>(string json, Func<string, T> parse) where T : class
    {
        if (string.IsNullOrWhiteSpace(json) || parse == null) return null;
        try { return parse(json); }
        catch (Exception) { return null; }
    }
}
