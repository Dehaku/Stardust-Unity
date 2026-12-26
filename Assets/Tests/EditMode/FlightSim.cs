using System;
using System.Collections.Generic;

/// <summary>
/// A rigid ship for the flight tests, built from a real design: its Mass, inertia, thrusters and gyroscopes are ShipStats', its thrust goes through
/// ThrustAllocator at each thruster's own place and its gyroscopes work as ShipFlight's do. Hulls are the parts' boxes; hulls that meet push each other
/// off, and every step they are into each other is counted.
/// </summary>
public sealed class SimShip
{
    public const float Dt = 0.02f;
    public readonly ShipDesign Design;
    public readonly ShipStats Stats;
    public Vec3 Centre, Velocity, Spin; // the centre of mass, and the spin in the world's axes
    public Axes Axes = Axes.Identity;
    public float Propellant;
    /// <summary>What the working thrusters gave in the last step, m/s2 along each axis' plus and minus side (ShipFlight.UsableAcceleration).</summary>
    public Vec3 Positive, Negative;
    public readonly List<HullBox> Hull = new List<HullBox>();
    public float LongestHalf; // Ship.Radius
    readonly float[] throttles;
    readonly bool[] available;
    readonly float[] inverseInertia;

    /// <summary>Cargo: the Mass in its first storage bay. Propellant is part of it.</summary>
    public SimShip(ShipDesign design, float cargo, float propellant, IEnumerable<CarriedLoad> carried = null)
    {
        Design = design;
        var loads = new List<CarriedLoad>();
        foreach (ShipPart p in design.Parts)
            if (p.Kind == PartKind.StorageBay && cargo > 0f) { loads.Add(CarriedLoad.Box(cargo, p.Center, new Vec3(p.Footprint))); break; }
        if (carried != null) loads.AddRange(carried);
        Stats = ShipStats.Compute(design, loads);
        Propellant = propellant;
        throttles = new float[Stats.Thrusters.Count];
        available = new bool[Stats.Thrusters.Count];
        inverseInertia = Invert(Stats.Inertia);
        DockHull.Add(design, DockPose.Identity, Hull);
        Int3 size = Stats.BoundsSize;
        LongestHalf = Math.Max(size.X, Math.Max(size.Y, size.Z)) * 0.5f;
        Usable();
    }

    public Vec3 Alpha => new Vec3(Stats.MaxAngularAcceleration(0), Stats.MaxAngularAcceleration(1), Stats.MaxAngularAcceleration(2));
    public Vec3 Origin { get => Centre - Axes.Out(Stats.Com); set => Centre = value + Axes.Out(Stats.Com); }
    public Vec3 Point(Vec3 local) => Centre + Axes.Out(local - Stats.Com);
    public Vec3 VelocityAt(Vec3 point) => Velocity + Spin.Cross(point - Centre);

    void Usable()
    {
        var cap = new float[6];
        ShipFuel.Availability(available, Stats, Propellant > 0f, true, null);
        for (int i = 0; i < Stats.Thrusters.Count; i++) if (available[i] && Stats.Thrusters[i].Active) cap[Stats.Thrusters[i].DirIndex] += Stats.Thrusters[i].MaxForce / Stats.Mass;
        Positive = new Vec3(cap[0], cap[2], cap[4]); Negative = new Vec3(cap[1], cap[3], cap[5]);
    }

    /// <summary>One physics step with this wanted acceleration and turn rate (ship axes) and outside pushes (world; the turn as an acceleration).</summary>
    public void Step(Vec3 accel, Vec3 rates, Vec3 pushAccel = default, Vec3 pushTurn = default, Vec3 contactForce = default, Vec3 contactTorque = default)
    {
        Usable();
        ThrustAllocator.Allocate(Stats, accel * Stats.Mass, throttles, available);
        Propellant = Math.Max(0f, Propellant - ShipFuel.BurnPerSecond(Stats, throttles) * Dt);
        Vec3 force = ThrustAllocator.Force(Stats, throttles), thrustTorque = ThrustAllocator.Torque(Stats, throttles);
        Vec3 spin = Axes.In(Spin);
        Vec3 torque = Stats.TimesInertia((rates - spin) * (1f / Dt)) - thrustTorque;
        torque = AutopilotMath.CapSpeed(torque, Stats.GyroTorque);
        Vec3 turned = Times(inverseInertia, torque + thrustTorque + Axes.In(contactTorque)) + Axes.In(pushTurn);
        Velocity += (Axes.Out(force) + contactForce) * (Dt / Stats.Mass) + pushAccel * Dt;
        Spin += Axes.Out(turned) * Dt;
        Centre += Velocity * Dt;
        Turn(Spin * Dt);
    }

    public void Turn(Vec3 by)
    {
        float angle = by.Magnitude;
        if (angle < 1e-9f) return;
        Vec3 n = by * (1f / angle);
        float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
        Vec3 R(Vec3 v) => v * c + n.Cross(v) * s + n * (n.Dot(v) * (1f - c));
        Axes = new Axes(R(Axes.X), R(Axes.Y), R(Axes.Z)).Squared();
    }

    /// <summary>How deep this ship's hull is into another's, and the push (N) and turning push that part them. Each half-metre ball in a cell against the other's boxes.</summary>
    public float Contact(SimShip other, out Vec3 force, out Vec3 torque)
    {
        force = torque = Vec3.Zero;
        float deepest = 0f;
        if ((other.Centre - Centre).Magnitude > 25f) return 0f;
        const float ball = 0.45f;
        float stiff = Stats.Mass * 400f, damp = Stats.Mass * 12f;
        foreach (ShipPart p in Design.Parts)
            foreach (Int3 cell in p.Cells())
            {
                Vec3 at = Point(new Vec3(cell) + new Vec3(0.5f, 0.5f, 0.5f)), local = other.Axes.In(at - other.Centre) + other.Stats.Com;
                foreach (HullBox b in other.Hull)
                {
                    var near = new Vec3(Mid(local.X, b.Min.X, b.Max.X), Mid(local.Y, b.Min.Y, b.Max.Y), Mid(local.Z, b.Min.Z, b.Max.Z));
                    Vec3 off = local - near;
                    float d = off.Magnitude;
                    if (d >= ball) continue;
                    Vec3 n = d > 1e-4f ? off * (1f / d) : other.Axes.In(Centre - other.Centre).Normalized;
                    float depth = ball - d;
                    deepest = Math.Max(deepest, depth);
                    n = other.Axes.Out(n);
                    float speed = (VelocityAt(at) - other.VelocityAt(at)).Dot(n);
                    Vec3 f = n * Math.Max(0f, stiff * depth - damp * speed);
                    force += f; torque += (at - Centre).Cross(f);
                }
            }
        // Many cells touch at once: the push together is no more than a hard shove.
        float m = force.Magnitude, most = Stats.Mass * 60f;
        if (m > most) { force *= most / m; torque *= most / m; }
        return deepest;
    }

    static float Mid(float v, float a, float b) => Math.Max(a, Math.Min(b, v));

    static Vec3 Times(float[] m, Vec3 v) => new Vec3(m[0] * v.X + m[1] * v.Y + m[2] * v.Z, m[3] * v.X + m[4] * v.Y + m[5] * v.Z, m[6] * v.X + m[7] * v.Y + m[8] * v.Z);

    static float[] Invert(float[] a)
    {
        double c0 = a[4] * (double)a[8] - a[5] * (double)a[7], c1 = a[5] * (double)a[6] - a[3] * (double)a[8], c2 = a[3] * (double)a[7] - a[4] * (double)a[6];
        double det = a[0] * c0 + a[1] * c1 + a[2] * c2, k = 1.0 / det;
        return new[]
        {
            (float)(c0 * k), (float)((a[2] * (double)a[7] - a[1] * (double)a[8]) * k), (float)((a[1] * (double)a[5] - a[2] * (double)a[4]) * k),
            (float)(c1 * k), (float)((a[0] * (double)a[8] - a[2] * (double)a[6]) * k), (float)((a[2] * (double)a[3] - a[0] * (double)a[5]) * k),
            (float)(c2 * k), (float)((a[1] * (double)a[6] - a[0] * (double)a[7]) * k), (float)((a[0] * (double)a[4] - a[1] * (double)a[3]) * k),
        };
    }

    /// <summary>The pilot's wish flown as FleetPilot does it.</summary>
    public void Fly(Vec3 velocity, bool eachAxis, bool hasFacing, in Axes facing, Vec3 pushAccel = default, Vec3 pushTurn = default, Vec3 contactForce = default, Vec3 contactTorque = default)
    {
        Vec3 want = Axes.In(AutopilotMath.CapSpeed(velocity, AutopilotMath.MaxSpeed)), now = Axes.In(Velocity);
        Vec3 accel = eachAxis ? AutopilotMath.VelocityAccelEachAxis(want, now, AutopilotMath.VelocityTau, Positive, Negative)
                              : AutopilotMath.VelocityAccel(want, now, AutopilotMath.VelocityTau, Positive, Negative);
        Vec3 rates = AutopilotMath.TurnRates(hasFacing ? Axes.TurnTo(facing) : Vec3.Zero, Alpha, AutopilotMath.MaxTurnRate);
        Step(accel, rates, pushAccel, pushTurn, contactForce, contactTorque);
    }
}
