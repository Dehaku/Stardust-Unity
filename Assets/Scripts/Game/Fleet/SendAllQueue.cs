using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Send all" of one matter from a ship: launches queued one after another, each carrying what the bays carry per launch, until none of that matter
/// is left in the hold. The Cargo tab's Send all and the hold drawer's All both start and cancel it here, so they always agree. One queue per ship (any
/// ship with a Transport bay, flown or not); starting another on the same ship replaces it. It stops by itself when the matter runs out, the target is
/// gone, the ship can't launch, or a launch can't be paid for (the reason goes to the flown ship's status line). It waits out the bays' cooldown.
/// Cancel stops further launches; a drone already in flight carries on. Not saved: it is plain runtime state, gone with a load.
/// </summary>
public sealed class SendAllQueue : MonoBehaviour
{
    sealed class Entry
    {
        public int ShipId, Matter;
        public UnloadTarget Target;
        public int Launches;
        public float Sent;
    }

    static readonly Dictionary<int, Entry> queues = new Dictionary<int, Entry>();
    static readonly Dictionary<int, string> notes = new Dictionary<int, string>();
    static readonly List<int> scratch = new List<int>();
    static SendAllQueue instance;
    float nextTick;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { queues.Clear(); notes.Clear(); instance = null; }
    /// <summary>Drops every queue: the game they belong to is over.</summary>
    internal static void Forget() { queues.Clear(); notes.Clear(); }

    /// <summary>Whether this ship has a queue running for this matter.</summary>
    public static bool Running(int shipId, int matter) => queues.TryGetValue(shipId, out Entry e) && e.Matter == matter;

    /// <summary>Whether this ship has any queue running.</summary>
    public static bool Running(int shipId) => queues.ContainsKey(shipId);

    /// <summary>"Sending all: 3 launches, 300 Mass so far", or how the last queue of this ship ended (while it is about this matter), else null.</summary>
    public static string Status(int shipId, int matter)
    {
        if (queues.TryGetValue(shipId, out Entry e)) return e.Matter == matter ? "Sending all: " + e.Launches + (e.Launches == 1 ? " launch, " : " launches, ") + Ui.Num(e.Sent) + " Mass so far" : null;
        return notes.TryGetValue(shipId, out string note) ? note : null;
    }

    /// <summary>Starts the queue for this ship; the first launch goes at the next tick. Returns false when no fleet is running.</summary>
    public static bool Start(int shipId, UnloadTarget target, int matter)
    {
        if (FleetManager.Active == null || matter < 0) return false;
        Ensure();
        queues[shipId] = new Entry { ShipId = shipId, Matter = matter, Target = target };
        notes.Remove(shipId);
        instance.nextTick = 0f;
        return true;
    }

    /// <summary>Stops further launches from this ship (a drone in flight carries on).</summary>
    public static void Cancel(int shipId)
    {
        if (!queues.TryGetValue(shipId, out Entry e)) return;
        queues.Remove(shipId);
        notes[shipId] = Ui.Colored("Cancelled after " + e.Launches + (e.Launches == 1 ? " launch" : " launches"), Ui.HexDim);
    }

    static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("Send all queue");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<SendAllQueue>();
    }

    void Update()
    {
        if (queues.Count == 0 || Time.unscaledTime < nextTick) return;
        nextTick = Time.unscaledTime + 0.2f;
        FleetManager fleet = FleetManager.Active;
        scratch.Clear();
        scratch.AddRange(queues.Keys);
        foreach (int id in scratch)
        {
            if (!queues.TryGetValue(id, out Entry e)) continue;
            if (fleet == null) { queues.Remove(id); continue; }
            Step(fleet, e);
        }
    }

    static void Step(FleetManager fleet, Entry e)
    {
        Ship from = fleet.LaunchShip(e.ShipId);
        if (from == null || from.Storage == null) { Stop(fleet, e, "Send all stopped: the ship is too far away to launch"); return; }
        if (from.Storage.Amount((Matter)e.Matter) <= 0.01f) { Stop(fleet, e, "Sent all the " + MatterInfo.DisplayName((Matter)e.Matter) + (e.Launches > 0 ? " (" + e.Launches + (e.Launches == 1 ? " launch)" : " launches)") : ""), true); return; }
        if (!TransportTargets.Valid(fleet, e.Target)) { Stop(fleet, e, "Send all stopped: the target is gone"); return; }
        Ship to = e.Target.Kind == UnloadKind.Vessel ? fleet.LiveShip(e.Target.VesselId) : null;
        if (to != null && from.Net != null && to.Net == from.Net) { Stop(fleet, e, "Send all stopped: that ship is docked here and shares this hold now"); return; }
        ManualLaunchPlan plan = fleet.PlanLaunch(e.ShipId, e.Target, e.Matter);
        if (!plan.CanLaunch)
        {
            if (plan.Cooling) return; // the next drone waits for the bays
            Stop(fleet, e, "Send all stopped: " + plan.Why);
            return;
        }
        if (!fleet.Launch(e.ShipId, e.Target, e.Matter, out string why)) { Stop(fleet, e, "Send all stopped: " + why); return; }
        e.Launches++;
        e.Sent += plan.Mass;
    }

    static void Stop(FleetManager fleet, Entry e, string line, bool done = false)
    {
        queues.Remove(e.ShipId);
        notes[e.ShipId] = Ui.Colored(line, done ? Ui.HexGood : Ui.HexAmber);
        Ship pilot = Pilot.Ship;
        if (pilot != null && pilot.Assembly != null && TransportBays.SharesFlownHold(fleet, e.ShipId)) pilot.Assembly.Announce(line);
    }
}
