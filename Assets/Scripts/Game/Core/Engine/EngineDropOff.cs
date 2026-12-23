using System;

/// <summary>What the engine site did (or would do) with a delivery from a Transport drone or a harvester.</summary>
public struct EngineDrop
{
    /// <summary>The Mass that went into the planet vault, and the Mass handed over to the projects.</summary>
    public double Stored, HandedOver;
    /// <summary>What the handed over part pays.</summary>
    public int Credits;
    /// <summary>A council contract was filled by it.</summary>
    public bool ContractFilled;
    public double Taken => Stored + HandedOver;
}

/// <summary>
/// The Celestial Engine as a place to send cargo to (UnloadKind.Engine): each matter goes into the planet vault while that has room, and what doesn't fit
/// (or all of it, before there is a vault) is handed over to the projects for pay, as in the engine's own window. Offered once the Survey camp stands,
/// since before that the site pays nothing. Plain C#.
/// </summary>
public static class EngineDropOff
{
    public const string SiteName = "Celestial Engine";

    /// <summary>Whether the site takes deliveries: the Survey camp stands.</summary>
    public static bool Offered(EngineProject project) => project != null && project.Done(EngineSection.SurveyCamp);

    /// <summary>A delivery made now would start going into the vault (it is built and not full).</summary>
    public static bool IntoVault(EngineProject project) => project != null && !project.Vault.IsFull;

    /// <summary>"Celestial Engine (vault)" or "Celestial Engine (hand over)".</summary>
    public static string Label(EngineProject project) => SiteName + " " + Note(project);

    /// <summary>"(vault)" or "(hand over)": which of the two a delivery made now goes to.</summary>
    public static string Note(EngineProject project) => IntoVault(project) ? "(vault)" : "(hand over)";

    /// <summary>What delivering this cargo (Mass by Matter) would do now. Changes nothing.</summary>
    public static EngineDrop Quote(EngineProject project, float[] cargo)
    {
        var sum = new EngineDrop();
        if (!Offered(project) || cargo == null) return sum;
        double room = project.Vault.FreeRoom;
        for (int i = 0; i < cargo.Length; i++)
        {
            if (!(cargo[i] > 0f)) continue;
            double stored = Math.Min(cargo[i], room);
            room -= stored;
            sum.Stored += stored;
            Add(ref sum, project.Quote((Matter)i, cargo[i] - stored));
        }
        return sum;
    }

    /// <summary>Delivers a drone's cargo: what the site takes leaves the array (Organic Goo stays when the vault has no room for it). The caller pays Credits.</summary>
    public static EngineDrop Deliver(EngineProject project, float[] cargo)
    {
        var sum = new EngineDrop();
        if (!Offered(project) || cargo == null) return sum;
        for (int i = 0; i < cargo.Length; i++)
        {
            if (!(cargo[i] > 0f)) continue;
            cargo[i] = Math.Max(0f, cargo[i] - (float)DeliverOne(project, (Matter)i, cargo[i], ref sum));
            if (cargo[i] < 1e-5f) cargo[i] = 0f;
        }
        return sum;
    }

    /// <summary>Delivers everything in a ship's hold. The caller pays Credits.</summary>
    public static EngineDrop Deliver(EngineProject project, IMatterStore hold)
    {
        var sum = new EngineDrop();
        if (!Offered(project) || hold == null) return sum;
        for (int i = 0; i < ShipStorage.MatterCount; i++)
        {
            var m = (Matter)i;
            float held = hold.Amount(m);
            if (!(held > 0f) || !Takes(project, m)) continue;
            float took = hold.Take(m, held);
            double left = took - DeliverOne(project, m, took, ref sum);
            if (left > 1e-5) hold.Deposit(m, (float)left, Vec3.Zero);
        }
        return sum;
    }

    /// <summary>Whether the site takes any of this matter now.</summary>
    public static bool Takes(EngineProject project, Matter matter) => Offered(project) && (!project.Vault.IsFull || MatterInfo.Tradeable(matter));

    /// <summary>Whether the site takes anything this hold has (true for an empty hold).</summary>
    public static bool TakesAny(EngineProject project, IMatterStore hold)
    {
        if (!Offered(project) || hold == null) return false;
        if (!project.Vault.IsFull || hold.IsEmpty) return true;
        for (int i = 0; i < ShipStorage.MatterCount; i++) if (MatterInfo.Tradeable((Matter)i) && hold.Amount((Matter)i) > 0.01f) return true;
        return false;
    }

    static double DeliverOne(EngineProject project, Matter matter, double mass, ref EngineDrop sum)
    {
        double stored = project.Vault.Add(matter, mass);
        sum.Stored += stored;
        if (!(mass - stored > 1e-6)) return mass;
        EngineDelivery d = project.HandOver(matter, mass - stored);
        Add(ref sum, d);
        return stored + d.Taken;
    }

    static void Add(ref EngineDrop sum, EngineDelivery d)
    {
        sum.HandedOver += d.Taken;
        sum.Credits += d.Credits;
        sum.ContractFilled |= d.ContractFilled;
    }

    /// <summary>What was done, in words: "stored 80 Mass in the planet vault", "handed over 80 Mass for 1,200 cr", or both.</summary>
    public static string Describe(EngineDrop d)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        string stored = d.Stored > 0.005 ? "stored " + d.Stored.ToString("#,0.#", c) + " Mass in the planet vault" : null;
        string handed = d.HandedOver > 0.005 ? "handed over " + d.HandedOver.ToString("#,0.#", c) + " Mass" + (d.Credits > 0 ? " for " + d.Credits.ToString("N0", c) + " cr" : "") : null;
        return stored != null && handed != null ? stored + " and " + handed : stored ?? handed ?? "delivered nothing";
    }
}
