using System;
using System.Collections.Generic;

/// <summary>The six ship-frame directions a thruster can push along, in the order of ShipStats.ThrustCapacity.</summary>
public static class ShipDirs
{
    public const int Count = 6;
    static readonly Int3[] vectors =
    {
        new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };
    static readonly string[] names = { "right", "left", "up", "down", "forward", "back" };

    /// <summary>0 right (+X), 1 left (-X), 2 up (+Y), 3 down (-Y), 4 forward (+Z), 5 back (-Z).</summary>
    public static Int3 Vector(int index) => vectors[index];
    public static string Name(int index) => names[index];

    /// <summary>The index of an axis-aligned unit vector; -1 for anything else.</summary>
    public static int Index(Int3 v)
    {
        for (int i = 0; i < Count; i++) if (vectors[i] == v) return i;
        return -1;
    }
}

/// <summary>One thruster (a chemical Thruster or a Photon thruster) as the flight code needs it: where it is, which way it pushes, how hard, and how clear its nozzle is.</summary>
public readonly struct ThrusterSpec
{
    public readonly int PartId;
    /// <summary>The middle of its cell, in metres in the ship's frame.</summary>
    public readonly Vec3 Position;
    /// <summary>The way it pushes the ship (a unit axis vector).</summary>
    public readonly Int3 Direction;
    /// <summary>Index of Direction in ShipDirs.</summary>
    public readonly int DirIndex;
    /// <summary>The most it pushes, in newtons: its full thrust scaled by Exposure.</summary>
    public readonly float MaxForce;
    /// <summary>0 to 1: the fraction of rays from its nozzle that leave the ship (ShipExposure). Scales its thrust.</summary>
    public readonly float Exposure;
    /// <summary>False when nothing leaves its nozzle (Exposure 0): it can't fire.</summary>
    public bool Active => Exposure > 0f;
    /// <summary>A Photon thruster: it pushes on electricity and burns no propellant. False: a chemical Thruster, which burns Propellant.</summary>
    public readonly bool Photon;
    /// <summary>What a Photon thruster draws at full throttle, in kW (100 kW a block of its part); 0 for a chemical Thruster.</summary>
    public readonly float PowerKW;

    public ThrusterSpec(int partId, Vec3 position, Int3 direction, float maxForce, float exposure, bool photon = false, float powerKW = -1f)
    {
        PartId = partId; Position = position; Direction = direction; DirIndex = ShipDirs.Index(direction); MaxForce = maxForce; Exposure = exposure; Photon = photon;
        PowerKW = powerKW >= 0f ? powerKW : photon ? PartDef.PhotonPowerUse : 0f;
    }
}

/// <summary>
/// What a ship's built parts add up to: Mass, centre of mass and inertia (from the cells, 10 Mass each), the thrusters and how hard
/// they can push along each of the six directions, the gyroscopes' torque, the cargo capacity. Scaffolds count for nothing until
/// built. Plain C#, so the maths is tested without Unity; the Rigidbody is set from it.
/// </summary>
public sealed class ShipStats
{
    /// <summary>Total Mass of the built parts.</summary>
    public float Mass { get; private set; }
    /// <summary>Centre of mass, in metres in the ship's frame (the grid's origin is the corner of cell (0,0,0)).</summary>
    public Vec3 Com { get; private set; }
    /// <summary>The inertia tensor about the centre of mass, in the ship's axes, row by row (kg m²).</summary>
    public float[] Inertia { get; } = new float[9];
    /// <summary>The principal moments of inertia (kg m²) and the principal axes they turn about, in the ship's axes (a right-handed set).</summary>
    public Vec3 PrincipalMoments { get; private set; }
    public Vec3 PrincipalAxisX { get; private set; }
    public Vec3 PrincipalAxisY { get; private set; }
    public Vec3 PrincipalAxisZ { get; private set; }

    /// <summary>Built parts.</summary>
    public int PartCount { get; private set; }
    public int CellCount { get; private set; }
    /// <summary>Cargo capacity: the sum of the storage bays, in Mass.</summary>
    public float StorageCapacity { get; private set; }
    /// <summary>The gyroscopes' combined torque, in newton metres.</summary>
    public float GyroTorque { get; private set; }
    public int GyroCount { get; private set; }
    public bool HasGrinder { get; private set; }
    public bool HasTether { get; private set; }
    /// <summary>What the batteries store together, in kJ.</summary>
    public float EnergyCapacity { get; private set; }
    /// <summary>What the solar generators make together at full exposure facing the star, in kW.</summary>
    public float SolarOutput { get; private set; }
    /// <summary>What the Thermal generators make together at their caps (with enough heat), in kW of electricity.</summary>
    public float ThermalOutput { get; private set; }
    /// <summary>What every part that uses electricity would draw if all ran at once, in kW.</summary>
    public float PeakPowerUse { get; private set; }

    public IReadOnlyList<ThrusterSpec> Thrusters => thrusters;
    readonly List<ThrusterSpec> thrusters = new List<ThrusterSpec>();
    /// <summary>Thrusters that can't fire because nothing gets out of their nozzle.</summary>
    public int BlockedThrusters { get; private set; }
    /// <summary>The most force the working thrusters (photon and chemical) give along each direction (ShipDirs order), in newtons.</summary>
    public float[] ThrustCapacity { get; } = new float[ShipDirs.Count];
    /// <summary>The part of ThrustCapacity that comes from Photon thrusters: what the ship can still do with no propellant (given power), in newtons.</summary>
    public float[] PhotonCapacity { get; } = new float[ShipDirs.Count];
    /// <summary>How many Photon thrusters the ship has (blocked ones included).</summary>
    public int PhotonCount { get; private set; }
    /// <summary>How many chemical Thrusters the ship has (blocked ones included): the ones that burn Propellant.</summary>
    public int ChemicalCount { get; private set; }

    /// <summary>Lowest corner and one-past-highest corner of the built parts' cells (for framing the camera).</summary>
    public Int3 BoundsMin { get; private set; }
    public Int3 BoundsMax { get; private set; }
    public Int3 BoundsSize => BoundsMax - BoundsMin;
    /// <summary>The middle of the ship's box, in metres.</summary>
    public Vec3 BoundsMiddle => (new Vec3(BoundsMin) + new Vec3(BoundsMax)) * 0.5f;

    /// <summary>Mass the ship carries that isn't parts (a body welded in a cargo bay or clamped on), in Mass. Included in Mass.</summary>
    public float CarriedMass { get; private set; }

    public static ShipStats Compute(ShipDesign design) => Compute(design, null);

    /// <summary>The ship's stats, counting carried loads (bodies in cargo bays or clamped on) as solid balls of their Mass.</summary>
    public static ShipStats Compute(ShipDesign design, IReadOnlyList<CarriedLoad> carried)
    {
        var s = new ShipStats();
        double mass = 0, cx = 0, cy = 0, cz = 0;
        var min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue);
        var max = new Int3(int.MinValue, int.MinValue, int.MinValue);

        foreach (ShipPart p in design.Parts)
        {
            if (!p.Built) continue;
            PartDef def = p.Def;
            s.PartCount++;
            s.StorageCapacity += p.Storage;
            if (def.Torque > 0f) { s.GyroTorque += p.Torque; s.GyroCount++; }
            if (p.Kind == PartKind.Grinder) s.HasGrinder = true;
            if (p.Kind == PartKind.TowingTether || p.Kind == PartKind.TractorProjector) s.HasTether = true; // something to move bodies with
            s.EnergyCapacity += p.EnergyCapacity;
            if (p.Kind == PartKind.SolarGenerator) s.SolarOutput += p.PowerOutput;
            else if (p.Kind == PartKind.ThermalGenerator) s.ThermalOutput += p.PowerOutput;
            if (!Conversions.IsConverter(p.Kind)) s.PeakPowerUse += p.PowerUse; // a converter takes only the power it is set to, or what is spare
            min = Int3.Min(min, p.Origin);
            max = Int3.Max(max, p.End);

            float blockMass = def.MassPerBlock;
            foreach (Int3 c in p.Cells())
            {
                mass += blockMass;
                cx += blockMass * (c.X + 0.5);
                cy += blockMass * (c.Y + 0.5);
                cz += blockMass * (c.Z + 0.5);
                s.CellCount++;
            }

            if (def.Thrust > 0f && def.Omni)
            {
                // An omni-thruster is six thrusters in one block, one each way, at full push: nothing blocks it.
                bool electric = def.Electric;
                for (int d = 0; d < ShipDirs.Count; d++)
                {
                    Int3 way = ShipDirs.Vector(d);
                    var spec = new ThrusterSpec(p.Id, p.Center, way, p.Thrust, 1f, electric, electric ? p.PowerUse : 0f);
                    s.thrusters.Add(spec);
                    s.ThrustCapacity[spec.DirIndex] += spec.MaxForce;
                    if (electric) s.PhotonCapacity[spec.DirIndex] += spec.MaxForce;
                }
                if (electric) s.PhotonCount++; else s.ChemicalCount++;
            }
            else if (def.Thrust > 0f)
            {
                Int3 facing = p.Facing;
                // Pushes along its facing; its nozzle and exhaust are on the other side, and the clearer that is the harder it pushes.
                float exposure = ShipExposure.Thruster(design, p);
                bool photon = def.Electric; // a Photon or a Moovium thruster
                var spec = new ThrusterSpec(p.Id, p.Center, facing, p.Thrust * exposure, exposure, photon, photon ? p.PowerUse : 0f);
                s.thrusters.Add(spec);
                if (photon) s.PhotonCount++; else s.ChemicalCount++;
                if (spec.Active)
                {
                    s.ThrustCapacity[ShipDirs.Index(facing)] += spec.MaxForce;
                    if (photon) s.PhotonCapacity[ShipDirs.Index(facing)] += spec.MaxForce;
                }
                else s.BlockedThrusters++;
            }
        }
        if (s.PartCount == 0) { s.Mass = 0f; s.Com = Vec3.Zero; s.PrincipalMoments = new Vec3(1f, 1f, 1f); s.PrincipalAxisX = new Vec3(1, 0, 0); s.PrincipalAxisY = new Vec3(0, 1, 0); s.PrincipalAxisZ = new Vec3(0, 0, 1); return s; }

        if (carried != null)
            foreach (CarriedLoad load in carried)
            {
                if (!(load.Mass > 0f)) continue;
                mass += load.Mass;
                cx += load.Mass * load.Centre.X; cy += load.Mass * load.Centre.Y; cz += load.Mass * load.Centre.Z;
                s.CarriedMass += load.Mass;
            }

        s.BoundsMin = min;
        s.BoundsMax = max;
        s.Mass = (float)mass;
        double comX = cx / mass, comY = cy / mass, comZ = cz / mass;
        s.Com = new Vec3((float)comX, (float)comY, (float)comZ);

        // Inertia about the centre of mass: each cell is a point mass at its centre plus the cell's own (a unit cube: m/6 about each axis).
        double[,] I = new double[3, 3];
        foreach (ShipPart p in design.Parts)
        {
            if (!p.Built) continue;
            double blockMass = p.Def.MassPerBlock;
            foreach (Int3 c in p.Cells())
            {
                double m = blockMass;
                double rx = c.X + 0.5 - comX, ry = c.Y + 0.5 - comY, rz = c.Z + 0.5 - comZ;
                double r2 = rx * rx + ry * ry + rz * rz;
                I[0, 0] += m * (r2 - rx * rx) + m / 6.0;
                I[1, 1] += m * (r2 - ry * ry) + m / 6.0;
                I[2, 2] += m * (r2 - rz * rz) + m / 6.0;
                I[0, 1] -= m * rx * ry; I[0, 2] -= m * rx * rz; I[1, 2] -= m * ry * rz;
            }
        }
        if (carried != null)
            foreach (CarriedLoad load in carried)
            {
                if (!(load.Mass > 0f)) continue;
                double m = load.Mass;
                double ownX, ownY, ownZ; // the load's own inertia about its centre
                if (load.IsBox)
                {
                    // a solid box with its sides along the ship's axes: m/12 (b² + c²) about each
                    double sx = load.Size.X * load.Size.X, sy = load.Size.Y * load.Size.Y, sz = load.Size.Z * load.Size.Z;
                    ownX = m * (sy + sz) / 12.0; ownY = m * (sx + sz) / 12.0; ownZ = m * (sx + sy) / 12.0;
                }
                else ownX = ownY = ownZ = 0.4 * m * load.Radius * load.Radius; // a solid ball: 2/5 m r²
                double rx = load.Centre.X - comX, ry = load.Centre.Y - comY, rz = load.Centre.Z - comZ;
                double r2 = rx * rx + ry * ry + rz * rz;
                I[0, 0] += m * (r2 - rx * rx) + ownX;
                I[1, 1] += m * (r2 - ry * ry) + ownY;
                I[2, 2] += m * (r2 - rz * rz) + ownZ;
                I[0, 1] -= m * rx * ry; I[0, 2] -= m * rx * rz; I[1, 2] -= m * ry * rz;
            }
        I[1, 0] = I[0, 1]; I[2, 0] = I[0, 2]; I[2, 1] = I[1, 2];
        for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) s.Inertia[r * 3 + c] = (float)I[r, c];
        s.Diagonalise(I);
        return s;
    }

    /// <summary>The most acceleration the thrusters give along a direction (ShipDirs index), in m/s². 0 with no thrusters pointing that way.</summary>
    public float MaxAcceleration(int dirIndex) => Mass > 0f ? ThrustCapacity[dirIndex] / Mass : 0f;

    /// <summary>The most acceleration the Photon thrusters alone give along a direction (ShipDirs index), in m/s²: what is left with no propellant.</summary>
    public float MaxPhotonAcceleration(int dirIndex) => Mass > 0f ? PhotonCapacity[dirIndex] / Mass : 0f;

    /// <summary>The ship's moment of inertia about a unit axis through its centre of mass (kg m²).</summary>
    public float InertiaAbout(Vec3 axis)
    {
        Vec3 u = axis.Normalized;
        return u.Dot(TimesInertia(u));
    }

    /// <summary>The inertia tensor applied to a vector (the torque that gives that angular acceleration).</summary>
    public Vec3 TimesInertia(Vec3 v) => new Vec3(
        Inertia[0] * v.X + Inertia[1] * v.Y + Inertia[2] * v.Z,
        Inertia[3] * v.X + Inertia[4] * v.Y + Inertia[5] * v.Z,
        Inertia[6] * v.X + Inertia[7] * v.Y + Inertia[8] * v.Z);

    /// <summary>The fastest the gyroscopes can speed up a turn about a ship axis (0 pitch, 1 yaw, 2 roll are X, Y, Z), in rad/s². 0 without gyroscopes.</summary>
    public float MaxAngularAcceleration(int axis)
    {
        Vec3 a = axis == 0 ? new Vec3(1, 0, 0) : axis == 1 ? new Vec3(0, 1, 0) : new Vec3(0, 0, 1);
        float i = InertiaAbout(a);
        return i > 1e-6f ? GyroTorque / i : 0f;
    }

    // Jacobi eigenvalue iteration for the symmetric 3 x 3 tensor.
    void Diagonalise(double[,] a)
    {
        double[,] v = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        double[,] m = (double[,])a.Clone();
        for (int sweep = 0; sweep < 32; sweep++)
        {
            double off = Math.Abs(m[0, 1]) + Math.Abs(m[0, 2]) + Math.Abs(m[1, 2]);
            if (off < 1e-12) break;
            for (int p = 0; p < 2; p++)
            for (int q = p + 1; q < 3; q++)
            {
                if (Math.Abs(m[p, q]) < 1e-14) continue;
                double theta = (m[q, q] - m[p, p]) / (2.0 * m[p, q]);
                double t = Math.Sign(theta == 0 ? 1 : theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1.0));
                double c = 1.0 / Math.Sqrt(t * t + 1.0), sn = t * c;
                for (int k = 0; k < 3; k++)
                {
                    double mkp = m[k, p], mkq = m[k, q];
                    m[k, p] = c * mkp - sn * mkq;
                    m[k, q] = sn * mkp + c * mkq;
                }
                for (int k = 0; k < 3; k++)
                {
                    double mpk = m[p, k], mqk = m[q, k];
                    m[p, k] = c * mpk - sn * mqk;
                    m[q, k] = sn * mpk + c * mqk;
                }
                for (int k = 0; k < 3; k++)
                {
                    double vkp = v[k, p], vkq = v[k, q];
                    v[k, p] = c * vkp - sn * vkq;
                    v[k, q] = sn * vkp + c * vkq;
                }
            }
        }
        PrincipalMoments = new Vec3((float)m[0, 0], (float)m[1, 1], (float)m[2, 2]);
        var ax = new Vec3((float)v[0, 0], (float)v[1, 0], (float)v[2, 0]);
        var ay = new Vec3((float)v[0, 1], (float)v[1, 1], (float)v[2, 1]);
        var az = ax.Cross(ay); // right-handed
        PrincipalAxisX = ax.Normalized;
        PrincipalAxisY = ay.Normalized;
        PrincipalAxisZ = az.Normalized;
    }
}

/// <summary>Something the ship carries that isn't a part: a body welded in a cargo bay or clamped on. Centre is in ship (design) metres.</summary>
public readonly struct CarriedLoad
{
    public readonly float Mass;
    public readonly Vec3 Centre;
    /// <summary>Its rough radius in metres, for its own inertia.</summary>
    public readonly float Radius;
    /// <summary>The load's box in metres along the ship's axes (a storage bay's load fills its bay). Zero on every axis: a ball of Radius instead.</summary>
    public readonly Vec3 Size;
    public bool IsBox => Size.X > 0f || Size.Y > 0f || Size.Z > 0f;
    public CarriedLoad(float mass, Vec3 centre, float radius) { Mass = mass; Centre = centre; Radius = radius; Size = Vec3.Zero; }
    CarriedLoad(float mass, Vec3 centre, Vec3 size) { Mass = mass; Centre = centre; Size = size; Radius = (size.X + size.Y + size.Z) / 6f; }
    /// <summary>A load spread evenly through a box (a bay's cargo): its inertia is the box's, m/12 (b² + c²) per axis, with the parallel-axis term added to the ship's.</summary>
    public static CarriedLoad Box(float mass, Vec3 centre, Vec3 size) => new CarriedLoad(mass, centre, size);
}
