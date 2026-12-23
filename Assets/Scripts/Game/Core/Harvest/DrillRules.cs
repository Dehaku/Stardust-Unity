using System;

/// <summary>
/// The Mining Drill's numbers and rules (milestone 15). A drill is a part pressed against a body: while its box touches the body it takes Mass
/// from the nearest solid voxel to it, one voxel after another, straight into the ship's cargo. It is not a cannon: no shots, no chips.
///
/// The rate is 1 Mass a second at tier 1 and scales like any part's output (its blocks times the size bonus, PartDef.OutputScaleAt). It draws
/// 1 kW per block while it drills (PartDef.PowerUse) and makes Medium heat (PartHeat).
///
/// A voxel holds Mass in the density above the surface level: 127 units (density 128 to 255) are one full voxel of rock, 10 Mass per cubic
/// metre. The drill takes whole density units, so what the voxel loses, the cargo gains and the body's ledger drops by, exactly: the budget
/// of Mass it may take (DrillBudget) carries the remainder from step to step. A voxel with no visible rock left is cleared right down, so the
/// hole is clean. Plain C#, no Unity types, so the rules are tested in EditMode.
/// </summary>
public static class DrillRules
{
    /// <summary>Mass a tier 1 drill takes a second (a block of it, before the size bonus).</summary>
    public const float MassPerSecond = 1f;
    /// <summary>Seconds between drilling steps: each step takes what the time since the last one allows (the voxel edits are queued by Voxelica, so not every physics step).</summary>
    public const float StepSeconds = 0.2f;
    /// <summary>The budget banks at most this many seconds of the rate (a step that couldn't run, waiting for Voxelica, makes up for itself, but not for ever).</summary>
    public const float BankSeconds = 1f;
    /// <summary>How far outside the part's box a collider still counts as touching it, in metres.</summary>
    public const float TouchMargin = 0.15f;
    /// <summary>The nearest voxel must be within the touch margin and this many voxels of the box (a voxel's centre sits inside the surface).</summary>
    public const float ReachVoxels = 1.5f;
    /// <summary>The nearest voxels kept to drill through, nearest first, before the search is run again.</summary>
    public const int NearestKept = 24;
    /// <summary>Most voxels one drill touches in one step (a huge drill must not stall the frame).</summary>
    public const int MaxVoxelsPerStep = 64;
    /// <summary>Voxel reads one search may make (the search window of a big drill is cut to this).</summary>
    public const int MaxSearchReads = 60000;
    /// <summary>Seconds a drill counts as working after it last took Mass (the glow, the sound and the power draw follow it).</summary>
    public const float WorkHold = 0.3f;

    /// <summary>The density Voxelica draws the surface at (AsteroidBody.SurfaceLevel): at or below it a voxel has no rock.</summary>
    public const int SurfaceLevel = 128;
    /// <summary>The highest density (a full voxel).</summary>
    public const int MaxDensity = 255;
    /// <summary>Density units above the surface level that make a full voxel of rock (AsteroidBody.VisibleRange).</summary>
    public const float VisibleRange = MaxDensity - SurfaceLevel;
    /// <summary>Mass of a cubic metre of rock (AsteroidOres.MassPerCubicMetre).</summary>
    public const float MassPerCubicMetre = 10f;

    /// <summary>What a drill of this tier takes a second, in Mass: 1 per block times the size bonus.</summary>
    public static float Rate(PartDef def, int tier) => MassPerSecond * def.OutputScaleAt(tier);

    /// <summary>What a placed drill takes a second, in Mass.</summary>
    public static float Rate(ShipPart part) => Rate(part.Def, part.Tier);

    /// <summary>The Mass one density unit of a voxel this wide (in metres) holds.</summary>
    public static float UnitMass(float voxelMetres) => MassPerCubicMetre * voxelMetres * voxelMetres * voxelMetres / VisibleRange;

    /// <summary>The Mass of the visible rock in a voxel of this width and density (0 when it is not solid).</summary>
    public static float VoxelMass(int density, float voxelMetres) => Math.Max(0, density - SurfaceLevel) * UnitMass(voxelMetres);

    /// <summary>A voxel has visible rock (the drill's target is the nearest of these).</summary>
    public static bool IsSolid(int density) => density > SurfaceLevel;

    /// <summary>How far from the part's box a voxel's centre may be and still be drilled, in metres.</summary>
    public static float Reach(float voxelMetres) => TouchMargin + ReachVoxels * voxelMetres;

    /// <summary>
    /// How far a point is from a box centred on the origin with these half sizes (0 inside it). The point is in the box's own frame: for a
    /// drill, the part's, turned with the ship.
    /// </summary>
    public static float DistanceToBox(float x, float y, float z, float halfX, float halfY, float halfZ)
    {
        float dx = Math.Max(0f, Math.Abs(x) - halfX), dy = Math.Max(0f, Math.Abs(y) - halfY), dz = Math.Max(0f, Math.Abs(z) - halfZ);
        return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// How many whole density units to take from a voxel this step: what the budget covers, no more than the voxel has visible, and no more than
    /// the cargo has room for. MassTaken is those units' Mass. A budget too small for one unit takes none and keeps its Mass for the next step.
    /// </summary>
    public static int Take(float budgetMass, float unitMass, int visibleUnits, float roomMass, out float massTaken)
    {
        massTaken = 0f;
        if (!(unitMass > 0f) || visibleUnits <= 0 || !(budgetMass > 0f) || !(roomMass > 0f)) return 0;
        int byBudget = (int)Math.Floor(budgetMass / unitMass + 1e-4f);
        int byRoom = (int)Math.Floor(roomMass / unitMass + 1e-4f);
        int units = Math.Min(visibleUnits, Math.Min(byBudget, byRoom));
        if (units <= 0) return 0;
        massTaken = units * unitMass;
        return units;
    }

    /// <summary>
    /// The density to remove from a voxel after taking Units of its Mass: just those units, or, when that was all its visible rock, all of its
    /// density (the part below the surface level holds no Mass, and leaving it would leave a ghost voxel in the hole's wall).
    /// </summary>
    public static int RemoveFor(int units, int density) => units >= density - SurfaceLevel ? density : units;

    /// <summary>Each drill hit throws off this share of the Mass it took as extra, loose chips (taken from the body on top of what goes into the cargo).</summary>
    public const float ChipRatio = 0.25f;
    /// <summary>The extra Mass is gathered and released as a spray once it adds up to this much: about 4 seconds of one tier 1 drill, chips of about 0.3 each.</summary>
    public const float ChipReleaseMass = 1f;
    /// <summary>Most chips one release makes.</summary>
    public const int ChipsPerRelease = 5;
    /// <summary>No extra chips are made while this many chips exist already (CannonChips.MaxAlive is 160 for every chip source together).</summary>
    public const int ChipsAliveLimit = 100;
    /// <summary>Seconds a freshly thrown chip isn't taken back by the drill that threw it.</summary>
    public const float ChipLeaveSeconds = 1.5f;
    /// <summary>How fast the spray leaves the surface, in metres a second.</summary>
    public const float ChipSpeed = 3f;

    /// <summary>
    /// The extra density units to take beside Units (ChipRatio of them). Fractions carry from one hit to the next, so the long-run share is exact.
    /// </summary>
    public static int ExtraUnits(int units, ref float carry)
    {
        if (units <= 0) return 0;
        float want = units * ChipRatio + carry;
        int whole = (int)Math.Floor(want);
        carry = want - whole;
        return whole;
    }

    /// <summary>The extra units to take out of a voxel: Extra, but no more than the visible rock the hit leaves in it.</summary>
    public static int ExtraWithin(int units, int extra, int visibleUnits) => Math.Max(0, Math.Min(extra, visibleUnits - units));

    /// <summary>The chips are made only while there is room for them.</summary>
    public static bool ChipsAllowed(int alive) => alive < ChipsAliveLimit;

    /// <summary>How many chips a release of this much Mass makes.</summary>
    public static int ChipCount(float pool) => pool < ChipReleaseMass ? 0 : Math.Min(ChipsPerRelease, CannonChips.CountFor(pool));

    /// <summary>
    /// One density unit of the voxel holds more than the drill takes in a second: a planet's voxels are 25 m wide and a unit is 1,230 Mass, more than a small
    /// hold has room for. Such rock is paid into the cargo as it is drilled, and the voxel loses a unit each time that much has been paid (DrillAdvance).
    /// </summary>
    public static bool PaidInParts(float unitMass, float rate) => unitMass > rate * BankSeconds;

    /// <summary>The most Mass a budget may hold: a second of the rate, or one density unit of the voxel it is working on when that is more (a big voxel's unit is lumps of Mass).</summary>
    public static float BankLimit(float rate, float unitMass) => Math.Max(rate * BankSeconds, unitMass * 1.01f);
}

/// <summary>What a drill has been paid for out of rock whose density units are too big to take in one go, and not yet taken from the body.</summary>
public sealed class DrillAdvance
{
    float paid;

    /// <summary>Mass paid out that the rock hasn't lost yet: always under one unit after Settle.</summary>
    public float Paid => paid;

    public void Pay(float mass) { if (mass > 0f) paid += mass; }

    /// <summary>The whole density units the rock now owes, at most what the voxel has to show. What is over waits for the next voxel.</summary>
    public int Settle(float unitMass, int visibleUnits)
    {
        if (!(unitMass > 0f) || visibleUnits <= 0) return 0;
        int units = Math.Min(visibleUnits, (int)Math.Floor(paid / unitMass + 1e-4f));
        if (units <= 0) return 0;
        paid = Math.Max(0f, paid - units * unitMass);
        return units;
    }
}

/// <summary>The Mass a drill may still take: it grows with the time and the rate, and what a step takes comes off it.</summary>
public sealed class DrillBudget
{
    float mass;

    /// <summary>Mass the drill may take now.</summary>
    public float Mass => mass;

    /// <summary>Adds Seconds of the Rate, up to Limit (see DrillRules.BankLimit).</summary>
    public void Add(float seconds, float rate, float limit)
    {
        if (seconds > 0f && rate > 0f) mass = Math.Min(mass + seconds * rate, Math.Max(limit, 0f));
    }

    /// <summary>Takes Amount off the budget.</summary>
    public void Spend(float amount) => mass = Math.Max(0f, mass - amount);

    /// <summary>Forgets what is banked (the drill stopped: nothing touching, no power, a full cargo).</summary>
    public void Clear() => mass = 0f;
}

/// <summary>
/// The few nearest things of many, found in one pass: Offer each thing's distance and an id of the caller's choosing, and the set keeps the
/// Capacity nearest, nearest first. The drill offers every solid voxel in reach and drills the survivors in order.
/// </summary>
public sealed class NearestSet
{
    readonly float[] distances;
    readonly int[] ids;
    int count;

    public NearestSet(int capacity)
    {
        distances = new float[Math.Max(1, capacity)];
        ids = new int[distances.Length];
    }

    public int Count => count;
    public int Capacity => distances.Length;
    /// <summary>The distance past which an offer is refused (infinite while the set has room): lets a caller skip the work of a far thing.</summary>
    public float Worst => count < distances.Length ? float.PositiveInfinity : distances[count - 1];
    public float DistanceAt(int rank) => distances[rank];
    public int IdAt(int rank) => ids[rank];

    public void Clear() => count = 0;

    /// <summary>Offers a thing. True when it was kept (it is among the nearest so far). Ties keep the one offered first.</summary>
    public bool Offer(float distance, int id)
    {
        if (count == distances.Length && distance >= distances[count - 1]) return false;
        int at = count < distances.Length ? count++ : count - 1;
        while (at > 0 && distances[at - 1] > distance)
        {
            distances[at] = distances[at - 1];
            ids[at] = ids[at - 1];
            at--;
        }
        distances[at] = distance;
        ids[at] = id;
        return true;
    }
}
