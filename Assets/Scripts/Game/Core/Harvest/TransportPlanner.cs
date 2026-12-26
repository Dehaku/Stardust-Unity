using System;
using System.Collections.Generic;

/// <summary>The result of checking a manual Transport bay launch (the Fleet menu's strip at the bottom).</summary>
public struct ManualLaunchPlan
{
    public bool CanLaunch;
    /// <summary>Null when it can launch; else why not, in words for the strip.</summary>
    public string Why;
    /// <summary>The Mass the drone would carry: the hold's, up to the bays' load.</summary>
    public float Mass;
    public double Metres;
    /// <summary>From TransportRules.CostKJ(metres, mass, load): the full launch's cost scaled to the share of a full load carried; the same number that is charged.</summary>
    public float CostKJ;
    public float StoredKJ;
    /// <summary>The launch could go but the bays are cooling down (a queue of launches waits for it).</summary>
    public bool Cooling;
    /// <summary>The launch could go once the batteries hold enough (a queue of launches waits for that too).</summary>
    public bool Charging;
    /// <summary>It can go now, or by itself after a wait: worth queueing.</summary>
    public bool CanQueue => CanLaunch || Cooling || Charging;
    /// <summary>What a Trade station, or a hand-over at the Celestial Engine, would pay for the load (0 for a ship). Set by the caller, which knows the place.</summary>
    public int SaleCredits;
    /// <summary>A launch to the Celestial Engine: the Mass that would go into the planet vault.</summary>
    public double VaultMass;
    /// <summary>Seconds the drone takes to get there (TransportRules.DroneSpeed).</summary>
    public double FlightSeconds => Metres / TransportRules.DroneSpeed;

    /// <summary>"Sends 80 Mass, 240 m, about 100 kJ (battery 9,500 kJ)".</summary>
    public string Line => $"Sends {Mass:0} Mass, {Metres:0} m, about {CostKJ:0} kJ (battery {StoredKJ:0} kJ)";
}

/// <summary>
/// Milestone 16: how much a Transport bay sends and when. Load per launch is the total of every built bay; "Transport when Mass is above" is a
/// number per Harvest order between 1 and that load (default 100, or the load when that is lower); the manual launch of the player's own ship
/// is checked here with the same TransportRules numbers the launch is charged by. Plain C#, tested in EditMode.
/// </summary>
public static class TransportPlanner
{
    public const float DefaultThreshold = 100f;
    public const float MinThreshold = 1f;

    /// <summary>The Mass one launch may carry: every built Transport bay's load added up.</summary>
    public static float TotalLoad(IEnumerable<ShipPart> parts)
    {
        float load = 0f;
        foreach (ShipPart p in parts) if (p.Kind == PartKind.TransportBay && p.Built) load += TransportRules.LoadOf(p);
        return load;
    }

    /// <summary>The threshold to use: the saved one (0 or less: not set) made to fit 1 .. load; the default is 100 or the load if lower.</summary>
    public static float Threshold(float saved, float load)
    {
        if (!(load > 0f)) return 0f;
        float want = saved > 0f ? saved : DefaultThreshold;
        return Math.Max(Math.Min(MinThreshold, load), Math.Min(want, load));
    }

    /// <summary>The hold is above the threshold, so a bay vessel launches. At or above counts (a threshold of 100 sends a hold of exactly 100).</summary>
    public static bool Due(float cargoUsed, float threshold) => threshold > 0f && cargoUsed >= threshold;

    /// <summary>Whether a manual launch can go ahead now, and what it would do.</summary>
    public static ManualLaunchPlan Manual(bool hasBay, bool hasTarget, float load, float cargoUsed, double metres, float storedKJ, float capacityKJ, float cooldownLeft)
    {
        float mass = Math.Min(load, cargoUsed);
        var plan = new ManualLaunchPlan { Mass = mass, Metres = metres, CostKJ = TransportRules.CostKJ(metres, mass, load), StoredKJ = storedKJ };
        if (!hasBay) plan.Why = "This ship has no Transport bay";
        else if (!hasTarget) plan.Why = "Choose a vessel or station to send to";
        else if (!(cargoUsed > 0.01f)) plan.Why = "The hold is empty";
        else if (!(capacityKJ > 0f)) plan.Why = "No working battery to launch with: build one, or switch one on";
        else if (capacityKJ < plan.CostKJ) plan.Why = $"Too far: needs {plan.CostKJ:0} kJ, the batteries hold {capacityKJ:0} at most. Fly closer";
        else if (cooldownLeft > 0f) { plan.Cooling = true; plan.Why = $"The bay is cooling down: {cooldownLeft:0.#} s"; }
        else if (storedKJ < plan.CostKJ) { plan.Charging = true; plan.Why = $"Not enough charge: needs {plan.CostKJ:0} kJ, battery {storedKJ:0} kJ. Let it recharge"; }
        plan.CanLaunch = plan.Why == null;
        return plan;
    }
}
