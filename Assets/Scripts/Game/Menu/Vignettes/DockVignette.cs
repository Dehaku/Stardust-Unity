using UnityEngine;

/// <summary>
/// Three ships come together and dock, then jump away on the hyperdrive. A Hauler waits; two Skiffs fly in from either side and meet its docking arms
/// at 5 seconds (the same arm geometry as the game's docking: DockRules.Offset gives where each Skiff's arm lands on the Hauler's). The three are
/// held as one from then on, the Hauler's Hyperdrive spools from 8 s, and at 10 s the formation leaps away along its facing: the look of the jump
/// (streaks, a wider view, the drive's glow) with the ships moved along a kinematic path, never at a speed physics could not hold.
/// </summary>
public class DockVignette : Vignette
{
    // ---- timing, in seconds
    const float ApproachStart = 0.4f, DockAt = 5f, SpoolStart = 8f, JumpAt = 10f;
    // ---- where the Skiffs come from, in stage space, and how far they swing round on the way (degrees of turn about up)
    static readonly Vector3 LeftStart = new Vector3(-17f, 2f, -14f), RightStart = new Vector3(17f, -2f, -18f);
    const float LeftTurn = -70f, RightTurn = 80f;
    /// <summary>How far the formation goes before it is hidden, in metres.</summary>
    const float GoneAt = 420f;

    ShowShip hauler, left, right;
    Vector3 leftEnd, rightEnd;
    Quaternion haulerRotation = Quaternion.identity;
    HyperStreaks streaks;
    Light flash;
    float flashLevel;
    bool docked, jumped;

    public override string Caption => "Dock ships into fleets";

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(14f, 6f, -42f), new Vector3(0f, 0f, 0f), 46f),
        new ShotKey(5f, new Vector3(14f, 5f, -26f), new Vector3(0f, 0f, 1f), 44f),
        new ShotKey(9.5f, new Vector3(12f, 4f, -16f), new Vector3(0f, 0f, 3f), 42f),
        new ShotKey(12f, new Vector3(16f, 5f, -14f), new Vector3(0f, 0f, 60f), 46f),
        new ShotKey(15f, new Vector3(22f, 6f, -10f), new Vector3(0f, 0f, 120f), 50f),
    };

    protected override void OnPrepare()
    {
        hauler = Kit.SpawnShip(ShowShips.Hauler(), "Hauler", W(0f, 0f, 0f), haulerRotation);
        left = Kit.SpawnShip(ShowShips.Skiff(), "Skiff", W(LeftStart), Quaternion.Euler(0f, LeftTurn, 0f));
        right = Kit.SpawnShip(ShowShips.Skiff(), "Skiff", W(RightStart), Quaternion.Euler(0f, RightTurn, 0f));
        // The Skiff's right arm (+X) meets the Hauler's left arm (-X), and its left arm the Hauler's right: no turn needed (identity roll).
        leftEnd = ArmMeet(hauler, left, new Int3(-1, 0, 0), new Int3(1, 0, 0));
        rightEnd = ArmMeet(hauler, right, new Int3(1, 0, 0), new Int3(-1, 0, 0));
        streaks = HyperStreaks.Make(Kit.Root);
        flash = new GameObject("Dock flash").AddComponent<Light>();
        flash.transform.SetParent(Kit.Root, false);
        flash.type = LightType.Point;
        flash.color = new Color(0.7f, 0.9f, 1f);
        flash.range = 14f;
        flash.intensity = 0f;
        flash.shadows = LightShadows.None;
    }

    /// <summary>Where the Skiff's origin sits, in stage space, when its arm facing <c>skiffFacing</c> meets the Hauler's arm facing <c>haulerFacing</c> (both ships unturned).</summary>
    Vector3 ArmMeet(ShowShip h, ShowShip s, Int3 haulerFacing, Int3 skiffFacing)
    {
        ShipPart armH = null, armS = null;
        foreach (ShipPart p in h.Assembly.Design.Parts) if (p.Kind == PartKind.DockingArm && p.Facing == haulerFacing) armH = p;
        foreach (ShipPart p in s.Assembly.Design.Parts) if (p.Kind == PartKind.DockingArm && p.Facing == skiffFacing) armS = p;
        Vec3 t = DockRules.Offset(armH, armS, Rot24.Identity);
        return new Vector3(t.X, t.Y, t.Z);
    }

    public override void Begin()
    {
        foreach (ShowShip s in Kit.Ships) s.SetKinematic(true);
    }

    public override void Tick(float t)
    {
        // The Hauler: still until the jump, drifting a little forward once the others are fast to it.
        float drift = t < DockAt ? 0f : 1.2f * (Mathf.Min(t, JumpAt) - DockAt);
        float jump = jumped || t >= JumpAt ? 6f * (Mathf.Exp(3.4f * (t - JumpAt)) - 1f) : 0f;
        Vector3 forward = haulerRotation * Vector3.forward;
        Vector3 haulerAt = W(0f, 0f, 0f) + forward * (drift + jump);
        hauler.PlaceAt(haulerAt, haulerRotation);

        Fly(left, LeftStart, leftEnd, Quaternion.Euler(0f, LeftTurn, 0f), t, haulerAt);
        Fly(right, RightStart, rightEnd, Quaternion.Euler(0f, RightTurn, 0f), t, haulerAt);

        if (!docked && t >= DockAt)
        {
            docked = true;
            flashLevel = 1f;
        }
        flashLevel = Mathf.MoveTowards(flashLevel, 0f, Time.deltaTime * 1.6f);
        flash.transform.position = haulerAt + new Vector3(0f, 1.5f, 1.5f);
        flash.intensity = flashLevel * 12f;

        // The drive: glows from SpoolStart, then the jump.
        float spool = VignetteTimeline.Between(t, SpoolStart, JumpAt);
        hauler.Glow(PartKind.Hyperdrive, t >= JumpAt ? 1f : spool);
        float thrust = t >= JumpAt ? 1f : 0f;
        hauler.Thrust(forward, thrust);
        if (docked)
        {
            left.Thrust(forward, thrust);
            right.Thrust(forward, thrust);
        }
        if (t >= JumpAt)
        {
            jumped = true;
            streaks.Emit(haulerAt - forward * 20f, forward, Mathf.Clamp01((t - JumpAt) * 2f) * (1f - VignetteTimeline.Between(t, 12.5f, 14f)));
            if (jump > GoneAt) foreach (ShowShip s in Kit.Ships) s.gameObject.SetActive(false);
        }
        FovKick = 14f * VignetteTimeline.Between(t, JumpAt - 0.3f, JumpAt + 0.8f) * (1f - VignetteTimeline.Between(t, 12.5f, 14.5f));
    }

    void Fly(ShowShip ship, Vector3 start, Vector3 end, Quaternion startRotation, float t, Vector3 haulerAt)
    {
        Vector3 offset = end; // where this Skiff sits against the Hauler
        if (t >= DockAt)
        {
            // Held to the Hauler: the same turn, the offset in its frame.
            ship.PlaceAt(haulerAt + haulerRotation * offset, haulerRotation);
            return;
        }
        float u = VignetteTimeline.Between(t, ApproachStart, DockAt);
        float eased = VignetteTimeline.Ease(u);
        Vector3 from = W(start), to = W(0f, 0f, 0f) + haulerRotation * offset;
        Vector3 position = Vector3.Lerp(from, to, eased) + Vector3.up * (Mathf.Sin(eased * Mathf.PI) * 3f);
        Quaternion rotation = Quaternion.Slerp(startRotation, haulerRotation, VignetteTimeline.Ease(Mathf.Clamp01(u * 1.15f)));
        Vector3 velocity = (to - from).normalized;
        ship.PlaceAt(position, rotation);
        // Thrusters push along the way it goes while it speeds up, and against it while it slows down.
        float pace = u < 0.5f ? 1f : -1f;
        ship.Thrust(velocity * pace, u > 0f && u < 0.97f ? Mathf.Sin(u * Mathf.PI) : 0f);
    }

    public override void End()
    {
        base.End();
    }
}
