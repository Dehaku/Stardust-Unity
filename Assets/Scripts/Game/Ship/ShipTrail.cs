using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where the ship the player flies has been, as GalacticPositions (never saved): one every 2 s (once it has moved a little) or after 200 m,
/// the last 30 minutes. Hyperdrive jumps and switching ships start a new segment, so no line is drawn across them. The map reads Segments
/// (or the flattened Points). Created at start-up; it keeps no Unity world position, so a floating-origin shift changes nothing.
/// </summary>
public sealed class ShipTrail : MonoBehaviour
{
    public const float Interval = 2f, MinMove = 1f, MoveSample = 200f, Keep = 1800f, TeleportMetres = 5000f;

    sealed class Segment { public readonly List<GalacticPosition> Points = new List<GalacticPosition>(); public readonly List<float> Times = new List<float>(); }

    static readonly List<Segment> segments = new List<Segment>();
    static readonly List<IReadOnlyList<GalacticPosition>> segmentViews = new List<IReadOnlyList<GalacticPosition>>();
    static readonly List<GalacticPosition> flat = new List<GalacticPosition>();
    static bool flatStale = true;
    static Ship tracked;
    static bool inJump;
    static float lastTime;
    static GalacticPosition lastPoint;

    /// <summary>The trail, one list per unbroken stretch, oldest first.</summary>
    public static IReadOnlyList<IReadOnlyList<GalacticPosition>> Segments => segmentViews;

    /// <summary>All points, oldest first (a new segment's first point follows the last of the old one).</summary>
    public static IReadOnlyList<GalacticPosition> Points
    {
        get
        {
            if (flatStale) { flat.Clear(); foreach (Segment s in segments) flat.AddRange(s.Points); flatStale = false; }
            return flat;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetStatics() { segments.Clear(); segmentViews.Clear(); flat.Clear(); flatStale = true; tracked = null; inJump = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("ShipTrail");
        DontDestroyOnLoad(go);
        go.AddComponent<ShipTrail>();
    }

    void Update()
    {
        Ship ship = Pilot.Ship;
        if (ship == null) return;
        Rigidbody rb = ship.GetComponent<Rigidbody>();
        if (rb == null) return;
        Hyperdrive hyper = ship.GetComponent<Hyperdrive>();
        float now = Time.time;
        bool jumping = hyper != null && hyper.Speed > 0f;
        GalacticPosition here = WorldOrigin.ToGalactic(rb.worldCenterOfMass);

        bool newShip = ship != tracked;
        tracked = ship;
        if (jumping) { inJump = true; return; } // nothing is drawn across a jump: a new segment starts when it ends
        bool brokeOff = newShip || inJump || segments.Count == 0;
        inJump = false;
        if (!brokeOff)
        {
            double moved = (here - lastPoint).Length;
            if (moved > TeleportMetres) brokeOff = true; // moved without flying (a respawn, a teleport)
            else if (!(moved >= MoveSample || (now - lastTime >= Interval && moved >= MinMove))) { Trim(now); return; }
        }
        if (brokeOff) { var s = new Segment(); segments.Add(s); segmentViews.Add(s.Points); }
        Segment last = segments[segments.Count - 1];
        last.Points.Add(here);
        last.Times.Add(now);
        lastPoint = here;
        lastTime = now;
        flatStale = true;
        Trim(now);
    }

    static void Trim(float now)
    {
        float oldest = now - Keep;
        while (segments.Count > 0)
        {
            Segment s = segments[0];
            int drop = 0;
            while (drop < s.Times.Count && s.Times[drop] < oldest) drop++;
            if (drop == 0) break;
            flatStale = true;
            if (drop >= s.Times.Count && segments.Count > 1) { segments.RemoveAt(0); segmentViews.RemoveAt(0); continue; }
            s.Points.RemoveRange(0, drop);
            s.Times.RemoveRange(0, drop);
            break;
        }
    }
}
