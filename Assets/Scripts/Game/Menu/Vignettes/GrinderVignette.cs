using UnityEngine;

/// <summary>
/// How the starting ships mine: Grinder 1 is parked and anchored, Clamp 2 holds a rock in its Mooring clamps and pushes it slowly into the mouth, and
/// Clamp 1 comes in with the next one. All real: the clamps' weld holds the rock (so the grinder works at its full rate), the anchor doubles the rate, and the
/// grinder's own bites, sparks, smoke and hot teeth eat the rock into its storage bays. Only the two Clamp ships are moved by script.
/// Where everything is and when, the camera too: GrinderScene (Core), tested in MenuVignetteTests.
/// </summary>
public class GrinderVignette : Vignette
{
    /// <summary>How the two rocks are turned. Fixed, so the scene looks the same every time.</summary>
    static readonly Quaternion RockTurn = Quaternion.Euler(20f, 140f, 10f), NextRockTurn = Quaternion.Euler(75f, 30f, 200f);
    /// <summary>Until the scene opens: Clamp 2 waits this far out, clear of the grinder's zone, and each rock floats this far off its clamps, in metres.</summary>
    const float WaitsAt = 20f, RockWaits = 5f;
    /// <summary>How hard Clamp 2's thrusters burn as it pushes, and Clamp 1's as it flies in (0 to 1): only their flames.</summary>
    const float PushFlame = 0.15f, FlightFlame = 0.8f;
    /// <summary>How far a look along the clamps for a rock's surface goes, in metres.</summary>
    const float Look = 12f;

    static readonly Quaternion Turn = Quaternion.Euler(0f, GrinderScene.SceneYaw, 0f);

    ShowShip grinder, feeder, next;
    AsteroidBody rock, nextRock;
    float sticksOut;

    public override string Caption => "Grind asteroids into cargo";
    protected override bool NeedsCounted => true;

    public override ShotKey[] Shots => System.Array.ConvertAll(GrinderScene.Camera, k => new ShotKey(k.Time, Turn * k.Position.ToVector3(), Turn * k.Look.ToVector3(), k.Fov));

    protected override void OnPrepare()
    {
        // The grinder ship is the one that is not moved by script: a kinematic ship can't be anchored. Marked as anchored in its record, it anchors itself as a loaded ship does.
        ShipDesign design = StarterFleet.GrinderVessel();
        grinder = Spawn(design, StarterFleet.GrinderName, GrinderScene.GrinderPose(design), false);
        grinder.Ship.Record.Anchored = true;

        design = StarterFleet.SecondClampVessel();
        feeder = Spawn(design, StarterFleet.ClampTwoName, GrinderScene.WithClampsAt(design, new Vec3(0f, 0f, WaitsAt), GrinderScene.FeederYaw), true);
        rock = SpawnRock(feeder, GrinderScene.RockMass, "feed", RockTurn);

        design = StarterFleet.ClampVessel();
        next = Spawn(design, StarterFleet.ClampName, GrinderScene.NextShip(design, 0f), true);
        nextRock = SpawnRock(next, GrinderScene.NextRockMass, "next", NextRockTurn);
    }

    ShowShip Spawn(ShipDesign design, string name, ScenePose pose, bool scripted) =>
        Kit.SpawnShip(design, name, W(Turn * pose.Position.ToVector3()), Turn * Quaternion.Euler(0f, pose.Yaw, 0f), scripted);

    /// <summary>A rock floating off a ship's clamps. It is not kinematic: a weld takes only a body that is free to move.</summary>
    AsteroidBody SpawnRock(ShowShip ship, float mass, string seed, Quaternion turn)
    {
        ClampsOf(ship, out Vector3 face, out Vector3 facing);
        return Kit.SpawnBody(ShowBodies.Rock(mass, seed), "Rock", face + facing * RockWaits, turn, Vector3.zero, Vector3.zero, false);
    }

    /// <summary>The middle of a ship's clamps' faces and the way they face, in the scene.</summary>
    static void ClampsOf(ShowShip ship, out Vector3 face, out Vector3 facing)
    {
        Vec3 at = GrinderScene.ClampFace(ship.Assembly.Design, out Vec3 way);
        face = ship.transform.TransformPoint(at.ToVector3());
        facing = ship.transform.TransformDirection(way.ToVector3());
    }

    public override void Begin()
    {
        // The rocks are whole now, so their real shape says where each touches the jaws and how far it reaches into the mouth.
        sticksOut = TakeHold(feeder, rock, GrinderScene.RockMass);
        TakeHold(next, nextRock, GrinderScene.NextRockMass);
        Move(feeder, GrinderScene.Feeder(feeder.Assembly.Design, sticksOut, 0f));
        if (!grinder.Ship.Anchor.Anchored) grinder.Ship.Anchor.Set(true, out _);
        grinder.Ship.Grinder.StartDrum(GrinderScene.DrumStart);
    }

    /// <summary>Brings a rock up to a ship's jaws and clamps it there. Returns how far it sticks out from the clamps' face, in metres.</summary>
    static float TakeHold(ShowShip ship, AsteroidBody rock, float mass)
    {
        float reach = GrinderScene.SticksOut(mass);
        if (rock == null) return reach;
        ClampsOf(ship, out Vector3 face, out Vector3 facing);
        Vector3 up = ship.transform.up, along = ship.transform.forward;
        float near = float.PositiveInfinity, far = float.NegativeInfinity;
        // The jaws are half a metre to each side of the middle, along the ship.
        for (int side = -1; side <= 1; side += 2)
            if (BodyRaycast.RaycastBody(rock, new Ray(face + along * (0.5f * side), facing), Look, out float d)) near = Mathf.Min(near, d);
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                if (BodyRaycast.RaycastBody(rock, new Ray(face + along * x + up * y + facing * Look, -facing), Look, out float d)) far = Mathf.Max(far, Look - d);
        float shift = RockWaits - reach * 0.5f; // no rock found (the wait for it ran out): as if it were a ball
        if (!float.IsInfinity(near)) shift = near + GrinderScene.JawBite;
        if (!float.IsInfinity(near) && !float.IsInfinity(far)) reach = far - shift;

        Vector3 position = rock.transform.position - facing * shift;
        rock.transform.position = position;
        if (rock.TryGetComponent(out Rigidbody body)) body.position = position;
        ship.Ship.Clamps.WeldBody(rock);
        return reach;
    }

    void Move(ShowShip ship, ScenePose pose) => ship.PlaceAt(W(Turn * pose.Position.ToVector3()), Turn * Quaternion.Euler(0f, pose.Yaw, 0f));

    public override void Tick(float t)
    {
        if (grinder == null || feeder == null || next == null) return;

        // The rock goes into the mouth without knocking on the grinder's hull, as when two ships dock with one between them.
        HeldLayers.Docking(grinder.Ship, feeder.Ship);
        Move(feeder, GrinderScene.Feeder(feeder.Assembly.Design, sticksOut, t));
        feeder.Thrust(Turn * Vector3.back, t < GrinderScene.FeedUntil ? PushFlame : 0f);

        Move(next, GrinderScene.NextShip(next.Assembly.Design, t));
        float u = GrinderScene.NextShare(t);
        Vector3 way = Turn * (GrinderScene.NextTo - GrinderScene.NextFrom).ToVector3();
        next.Thrust(u < 0.5f ? way : -way, FlightFlame * Mathf.Sin(u * Mathf.PI)); // speeding up, then braking

        if (t > 1f) { RestClamps(feeder); RestClamps(next); }
    }

    /// <summary>Switches off a clamp that holds nothing (its rock is eaten, or a lump kept it off the surface): it would draw its guide beam across the scene.</summary>
    static void RestClamps(ShowShip ship)
    {
        MooringClamps clamps = ship.Ship.Clamps;
        var parts = ship.Assembly.Design.Parts;
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].Kind == PartKind.MooringClamp && clamps.IsEngaged(parts[i]) && !clamps.IsHolding(parts[i])) clamps.SetEngaged(parts[i], false);
    }
}
