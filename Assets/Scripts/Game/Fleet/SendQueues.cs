using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The queues of what Transport bays are to send by hand (SendQueue, SendPlanner). The hold drawer, the Operations window's Cargo tab and the Fleet menu's
/// Transport tab all send through here, so they share one queue: one per ship, and one for all the ships that share a hold (docked, crossfeed on), whose bays
/// all serve it. A send goes at once when a bay is ready, else it waits; what waits for the same target leaves together, as much as one launch carries.
/// An entry drops out when its matter is used up or its target is gone; a full target, a station without credits, too great a distance or too little charge is waited for
/// (Status says so). A drone in flight carries on whatever happens here. Not saved: gone with a load.
/// </summary>
public sealed class SendQueues : MonoBehaviour
{
    const float TickSeconds = 0.2f, NoteSeconds = 8f, AwaySeconds = 10f;

    /// <summary>One ship's queue, and how its next launch stood at the last look.</summary>
    sealed class Line
    {
        public int ShipId;
        public readonly SendQueue Queue = new SendQueue();
        public readonly SendLoad Next = new SendLoad();
        public SendWait Wait;
        public bool Ready;
        public float Cooldown, AwaySince = -1f;
    }

    static readonly List<Line> lines = new List<Line>();
    static readonly List<SendPlace> places = new List<SendPlace>();
    static readonly List<ShipPart> readyBays = new List<ShipPart>();
    static readonly float[] held = new float[ShipStorage.MatterCount];
    static SendQueues instance;
    static string note;
    static int noteShip = -1;
    static float noteUntil;
    float nextTick;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Forget(); instance = null; }
    /// <summary>Drops every queue: the game they belong to is over.</summary>
    internal static void Forget() { lines.Clear(); note = null; noteShip = -1; }

    // ------------------------------------------------------------------ asking

    /// <summary>The queue this ship's hold has (its own, or that of a ship it shares the hold with), or null when nothing waits.</summary>
    public static SendQueue Of(Ship ship) => LineOf(ship)?.Queue;

    static Line LineOf(Ship ship)
    {
        if (ship == null || lines.Count == 0) return null;
        ShipNet net = ship.Net;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].ShipId == ship.Id) return lines[i];
            if (net == null) continue;
            for (int s = 0; s < net.Ships.Count; s++) if (net.Ships[s].Id == lines[i].ShipId) return lines[i];
        }
        return null;
    }

    /// <summary>All of this matter is queued ("Send all").</summary>
    public static bool SendsAll(Ship ship, int matter) { SendQueue q = Of(ship); return q != null && matter >= 0 && q.SendsAll((Matter)matter); }

    /// <summary>What Send would add to this ship's queue: one launch's worth of the matter, as far as it isn't queued already.</summary>
    public static float NextAmount(Ship ship, int matter, float load)
    {
        if (ship == null || ship.Storage == null || matter < 0) return 0f;
        float amount = ship.Storage.Amount((Matter)matter);
        SendQueue q = Of(ship);
        return Mathf.Min(load, q != null ? q.Spare((Matter)matter, amount) : amount);
    }

    /// <summary>"Next launch in 2.0 s: 80 Mass", or why it waits (amber); with nothing queued, why something was dropped a moment ago, or null.</summary>
    public static string Status(FleetManager fleet, Ship ship)
    {
        Line line = LineOf(ship);
        if (line == null) return note != null && Time.unscaledTime < noteUntil && ship != null && SharesHold(ship, noteShip) ? Ui.Colored(note, Ui.HexAmber) : null;
        if (!line.Ready) return line.Wait.Why == SendBlock.None ? null : Ui.Colored(line.Wait.Text(PlaceName(fleet, line.Wait.For)), Ui.HexAmber);
        string next = "Next launch" + (line.Cooldown > 0f ? " in " + line.Cooldown.ToString("0.0", Ui.Culture) + " s" : "") + ": " + Ui.Num(line.Next.Mass) + " Mass";
        return Ui.Colored(line.Next.Shares.Count > 1 ? next + ", " + line.Next.Shares.Count + " matters" : next, Ui.HexDim);
    }

    /// <summary>The same with how many wait before it, for a window that doesn't list them: "3 queued  ·  Next launch in 2.0 s: 80 Mass".</summary>
    public static string Summary(FleetManager fleet, Ship ship)
    {
        SendQueue q = Of(ship);
        string status = Status(fleet, ship);
        return q == null ? status : q.Count + " queued" + (status != null ? Ui.Colored("  ·  ", Ui.HexDim) + status : "");
    }

    static bool SharesHold(Ship ship, int otherId)
    {
        if (ship.Id == otherId) return true;
        ShipNet net = ship.Net;
        for (int i = 0; net != null && i < net.Ships.Count; i++) if (net.Ships[i].Id == otherId) return true;
        return false;
    }

    /// <summary>What a target is called in a line of text.</summary>
    public static string PlaceName(FleetManager fleet, UnloadTarget t) =>
        t.Kind == UnloadKind.Station ? t.StationName : t.Kind == UnloadKind.Engine ? "the " + EngineDropOff.SiteName : fleet != null ? fleet.NameOf(t.VesselId) : "";

    // ------------------------------------------------------------------ sending

    /// <summary>
    /// Sends one launch's worth of a matter (-1: a share of everything) from this ship's hold: at once when a bay is ready and nothing waits before it, else
    /// it joins the queue. False, with the reason, when there is nothing to add or it could never go.
    /// </summary>
    public static bool Send(FleetManager fleet, Ship ship, UnloadTarget to, int matter, out string why)
    {
        if (!Check(fleet, ship, to, matter, out TransportBays.Source source, out why)) return false;
        IMatterStore hold = ship.Storage;
        Line line = LineOf(ship);
        SendQueue queue = line != null ? line.Queue : null;
        if (queue == null) lines.Add(line = new Line { ShipId = source.ShipId });
        float added = 0f;
        if (matter >= 0) added = line.Queue.Add((Matter)matter, to, source.Load, hold.Amount((Matter)matter));
        else
        {
            float[] mix = TransportDrone.Mix(hold, source.Load);
            for (int i = 0; i < mix.Length; i++)
                if (Takes(to, (Matter)i)) added += line.Queue.Add((Matter)i, to, mix[i], hold.Amount((Matter)i));
        }
        if (line.Queue.Count == 0) lines.Remove(line);
        if (!(added > 0f))
        {
            why = queue == null ? "Nothing in the hold to send" : matter >= 0 ? "All the " + MatterInfo.DisplayName((Matter)matter) + " is queued already" : "All of it is queued already";
            return false;
        }
        Go(fleet, line);
        return true;
    }

    /// <summary>"Send all": queues all there is of the matter, launch after launch until none is left; when it is queued so already, takes the matter out of the queue.</summary>
    public static bool ToggleAll(FleetManager fleet, Ship ship, UnloadTarget to, int matter, out string why)
    {
        why = null;
        if (matter < 0) return false;
        Line line = LineOf(ship);
        if (line != null && line.Queue.SendsAll((Matter)matter)) { line.Queue.Remove((Matter)matter); Tidy(line); return true; }
        if (!Check(fleet, ship, to, matter, out TransportBays.Source source, out why)) return false;
        if (line == null) lines.Add(line = new Line { ShipId = source.ShipId });
        line.Queue.AddAll((Matter)matter, to);
        Go(fleet, line);
        return true;
    }

    /// <summary>Takes one entry out of this ship's queue.</summary>
    public static void Remove(Ship ship, int entryId) { Line line = LineOf(ship); if (line != null) { line.Queue.Remove(entryId); Tidy(line); } }

    /// <summary>Empties this ship's queue (a drone in flight carries on).</summary>
    public static void Clear(Ship ship) { Line line = LineOf(ship); if (line != null) lines.Remove(line); }

    static void Tidy(Line line)
    {
        if (line.Queue.Count == 0) lines.Remove(line);
        else if (instance != null) instance.nextTick = 0f; // what goes next has changed
    }

    static void Go(FleetManager fleet, Line line)
    {
        if (instance == null)
        {
            var go = new GameObject("Send queues");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SendQueues>();
        }
        note = null;
        Step(fleet, line);
        if (line.Queue.Count == 0) lines.Remove(line);
    }

    /// <summary>Whether this could be sent now or after a wait (the bays cool down, the batteries charge), and from whose bays.</summary>
    static bool Check(FleetManager fleet, Ship ship, UnloadTarget to, int matter, out TransportBays.Source source, out string why)
    {
        source = default;
        why = null;
        if (fleet == null || ship == null || ship.Storage == null) { why = "That ship is too far away to launch"; return false; }
        source = TransportBays.SourceFor(fleet, ship);
        if (!source.HasBay) why = source.WhyText(fleet);
        else if (to.Kind == UnloadKind.None) why = TransportTargets.Nowhere;
        else if (HoldIsHere(fleet, ship, to)) why = "That ship is docked here and shares this hold";
        else if (matter >= 0 && to.Kind == UnloadKind.Station && !Takes(to, (Matter)matter)) why = "No station buys " + MatterInfo.DisplayName((Matter)matter);
        else
        {
            ManualLaunchPlan plan = fleet.PlanLaunch(source.ShipId, to, matter);
            if (!plan.CanQueue) why = plan.Why;
        }
        return why == null;
    }

    static bool Takes(UnloadTarget to, Matter matter) => MatterInfo.Tradeable(matter) || !TradeOnly(to);

    static bool TradeOnly(UnloadTarget to) => to.Kind == UnloadKind.Station || (to.Kind == UnloadKind.Engine && !EngineDropOff.IntoVault(EngineRunner.Project));

    /// <summary>The target ship shares this ship's hold: the cargo is there already.</summary>
    static bool HoldIsHere(FleetManager fleet, Ship ship, UnloadTarget to)
    {
        if (to.Kind != UnloadKind.Vessel) return false;
        Ship other = fleet.LaunchShip(to.VesselId);
        return other != null && (other == ship || (ship.Net != null && other.Net == ship.Net));
    }

    // ------------------------------------------------------------------ the launches

    void Update()
    {
        if (lines.Count == 0 || Time.unscaledTime < nextTick) return;
        nextTick = Time.unscaledTime + TickSeconds;
        FleetManager fleet = FleetManager.Active;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (i >= lines.Count) continue; // the one before joined two queues
            Line line = lines[i];
            if (fleet == null) line.Queue.Clear();
            else Step(fleet, line);
            if (line.Queue.Count == 0) lines.Remove(line);
        }
    }

    /// <summary>Drops what can't be sent any more, works out the next launch, and sends it when a bay is ready.</summary>
    static void Step(FleetManager fleet, Line line)
    {
        SendQueue queue = line.Queue;
        line.Ready = false;
        line.Wait = default;
        Ship ship = fleet.LaunchShip(line.ShipId);
        if (ship == null || ship.Storage == null)
        {
            // Not live: a moment while another ship is taken over, or it was left behind.
            if (line.AwaySince < 0f) line.AwaySince = Time.unscaledTime;
            if (Time.unscaledTime - line.AwaySince > AwaySeconds) queue.Clear();
            return;
        }
        line.AwaySince = -1f;
        Join(line, ship);

        IMatterStore hold = ship.Storage;
        for (int i = 0; i < held.Length; i++) held[i] = hold.Amount((Matter)i);
        int ranOut = queue.RemoveRunOut(held);
        if (ranOut >= 0) Note(fleet, line, "No more " + MatterInfo.DisplayName((Matter)ranOut) + " to send", false);
        if (queue.Count == 0) return;

        TransportBays.Source source = TransportBays.SourceFor(fleet, ship);
        Ship from = source.HasBay ? fleet.LaunchShip(source.ShipId) : null;
        if (from == null || from.Assembly == null)
        {
            queue.Clear();
            Note(fleet, line, "Sending stopped: no Transport bay to send with", true);
            return;
        }
        line.Cooldown = source.Cooldown;
        ReadPlaces(fleet, line, ship, from);
        if (queue.Count == 0) return;

        TransportBays.Collect(from.Assembly.Design, TransportBays.ReadyAt(source.ShipId), readyBays);
        float load = readyBays.Count > 0 ? TransportBays.Load(readyBays, out int _) : source.Load;
        ShipPower power = from.Power;
        line.Ready = SendPlanner.Next(queue, places, held, load, power != null ? power.Stored : 0f, power != null ? power.Capacity : 0f, line.Next, out line.Wait);
        if (!line.Ready || readyBays.Count == 0) return;
        if (!fleet.LaunchCargo(source.ShipId, line.Next.To, line.Next.Cargo, line.Next.CostKJ, out string _)) return; // tried again at the next look
        queue.Sent(line.Next);
        Step(fleet, line); // what comes after it, and the bays of another ship if they are ready too
    }

    /// <summary>Ships that have come to share a hold have one queue: the others' entries go behind this one's.</summary>
    static void Join(Line line, Ship ship)
    {
        if (ship.Net == null || !ship.Net.Shared) return;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            Line other = lines[i];
            if (other == line || !SharesHold(ship, other.ShipId)) continue;
            line.Queue.Absorb(other.Queue);
            lines.RemoveAt(i);
        }
    }

    /// <summary>Fills Places with the queue's targets as they are now, and drops the entries of one that is gone.</summary>
    static void ReadPlaces(FleetManager fleet, Line line, Ship ship, Ship from)
    {
        places.Clear();
        GalacticPosition here = WorldOrigin.ToGalactic(from.Body.worldCenterOfMass);
        for (int i = 0; i < line.Queue.Count; i++)
        {
            UnloadTarget to = line.Queue.Entries[i].To;
            if (Listed(to)) continue;
            bool shares = HoldIsHere(fleet, ship, to), known = TransportDrones.PlaceOf(to, out GalacticPosition at);
            if (!shares && !known && to.Kind == UnloadKind.Vessel && fleet.Roster.Exists(to.VesselId)) continue; // for a moment while the player changes ships
            if (shares || !known)
            {
                Note(fleet, line, shares ? "Sending stopped: " + PlaceName(fleet, to) + " is docked here and shares this hold now" : "Sending stopped: the target is gone", true);
                line.Queue.Remove(to);
                i = -1; // the list has changed: from the start
                continue;
            }
            places.Add(PlaceNow(fleet, to, (at - here).Length));
        }
    }

    static bool Listed(UnloadTarget to)
    {
        for (int i = 0; i < places.Count; i++) if (places[i].To.Equals(to)) return true;
        return false;
    }

    static SendPlace PlaceNow(FleetManager fleet, UnloadTarget to, double metres)
    {
        SendPlace place = SendPlace.Open(to, metres);
        place.TradeOnly = TradeOnly(to);
        TransportDrones drones = TransportDrones.Active;
        if (to.Kind == UnloadKind.Vessel)
        {
            IMatterStore hold = fleet.Cargo(to.VesselId);
            if (hold == null) return place;
            place.Room = hold.Free;
            for (int i = 0; drones != null && i < drones.Drones.Count; i++)
                if (Bound(fleet, drones.Drones[i], to)) place.Room -= drones.Drones[i].Mass;
            place.Room = Mathf.Max(0f, place.Room);
        }
        else if (to.Kind == UnloadKind.Station)
        {
            TradeStation station = TradeStation.Named(to.StationName);
            StationTrade ledger = station != null && Player.Active != null ? station.LedgerFor(Player.Active.State) : null;
            if (ledger == null) return place;
            place.BuyRate = station.BuyRate;
            place.Credits = ledger.Credits;
            for (int i = 0; drones != null && i < drones.Drones.Count; i++)
                if (Bound(fleet, drones.Drones[i], to)) place.Credits -= CargoSale.Quote(drones.Drones[i].Cargo, station.BuyRate);
            place.Credits = Mathf.Max(0, place.Credits);
        }
        return place;
    }

    /// <summary>A drone on its way to this target.</summary>
    static bool Bound(FleetManager fleet, TransportDrone d, UnloadTarget to) =>
        d.Destination.Equals(to) || (to.Kind == UnloadKind.Vessel && d.Destination.Kind == UnloadKind.Vessel && fleet.Roster.Resolve(d.Destination.VesselId) == fleet.Roster.Resolve(to.VesselId));

    /// <summary>Says why something left the queue: on the strips for a few seconds, and (Tell) on the flown ship's status line.</summary>
    static void Note(FleetManager fleet, Line line, string text, bool tell)
    {
        note = text;
        noteShip = line.ShipId;
        noteUntil = Time.unscaledTime + NoteSeconds;
        Ship pilot = Pilot.Ship;
        if (tell && pilot != null && pilot.Assembly != null && TransportBays.SharesFlownHold(fleet, line.ShipId)) pilot.Assembly.Announce(text);
    }
}
