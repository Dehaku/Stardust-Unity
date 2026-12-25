using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Transport bays of one ship and their cooldowns (ReadyAt, per ship), shared by a harvesting vessel (HarvestRunner) and launches by hand (FleetManager). One launch
/// uses every bay that is ready and sends the total of their loads (TransportRules.LoadOf each); each bay used cools down on its own.
/// Ships that share a hold (docked, crossfeed on: ShipNet) send with each other's bays: SourceFor picks the ship a launch by hand from the flown one goes from.
/// </summary>
public static class TransportBays
{
    static readonly Dictionary<int, Dictionary<int, float>> readyAtByShip = new Dictionary<int, Dictionary<int, float>>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetStatics() { readyAtByShip.Clear(); lastQueueShip = -1; }

    /// <summary>
    /// When each of a ship's bays (by part id) is ready again: one table per ship, shared by its Harvest order and every launch by hand (the
    /// Fleet menu's Transport tab), so a bay used by one is cooling down for the other too.
    /// </summary>
    public static Dictionary<int, float> ReadyAt(int shipId)
    {
        if (!readyAtByShip.TryGetValue(shipId, out Dictionary<int, float> table)) readyAtByShip[shipId] = table = new Dictionary<int, float>();
        return table;
    }

    /// <summary>Fills Ready with the built bays that are not cooling down; returns whether the ship has any built bay at all.</summary>
    public static bool Collect(ShipDesign design, Dictionary<int, float> readyAt, List<ShipPart> ready)
    {
        ready.Clear();
        bool any = false;
        if (design == null) return false;
        foreach (ShipPart part in design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.TransportBay) continue;
            any = true;
            if (readyAt != null && readyAt.TryGetValue(part.Id, out float at) && Time.time < at) continue;
            ready.Add(part);
        }
        return any;
    }

    /// <summary>Seconds until the first bay is ready again (0 when one is, or the ship has none).</summary>
    public static float CooldownLeft(ShipDesign design, Dictionary<int, float> readyAt)
    {
        float soonest = float.MaxValue;
        bool any = false;
        foreach (ShipPart part in design.Parts)
        {
            if (!part.Built || part.Kind != PartKind.TransportBay) continue;
            any = true;
            float left = readyAt != null && readyAt.TryGetValue(part.Id, out float at) ? Mathf.Max(0f, at - Time.time) : 0f;
            soonest = Mathf.Min(soonest, left);
        }
        return any ? soonest : 0f;
    }

    /// <summary>The Mass the ready bays carry together, and the highest tier among them.</summary>
    public static float Load(List<ShipPart> ready, out int tier)
    {
        float load = 0f; tier = 1;
        foreach (ShipPart p in ready) { load += TransportRules.LoadOf(p); if (p.Tier > tier) tier = p.Tier; }
        return load;
    }

    /// <summary>Starts the cooldown of every bay in the list.</summary>
    public static void StartCooldown(List<ShipPart> used, Dictionary<int, float> readyAt)
    {
        foreach (ShipPart p in used) readyAt[p.Id] = Time.time + TransportRules.CooldownSeconds;
    }

    // ------------------------------------------------------------------ ships that share a hold

    /// <summary>The ship whose bays a launch by hand uses, or why there is none.</summary>
    public struct Source
    {
        /// <summary>There is a built bay to launch from.</summary>
        public bool HasBay;
        /// <summary>The ship to launch from (FleetManager.PlanLaunch, Launch); with no bay, the ship Why is about.</summary>
        public int ShipId;
        /// <summary>It is the flown ship itself.</summary>
        public bool Flown;
        public int Count;
        /// <summary>The Mass all its bays carry per launch.</summary>
        public float Load;
        /// <summary>Seconds until its first bay is ready.</summary>
        public float Cooldown;
        /// <summary>With no bay: why.</summary>
        public NoBayReason Why;

        /// <summary>"Transport bay", "2 Transport bays", or "Grinder 1's Transport bay" when they aren't the flown ship's.</summary>
        public string Label(FleetManager fleet)
        {
            string bays = Flown ? (Count == 1 ? "Transport bay" : Count + " Transport bays") : fleet.NameOf(ShipId) + (Count == 1 ? "'s Transport bay" : "'s " + Count + " Transport bays");
            return bays;
        }

        /// <summary>Why nothing can be sent, and what to do about it.</summary>
        public string WhyText(FleetManager fleet) =>
            TransportSource.WhyNone(Why, Flown || fleet == null ? null : fleet.NameOf(ShipId), KeyBindings.KeyText("Hud", "Fleet", "U"));

        /// <summary>What a layout that shows the bay, or the reason, depends on.</summary>
        public int Signature => HasBay ? 0 : 1 + (int)Why + 8 * ShipId;
    }

    static readonly List<BayShip> bayShips = new List<BayShip>();
    static readonly List<int> dockedScratch = new List<int>();
    static int lastQueueShip = -1;

    /// <summary>Which ship's bays send the flown ship's cargo: its own, or those of a ship it shares its hold with (TransportSource.Pick).</summary>
    public static Source SourceFor(FleetManager fleet, Ship flown)
    {
        var source = new Source { Flown = true, Why = NoBayReason.Alone };
        if (fleet == null || flown == null) return source;
        int me = fleet.Roster.PilotedId;
        source.ShipId = me;
        ShipNet net = flown.Net;
        bayShips.Clear();
        int unbuilt = -1;
        if (net == null) AddShip(me, flown, ref unbuilt);
        else for (int i = 0; i < net.Ships.Count; i++) AddShip(net.Ships[i] == flown ? me : net.Ships[i].Id, net.Ships[i], ref unbuilt);
        int pick = TransportSource.Pick(bayShips, me);
        if (pick >= 0)
        {
            BayShip b = bayShips[pick];
            source.HasBay = true;
            source.ShipId = b.ShipId;
            source.Flown = b.ShipId == me;
            source.Count = b.Bays;
            source.Load = b.Load;
            source.Cooldown = b.Cooldown;
            return source;
        }
        int about = me;
        if (DockGroups.Active != null)
        {
            DockGroups.Active.GroupOf(me, dockedScratch);
            if (dockedScratch.Count > 1) source.Why = NoBayReason.Docked;
            for (int i = 0; i < dockedScratch.Count; i++)
            {
                Ship other = fleet.LiveShip(dockedScratch[i]);
                if (other == null || other == flown || (net != null && other.Net == net) || other.Assembly == null || other.Assembly.Design == null) continue;
                if (!(TransportPlanner.TotalLoad(other.Assembly.Design.Parts) > 0f)) continue;
                source.Why = NoBayReason.NotShared;
                about = dockedScratch[i];
                break;
            }
        }
        if (source.Why != NoBayReason.NotShared && unbuilt >= 0) { source.Why = NoBayReason.BeingBuilt; about = unbuilt; }
        if (source.Why == NoBayReason.Alone || source.Why == NoBayReason.Docked)
            foreach (VesselRecord r in fleet.Roster.Vessels) // another ship of the fleet has one: say which
            {
                if (r == null || r.Id == me || r.Design == null || !(TransportPlanner.TotalLoad(r.Design.Parts) > 0f)) continue;
                source.Why = NoBayReason.Elsewhere;
                about = r.Id;
                break;
            }
        source.ShipId = about;
        source.Flown = about == me;
        return source;
    }

    /// <summary>Lists a ship's built bays (none: not listed); Unbuilt becomes its id when it has one still to be built.</summary>
    static void AddShip(int id, Ship ship, ref int unbuilt)
    {
        ShipDesign design = ship != null && ship.Assembly != null ? ship.Assembly.Design : null;
        if (design == null) return;
        var b = new BayShip { ShipId = id };
        for (int i = 0; i < design.Parts.Count; i++)
        {
            ShipPart p = design.Parts[i];
            if (p.Kind != PartKind.TransportBay) continue;
            if (!p.Built) { if (unbuilt < 0) unbuilt = id; continue; }
            b.Bays++;
            b.Load += TransportRules.LoadOf(p);
        }
        if (b.Bays == 0) return;
        b.Cooldown = CooldownLeft(design, ReadyAt(id));
        bayShips.Add(b);
    }

    /// <summary>The ship is the flown one, or shares its hold with it.</summary>
    public static bool SharesFlownHold(FleetManager fleet, int shipId)
    {
        if (fleet == null) return false;
        if (fleet.Roster.Resolve(shipId) == fleet.Roster.PilotedId) return true;
        Ship flown = Pilot.Ship, other = fleet.LiveShip(shipId);
        return flown != null && other != null && flown.Net != null && other.Net == flown.Net;
    }

    /// <summary>The ship whose "Send all" of this matter to show: the one running it among those that share the hold, else the one that last had one, else Source.</summary>
    public static int QueueShip(Ship flown, int source, int matter)
    {
        ShipNet net = flown != null ? flown.Net : null;
        if (net == null) return source;
        for (int i = 0; i < net.Ships.Count; i++) if (SendAllQueue.Running(net.Ships[i].Id, matter)) return net.Ships[i].Id;
        for (int i = 0; i < net.Ships.Count; i++) if (net.Ships[i].Id == lastQueueShip) return lastQueueShip;
        return source;
    }

    /// <summary>The Send all button: cancels the queue running for this matter on any ship that shares the hold, or starts one from the bays SourceFor picks. False, with the reason, when it can't.</summary>
    public static bool ToggleSendAll(FleetManager fleet, Ship flown, UnloadTarget to, int matter, out string why)
    {
        why = null;
        Source source = SourceFor(fleet, flown);
        int queue = QueueShip(flown, source.ShipId, matter);
        if (SendAllQueue.Running(queue, matter)) { lastQueueShip = queue; SendAllQueue.Cancel(queue); return true; }
        if (!source.HasBay) why = source.WhyText(fleet);
        else if (to.Kind == UnloadKind.None) why = TransportTargets.Nowhere;
        if (why != null) return false;
        lastQueueShip = source.ShipId;
        return SendAllQueue.Start(source.ShipId, to, matter);
    }

    /// <summary>One launch of this matter from the bays SourceFor picks. False, with the reason, when it can't go.</summary>
    public static bool LaunchShared(FleetManager fleet, Ship flown, UnloadTarget to, int matter, out string why)
    {
        Source source = SourceFor(fleet, flown);
        why = !source.HasBay ? source.WhyText(fleet) : to.Kind == UnloadKind.None ? TransportTargets.Nowhere : null;
        return why == null && fleet.Launch(source.ShipId, to, matter, out why);
    }
}
