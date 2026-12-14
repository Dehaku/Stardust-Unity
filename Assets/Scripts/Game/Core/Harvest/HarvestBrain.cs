using System;
using System.Collections.Generic;

/// <summary>What a rock the harvest order may look at is.</summary>
public enum RockKind
{
    /// <summary>A whole asteroid.</summary>
    Asteroid,
    /// <summary>A piece split off a body.</summary>
    Piece,
    /// <summary>A loose chip a Mass cannon or a charge knocked off (swallowed whole by the drill).</summary>
    Chip,
    /// <summary>A moon or a planet: too big to harvest.</summary>
    Moon,
    Planet,
}

/// <summary>One rock the order might harvest, as the host sees it.</summary>
public struct RockCandidate
{
    /// <summary>Whatever the host needs to find the rock again (an index in its own list).</summary>
    public int Key;
    public RockKind Kind;
    /// <summary>Metres from the vessel to the rock's surface (0 when touching).</summary>
    public float Gap;
    /// <summary>The Mass it holds, or a negative number when it isn't known (a rock that isn't loaded as a body yet).</summary>
    public float Mass;
    /// <summary>The player has it in a cargo bay or a clamp, or is towing it with the tractor.</summary>
    public bool Held;
    /// <summary>The order gave up on it a while ago (nothing came out of it).</summary>
    public bool Banned;
}

/// <summary>Why a drill that touches rock isn't taking any: the order waits instead of giving the rock up.</summary>
public enum DrillStall
{
    None,
    /// <summary>Switched off in its panel.</summary>
    Off,
    /// <summary>Too hot: shut down until it cools.</summary>
    Hot,
    /// <summary>No power for it.</summary>
    NoPower,
}

/// <summary>Which rock the Harvest Nearest Asteroids order goes for.</summary>
public static class AsteroidPicker
{
    /// <summary>How far the order looks for a rock, in metres from the vessel to its surface.</summary>
    public const float SearchMetres = 2000f;
    /// <summary>A rock with less Mass than this is used up.</summary>
    public const float UsedUpMass = 1f;

    /// <summary>
    /// Whether the order may harvest the rock: an asteroid, a piece or a chip (never a moon or a planet), not used up, not held or towed by the
    /// player, not given up on, within reach, and (a chip, which is taken whole) one the cargo has room for.
    /// </summary>
    public static bool IsValid(in RockCandidate rock, float freeCapacity, float searchMetres = SearchMetres)
    {
        if (rock.Kind == RockKind.Moon || rock.Kind == RockKind.Planet) return false;
        if (rock.Held || rock.Banned || !(rock.Gap <= searchMetres)) return false;
        if (rock.Mass >= 0f && rock.Mass < UsedUpMass) return false;
        if (rock.Kind == RockKind.Chip && rock.Mass > freeCapacity) return false;
        return true;
    }

    /// <summary>The index of the nearest valid rock (by its surface), or -1 when there is none. A tie goes to the lower key.</summary>
    public static int Pick(IReadOnlyList<RockCandidate> rocks, float freeCapacity, float searchMetres = SearchMetres)
    {
        int best = -1;
        for (int i = 0; i < rocks.Count; i++)
        {
            RockCandidate r = rocks[i];
            if (!IsValid(r, freeCapacity, searchMetres)) continue;
            if (best < 0 || r.Gap < rocks[best].Gap || (r.Gap == rocks[best].Gap && r.Key < rocks[best].Key)) best = i;
        }
        return best;
    }
}

/// <summary>What the order is doing.</summary>
public enum HarvestStage
{
    /// <summary>Looking for the nearest asteroid.</summary>
    Seeking,
    /// <summary>Flying to the asteroid.</summary>
    Approaching,
    /// <summary>Pressing the drill against it until the cargo is full.</summary>
    Drilling,
    /// <summary>The cargo is full: flying to the unload target.</summary>
    ToUnload,
    /// <summary>At the target (or launching a drone to it): giving the cargo up.</summary>
    Unloading,
    /// <summary>The drill touches but nothing comes out (it has dug as deep as it reaches): moving round to a fresh spot on the same rock.</summary>
    Repositioning,
}

/// <summary>Where the vessel should go this step (the autopilot's part).</summary>
public enum HarvestMove
{
    /// <summary>Stay where it is (flight assist holds it still).</summary>
    Hold,
    /// <summary>Fly toward the asteroid, slowing for it (HarvestRules.ApproachSpeed).</summary>
    ToAsteroid,
    /// <summary>Touching or about to: keep the drill gently against the surface, going with the surface (HarvestRules.PressSpeed).</summary>
    PressAsteroid,
    /// <summary>Fly toward the unload target.</summary>
    ToUnloadTarget,
    /// <summary>Move round the asteroid to a fresh side of it (the host picks the side when NewSide is set).</summary>
    Reposition,
}

/// <summary>What the vessel does once, at the unload target.</summary>
public enum HarvestAct
{
    None,
    /// <summary>Move the cargo into the target vessel's storage (within transfer range).</summary>
    Transfer,
    /// <summary>Sell the cargo at the Trade station; the credits go to the player.</summary>
    Sell,
    /// <summary>Launch a Transport bay drone with the cargo to the target.</summary>
    Launch,
}

/// <summary>What the host tells the order about the world each step.</summary>
public struct HarvestInput
{
    public float Dt;

    // The vessel.
    /// <summary>It has a built drill.</summary>
    public bool HasDrill;
    public float CargoUsed, CargoCapacity;
    /// <summary>The cargo has (practically) no room left (ShipStorage.IsFull).</summary>
    public bool CargoFull;

    // Looking for an asteroid (read only while Seeking).
    public bool CandidateFound;
    public int CandidateKey;
    public string CandidateName;
    /// <summary>Metres from the vessel to the candidate's surface.</summary>
    public float CandidateGap;
    /// <summary>The candidate is the asteroid it already has.</summary>
    public bool CandidateIsTarget;

    // The asteroid it has chosen.
    /// <summary>It is still there, is not used up and is not held by the player.</summary>
    public bool TargetValid;
    public string TargetName;
    /// <summary>Metres from the vessel to its surface.</summary>
    public float TargetGap;
    /// <summary>A drill's box touches it.</summary>
    public bool Touching;
    /// <summary>A drill took Mass (or swallowed a chip) a moment ago.</summary>
    public bool DrillTookMass;
    /// <summary>Why a touching drill can't work (no power, too hot, switched off), or None.</summary>
    public DrillStall Stall;
    /// <summary>Repositioning: the vessel has reached the fresh side.</summary>
    public bool RepositionDone;

    // The unload target.
    public UnloadKind Unload;
    /// <summary>The vessel or station the dropdown names still exists.</summary>
    public bool UnloadExists;
    public string UnloadName;
    /// <summary>Metres from the vessel to where it can hand the cargo over (the vessel's centre, the station's marker).</summary>
    public float UnloadGap;
    /// <summary>Within this the cargo can be handed over (about 20 m for a vessel, the dock radius for a station).</summary>
    public float UnloadRange;
    /// <summary>The target vessel's storage has room for some of it (always true for a station).</summary>
    public bool UnloadHasRoom;
    public bool HasTransportBay;
    /// <summary>What TransportRules.Decide says about a launch to the target from here (read when it has a bay).</summary>
    public LaunchDecision Launch;
    public float LaunchCostKJ, StoredKJ;
    /// <summary>"Transport when Mass is above" for this vessel, already held to 1 .. its bays' load (TransportPlanner.Threshold); 0 when it has no bay.</summary>
    public float TransportAt;
}

/// <summary>What the order wants done this step.</summary>
public struct HarvestCommand
{
    public HarvestMove Move;
    public HarvestAct Act;
    /// <summary>The host should look for an asteroid and put the result in the next input (CandidateFound).</summary>
    public bool WantCandidate;
    /// <summary>The order took the candidate: it is the new target (from Seeking, or a nearer one met on the way).</summary>
    public bool TakeCandidate;
    /// <summary>Repositioning starts: the host picks a fresh side of the asteroid to move to.</summary>
    public bool NewSide;
    /// <summary>The key of the asteroid it is working on (Approaching and Drilling).</summary>
    public int TargetKey;
    /// <summary>The order gave up on the asteroid: the host should ban it for a while.</summary>
    public bool AbandonTarget;
    /// <summary>What the Fleet menu shows: "Harvesting (Asteroid 12, 34% full)", "Flying to unload at Nomad", "No asteroids within 2 km"...</summary>
    public string Status;
}

/// <summary>
/// The rules of the Harvest Nearest Asteroids order (milestone 15), as a state machine over plain values so they are tested without a scene.
/// The vessel finds the nearest asteroid that isn't used up, flies to it, presses its drill against it until its cargo is full, then gives the
/// cargo up at the unload target (an owned vessel within about 20 m, a drone if it has a Transport bay, or a Trade station that buys it) and goes
/// back to harvesting. It holds, with a status that says why, when there is no drill, no cargo, no asteroid within 2 km, no unload target or the
/// target is gone or full. Nothing here is saved: a vessel loaded mid-harvest looks at its cargo and its surroundings and carries on from there.
/// </summary>
public sealed class HarvestBrain
{
    /// <summary>Seconds a drill may lose touch with the asteroid before the vessel flies to it again.</summary>
    public const float LostTouchSeconds = 2f;
    /// <summary>Seconds touching without any Mass coming out before the order gives the asteroid up (a body of no visible rock, one the drill can't reach).</summary>
    public const float NothingComesOutSeconds = 6f;
    /// <summary>Seconds on the way to an asteroid before the order gives it up (something is in the way).</summary>
    public const float ApproachSeconds = 180f;
    /// <summary>The cargo counts as empty under this Mass.</summary>
    public const float EmptyMass = 0.01f;
    /// <summary>Seconds touching with nothing coming out before the vessel moves round to a fresh spot on the rock.</summary>
    public const float RepositionAfterSeconds = 3f;
    /// <summary>Fresh spots tried on one rock (with nothing coming out at any) before the order gives it up.</summary>
    public const int MaxRepositions = 4;
    /// <summary>Seconds a move to a fresh spot may take before the vessel approaches from wherever it got to.</summary>
    public const float RepositionSeconds = 15f;
    /// <summary>On the way, a rock nearer than this share of the target's gap (less SwitchMetres) becomes the target instead.</summary>
    public const float SwitchShare = 0.7f, SwitchMetres = 10f;

    /// <summary>Whether a candidate met on the way is enough nearer than the target to switch to (so two rocks at about the same distance don't swap back and forth).</summary>
    public static bool Nearer(float candidateGap, float targetGap) => candidateGap < targetGap * SwitchShare - SwitchMetres;

    public HarvestStage Stage { get; private set; } = HarvestStage.Seeking;
    public int TargetKey { get; private set; } = -1;

    float lostTouch, idle, approaching, moving;
    int repositions;

    /// <summary>Back to looking for an asteroid (a new order, or the order was changed).</summary>
    public void Reset()
    {
        Stage = HarvestStage.Seeking;
        TargetKey = -1;
        lostTouch = idle = approaching = moving = 0f;
        repositions = 0;
    }

    public HarvestCommand Step(in HarvestInput i)
    {
        var cmd = new HarvestCommand { Move = HarvestMove.Hold, TargetKey = TargetKey };
        if (!i.HasDrill) { cmd.Status = "No drill to harvest with"; return cmd; }
        if (!(i.CargoCapacity > 0f)) { cmd.Status = "No cargo storage"; return cmd; }

        bool empty = i.CargoUsed < EmptyMass;
        float fill = Math.Min(1f, i.CargoUsed / i.CargoCapacity);
        string percent = Math.Round(fill * 100f).ToString("0") + "% full";

        switch (Stage)
        {
            case HarvestStage.Seeking:
                if (i.CargoFull) { Enter(HarvestStage.ToUnload); goto case HarvestStage.ToUnload; }
                ThresholdLaunch(i, ref cmd);
                cmd.WantCandidate = true;
                if (i.CandidateFound)
                {
                    TargetKey = cmd.TargetKey = i.CandidateKey;
                    cmd.TakeCandidate = true;
                    repositions = 0;
                    Enter(HarvestStage.Approaching);
                    cmd.Move = HarvestMove.ToAsteroid;
                    cmd.Status = "Flying to " + (i.CandidateName ?? "an asteroid");
                }
                else cmd.Status = "No asteroids within " + (AsteroidPicker.SearchMetres / 1000f).ToString("0") + " km";
                return cmd;

            case HarvestStage.Approaching:
                if (i.CargoFull) { Enter(HarvestStage.ToUnload); goto case HarvestStage.ToUnload; }
                ThresholdLaunch(i, ref cmd);
                approaching += i.Dt;
                if (!i.TargetValid) { cmd.AbandonTarget = false; Enter(HarvestStage.Seeking); cmd.WantCandidate = true; cmd.Status = "Looking for an asteroid"; return cmd; }
                if (approaching > ApproachSeconds) { cmd.AbandonTarget = true; Enter(HarvestStage.Seeking); cmd.WantCandidate = true; cmd.Status = "Couldn't reach " + i.TargetName; return cmd; }
                if (i.Touching) { Enter(HarvestStage.Drilling); goto case HarvestStage.Drilling; }
                // Always the nearest: a rock met on the way that is clearly nearer becomes the target.
                cmd.WantCandidate = true;
                if (i.CandidateFound && !i.CandidateIsTarget && Nearer(i.CandidateGap, i.TargetGap))
                {
                    TargetKey = cmd.TargetKey = i.CandidateKey;
                    cmd.TakeCandidate = true;
                    approaching = 0f;
                    repositions = 0;
                    cmd.Move = HarvestMove.ToAsteroid;
                    cmd.Status = "Flying to " + (i.CandidateName ?? "an asteroid") + ", " + Math.Round(i.CandidateGap).ToString("0") + " m";
                    return cmd;
                }
                cmd.Move = HarvestMove.ToAsteroid;
                cmd.Status = "Flying to " + (i.TargetName ?? "the asteroid") + ", " + Math.Round(i.TargetGap).ToString("0") + " m";
                return cmd;

            case HarvestStage.Drilling:
                if (i.CargoFull) { Enter(HarvestStage.ToUnload); goto case HarvestStage.ToUnload; }
                ThresholdLaunch(i, ref cmd);
                if (!i.TargetValid) { Enter(HarvestStage.Seeking); cmd.WantCandidate = true; cmd.Status = "Looking for an asteroid"; return cmd; }
                cmd.Move = HarvestMove.PressAsteroid;
                if (i.Touching)
                {
                    lostTouch = 0f;
                    if (i.Stall != DrillStall.None && !i.DrillTookMass)
                    {
                        // It can't drill for now (power, heat, switched off): it stays on the rock and waits, rather than giving the rock up.
                        idle = 0f;
                        cmd.Status = StallText(i.Stall) + " (" + (i.TargetName ?? "asteroid") + ", " + percent + ")";
                        return cmd;
                    }
                    idle = i.DrillTookMass ? 0f : idle + i.Dt;
                    if (i.DrillTookMass) repositions = 0;
                    if (idle > RepositionAfterSeconds && repositions < MaxRepositions)
                    {
                        // Dug as deep as the drill reaches here (the hull is on the rock): a fresh spot on the same rock, not another rock.
                        repositions++;
                        Enter(HarvestStage.Repositioning);
                        cmd.Move = HarvestMove.Reposition;
                        cmd.NewSide = true;
                        cmd.Status = "Moving to a fresh spot on " + (i.TargetName ?? "the asteroid");
                        return cmd;
                    }
                    if (idle > NothingComesOutSeconds) { cmd.AbandonTarget = true; Enter(HarvestStage.Seeking); cmd.Move = HarvestMove.Hold; cmd.WantCandidate = true; cmd.Status = "Nothing to drill in " + i.TargetName; return cmd; }
                }
                else
                {
                    lostTouch += i.Dt;
                    if (lostTouch > LostTouchSeconds) { Enter(HarvestStage.Approaching); cmd.Move = HarvestMove.ToAsteroid; }
                }
                cmd.Status = "Harvesting (" + (i.TargetName ?? "asteroid") + ", " + percent + ")";
                return cmd;

            case HarvestStage.Repositioning:
                if (i.CargoFull) { Enter(HarvestStage.ToUnload); goto case HarvestStage.ToUnload; }
                ThresholdLaunch(i, ref cmd);
                if (!i.TargetValid) { Enter(HarvestStage.Seeking); cmd.WantCandidate = true; cmd.Status = "Looking for an asteroid"; return cmd; }
                moving += i.Dt;
                if (i.RepositionDone || moving > RepositionSeconds)
                {
                    Enter(HarvestStage.Approaching);
                    cmd.Move = HarvestMove.ToAsteroid;
                    cmd.Status = "Flying to " + (i.TargetName ?? "the asteroid") + ", " + Math.Round(i.TargetGap).ToString("0") + " m";
                    return cmd;
                }
                cmd.Move = HarvestMove.Reposition;
                cmd.Status = "Moving to a fresh spot on " + (i.TargetName ?? "the asteroid");
                return cmd;

            case HarvestStage.ToUnload:
                if (empty) { Enter(HarvestStage.Seeking); cmd.WantCandidate = true; cmd.Status = "Looking for an asteroid"; return cmd; }
                if (Blocked(i, ref cmd)) return cmd;
                if (UsesBay(i) || i.UnloadGap <= i.UnloadRange) { Enter(HarvestStage.Unloading); goto case HarvestStage.Unloading; }
                cmd.Move = HarvestMove.ToUnloadTarget;
                cmd.Status = "Flying to unload at " + i.UnloadName;
                return cmd;

            case HarvestStage.Unloading:
                if (empty) { Enter(HarvestStage.Seeking); cmd.WantCandidate = true; cmd.Status = "Looking for an asteroid"; return cmd; }
                if (Blocked(i, ref cmd)) return cmd;
                if (UsesBay(i))
                {
                    switch (i.Launch)
                    {
                        case LaunchDecision.Launch: cmd.Act = HarvestAct.Launch; cmd.Status = "Launching a drone to " + i.UnloadName; break;
                        case LaunchDecision.WaitForCharge: cmd.Status = "Waiting for charge to launch a drone to " + i.UnloadName + " (needs " + Math.Round(i.LaunchCostKJ).ToString("0") + " kJ, has " + Math.Round(i.StoredKJ).ToString("0") + ")"; break;
                        default: cmd.Status = "Waiting for the Transport bay"; break;
                    }
                    return cmd;
                }
                if (i.UnloadGap > i.UnloadRange * 1.5f) { Enter(HarvestStage.ToUnload); cmd.Move = HarvestMove.ToUnloadTarget; cmd.Status = "Flying to unload at " + i.UnloadName; return cmd; }
                if (i.Unload == UnloadKind.Station) { cmd.Act = HarvestAct.Sell; cmd.Status = "Selling at " + i.UnloadName; return cmd; }
                if (!i.UnloadHasRoom) { cmd.Status = i.UnloadName + " is full: waiting"; return cmd; }
                cmd.Act = HarvestAct.Transfer;
                cmd.Status = "Unloading into " + i.UnloadName;
                return cmd;

            default:
                return cmd;
        }
    }

    /// <summary>
    /// "Transport when Mass is above": a vessel with a Transport bay launches a drone as soon as its hold reaches the threshold, beside whatever it is doing (it keeps
    /// flying and drilling; nothing changes stage). While the bay is busy or the charge too low it asks again every step. A full hold still goes to unload.
    /// </summary>
    static void ThresholdLaunch(in HarvestInput i, ref HarvestCommand cmd)
    {
        if (i.HasTransportBay && i.Unload != UnloadKind.None && i.UnloadExists && i.Launch == LaunchDecision.Launch && TransportPlanner.Due(i.CargoUsed, i.TransportAt)) cmd.Act = HarvestAct.Launch;
    }

    static string StallText(DrillStall stall) => stall == DrillStall.NoPower ? "Drill waiting for power" : stall == DrillStall.Hot ? "Drill cooling down" : "Drill switched off";

    /// <summary>The unload target can't be used: none chosen, or gone. The vessel holds and says so.</summary>
    static bool Blocked(in HarvestInput i, ref HarvestCommand cmd)
    {
        if (i.Unload == UnloadKind.None) { cmd.Status = "No unload target chosen: holding"; return true; }
        if (!i.UnloadExists) { cmd.Status = "Unload target gone: holding"; return true; }
        return false;
    }

    /// <summary>The cargo goes by drone: the vessel has a Transport bay and the launch is one it can ever pay for.</summary>
    static bool UsesBay(in HarvestInput i) => i.HasTransportBay && i.Launch != LaunchDecision.FlyInstead;

    void Enter(HarvestStage stage)
    {
        if (stage == Stage) return;
        Stage = stage;
        lostTouch = idle = approaching = moving = 0f;
        if (stage == HarvestStage.Seeking) { TargetKey = -1; repositions = 0; }
    }
}

/// <summary>The speeds of the order's flying: gently into a drifting, turning rock.</summary>
public static class HarvestRules
{
    /// <summary>The fastest the vessel closes on an asteroid, in metres a second.</summary>
    public const float MaxApproachSpeed = 15f;
    /// <summary>How fast the drill is kept against the surface, in metres a second relative to the surface (a gentle press, never a ram).</summary>
    public const float PressSpeed = 0.3f;

    /// <summary>
    /// The speed to close on the surface at, relative to it, when Gap metres away: slow enough to stop in half of the gap at half of the vessel's
    /// acceleration, never over MaxApproachSpeed, and never under PressSpeed (so it arrives and touches instead of creeping for ever).
    /// </summary>
    public static float ApproachSpeed(float gap, float acceleration)
    {
        float brake = Math.Max(0f, acceleration) * 0.5f;
        float v = PressSpeed + (float)Math.Sqrt(2f * brake * Math.Max(0f, gap) * 0.5f);
        return Math.Min(MaxApproachSpeed, v);
    }
}
