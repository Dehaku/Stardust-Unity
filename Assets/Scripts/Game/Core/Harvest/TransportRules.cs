using System;

/// <summary>What a vessel with a Transport bay does when it has cargo to send.</summary>
public enum LaunchDecision
{
    /// <summary>Launch the drone now (the bay is ready and the batteries hold the launch's electricity).</summary>
    Launch,
    /// <summary>The batteries could pay for the launch but hold too little now: wait for the charge (the solar generators refill them).</summary>
    WaitForCharge,
    /// <summary>The bay is busy (it launched a drone a moment ago): wait.</summary>
    BayBusy,
    /// <summary>Even full batteries could not pay for the launch (too far): the vessel flies to the target instead.</summary>
    FlyInstead,
}

/// <summary>
/// The Transport bay's numbers and rules (milestone 15; PARTS.md, IDEAS.md Transfers). A vessel with a bay doesn't fly its cargo anywhere: it
/// launches a drone, a small box that carries the cargo to the target and deposits it there. The launch costs electricity from the batteries that
/// rises with the distance, flat up to FlatRangeMetres and then doubling every DoublingMetres, so vessels are encouraged to stay close:
/// 100 kJ up to 300 m, 200 kJ at 600 m, 400 at 900, 800 at 1.2 km, 3.2 MJ at 1.8 km, 12.8 MJ at 2.4 km (more than a tier 1 battery holds: past about
/// 2.3 km a vessel with one battery flies instead). A bay carries LoadPerLaunch Mass of cargo at tier 1 and more with its tier, by the same rule as
/// every part's output (its blocks times the size bonus: 2,835 at tier 2). A drone is plain data (TransportDrone): its place is a GalacticPosition and
/// it flies by arithmetic, so a shift of the floating origin or a vessel freezing far away changes nothing about it. Plain C#, tested in EditMode.
/// </summary>
public static class TransportRules
{
    /// <summary>A launch costs the base amount up to this far, in metres.</summary>
    public const float FlatRangeMetres = 300f;
    /// <summary>Past the flat range the cost doubles every this many metres.</summary>
    public const float DoublingMetres = 300f;
    /// <summary>The electricity of a launch up to the flat range, in kJ.</summary>
    public const float BaseCostKJ = 100f;
    /// <summary>The Mass one tier 1 bay carries in a drone.</summary>
    public const float LoadPerLaunch = 100f;
    /// <summary>Seconds a bay needs between launches.</summary>
    public const float CooldownSeconds = 5f;
    /// <summary>How fast a drone flies, in metres a second (it is not a Rigidbody: it never reaches the physics).</summary>
    public const float DroneSpeed = 40f;
    /// <summary>A drone has arrived when it is this close to its destination, in metres.</summary>
    public const double ArriveMetres = 4.0;
    /// <summary>Seconds after a launch that the bay makes its Low heat (a pulse, not a continuous load).</summary>
    public const float LaunchHeatSeconds = 2f;

    /// <summary>The electricity a launch over this distance costs, in kJ: continuous, flat then doubling.</summary>
    public static float CostKJ(double metres)
    {
        if (!(metres > FlatRangeMetres)) return BaseCostKJ;
        return BaseCostKJ * (float)Math.Pow(2.0, (metres - FlatRangeMetres) / DoublingMetres);
    }

    /// <summary>The least share of a full launch's cost any launch pays (a few grams still cost a little).</summary>
    public const float MinLoadShare = 0.01f;

    /// <summary>How much of a full launch a load is: Mass over the bays' load per launch, from MinLoadShare up to 1 (full loads and no known load are 1).</summary>
    public static float LoadShare(float mass, float load)
    {
        if (!(load > 0f)) return 1f;
        return Math.Max(MinLoadShare, Math.Min(1f, mass / load));
    }

    /// <summary>The electricity a launch carrying Mass costs, in kJ: the full launch's cost over this distance times the share of a full load it carries.</summary>
    public static float CostKJ(double metres, float mass, float load) => CostKJ(metres) * LoadShare(mass, load);

    /// <summary>The Mass one launch of a bay of this tier may carry.</summary>
    public static float LoadAt(PartDef def, int tier) => LoadPerLaunch * def.OutputScaleAt(tier);

    /// <summary>The Mass one launch of a placed bay may carry.</summary>
    public static float LoadOf(ShipPart part) => LoadAt(part.Def, part.Tier);

    /// <summary>
    /// Launch, wait or fly. StoredKJ and CapacityKJ are the batteries' (ShipPower): a launch that even a full battery could not pay for is
    /// never waited for; the vessel flies instead. Share: of a full launch the load is (LoadShare), which scales the cost.
    /// </summary>
    public static LaunchDecision Decide(double metres, float storedKJ, float capacityKJ, bool bayReady, float share = 1f)
    {
        float cost = CostKJ(metres) * share;
        if (capacityKJ < cost) return LaunchDecision.FlyInstead;
        if (!bayReady) return LaunchDecision.BayBusy;
        return storedKJ >= cost ? LaunchDecision.Launch : LaunchDecision.WaitForCharge;
    }
}

/// <summary>
/// A drone in flight, as data: whose cargo it carries, where it is and where it is going. It homes on its destination (the target vessel or
/// station, wherever that is now: the caller gives the place each step), and when the target is gone it turns back for the sender. Arriving is
/// the caller's business (deposit the cargo; Unload says what didn't fit).
/// </summary>
public sealed class TransportDrone
{
    public int Id;
    /// <summary>The vessel (or the ship the player flies) that launched it.</summary>
    public int FromId;
    /// <summary>The vessel or station it carries the cargo to.</summary>
    public UnloadTarget To;
    public GalacticPosition Position;
    /// <summary>It is flying back to the sender (the target was gone, or had no room for all of it).</summary>
    public bool Returning;
    /// <summary>Seconds since the launch.</summary>
    public float Age;
    /// <summary>The tier of the bay that launched it (the size of its box).</summary>
    public int Tier = 1;
    public readonly float[] Cargo = new float[ShipStorage.MatterCount];

    /// <summary>The Mass it carries.</summary>
    public float Mass { get { float t = 0f; for (int i = 0; i < Cargo.Length; i++) t += Cargo[i]; return t; } }

    /// <summary>Where it is flying to now: its target, or the sender when it is on its way back.</summary>
    public UnloadTarget Destination => Returning ? UnloadTarget.Vessel(FromId) : To;

    /// <summary>
    /// Takes up to MaxMass of the storage's cargo into the drone, a share of every kind of matter held (so it is the same mix, and a full
    /// storage doesn't give up only its first kind). Returns the Mass loaded.
    /// </summary>
    public float Load(IMatterStore from, float maxMass, Vec3 at = default)
    {
        float used = from.Used;
        if (!(used > 0f) || !(maxMass > 0f)) return 0f;
        float share = Math.Min(1f, maxMass / used);
        float loaded = 0f;
        for (int i = 0; i < Cargo.Length; i++)
        {
            float took = from.Take((Matter)i, from.Amount((Matter)i) * share, at);
            Cargo[i] += took;
            loaded += took;
        }
        return loaded;
    }

    /// <summary>Takes up to MaxMass of one kind of matter only (a launch by hand that sends just that). Returns the Mass loaded.</summary>
    public float LoadOne(IMatterStore from, Matter matter, float maxMass, Vec3 at = default)
    {
        float want = Math.Min(maxMass, from.Amount(matter));
        if (!(want > 0f)) return 0f;
        float took = from.Take(matter, want, at);
        Cargo[(int)matter] += took;
        return took;
    }

    /// <summary>Takes these amounts (Mass by Matter) into the drone, or what there is of them: several matters that leave together. Returns the Mass loaded.</summary>
    public float LoadThese(IMatterStore from, float[] masses, Vec3 at = default)
    {
        float loaded = 0f;
        for (int i = 0; i < Cargo.Length && i < masses.Length; i++) if (masses[i] > 0f) loaded += LoadOne(from, (Matter)i, masses[i], at);
        return loaded;
    }

    /// <summary>
    /// What Load would take from these amounts (each matter's share, up to MaxMass), or only Matter's when Only is 0 or more: the mix a
    /// launch would carry, for its price before it goes.
    /// </summary>
    public static float[] Mix(IMatterStore from, float maxMass, int only = -1)
    {
        var mix = new float[ShipStorage.MatterCount];
        if (only >= 0 && only < mix.Length) { mix[only] = Math.Min(maxMass, from.Amount((Matter)only)); return mix; }
        float used = from.Used;
        if (!(used > 0f) || !(maxMass > 0f)) return mix;
        float share = Math.Min(1f, maxMass / used);
        for (int i = 0; i < mix.Length; i++) mix[i] = from.Amount((Matter)i) * share;
        return mix;
    }

    /// <summary>Puts what the storage has room for into it. Returns the Mass left in the drone.</summary>
    public float Unload(IMatterStore into, Vec3 at = default)
    {
        float left = 0f;
        for (int i = 0; i < Cargo.Length; i++)
        {
            if (!(Cargo[i] > 0f)) continue;
            Cargo[i] -= into.Deposit((Matter)i, Cargo[i], at);
            if (Cargo[i] < 1e-5f) Cargo[i] = 0f;
            left += Cargo[i];
        }
        return left;
    }

    /// <summary>Flies Seconds toward the place. True when it has arrived (within ArriveMetres of it).</summary>
    public bool Step(GalacticPosition destination, double seconds)
    {
        Age += (float)seconds;
        Double3 to = destination - Position;
        double distance = to.Length;
        if (distance > TransportRules.ArriveMetres)
        {
            double move = Math.Min(distance, TransportRules.DroneSpeed * seconds);
            Position = Position + to * (move / distance);
            distance -= move;
        }
        return distance <= TransportRules.ArriveMetres;
    }

    public TransportDroneData ToData() => new TransportDroneData
    {
        id = Id, from = FromId, toKind = To.Kind.ToString(), toVessel = To.VesselId, toStation = To.StationName, position = Position.ToData(), returning = Returning, age = Age, tier = Tier, cargo = (float[])Cargo.Clone(),
    };

    public static TransportDrone FromData(TransportDroneData d)
    {
        if (d == null) return null;
        UnloadTarget to = UnloadTarget.FromSave(d.toKind, d.toVessel, d.toStation);
        if (to.Kind == UnloadKind.None) return null; // a drone with nowhere to go can't be flown
        var drone = new TransportDrone { Id = d.id, FromId = d.from, To = to, Position = d.position.ToPosition(), Returning = d.returning, Age = d.age, Tier = Math.Max(1, d.tier) };
        if (d.cargo != null) Array.Copy(d.cargo, drone.Cargo, Math.Min(d.cargo.Length, drone.Cargo.Length)); // a save from before more kinds of matter keeps what it had
        return drone;
    }
}

/// <summary>A drone in the fleet save (JsonUtility friendly). The fleet file keeps a list of these: a drone in flight when the game stops carries on when it starts.</summary>
[Serializable]
public sealed class TransportDroneData
{
    public int id, from;
    public string toKind, toStation;
    public int toVessel = -1;
    public GalacticPositionData position;
    public bool returning;
    public float age;
    public int tier;
    public float[] cargo;
}
