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
/// A ship the player owns (the one they fly too): the truth about it while it is not a live body, and what is saved. A live
/// ship (Ship) reads its design and cargo from here and writes its pose back when it freezes or the game saves. Plain C#.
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
    public VesselOrder Order { get; } = new VesselOrder();
    /// <summary>Not saved: it is stored as data only (too far from the focus to be a live body).</summary>
    public bool Frozen { get; set; }
    /// <summary>The HUD shows a marker for this vessel (the Fleet menu's Marker box). The piloted ship never has one.</summary>
    public bool ShowMarker { get; set; } = true;
    /// <summary>
    /// The Fleet menu's Autopilot box, for the ship the player flies: its order acts (the keys don't fly it) while this is on. Off by default and
    /// switched off whenever the player takes a ship. Other ships always act on their orders.
    /// </summary>
    public bool Autopilot { get; set; }
    /// <summary>The grinder's anchor holds the ship where it is (AnchorRules, GrinderAnchor).</summary>
    public bool Anchored { get; set; }
    /// <summary>Bodies welded in its cargo bays (milestone 16), at their pose in the ship's frame. Written at every save from the live ship; read to weld them back on load.</summary>
    public List<WeldRecord> Welds { get; } = new List<WeldRecord>();
    /// <summary>The state of each part (switches, battery charge, bay matter), by stable part key: the truth about the ship's cargo and charge, live or frozen. A live ship's networks (ShipNetworkHub) read and write these same objects.</summary>
    public PartStates Parts { get; } = new PartStates();
    /// <summary>This ship's crafting machines: the auto-production switches and stock targets.</summary>
    public CraftingSettings Crafting { get; } = new CraftingSettings();
    /// <summary>What the player chose to keep in its bays. Read it with ReserveOf.</summary>
    public CargoReserves Reserves { get; } = new CargoReserves();

    /// <summary>The Mass of a matter this ship keeps in reserve: what the player chose, or else the default for its parts.</summary>
    public float ReserveOf(Matter matter) => Reserves.IsSet(matter) ? Reserves.Of(matter) : CargoReserves.DefaultFor(matter, Design);

    public VesselRecord(int id, string name, ShipDesign design)
    {
        Id = id; Name = name; Design = design;
    }

    /// <summary>The cargo capacity the design's storage bays give.</summary>
    public float Capacity => ShipStats.Compute(Design).StorageCapacity;

    /// <summary>The ship's own bays as a hold, in its own frame: how a ship that is only data (frozen) is loaded and unloaded. Shares the part states with the live ship.</summary>
    public BayNetwork SoloBays() => NetworkBuild.SoloBays(Id, Design, Parts);
}
