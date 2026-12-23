using System;

/// <summary>What a fleet vessel is ordered to do. Saved by name, so new orders go anywhere in the list.</summary>
public enum OrderKind
{
    /// <summary>Keep between a Min and a Max distance of another owned vessel (the ship the player flies too, or Me).</summary>
    Follow,
    /// <summary>Hold the point where the order was given, and come back to it when more than HoldRules.ReturnDistance away.</summary>
    MaintainPosition,
    /// <summary>Mine the nearest asteroids and unload at a target. The behaviour is the Harvest milestone's; until then it holds position.</summary>
    HarvestNearestAsteroids,
    /// <summary>Dock with another ship: line a free docking arm up with a free arm of the target, approach slowly and let the arms lock (FollowTargetId is the target; the hold point is where it stays if it can't).</summary>
    DockWith,
    /// <summary>A tug: fetch loose asteroids for a grinder ship (FollowTargetId is the grinder's vessel), tow them to its face and have its clamps weld them there. The hold point is where it stays if it can't.</summary>
    FetchForGrinder,
}

/// <summary>The words the Fleet menu shows for the orders.</summary>
public static class OrderInfo
{
    public static readonly OrderKind[] All = { OrderKind.Follow, OrderKind.MaintainPosition, OrderKind.HarvestNearestAsteroids, OrderKind.DockWith, OrderKind.FetchForGrinder };

    public static string Name(OrderKind kind)
    {
        switch (kind)
        {
            case OrderKind.Follow: return "Follow";
            case OrderKind.MaintainPosition: return "Maintain Position";
            case OrderKind.DockWith: return "Dock with";
            case OrderKind.FetchForGrinder: return "Fetch asteroids for grinder";
            default: return "Harvest Nearest Asteroids";
        }
    }

    /// <summary>The order with this name (saved or shown); Maintain Position for anything unknown.</summary>
    public static OrderKind Parse(string name)
    {
        if (!string.IsNullOrEmpty(name) && Enum.TryParse(name, out OrderKind kind) && Enum.IsDefined(typeof(OrderKind), kind)) return kind;
        return OrderKind.MaintainPosition;
    }
}

/// <summary>What a Harvest order unloads into, and a Transport drone flies to. Saved by name.</summary>
public enum UnloadKind
{
    None, Vessel, Station,
    /// <summary>The Celestial Engine's site: into its vault, or handed over to its projects (EngineDropOff).</summary>
    Engine,
}

/// <summary>
/// Where a harvesting vessel unloads: another owned ship (FleetRoster.Me for whichever ship the player flies), a trade station, which is named (stations are scene
/// objects that move with the floating origin, so a name is the stable key), or the Celestial Engine's site (there is only one).
/// </summary>
public readonly struct UnloadTarget : IEquatable<UnloadTarget>
{
    public readonly UnloadKind Kind;
    public readonly int VesselId;
    public readonly string StationName;

    UnloadTarget(UnloadKind kind, int vesselId, string station) { Kind = kind; VesselId = vesselId; StationName = station ?? ""; }

    public static readonly UnloadTarget None = new UnloadTarget(UnloadKind.None, -1, "");
    public static UnloadTarget Vessel(int id) => new UnloadTarget(UnloadKind.Vessel, id, "");
    public static UnloadTarget Station(string name) => string.IsNullOrEmpty(name) ? None : new UnloadTarget(UnloadKind.Station, -1, name);
    public static readonly UnloadTarget Engine = new UnloadTarget(UnloadKind.Engine, -1, "");

    /// <summary>A target from its saved fields (the kind by name). None for a kind this version doesn't know.</summary>
    public static UnloadTarget FromSave(string kind, int vesselId, string station)
    {
        if (kind == UnloadKind.Vessel.ToString()) return Vessel(vesselId);
        if (kind == UnloadKind.Station.ToString()) return Station(station);
        return kind == UnloadKind.Engine.ToString() ? Engine : None;
    }

    public bool Equals(UnloadTarget o) => Kind == o.Kind && VesselId == o.VesselId && StationName == o.StationName;
    public override bool Equals(object obj) => obj is UnloadTarget o && Equals(o);
    public override int GetHashCode() => HashCode.Combine((int)Kind, VesselId, StationName);
}

/// <summary>
/// One vessel's order and its settings. Every Set* call counts as giving the order again (Revision goes up), which is what resets a
/// Maintain Position's hold point and makes the pilot start afresh.
/// </summary>
public sealed class VesselOrder
{
    public const float DefaultMin = 30f;
    public const float DefaultMax = 80f;

    public OrderKind Kind { get; private set; } = OrderKind.MaintainPosition;
    /// <summary>The ship followed: its id, or FleetRoster.Me for whichever ship the player flies. Follow only.</summary>
    public int FollowTargetId { get; private set; } = FleetRoster.Me;
    /// <summary>An order has been given to this ship (false for the ship the player started in, which had none).</summary>
    public bool Given { get; private set; }
    /// <summary>Closer than this to the followed vessel and it backs off, in metres between their centres.</summary>
    public float MinFollow { get; private set; } = DefaultMin;
    /// <summary>Further than this and it closes in, in metres between their centres.</summary>
    public float MaxFollow { get; private set; } = DefaultMax;
    /// <summary>The point to hold, set when a Maintain Position or Harvest order is given. Exact at any distance.</summary>
    public GalacticPosition HoldPosition { get; private set; } = GalacticPosition.Zero;
    public Quat4 HoldRotation { get; private set; } = Quat4.Identity;
    public bool HasHold { get; private set; }
    /// <summary>Where a Harvest order unloads. Kept when the order changes, so switching back finds it again.</summary>
    public UnloadTarget Unload { get; private set; } = UnloadTarget.None;
    /// <summary>Goes up every time an order is given (even the same one again).</summary>
    public int Revision { get; private set; }
    /// <summary>"Transport when Mass is above": a Harvest order's Transport bay launch threshold, in Mass. 0 = not set (TransportPlanner.Threshold gives the default).
    /// Not an order given again: changing it never bumps Revision.</summary>
    public float TransportAbove { get; private set; }

    /// <summary>Maintain Position: hold this point, facing this way.</summary>
    public void SetMaintain(GalacticPosition at, Quat4 facing)
    {
        Kind = OrderKind.MaintainPosition;
        HoldPosition = at; HoldRotation = facing; HasHold = true;
        Given = true;
        Revision++;
    }

    /// <summary>Harvest Nearest Asteroids: until the harvest behaviour exists it holds this point, like Maintain Position.</summary>
    public void SetHarvest(GalacticPosition at, Quat4 facing)
    {
        Kind = OrderKind.HarvestNearestAsteroids;
        HoldPosition = at; HoldRotation = facing; HasHold = true;
        Given = true;
        Revision++;
    }

    /// <summary>Dock with this ship (the roster has checked it exists); the hold point is where to stay if it can't.</summary>
    public void SetDock(int targetId, GalacticPosition at, Quat4 facing)
    {
        Kind = OrderKind.DockWith;
        FollowTargetId = targetId;
        HoldPosition = at; HoldRotation = facing; HasHold = true;
        Given = true;
        Revision++;
    }

    /// <summary>Fetch asteroids for this grinder ship (the roster has checked it exists and has a grinder); the hold point is where it stays if it can't.</summary>
    public void SetFetch(int targetId, GalacticPosition at, Quat4 facing)
    {
        Kind = OrderKind.FetchForGrinder;
        FollowTargetId = targetId;
        HoldPosition = at; HoldRotation = facing; HasHold = true;
        Given = true;
        Revision++;
    }

    /// <summary>Follow this vessel at the band's distances (the roster has checked the target is allowed).</summary>
    public void SetFollow(int targetId, float min, float max)
    {
        Kind = OrderKind.Follow;
        FollowTargetId = targetId;
        Given = true;
        FollowRules.NormalizeBand(ref min, ref max);
        MinFollow = min; MaxFollow = max;
        Revision++;
    }

    /// <summary>Changes the distances of a Follow order (the pilot picks them up).</summary>
    public void SetBand(float min, float max)
    {
        FollowRules.NormalizeBand(ref min, ref max);
        MinFollow = min; MaxFollow = max;
        Revision++;
    }

    public void SetUnload(UnloadTarget target) => Unload = target;

    /// <summary>Sets "Transport when Mass is above" (0 or less: back to the default). The load it is held to is the design's, so the menu and the brain clamp it (TransportPlanner.Threshold).</summary>
    public void SetTransportAbove(float mass) => TransportAbove = mass > 0f && !float.IsNaN(mass) && !float.IsInfinity(mass) ? mass : 0f;

    /// <summary>Restores a saved order exactly (no Revision change that matters: a load is a fresh start anyway).</summary>
    public void Restore(OrderKind kind, int followTarget, float min, float max, bool hasHold, GalacticPosition hold, Quat4 holdRotation, UnloadTarget unload, bool given = true, float transportAbove = 0f)
    {
        Given = given;
        SetTransportAbove(transportAbove);
        Kind = kind; FollowTargetId = followTarget;
        FollowRules.NormalizeBand(ref min, ref max);
        MinFollow = min; MaxFollow = max;
        HasHold = hasHold; HoldPosition = hold; HoldRotation = holdRotation; Unload = unload;
        Revision++;
    }
}
