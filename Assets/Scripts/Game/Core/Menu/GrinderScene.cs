using System;

/// <summary>A place in a scene's own space: a position in metres and a turn about up in degrees (0 faces +Z, 90 faces +X).</summary>
public readonly struct ScenePose
{
    public readonly Vec3 Position;
    public readonly float Yaw;

    public ScenePose(Vec3 position, float yaw) { Position = position; Yaw = yaw; }

    /// <summary>A direction of the thing's own frame, turned into the scene's.</summary>
    public Vec3 Turn(Vec3 v)
    {
        double a = Yaw * Math.PI / 180.0;
        float s = (float)Math.Sin(a), c = (float)Math.Cos(a);
        return new Vec3(c * v.X + s * v.Z, v.Y, c * v.Z - s * v.X);
    }

    /// <summary>A point of the thing's own frame, in the scene.</summary>
    public Vec3 ToScene(Vec3 local) => Position + Turn(local);

    /// <summary>A point of the scene, in the thing's own frame.</summary>
    public Vec3 ToLocal(Vec3 point) => new ScenePose(Vec3.Zero, -Yaw).Turn(point - Position);
}

/// <summary>One key of a scene's camera: at Time it sits at Position, looks at Look, and sees Fov degrees up and down.</summary>
public readonly struct SceneShot
{
    public readonly float Time, Fov;
    public readonly Vec3 Position, Look;

    public SceneShot(float time, Vec3 position, Vec3 look, float fov) { Time = time; Position = position; Look = look; Fov = fov; }
}

/// <summary>
/// The numbers of the menu's "Grind asteroids into cargo" scene (GrinderVignette plays it): where the three starting ships are, how fast the rock is
/// fed, and the camera. Everything to tune is here. Plain C#, so a test can check that no ship touches another and that the camera sees the mouth.
///
/// The scene's space: the origin is the middle of the grinder's face, +Z comes out of its mouth, +Y is up, +X is the camera's side. Grinder 1 is
/// parked there, anchored, its teeth reaching 2.17 m out. Clamp 2 holds a rock in the clamps on its right side, crosswise in front of the mouth with its nose
/// to the camera, and pushes it in sideways: that way the whole rock can go in, and nothing hides it. Clamp 1 comes in behind with the next rock.
/// </summary>
public static class GrinderScene
{
    // ---- the rocks
    /// <summary>Mass of the rock being fed. 500 is a ball 4.6 m across: it just fits the 5 m mouth. Much more leaves a rim the grinder never reaches.</summary>
    public const float RockMass = 500f;
    /// <summary>Mass of the next rock, on Clamp 1.</summary>
    public const float NextRockMass = 420f;
    /// <summary>How deep the jaws sit in a rock's surface, in metres (their tips are 0.1 m behind the clamp's face). More if a rock seems to float off its clamps.</summary>
    public const float JawBite = 0.25f;

    // ---- feeding
    /// <summary>How far the rock is into the grinder's 2 m deep zone as the scene opens, in metres: it is being eaten from the first moment.</summary>
    public const float StartBite = 0.3f;
    /// <summary>Clamp 2's clamp face at the end, in metres from the grinder's face. The teeth reach 2.17: less than about 2.4 and they touch the clamps.</summary>
    public const float FeedEnd = 2.6f;
    /// <summary>When the push stops, in seconds. The speed follows from it (about 0.25 m/s). Shorter is faster.</summary>
    public const float FeedUntil = 14.5f;
    /// <summary>The fastest it pushes, m/s: the game's own Fetch order stays under this too. Over 0.5 the rock counts as sliding and is ground at a fifth of the rate.</summary>
    public const float FeedMaxSpeed = FetchFeed.TopSpeed;
    /// <summary>The drum's speed as the scene opens (0 to 1): it has been at work a while. It takes 15 s to spin up from nothing. Lower if the rock melts before it reaches the teeth.</summary>
    public const float DrumStart = 0.5f;

    // ---- Clamp 1 coming in with the next rock: where its clamps' face is, and which way its nose points
    public static readonly Vec3 NextFrom = new Vec3(-42f, 8f, 21f), NextTo = new Vec3(-18f, 2.2f, -2.5f);
    public const float NextYawFrom = 140f, NextYawTo = 180f;
    /// <summary>When it sets out and when it stops to wait its turn, in seconds.</summary>
    public const float NextSetsOut = 0f, NextArrives = 9f;

    /// <summary>Turns the whole scene about up, in degrees, camera and all, so the menu's sun (low, over the camera's shoulder) lights the rock and the mouth.</summary>
    public const float SceneYaw = 72f;

    // ---- the camera (the menu is on the left: the rig pushes the look-at point to the right of the screen's middle)
    public static readonly SceneShot[] Camera =
    {
        new SceneShot(0f, new Vec3(17f, 6f, 13.5f), new Vec3(0f, 1.2f, 3.6f), 46f),
        new SceneShot(15f, new Vec3(13.5f, 5f, 10.5f), new Vec3(0f, 1f, 2.4f), 46f),
    };

    // ---------------------------------------------------------------- worked out from the designs

    /// <summary>How far the harvest zone reaches out of a tier 1 grinder's face, and how far its teeth do, in metres.</summary>
    public const float ZoneDepth = 2f, TeethReach = 2.17f;
    /// <summary>Half the mouth's width, in metres.</summary>
    public const float MouthHalf = 2.5f;

    /// <summary>Clamp 2 lies across the mouth, its nose to the camera: its right side, with the clamps, faces the grinder.</summary>
    public const float FeederYaw = 90f;

    /// <summary>Grinder 1: the middle of its face on the scene's origin.</summary>
    public static ScenePose GrinderPose(ShipDesign grinder)
    {
        ShipPart part = grinder.Find(PartKind.Grinder);
        return new ScenePose(-(part.Center + new Vec3(part.Facing) * CargoGeometry.FaceDistance(part)), 0f);
    }

    /// <summary>The middle of a ship's Mooring clamps' faces, in the ship's frame, and the way they face.</summary>
    public static Vec3 ClampFace(ShipDesign ship, out Vec3 facing)
    {
        Vec3 sum = Vec3.Zero;
        int n = 0;
        facing = Vec3.Zero;
        for (int i = 0; i < ship.Parts.Count; i++) // asked every frame: foreach over this list makes garbage
        {
            ShipPart p = ship.Parts[i];
            if (p.Kind != PartKind.MooringClamp) continue;
            facing = new Vec3(p.Facing);
            sum += p.Center + facing * CargoGeometry.FaceDistance(p);
            n++;
        }
        if (n == 0) throw new InvalidOperationException("The grinder scene's ship has no Mooring clamp.");
        return sum * (1f / n);
    }

    /// <summary>The pose that puts a ship's clamps' face at a point.</summary>
    public static ScenePose WithClampsAt(ShipDesign ship, Vec3 point, float yaw) =>
        new ScenePose(point - new ScenePose(Vec3.Zero, yaw).Turn(ClampFace(ship, out _)), yaw);

    /// <summary>How far Clamp 2's clamps' face is from the grinder's face as the scene opens, with a rock that sticks out this far from it.</summary>
    public static float FeedStart(float rockSticksOut) => Math.Max(FeedEnd, ZoneDepth - StartBite + rockSticksOut);

    /// <summary>The speed the rock is pushed in at, m/s.</summary>
    public static float FeedSpeed(float rockSticksOut) => Math.Min(FeedMaxSpeed, (FeedStart(rockSticksOut) - FeedEnd) / FeedUntil);

    /// <summary>Clamp 2 at a time, with a rock that sticks out this far from its clamps' face.</summary>
    public static ScenePose Feeder(ShipDesign ship, float rockSticksOut, float t)
    {
        float z = FeedStart(rockSticksOut) - FeedSpeed(rockSticksOut) * Math.Max(0f, Math.Min(t, FeedUntil));
        return WithClampsAt(ship, new Vec3(0f, 0f, z), FeederYaw);
    }

    /// <summary>How far Clamp 1 is along its way at a time, 0 to 1.</summary>
    public static float NextShare(float t) => VignetteTimeline.Between(t, NextSetsOut, NextArrives);

    /// <summary>Clamp 1 at a time.</summary>
    public static ScenePose NextShip(ShipDesign ship, float t)
    {
        float u = VignetteTimeline.Ease(NextShare(t));
        return WithClampsAt(ship, NextFrom + (NextTo - NextFrom) * u, NextYawFrom + (NextYawTo - NextYawFrom) * u);
    }

    /// <summary>How far a ball of this Mass sticks out from the clamps that hold it, in metres.</summary>
    public static float SticksOut(float mass) => 2f * (float)BodyResolution.RadiusOfMass(mass) - JawBite;
}
