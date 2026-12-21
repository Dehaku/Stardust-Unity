using System;
using System.Collections.Generic;

/// <summary>What the Fetch asteroids for a grinder order is doing.</summary>
public enum FetchStage
{
    /// <summary>Looking for an asteroid it can tow (or holding with the reason it has none).</summary>
    Seeking,
    /// <summary>The grinder is busy with a body: waiting at the holding spot.</summary>
    Waiting,
    /// <summary>Flying to the chosen asteroid.</summary>
    Approaching,
    /// <summary>In tether range: latching the tractor beam onto it.</summary>
    Latching,
    /// <summary>Latched: reeling it in, then towing it to the grinder's face.</summary>
    Towing,
    /// <summary>The asteroid is in front of the face: the clamps are asked to weld it.</summary>
    Clamping,
    /// <summary>No clamp holds it (or none reaches): the tractor holds it still while the grinder works.</summary>
    Holding,
}

/// <summary>Where the tug should go this step (the host turns it into an autopilot goal).</summary>
public enum FetchMove
{
    /// <summary>Stay where it is.</summary>
    Hold,
    /// <summary>The holding spot off the grinder ship's flank (backing clear of the face first when it is near it).</summary>
    ToWaitSpot,
    /// <summary>Fly up to the asteroid and stop a little short of it.</summary>
    ToRock,
    /// <summary>Latched with the asteroid not at the nose yet: hold still while the tether reels it in.</summary>
    ReelIn,
    /// <summary>Tow the asteroid to the grinder's face (staging point first, then slowly up to the face).</summary>
    Tow,
    /// <summary>Stay on the delivery post, still.</summary>
    HoldPost,
}

/// <summary>What the tug does once.</summary>
public enum FetchAct
{
    None,
    /// <summary>Latch the tractor beam onto the chosen asteroid.</summary>
    Latch,
    /// <summary>Engage the clamps of the grinder's group.</summary>
    EngageClamps,
    /// <summary>Let go of the asteroid with the tractor (the clamps hold it, or it is given up).</summary>
    ReleaseTether,
}

/// <summary>Why no asteroid was picked.</summary>
public enum FetchNone
{
    /// <summary>Nothing valid within reach of the grinder.</summary>
    NoneInRange,
    /// <summary>There are asteroids, but every one is heavier than the tug can tow.</summary>
    AllTooHeavy,
}

/// <summary>What the host sees this step.</summary>
public struct FetchInput
{
    public float Dt;
    /// <summary>The tug has a Towing Tether part.</summary>
    public bool HasTractor;
    /// <summary>Charge is known (ChargeFraction is the tug's stored power, 0..1); a tug only sets out on a trip with enough of it.</summary>
    public bool ChargeKnown;
    /// <summary>The tug flies on chemical thrusters, and Propellant is what it has of their fuel.</summary>
    public bool BurnsPropellant;
    public float Propellant;
    public float ChargeFraction;
    /// <summary>The tractor is shut down for heat (it can't latch until it cools).</summary>
    public bool TractorHot;
    public bool TargetExists;
    /// <summary>The grinder ship is simulated (not frozen far away).</summary>
    public bool TargetLive;
    public string TargetName;
    /// <summary>This tug's name, for the words about what it can tow.</summary>
    public string SelfName;
    /// <summary>The target ship, or one docked with it, has a grinder.</summary>
    public bool TargetHasGrinder;
    /// <summary>The grinder is working on a body (or another tug is delivering one): it is not ready for another.</summary>
    public bool GrinderBusy;
    /// <summary>Another tug is bringing the grinder a body right now (this tug's own rock in the zone doesn't count).</summary>
    public bool OthersBusy;
    /// <summary>The target group has mooring clamps.</summary>
    public bool HasClamps;
    /// <summary>A clamp of the group holds the asteroid.</summary>
    public bool Clamped;

    // The search (valid while Seeking, when the host looked).
    public bool CandidateFound;
    public string CandidateName;
    public FetchNone NoneWhy;
    public float TowLimit;
    public float Search;

    // The chosen asteroid.
    /// <summary>It still exists, isn't used up, and nobody else holds it.</summary>
    public bool RockValid;
    /// <summary>Its Mass is known now and is more than the tug can tow.</summary>
    public bool RockTooHeavy;
    /// <summary>The tractor's end is within latching reach of it.</summary>
    public bool CanLatch;
    /// <summary>Metres from the tug to the asteroid's surface.</summary>
    public float Gap;
    /// <summary>The tractor is latched onto the chosen asteroid.</summary>
    public bool Latched;
    /// <summary>It is reeled in against the tug's nose.</summary>
    public bool AtNose;
    /// <summary>Metres from the asteroid's centre to where it should sit in front of the face.</summary>
    public float RockToDeliver;
    /// <summary>The asteroid's speed relative to the grinder ship, m/s.</summary>
    public float RockSpeed;
    /// <summary>The tug has arrived at its delivery post and is nearly still.</summary>
    public bool AtPost;
}

/// <summary>What the order asks of the host this step.</summary>
public struct FetchCommand
{
    public FetchMove Move;
    public FetchAct Act;
    public string Status;
    /// <summary>Take the search's pick as the target.</summary>
    public bool TakeCandidate;
    /// <summary>Give the chosen asteroid up (the host bans it for a while).</summary>
    public bool AbandonRock;
    /// <summary>Look for an asteroid now.</summary>
    public bool WantCandidate;
}

/// <summary>Which asteroid a fetching tug goes for, and what it can tow.</summary>
public static class FetchRules
{
    /// <summary>How far from the grinder the order looks for an asteroid, in metres.</summary>
    public const float SearchMetres = AsteroidPicker.SearchMetres;
    /// <summary>The acceleration the tether gives a held body, m/s2 (TowingTether's Hold Acceleration).</summary>
    public const float HoldAcceleration = 1.5f;
    /// <summary>The share of the tug's thrust the held body's reaction may use, so the tug keeps enough to steer and brake.</summary>
    public const float ThrustShare = 0.4f;
    /// <summary>The rock's centre must be within this of its place in front of the face (metres)...</summary>
    public const float DeliverDistance = 3f;
    /// <summary>...and slower than this relative to the grinder (m/s).</summary>
    public const float DeliverSpeed = 0.3f;

    /// <summary>
    /// The most Mass a tug can tow. The tether pulls a held body along at up to HoldAcceleration, so the body pushes back on the tug with
    /// HoldAcceleration per Mass: that reaction may use ThrustShare of the tug's thrust (so it can still steer and brake), and it can't be more
    /// than the tether's own pull. thrustN is the weaker of the tug's forward and backward thrust; pullN the tether's strongest pull (its force
    /// cap times its tier's strength).
    /// </summary>
    public static float TowLimit(float thrustN, float pullN)
    {
        if (!(thrustN > 0f) || !(pullN > 0f)) return 0f;
        return Math.Min(thrustN * ThrustShare, pullN) / HoldAcceleration;
    }

    /// <summary>Whether the tug may fetch the rock: an asteroid or a piece (never a chip, moon or planet), loose, not used up, in reach, and not heavier than the limit (an unloaded rock's Mass isn't known: it is checked once it loads).</summary>
    public static bool IsValid(in RockCandidate rock, float towLimit, float searchMetres = SearchMetres)
    {
        if (rock.Kind == RockKind.Chip) return false;
        if (!AsteroidPicker.IsValid(rock, float.MaxValue, searchMetres)) return false;
        return rock.Mass < 0f || rock.Mass <= towLimit;
    }

    /// <summary>The index of the valid rock nearest the grinder (by Gap, the lower key on a tie), or -1.</summary>
    public static int Pick(IReadOnlyList<RockCandidate> rocks, float towLimit, float searchMetres = SearchMetres)
    {
        int best = -1;
        for (int i = 0; i < rocks.Count; i++)
        {
            RockCandidate r = rocks[i];
            if (!IsValid(r, towLimit, searchMetres)) continue;
            if (best < 0 || r.Gap < rocks[best].Gap || (r.Gap == rocks[best].Gap && r.Key < rocks[best].Key)) best = i;
        }
        return best;
    }

    /// <summary>Why Pick found nothing: every otherwise-valid rock was too heavy, or there was none.</summary>
    public static FetchNone Why(IReadOnlyList<RockCandidate> rocks, float towLimit, float searchMetres = SearchMetres)
    {
        for (int i = 0; i < rocks.Count; i++)
        {
            RockCandidate r = rocks[i];
            if (r.Kind == RockKind.Chip || !AsteroidPicker.IsValid(r, float.MaxValue, searchMetres)) continue;
            if (r.Mass > towLimit) return FetchNone.AllTooHeavy;
        }
        return FetchNone.NoneInRange;
    }

    /// <summary>
    /// Where the rock's centre should be for the grinder to work it, in the grinder's frame of reference (the zone's centre, its facing out of the
    /// face, half its depth). With no clamp the rock's centre sits half its radius (plus a quarter of the zone's half depth) out of the zone's
    /// centre: the radius bounds the rock, and a lumpy rock's real surface is well inside it (about two thirds out, measured in Play), so aiming
    /// by the full radius left rocks clamped just short of the zone. One that is too deep only meets the grinder's face. With a clamp (its probe centre and
    /// facing, both given when ClampFacing is mostly across the zone's axis) the rock keeps that depth but moves sideways until its surface
    /// reaches the clamp's probe, so the clamp can weld it.
    /// </summary>
    public static Vec3 DeliveryCentre(Vec3 zoneCentre, Vec3 zoneForward, float zoneHalfDepth, float rockRadius, bool hasClamp, Vec3 clampProbe, Vec3 clampFacing)
    {
        Vec3 u = zoneForward.Normalized;
        float depth = 0.5f * rockRadius + 0.25f * zoneHalfDepth;
        Vec3 onAxis = zoneCentre + u * depth;
        if (!hasClamp) return onAxis;
        Vec3 f = clampFacing.Normalized;
        if (Math.Abs(f.Dot(u)) > 0.5f) return onAxis; // a clamp that faces along the axis can't be reached by shifting sideways
        // Keep the depth; slide out along the clamp's facing until the rock's surface (a little inside the probe) reaches the probe.
        float along = (onAxis - clampProbe).Dot(u);
        float reach = Math.Max(0f, rockRadius - 0.4f);
        float across = (float)Math.Sqrt(Math.Max(0f, reach * reach - along * along));
        return clampProbe + u * along + f * across;
    }

    /// <summary>
    /// Where a waiting tug holds, in the grinder ship's own frame: about 40 m off a flank (alternating sides, and spread apart by ship id so
    /// several tugs don't share a spot), clear of the face.
    /// </summary>
    public static Vec3 WaitOffset(int shipId, float grinderShipRadius)
    {
        int slot = ((shipId % 5) + 5) % 5;
        float side = (shipId & 1) == 0 ? 1f : -1f;
        return new Vec3(side * (grinderShipRadius + 40f), (slot % 2 == 0 ? 1f : -1f) * 6f * (slot / 2), (slot - 2) * -14f);
    }

    /// <summary>The words for "no asteroid": the reason, in the order's status.</summary>
    public static string NoRockText(string grinder, string tug, FetchNone why, float towLimit, float searchMetres = SearchMetres)
    {
        if (why == FetchNone.AllTooHeavy)
            return $"No asteroid within {searchMetres / 1000f:0.#} km of {grinder} that {tug} can tow (limit {towLimit:0} Mass)";
        return $"No asteroid within {searchMetres / 1000f:0.#} km of {grinder}";
    }
}

/// <summary>
/// The rules of the Fetch asteroids for a grinder order, over plain values (the host, FetchRunner, gives it what the tug sees and flies the tug by
/// what it asks). It finds an asteroid the tug can tow, flies to it, latches the tractor, tows it to the grinder's face, has the clamps weld it
/// (or keeps holding it with the tractor), and goes back to waiting for the grinder to be free. Nothing is saved: a tug loaded mid-order looks at
/// its surroundings and carries on from Seeking.
/// </summary>
public sealed class FetchBrain
{
    public const float LatchRetrySeconds = 0.5f, LatchGiveUpSeconds = 8f;
    public const float ClampRetrySeconds = 1f, ClampWaitSeconds = 8f;
    /// <summary>How long "Delivered" is shown, and the tug backs clear before it looks for another rock.</summary>
    public const float DeliveredSeconds = 4f;
    /// <summary>A rock held with the tractor that the grinder isn't taking for this long is given up.</summary>
    public const float IdleGiveUpSeconds = 25f;
    /// <summary>Reeling a rock in to the nose takes no longer than this.</summary>
    public const float ReelGiveUpSeconds = 60f;
    /// <summary>On the post and still this long counts as in place, even if the rock lags a little.</summary>
    public const float PostSettleSeconds = 6f;
    /// <summary>A tug below SetOutCharge waits by the grinder until it has RechargedCharge before the next trip (a trip of thrusting and towing
    /// drains a small tug's batteries, and one that runs flat mid-tow drifts away).</summary>
    public const float SetOutCharge = 0.6f, RechargedCharge = 0.9f;
    /// <summary>A tug on chemical thrusters with less Propellant than this doesn't set out (it would run dry with a rock in tow).</summary>
    public const float SetOutPropellant = 20f;
    bool recharging;

    public FetchStage Stage { get; private set; } = FetchStage.Seeking;

    float stageTime, retry, clampTimer, delivered, idle, post;

    public void Reset()
    {
        Stage = FetchStage.Seeking;
        stageTime = retry = clampTimer = delivered = idle = post = 0f;
        recharging = false;
    }

    void Go(FetchStage stage)
    {
        Stage = stage;
        stageTime = retry = clampTimer = idle = post = 0f;
    }

    static FetchCommand Say(FetchMove move, string status) => new FetchCommand { Move = move, Status = status };

    public FetchCommand Step(in FetchInput i)
    {
        string who = string.IsNullOrEmpty(i.TargetName) ? "the grinder" : i.TargetName;
        string rock = string.IsNullOrEmpty(i.CandidateName) ? "asteroid" : i.CandidateName;
        stageTime += i.Dt;
        if (delivered > 0f) delivered -= i.Dt;

        // The things that stop the order whatever it is doing (a held rock is let go of).
        string stop = null;
        if (!i.TargetExists) stop = "Waiting: the grinder ship is gone";
        else if (!i.HasTractor) stop = "No tractor beam fitted: it can't tow";
        else if (!i.TargetLive) stop = $"Waiting: {who} is far away";
        else if (!i.TargetHasGrinder) stop = $"{who} has no grinder";
        if (stop != null)
        {
            bool had = Stage >= FetchStage.Latching;
            Go(FetchStage.Seeking);
            return new FetchCommand { Move = FetchMove.Hold, Status = stop, Act = had && i.Latched ? FetchAct.ReleaseTether : FetchAct.None };
        }

        switch (Stage)
        {
            case FetchStage.Seeking:
            {
                if (delivered > 0f) return Say(FetchMove.ToWaitSpot, $"Delivered asteroid to {who}");
                if (i.TractorHot) return Say(FetchMove.ToWaitSpot, "Tractor beam too hot: waiting for it to cool");
                if (i.BurnsPropellant && i.Propellant < SetOutPropellant) return Say(FetchMove.ToWaitSpot, $"Low on propellant ({i.Propellant:0}): put some in its storage");
                if (i.ChargeKnown)
                {
                    if (i.ChargeFraction < SetOutCharge) recharging = true;
                    else if (i.ChargeFraction >= RechargedCharge) recharging = false;
                    if (recharging) return Say(FetchMove.ToWaitSpot, $"Recharging before the next trip ({(int)(i.ChargeFraction * 100f)}%)");
                }
                if (i.GrinderBusy) { Go(FetchStage.Waiting); return Say(FetchMove.ToWaitSpot, $"Waiting: {who} is busy"); }
                if (i.CandidateFound) { Go(FetchStage.Approaching); return new FetchCommand { Move = FetchMove.ToRock, Status = $"Going for the {rock}", TakeCandidate = true }; }
                return new FetchCommand { Move = FetchMove.ToWaitSpot, WantCandidate = true, Status = FetchRules.NoRockText(who, string.IsNullOrEmpty(i.SelfName) ? "the tug" : i.SelfName, i.NoneWhy, i.TowLimit, i.Search > 0f ? i.Search : FetchRules.SearchMetres) };
            }
            case FetchStage.Waiting:
            {
                if (!i.GrinderBusy) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, WantCandidate = true, Status = "Looking for an asteroid" }; }
                return Say(FetchMove.ToWaitSpot, $"Waiting: {who} is busy");
            }
            case FetchStage.Approaching:
            {
                if (!i.RockValid || i.RockTooHeavy) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, AbandonRock = true, WantCandidate = true, Status = i.RockTooHeavy ? "That asteroid is too heavy to tow: looking again" : "Lost the asteroid: looking again" }; }
                if (i.TractorHot) return Say(FetchMove.Hold, "Tractor beam too hot: waiting for it to cool");
                if (i.CanLatch) { Go(FetchStage.Latching); return Say(FetchMove.ToRock, "Latching onto the asteroid"); }
                return Say(FetchMove.ToRock, $"Flying to the {rock}, {i.Gap:0} m");
            }
            case FetchStage.Latching:
            {
                if (!i.RockValid || i.RockTooHeavy) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, AbandonRock = true, WantCandidate = true, Status = "Lost the asteroid: looking again" }; }
                if (i.Latched) { Go(FetchStage.Towing); return Say(FetchMove.ReelIn, "Reeling in the asteroid"); }
                if (!i.CanLatch) { Go(FetchStage.Approaching); return Say(FetchMove.ToRock, $"Flying to the {rock}, {i.Gap:0} m"); }
                retry += i.Dt;
                if (stageTime > LatchGiveUpSeconds) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, AbandonRock = true, WantCandidate = true, Status = "Couldn't latch onto the asteroid: looking again" }; }
                var cmd = Say(FetchMove.ToRock, "Latching onto the asteroid");
                if (stageTime <= i.Dt || retry >= LatchRetrySeconds) { retry = 0f; cmd.Act = FetchAct.Latch; }
                return cmd;
            }
            case FetchStage.Towing:
            {
                if (i.Clamped) return Delivered(who);
                if (!i.RockValid || i.RockTooHeavy)
                {
                    Go(FetchStage.Seeking);
                    return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = i.Latched ? FetchAct.ReleaseTether : FetchAct.None, AbandonRock = true, WantCandidate = true, Status = "Lost the asteroid: looking again" };
                }
                if (!i.Latched) { Go(FetchStage.Approaching); return Say(FetchMove.ToRock, "Lost the tow: going back for the asteroid"); }
                if (!i.AtNose)
                {
                    if (stageTime > ReelGiveUpSeconds) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = FetchAct.ReleaseTether, AbandonRock = true, WantCandidate = true, Status = "Couldn't reel the asteroid in: looking again" }; }
                    return Say(FetchMove.ReelIn, "Reeling in the asteroid");
                }
                if (i.OthersBusy && !i.AtPost) return Say(FetchMove.Hold, $"Waiting: {who} is busy (holding the asteroid)");
                if (i.AtPost) post += i.Dt; else post = 0f;
                if ((i.RockToDeliver <= FetchRules.DeliverDistance || post >= PostSettleSeconds) && i.RockSpeed <= FetchRules.DeliverSpeed)
                {
                    FetchStage next = i.HasClamps ? FetchStage.Clamping : FetchStage.Holding;
                    Go(next);
                    return Say(FetchMove.HoldPost, i.HasClamps ? $"Clamping the asteroid at {who}" : $"Holding the asteroid for {who}");
                }
                return Say(FetchMove.Tow, $"Towing the {rock} to {who}, {i.RockToDeliver:0} m");
            }
            case FetchStage.Clamping:
            {
                if (i.Clamped) return Delivered(who);
                if (!i.Latched) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, AbandonRock = !i.RockValid, WantCandidate = true, Status = "Lost the asteroid: looking again" }; }
                if (i.RockToDeliver > FetchRules.DeliverDistance * 3f || i.RockSpeed > FetchRules.DeliverSpeed * 4f) { Go(FetchStage.Towing); return Say(FetchMove.Tow, $"Towing the {rock} to {who}, {i.RockToDeliver:0} m"); }
                clampTimer += i.Dt;
                if (clampTimer > ClampWaitSeconds) { Go(FetchStage.Holding); return Say(FetchMove.HoldPost, $"The clamps can't reach it: holding the asteroid for {who} with the tractor"); }
                var cmd = Say(FetchMove.HoldPost, $"Clamping the asteroid at {who}");
                retry += i.Dt;
                if (stageTime <= i.Dt || retry >= ClampRetrySeconds) { retry = 0f; cmd.Act = FetchAct.EngageClamps; }
                return cmd;
            }
            default: // Holding
            {
                if (i.Clamped) return Delivered(who);
                if (!i.Latched || !i.RockValid) { Go(FetchStage.Seeking); delivered = DeliveredSeconds; return Say(FetchMove.ToWaitSpot, $"Delivered asteroid to {who}"); }
                if (i.RockToDeliver > FetchRules.DeliverDistance * 3f) { Go(FetchStage.Towing); return Say(FetchMove.Tow, $"Towing the {rock} to {who}, {i.RockToDeliver:0} m"); }
                if (i.GrinderBusy) idle = 0f; else idle += i.Dt;
                if (idle > IdleGiveUpSeconds) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = FetchAct.ReleaseTether, AbandonRock = true, WantCandidate = true, Status = $"{who} isn't taking the asteroid: looking for another" }; }
                return Say(FetchMove.HoldPost, $"Holding the asteroid for {who} with the tractor");
            }
        }
    }

    FetchCommand Delivered(string who)
    {
        Go(FetchStage.Seeking);
        delivered = DeliveredSeconds;
        return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = FetchAct.ReleaseTether, Status = $"Delivered asteroid to {who}" };
    }
}
