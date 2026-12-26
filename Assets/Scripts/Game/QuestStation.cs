using UnityEngine;

/// <summary>
/// The Quest station: jobs, standing and blueprints (QuestDesk, QuestPanel). It takes no bodies: its standing request for one is gone (the user, 2026-12-25);
/// the Mining station buys them.
/// </summary>
public class QuestStation : Station
{
    [Tooltip("Seed for the hand-placed station's job offers.")]
    [SerializeField] int seed = 20261205;

    /// <summary>The quest station the ship is at (the nearest station, when it is a Quest station), else the hand-placed one, else any.</summary>
    public static QuestStation Active
    {
        get
        {
            Player player = Player.Active;
            if (player != null && player.Station is QuestStation near) return near;
            QuestStation any = null;
            foreach (Station s in All)
            {
                if (!(s is QuestStation q) || q == null) continue;
                if (q.GeneratedId == 0) return q;
                if (any == null) any = q;
            }
            return any;
        }
    }

    public override StationKind Kind => StationKind.Quest;

    /// <summary>The station's name in saved jobs: its generated id, or its name for the hand-placed home station (stable between runs).</summary>
    public string JobKey => GeneratedId != 0 ? "g" + GeneratedId : "h:" + StationName;
    /// <summary>What this station's job offers are seeded from (see JobRules.MakeOffer).</summary>
    public long JobSeed => GeneratedId != 0 ? GeneratedId : seed;

    /// <summary>This station's blueprint shop in the player's save (null without a player).</summary>
    public StationTrade BlueprintShop(PlayerState state) => state != null ? state.Stations.BlueprintShopOf(JobKey, GeneratedId) : null;
}
