using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Transport bays of one ship and their cooldowns (ReadyAt, per ship), shared by a harvesting vessel (HarvestRunner) and launches by hand (FleetManager). One launch
/// uses every bay that is ready and sends the total of their loads (TransportRules.LoadOf each); each bay used cools down on its own.
/// </summary>
public static class TransportBays
{
    static readonly Dictionary<int, Dictionary<int, float>> readyAtByShip = new Dictionary<int, Dictionary<int, float>>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetStatics() => readyAtByShip.Clear();

    /// <summary>
    /// When each of a ship's bays (by part id) is ready again: one table per ship, shared by its Harvest order and every launch by hand (the
    /// Fleet menu's Transport tab), so a bay used by one is cooling down for the other too.
    /// </summary>
    public static Dictionary<int, float> ReadyAt(int shipId)
    {
        if (!readyAtByShip.TryGetValue(shipId, out Dictionary<int, float> table)) readyAtByShip[shipId] = table = new Dictionary<int, float>();
        return table;
    }

    /// <summary>Fills Ready with the built bays that are not cooling down; returns whether the ship has any built bay at all.</summary>
    public static bool Collect(ShipDesign design, Dictionary<int, float> readyAt, List<ShipPart> ready)
    {
        ready.Clear();
        bool any = false;
        if (design == null) return false;
        foreach (ShipPart part in design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.TransportBay) continue;
            any = true;
            if (readyAt != null && readyAt.TryGetValue(part.Id, out float at) && Time.time < at) continue;
            ready.Add(part);
        }
        return any;
    }

    /// <summary>Seconds until the first bay is ready again (0 when one is, or the ship has none).</summary>
    public static float CooldownLeft(ShipDesign design, Dictionary<int, float> readyAt)
    {
        float soonest = float.MaxValue;
        bool any = false;
        foreach (ShipPart part in design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.TransportBay) continue;
            any = true;
            float left = readyAt != null && readyAt.TryGetValue(part.Id, out float at) ? Mathf.Max(0f, at - Time.time) : 0f;
            soonest = Mathf.Min(soonest, left);
        }
        return any ? soonest : 0f;
    }

    /// <summary>The Mass the ready bays carry together, and the highest tier among them.</summary>
    public static float Load(List<ShipPart> ready, out int tier)
    {
        float load = 0f; tier = 1;
        foreach (ShipPart p in ready) { load += TransportRules.LoadOf(p); if (p.Tier > tier) tier = p.Tier; }
        return load;
    }

    /// <summary>Starts the cooldown of every bay in the list.</summary>
    public static void StartCooldown(List<ShipPart> used, Dictionary<int, float> readyAt)
    {
        foreach (ShipPart p in used) readyAt[p.Id] = Time.time + TransportRules.CooldownSeconds;
    }
}
