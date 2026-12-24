using System;

/// <summary>
/// What the player's dealings have done to each station, saved with the player (player.json "stations"): a Trade station's credit pool and
/// stock, a Quest station's blueprint shop and standing, a Mining station's intake, an Exchange station's offers, which derelicts are looted. Each kind of station keeps its own part in a
/// partial file (StationBook.Trade.cs and so on) and fills in the partial methods below; a part not written yet just isn't saved.
/// Stations are keyed by StationKey: "g" + id for a generated one, "h:" + name for a home station (the same keys as JobLog).
/// Times are real UTC (Now), so a station recovers while the game is closed too.
/// </summary>
public sealed partial class StationBook
{
    /// <summary>The clock (real UTC). Tests replace it.</summary>
    public static Func<DateTime> Now = () => DateTime.UtcNow;

    /// <summary>The key of a station: "g" + its layout id when generated, else "h:" + its name.</summary>
    public static string StationKey(long generatedId, string name) => generatedId != 0 ? "g" + generatedId : "h:" + name;

    public StationBookData ToData()
    {
        var data = new StationBookData();
        SaveTrade(data);
        SaveBlueprintShops(data);
        SaveQuests(data);
        SaveCargo(data);
        SaveExchange(data);
        SaveDerelicts(data);
        SaveEngine(data);
        return data;
    }

    /// <summary>Restores saved data; null (a save from before stations kept anything) starts every station fresh.</summary>
    public void Apply(StationBookData data)
    {
        Clear();
        if (data == null) return;
        LoadTrade(data);
        LoadQuests(data); // before the shops: their open slots come from the standing
        LoadBlueprintShops(data);
        LoadCargo(data);
        LoadExchange(data);
        LoadDerelicts(data);
        LoadEngine(data);
    }

    /// <summary>Forgets everything (a new game).</summary>
    public void Clear()
    {
        ClearTrade();
        blueprintShops.Clear();
        quests.Clear();
        Target = null;
        QuestsMissing = false;
        ClearCargo();
        ClearExchange();
        ClearDerelicts();
        Engine.Clear();
    }

    partial void SaveTrade(StationBookData data);
    partial void LoadTrade(StationBookData data);
    partial void ClearTrade();
    partial void SaveCargo(StationBookData data);
    partial void LoadCargo(StationBookData data);
    partial void ClearCargo();
    partial void SaveExchange(StationBookData data);
    partial void LoadExchange(StationBookData data);
    partial void ClearExchange();
    partial void SaveDerelicts(StationBookData data);
    partial void LoadDerelicts(StationBookData data);
    partial void ClearDerelicts();
}

/// <summary>The saved form of StationBook. Each partial file adds its own fields.</summary>
[Serializable]
public sealed partial class StationBookData
{
}
