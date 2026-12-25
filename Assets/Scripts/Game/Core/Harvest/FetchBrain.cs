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
    /// <summary>In tether range: latching the Towing tether onto it.</summary>
    Latching,
    /// <summary>Latched: reeling it in, then towing it to the grinder's face.</summary>
    Towing,
    /// <summary>The asteroid is in front of the face: pushing it in as the grinder eats it (FetchFeed).</summary>
    Feeding,
    /// <summary>Another tug is at the grinder for a while: it has let go of its asteroid (still its own) and waits beside it, drawing no power for the tether.</summary>
    Parked,
}

/// <summary>Where the tug should go this step (the host turns it into an autopilot goal).</summary>
public enum FetchMove
{
    /// <summary>Stay where it is.</summary>
    Hold,
    /// <summary>Out to the side of the space in front of the grinder, asteroid and all: the player is there.</summary>
    MakeWay,
    /// <summary>The holding spot off the grinder ship's flank (backing clear of the face first when it is near it).</summary>
    ToWaitSpot,
    /// <summary>Fly up to the asteroid and stop a little short of it.</summary>
    ToRock,
    /// <summary>Latched with the asteroid not at the nose yet: hold still while the tether reels it in.</summary>
    ReelIn,
    /// <summary>Tow the asteroid to the grinder's face (staging point first, then slowly up to the face).</summary>
    Tow,
    /// <summary>At the face: push the asteroid into the grinder as it melts, or hold it just clear while the grinder can't take any.</summary>
    Feed,
    /// <summary>Back off a little from the asteroid it has let go of, and wait there.</summary>
    Park,
    /// <summary>Dock with the grinder's ships, to recharge from their generators.</summary>
    DockToCharge,
}

/// <summary>What the tug does once.</summary>
public enum FetchAct
{
    None,
    /// <summary>Latch the Towing tether onto the chosen asteroid.</summary>
    Latch,
    /// <summary>Let go of the asteroid (a clamp holds it, or it is given up).</summary>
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
    /// <summary>Whether it is getting its charge back, and why not (RechargeWatch).</summary>
    public SunCharge Sun;
    /// <summary>It could dock with the grinder's ships and charge from what their generators have to spare.</summary>
    public bool CanDockToCharge;
    /// <summary>The tether is shut down for heat (it can't latch until it cools).</summary>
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
    /// <summary>The player's ship is in front of the grinder (FetchRules.InLane) and this tug isn't ahead of it on its last leg: the player goes first.</summary>
    public bool PlayerFirst;
    /// <summary>The player is bringing the grinder a body of their own: even a tug that is feeding makes way.</summary>
    public bool PlayerFeeds;
    /// <summary>The tug, with what it tows, is in that space too.</summary>
    public bool InLane;
    /// <summary>Why the grinder can't take rock now ("is switched off", "has no power", "has a full hold"), or null when it can.</summary>
    public string GrinderStopped;
    /// <summary>The grinder is taking rock right now.</summary>
    public bool GrinderWorking;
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
    /// <summary>The tether's end is within latching reach of it.</summary>
    public bool CanLatch;
    /// <summary>Metres from the tug to the asteroid's surface.</summary>
    public float Gap;
    /// <summary>The tether is latched onto the chosen asteroid.</summary>
    public bool Latched;
    /// <summary>It is reeled in against the tug's nose.</summary>
    public bool AtNose;
    /// <summary>Metres from the asteroid's centre to where it should sit in front of the face.</summary>
    public float RockToDeliver;
    /// <summary>The asteroid's speed relative to the grinder ship, m/s.</summary>
    public float RockSpeed;
    /// <summary>The tug has arrived at its delivery post, faces the grinder and is nearly still.</summary>
    public bool AtPost;
    /// <summary>The tug is still in front of the grinder's face, near enough to feed it.</summary>
    public bool AtFace;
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

/// <summary>Where one of several tugs is in bringing the same grinder an asteroid (FetchRules.GoesFirst).</summary>
public struct FetchTurn
{
    public FetchStage Stage;
    /// <summary>Towing, and past the staging point: on its way up to the face.</summary>
    public bool FinalLeg;
    /// <summary>It has delivered and is still backing out of the space before the face.</summary>
    public bool Clearing;
    /// <summary>When it began its tow, in seconds.</summary>
    public float Since;
    public int Id;
}

/// <summary>Which asteroid a fetching tug goes for, and what it can tow.</summary>
public static class FetchRules
{
    /// <summary>How far from the grinder the order looks for an asteroid, in metres.</summary>
    public const float SearchMetres = AsteroidPicker.SearchMetres;
    /// <summary>
    /// Whether a grinder's hold counts as full, given whether it did before. The last few Mass would take minutes (the grinder slows as the room runs out), so
    /// nearly full is full, and it takes some room to go on.
    /// </summary>
    public static bool HoldFull(bool was, float free, float capacity) =>
        free < Math.Max(1f, capacity * 0.005f) || (was && free <= Math.Max(20f, capacity * 0.03f));
    /// <summary>The acceleration the tether gives a held body, m/s2 (TowingTether's Hold Acceleration).</summary>
    public const float HoldAcceleration = 1.5f;
    /// <summary>The share of the tug's thrust the held body's reaction may use, so the tug keeps enough to steer and brake.</summary>
    public const float ThrustShare = 0.4f;
    /// <summary>On the post, the rock must be slower than this relative to the grinder (m/s) before it is fed in.</summary>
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
    /// Whether another tug bringing the same grinder an asteroid goes before this one: the one at the face, then one backing out of the space before it, then
    /// one on its last leg, then whichever began its tow first (the lower id at the same moment). So of any two only one ever waits, and a tug under way is
    /// never overtaken and left standing in the other's path.
    /// </summary>
    public static bool GoesFirst(in FetchTurn other, in FetchTurn self)
    {
        int o = Place(other), s = Place(self);
        if (o == 0) return false;
        if (o != s) return o > s;
        return other.Since != self.Since ? other.Since < self.Since : other.Id < self.Id;
    }

    /// <summary>The space in front of a grinder that a ship there keeps to itself: this far out from the face, and this far to the sides of its middle, in metres.</summary>
    public const float LaneLength = 60f, LaneHalfWidth = 20f;

    /// <summary>
    /// Whether a ship is in front of the grinder, bringing it something by hand or about to. ahead: metres out from the face; aside: from the line out of its
    /// middle; radius: the ship's own size. was: it was there before (it has to go a little further to be out of it).
    /// </summary>
    public static bool InLane(float ahead, float aside, float radius, bool was)
    {
        float more = was ? 8f : 0f;
        return ahead > -radius - more && ahead < LaneLength + more && aside < LaneHalfWidth + radius + more;
    }

    static int Place(in FetchTurn t) =>
        t.Stage == FetchStage.Feeding ? 4 : t.Clearing ? 3 : t.Stage != FetchStage.Towing ? 0 : t.FinalLeg ? 2 : 1;

    /// <summary>
    /// Of two tugs going for the same asteroid, whether this one leaves it to the other: the one further along keeps it, else the lower id. So exactly one yields.
    /// </summary>
    public static bool Yields(FetchStage self, int selfId, FetchStage other, int otherId)
    {
        int s = Along(self), o = Along(other);
        return o != s ? o > s : otherId < selfId;
    }

    static int Along(FetchStage stage) => stage >= FetchStage.Towing ? 2 : stage == FetchStage.Latching ? 1 : 0;

    /// <summary>
    /// Where a waiting tug holds, in the grinder ship's own frame: about 40 m off a flank, clear of the face. side: 1 the grinder ship's right, -1 its left,
    /// the one the tug is on already, so it never crosses the grinder to get there. Ten ids in a row all get a spot of their own on one side.
    /// </summary>
    public static Vec3 WaitOffset(int shipId, float grinderShipRadius, int side)
    {
        int n = ((shipId % 10) + 10) % 10, slot = n % 5, row = n / 5;
        return new Vec3((side < 0 ? -1f : 1f) * (grinderShipRadius + 40f + row * 16f), (slot % 2 == 0 ? 1f : -1f) * 6f * (slot / 2), (slot - 2) * -14f);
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
/// what it asks). It finds an asteroid the tug can tow, flies to it, latches the Towing tether, tows it to the grinder's face, feeds it in
/// until it is used up (FetchFeed says how), and goes back to waiting for the grinder to be free. Nothing is saved: a tug loaded mid-order looks at
/// its surroundings and carries on from Seeking.
/// </summary>
public sealed class FetchBrain
{
    public const float LatchRetrySeconds = 0.5f, LatchGiveUpSeconds = 8f;
    /// <summary>How long "Delivered" is shown, and the tug backs clear before it looks for another rock.</summary>
    public const float DeliveredSeconds = 4f;
    /// <summary>A rock at the face that the grinder isn't taking for this long is backed out and set again; the second time it is given up.</summary>
    public const float IdleRetrySeconds = 20f;
    /// <summary>Reeling a rock in to the nose takes no longer than this.</summary>
    public const float ReelGiveUpSeconds = 60f;
    /// <summary>On the post and still this long counts as in place, even if the rock lags a little.</summary>
    public const float PostSettleSeconds = 6f;
    /// <summary>A tug below SetOutCharge waits by the grinder until it has RechargedCharge before the next trip (a trip of thrusting and towing
    /// drains a small tug's batteries, and one that runs flat mid-tow drifts away).</summary>
    public const float SetOutCharge = 0.6f, RechargedCharge = 0.9f;
    /// <summary>A tug on chemical thrusters with less Propellant than this doesn't set out (it would run dry with a rock in tow).</summary>
    public const float SetOutPropellant = 20f;
    /// <summary>Held up behind another tug this long, it lets go of its asteroid and waits beside it (the tether would drain its batteries meanwhile).</summary>
    public const float ParkSeconds = 6f;
    /// <summary>A parked tug takes its asteroid up again only with this much charge.</summary>
    public const float ParkedCharge = 0.35f;
    bool recharging;
    /// <summary>It is waiting for charge before the next trip.</summary>
    public bool Recharging => recharging;

    public FetchStage Stage { get; private set; } = FetchStage.Seeking;

    float stageTime, retry, delivered, idle, post, queued;
    int tries; // times this rock was set again because the grinder took none of it

    public void Reset()
    {
        Stage = FetchStage.Seeking;
        stageTime = retry = delivered = idle = post = queued = 0f;
        tries = 0;
        recharging = false;
    }

    void Go(FetchStage stage)
    {
        Stage = stage;
        stageTime = retry = idle = post = queued = 0f;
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
        else if (!i.HasTractor) stop = "No Towing tether fitted: it can't tow";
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
                if (i.TractorHot) return Say(FetchMove.ToWaitSpot, "Towing tether too hot: waiting for it to cool");
                if (i.BurnsPropellant && i.Propellant < SetOutPropellant) return Say(FetchMove.ToWaitSpot, $"Low on propellant ({i.Propellant:0}): put some in its storage");
                if (i.ChargeKnown)
                {
                    if (i.ChargeFraction < SetOutCharge) recharging = true;
                    else if (i.ChargeFraction >= RechargedCharge) recharging = false;
                    if (recharging && i.Sun != SunCharge.Gaining)
                    {
                        // No more charge is coming: enough for a trip is enough, else it charges from the grinder's ships, else it says why it can't go.
                        if (i.ChargeFraction >= SetOutCharge) recharging = false;
                        else if (i.CanDockToCharge) return Say(FetchMove.DockToCharge, $"Docking with {who} to recharge ({RechargeWatch.Why(i.Sun)})");
                        else return Say(FetchMove.ToWaitSpot, $"Can't recharge: {RechargeWatch.Why(i.Sun)} ({(int)(i.ChargeFraction * 100f)}%)");
                    }
                    if (recharging) return Say(FetchMove.ToWaitSpot, $"Recharging before the next trip ({(int)(i.ChargeFraction * 100f)}%)");
                }
                if (i.PlayerFirst) { Go(FetchStage.Waiting); return Say(FetchMove.ToWaitSpot, PlayerThere(who)); }
                if (i.GrinderBusy) { Go(FetchStage.Waiting); return Say(FetchMove.ToWaitSpot, $"Waiting: {who} is busy"); }
                if (!string.IsNullOrEmpty(i.GrinderStopped)) return Say(FetchMove.ToWaitSpot, $"Waiting: {who} {i.GrinderStopped}");
                if (i.CandidateFound) { Go(FetchStage.Approaching); tries = 0; return new FetchCommand { Move = FetchMove.ToRock, Status = $"Going for the {rock}", TakeCandidate = true }; }
                return new FetchCommand { Move = FetchMove.ToWaitSpot, WantCandidate = true, Status = FetchRules.NoRockText(who, string.IsNullOrEmpty(i.SelfName) ? "the tug" : i.SelfName, i.NoneWhy, i.TowLimit, i.Search > 0f ? i.Search : FetchRules.SearchMetres) };
            }
            case FetchStage.Waiting:
            {
                if (i.PlayerFirst) return Say(FetchMove.ToWaitSpot, PlayerThere(who));
                if (!i.GrinderBusy) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, WantCandidate = true, Status = "Looking for an asteroid" }; }
                return Say(FetchMove.ToWaitSpot, $"Waiting: {who} is busy");
            }
            case FetchStage.Approaching:
            {
                if (!i.RockValid || i.RockTooHeavy) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, AbandonRock = true, WantCandidate = true, Status = i.RockTooHeavy ? "That asteroid is too heavy to tow: looking again" : "Lost the asteroid: looking again" }; }
                if (i.TractorHot) return Say(FetchMove.Hold, "Towing tether too hot: waiting for it to cool");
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
                if (i.PlayerFirst && i.InLane) { queued = post = 0f; return Say(FetchMove.MakeWay, $"Making way: you are in front of {who}"); }
                if (!i.AtNose)
                {
                    if (stageTime > ReelGiveUpSeconds) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = FetchAct.ReleaseTether, AbandonRock = true, WantCandidate = true, Status = "Couldn't reel the asteroid in: looking again" }; }
                    return Say(FetchMove.ReelIn, "Reeling in the asteroid");
                }
                if (i.PlayerFirst || i.OthersBusy && !i.AtPost)
                {
                    queued += i.Dt;
                    if (queued <= ParkSeconds) return Say(FetchMove.Hold, i.PlayerFirst ? PlayerThere(who) : $"Waiting: {who} is busy (holding the asteroid)");
                    Go(FetchStage.Parked);
                    return new FetchCommand { Move = FetchMove.Park, Act = FetchAct.ReleaseTether, Status = i.PlayerFirst ? PlayerThere(who) : $"Waiting beside the asteroid: {who} is busy" };
                }
                queued = 0f;
                if (i.AtPost) post += i.Dt; else post = 0f;
                if (i.AtPost && (i.RockSpeed <= FetchRules.DeliverSpeed || post >= PostSettleSeconds)) { Go(FetchStage.Feeding); return Say(FetchMove.Feed, $"Feeding the asteroid to {who}"); }
                return Say(FetchMove.Tow, $"Towing the {rock} to {who}, {i.RockToDeliver:0} m");
            }
            case FetchStage.Parked:
            {
                if (i.Clamped) return Delivered(who);
                if (!i.RockValid || i.RockTooHeavy) { Go(FetchStage.Seeking); return new FetchCommand { Move = FetchMove.ToWaitSpot, AbandonRock = true, WantCandidate = true, Status = "Lost the asteroid: looking again" }; }
                if (i.PlayerFirst) return Say(FetchMove.Park, PlayerThere(who));
                if (i.OthersBusy) return Say(FetchMove.Park, $"Waiting beside the asteroid: {who} is busy");
                if (i.ChargeKnown && i.ChargeFraction < ParkedCharge && i.Sun == SunCharge.Gaining) return Say(FetchMove.Park, $"Recharging beside the asteroid ({(int)(i.ChargeFraction * 100f)}%)");
                Go(FetchStage.Approaching);
                return Say(FetchMove.ToRock, "Going back for the asteroid");
            }
            default: // Feeding
            {
                if (i.Clamped) return Delivered(who);
                if (!i.RockValid) return Delivered(who); // used up
                if (!i.Latched) { Go(FetchStage.Approaching); return Say(FetchMove.ToRock, "Lost the tow: going back for the asteroid"); }
                if (i.PlayerFirst && i.PlayerFeeds) { Go(FetchStage.Towing); return Say(FetchMove.MakeWay, $"Making way: you are in front of {who}"); }
                if (!i.AtFace) { Go(FetchStage.Towing); return Say(FetchMove.Tow, $"Towing the {rock} to {who}, {i.RockToDeliver:0} m"); }
                if (!string.IsNullOrEmpty(i.GrinderStopped))
                {
                    idle = 0f; // not the rock's fault: it is kept until the grinder can go on
                    return Say(FetchMove.Feed, $"Holding the asteroid: {who} {i.GrinderStopped}");
                }
                if (i.GrinderWorking) { idle = 0f; tries = 0; } else idle += i.Dt;
                if (idle > IdleRetrySeconds)
                {
                    if (tries++ == 0) { Go(FetchStage.Towing); return Say(FetchMove.Tow, "The grinder isn't reaching the asteroid: setting it again"); }
                    Go(FetchStage.Seeking);
                    return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = FetchAct.ReleaseTether, AbandonRock = true, WantCandidate = true, Status = $"{who} isn't taking the asteroid: looking for another" };
                }
                return Say(FetchMove.Feed, $"Feeding the asteroid to {who}");
            }
        }
    }

    static string PlayerThere(string who) => $"Waiting: you are in front of {who}";

    FetchCommand Delivered(string who)
    {
        Go(FetchStage.Seeking);
        delivered = DeliveredSeconds;
        return new FetchCommand { Move = FetchMove.ToWaitSpot, Act = FetchAct.ReleaseTether, Status = $"Delivered asteroid to {who}" };
    }
}
