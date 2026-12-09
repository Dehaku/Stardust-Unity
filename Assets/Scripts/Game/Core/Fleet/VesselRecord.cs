using System;
using System.Collections.Generic;

/// <summary>Scaling a Quat4 (the rotation struct beside GeneratedAsteroid) to length 1.</summary>
public static class Quat4Extensions
{
    /// <summary>Scaled to length 1 (the identity for a zero or broken one, so a damaged save never gives Unity a NaN rotation).</summary>
    public static Quat4 Normalized(this Quat4 q)
    {
        float m = (float)Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
        if (!(m > 1e-6f) || float.IsInfinity(m)) return Quat4.Identity;
        return new Quat4(q.X / m, q.Y / m, q.Z / m, q.W / m);
    }
}

/// <summary>
/// A vessel the player owns but doesn't fly (fleet control): the truth about it while it is not a live body, and what is saved. A live
/// vessel (FleetVessel) reads its design and cargo from here and writes its pose back when it freezes or the game saves. Plain C#.
/// Position is where the ship's own origin is (not its centre of mass); the order's hold point is a centre of mass.
/// </summary>
public sealed class VesselRecord
{
    /// <summary>Stable for the vessel's life, never reused. The ship the player flies has a record too (FleetRoster.Piloted).</summary>
    public int Id { get; }
    public string Name { get; set; }
    /// <summary>The parts, all built, with their tiers.</summary>
    public ShipDesign Design { get; set; }
    public GalacticPosition Position { get; set; }
    public Quat4 Rotation { get; set; } = Quat4.Identity;
    public Vec3 Velocity { get; set; }
    /// <summary>Its own hold. Its capacity is its storage bays' (RefreshCapacity); a chemical thruster burns Propellant from it.</summary>
    public ShipStorage Cargo { get; } = new ShipStorage(0f);
    public VesselOrder Order { get; } = new VesselOrder();
    /// <summary>Not saved: it is stored as data only (too far from the focus to be a live body).</summary>
    public bool Frozen { get; set; }
    /// <summary>The HUD shows a marker for this vessel (the Fleet menu's Marker box). The piloted ship never has one.</summary>
    public bool ShowMarker { get; set; } = true;
    /// <summary>Bodies welded in its cargo bays (milestone 16), at their pose in the ship's frame. Written at every save from the live ship; read to weld them back on load.</summary>
    public List<WeldRecord> Welds { get; } = new List<WeldRecord>();
    /// <summary>The battery charge in kJ; negative when not known (a new ship, or a save from before: the batteries start full).</summary>
    public float ChargeKJ { get; set; } = -1f;

    public VesselRecord(int id, string name, ShipDesign design)
    {
        Id = id; Name = name; Design = design;
        RefreshCapacity();
    }

    /// <summary>The cargo capacity the design's storage bays give.</summary>
    public float Capacity => ShipStats.Compute(Design).StorageCapacity;

    /// <summary>Sets the hold's capacity from the design (stored cargo is never thrown away if it is now over).</summary>
    public void RefreshCapacity() => Cargo.Capacity = Capacity;
}
