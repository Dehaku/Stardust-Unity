using System;
using System.Collections.Generic;

/// <summary>What the player and one Quest station know of each other: its standing points, and whether (and where) the player has docked there.</summary>
public sealed class QuestRecord
{
    public string Key { get; }
    /// <summary>The station's layout id (0 for the home station).</summary>
    public long Id { get; }
    /// <summary>Its name and place, known once visited.</summary>
    public string Name { get; internal set; }
    public GalacticPosition At { get; internal set; }
    /// <summary>The player has docked there, so the blueprint finder may tell what it sells.</summary>
    public bool Visited { get; internal set; }
    public int Points { get; internal set; }
    public int Level => StandingRules.LevelOf(Points);
    public StationTheme Theme => StationThemes.Of(Id);

    public QuestRecord(string key, long id) { Key = key; Id = id; Name = key.StartsWith("h:", StringComparison.Ordinal) ? key.Substring(2) : key; }
}

/// <summary>The blueprint the player is working toward, and the station it is to come from.</summary>
public sealed class BlueprintTarget
{
    public string StationKey;
    public PartType Part;
}

/// <summary>The Quest stations' standing, the visited ones and the target blueprint.</summary>
public sealed partial class StationBook
{
    readonly Dictionary<string, QuestRecord> quests = new Dictionary<string, QuestRecord>();

    /// <summary>Every Quest station dealt with so far.</summary>
    public IEnumerable<QuestRecord> Quests => quests.Values;
    /// <summary>The blueprint picked as the target, or null.</summary>
    public BlueprintTarget Target { get; private set; }
    /// <summary>The saved data had no standings (a save from before them): PlayerState then works them out from the jobs done.</summary>
    internal bool QuestsMissing { get; private set; }

    /// <summary>The layout id in a station's key ("g123" is 123; a home station, "h:...", is 0).</summary>
    public static long IdOf(string key) => key != null && key.Length > 1 && key[0] == 'g' && long.TryParse(key.Substring(1), out long id) ? id : 0;

    /// <summary>A Quest station's record, made on first use.</summary>
    public QuestRecord QuestOf(string key)
    {
        if (!quests.TryGetValue(key, out QuestRecord q)) quests[key] = q = new QuestRecord(key, IdOf(key));
        return q;
    }

    /// <summary>The player docked at a Quest station: it is remembered by name and place. True the first time.</summary>
    public bool Visit(string key, string name, GalacticPosition at)
    {
        QuestRecord q = QuestOf(key);
        bool first = !q.Visited;
        q.Visited = true;
        if (!string.IsNullOrEmpty(name)) q.Name = name;
        q.At = at;
        return first;
    }

    /// <summary>Adds standing for a job done. Returns the level reached when it went up, else 0.</summary>
    public int AddStanding(string key, int gained)
    {
        QuestRecord q = QuestOf(key);
        int before = q.Level;
        q.Points = StandingRules.Add(q.Points, gained);
        if (q.Level == before) return 0;
        if (blueprintShops.TryGetValue(key, out StationTrade shop)) Settle(shop);
        return q.Level;
    }

    /// <summary>Gives a blueprint shop what the station's standing gives: open slots and the discount.</summary>
    void Settle(StationTrade shop)
    {
        int level = quests.TryGetValue(shop.Key, out QuestRecord q) ? q.Level : 1;
        shop.SetStanding(StandingRules.SlotsOpen(level), StandingRules.Discount(level));
    }

    /// <summary>Picks the target blueprint (a null key picks none).</summary>
    public void SetTarget(string stationKey, PartType part) =>
        Target = string.IsNullOrEmpty(stationKey) ? null : new BlueprintTarget { StationKey = stationKey, Part = part };

    public bool IsTarget(string stationKey, PartType part) => Target != null && Target.StationKey == stationKey && Target.Part == part;

    void SaveQuests(StationBookData data)
    {
        var list = new List<QuestStationData>();
        foreach (QuestRecord q in quests.Values)
            if (q.Visited || q.Points > 0) list.Add(new QuestStationData { key = q.Key, name = q.Name, at = q.At.ToData(), visited = q.Visited, points = q.Points });
        data.quests = list.ToArray();
        data.questsSaved = true;
        data.targetStation = Target != null ? Target.StationKey : null;
        data.targetPart = Target != null ? Target.Part.Kind.ToString() : null;
        data.targetTier = Target != null ? Target.Part.Tier : 0;
    }

    void LoadQuests(StationBookData data)
    {
        QuestsMissing = !data.questsSaved;
        if (data.quests != null)
            foreach (QuestStationData d in data.quests)
            {
                if (d == null || string.IsNullOrEmpty(d.key)) continue;
                QuestRecord q = QuestOf(d.key);
                if (!string.IsNullOrEmpty(d.name)) q.Name = d.name;
                q.At = d.at.ToPosition();
                q.Visited = d.visited;
                q.Points = Math.Max(0, d.points);
            }
        if (!string.IsNullOrEmpty(data.targetStation) && PartKindNames.TryParse(data.targetPart, out PartKind kind) && data.targetTier > 0)
            SetTarget(data.targetStation, new PartType(kind, data.targetTier));
    }

    /// <summary>
    /// For a save from before standing: each station's points come from the jobs it has had done (one each) and the locked blueprints its handed-in Mass had
    /// already revealed there, so nobody loses one.
    /// </summary>
    internal void StandingFromJobs(JobLog jobs)
    {
        QuestsMissing = false;
        foreach (KeyValuePair<string, int> d in jobs.CompletedByStation()) QuestOf(d.Key).Points = Math.Max(QuestOf(d.Key).Points, d.Value);
        foreach (StationTrade shop in blueprintShops.Values)
        {
            int revealed = shop.SlotsByMass;
            if (revealed == 0) continue;
            QuestRecord q = QuestOf(shop.Key);
            q.Points = Math.Max(q.Points, StandingRules.LevelPoints[StandingRules.LevelForSlot(revealed - 1) - 1]);
        }
        foreach (StationTrade shop in blueprintShops.Values) Settle(shop);
    }
}

public sealed partial class StationBookData
{
    /// <summary>Standing and visited places of the Quest stations; questsSaved is false in a save from before them.</summary>
    public bool questsSaved;
    public QuestStationData[] quests;
    /// <summary>The target blueprint (empty for none).</summary>
    public string targetStation, targetPart;
    public int targetTier;
}

[Serializable]
public sealed class QuestStationData
{
    public string key, name;
    public GalacticPositionData at;
    public bool visited;
    public int points;
}
