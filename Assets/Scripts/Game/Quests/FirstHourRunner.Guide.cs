using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The First Hour's guiding (2026-12-25): reads how things stand (GuideState), asks FirstHourGuide what to say, mark and light up, and does it. The
/// objective in the tracker glows until the pointer has been over it, and again after half an hour on the same goal; while the pointer is over it a line runs
/// to what it is about: the glowing control when one is on screen, else the mark in the world. It also hands over the council's gift for the craft goal.
/// </summary>
public sealed partial class FirstHourRunner
{
    const float RemindEvery = 1800f;
    static readonly Color Glow = new Color(1f, 0.78f, 0.3f, 1f);

    const string GiftTitle = "A gift from the council";
    const string GiftBody =
        "The council has given you the materials and the blueprints to build a Sensor Array and a Drill.\n\n" +
        "The materials are raw elements, in your hold now. Order one of each part in Operations: your Fabricator and Assembler make what they need, and your Factory puts them together.\n\n" +
        "With a Sensor Array you can find the asteroids that hold the ore you want, and a Drill mines them where they are. Your grinder is still the fastest way through plain rock. How you play is up to you.";

    /// <summary>What the last look read, for the tracker's counts.</summary>
    public static FirstHourFacts Facts { get; private set; }
    /// <summary>The parts the current goal is about, shown first in the Parts tab and the build catalog; empty for none.</summary>
    public static IReadOnlyList<PartKind> Wanted { get; private set; } = Array.Empty<PartKind>();

    static FirstHour guideFor;
    static GuideStep step;

    static void ForgetGuide() { Facts = default; Wanted = Array.Empty<PartKind>(); guideFor = null; step = default; }

    /// <summary>The hint for the current goal as things stand, or null before the first look.</summary>
    public static string HintFor(FirstHour fh) => guideFor == fh ? step.Hint : null;

    /// <summary>How much of a material to order for the current goal (0: no advice): the Make tab starts from it.</summary>
    public static float AmountFor(Matter matter)
    {
        FirstHour fh = guideFor;
        return fh != null && !fh.Hidden && fh.Current != null && fh.Current.Kind == FirstHourGoal.SurveyCamp ? FirstHourGuide.SurveyNeed(matter) : 0f;
    }

    readonly HashSet<Matter> ordered = new HashSet<Matter>();
    AsteroidBody rock;
    RectTransform glowing;
    int guideStep = -1;
    float seenAt = -1f;
    bool giftUp;
    bool grinderFull;

    /// <summary>A game was entered: the objective starts glowing.</summary>
    void StartGuiding() { ForgetGuide(); StopGuiding(); giftUp = false; }

    void StopGuiding()
    {
        if (guideFor != null) ForgetGuide();
        guideStep = -1;
        seenAt = -1f;
        grinderFull = false;
        rock = null;
        glowing = null;
        ordered.Clear();
        FleetMarkers.BlinkId = 0;
        marker.Pointer = null;
        marker.Clear();
    }

    /// <summary>Every frame: the objective's glow and the line from it.</summary>
    void GuideFrame(FirstHour fh, float now)
    {
        HudStrip strip = HudStrip.Instance;
        marker.Pointer = null;
        if (strip == null || fh.Done || fh.Hidden || guideFor != fh) return;
        if (fh.Step != guideStep) { guideStep = fh.Step; seenAt = -1f; ordered.Clear(); }
        if (strip.FirstHourHovered)
        {
            seenAt = now;
            Vector2? to = glowing != null && glowing.gameObject.activeInHierarchy ? GuideTag.Centre(glowing) : marker.DrawnAt ?? FleetMarkers.BlinkAt;
            if (to.HasValue) marker.Pointer = (EdgeToward(strip.FirstHourRect, to.Value), to.Value);
        }
        else if (seenAt < 0f || now - seenAt > RemindEvery) UiPulse.Keep(strip.FirstHourRect, Glow);
    }

    static readonly Vector3[] corners = new Vector3[4];

    /// <summary>Where a line from the middle of a box toward a point leaves the box.</summary>
    static Vector2 EdgeToward(RectTransform box, Vector2 to)
    {
        box.GetWorldCorners(corners);
        Vector2 min = corners[0], max = corners[2], centre = (min + max) * 0.5f, d = to - centre;
        float k = Mathf.Min(Mathf.Abs(d.x) > 0.01f ? (max.x - min.x) * 0.5f / Mathf.Abs(d.x) : 1f, Mathf.Abs(d.y) > 0.01f ? (max.y - min.y) * 0.5f / Mathf.Abs(d.y) : 1f);
        return centre + d * Mathf.Min(1f, k);
    }

    void Guide(Player player, PlayerState state, FirstHour fh, FleetManager fleet, Ship flown, in FirstHourFacts facts)
    {
        Goal g = fh.Current;
        if (g == null || fh.Hidden || flown.Body == null)
        {
            StopGuiding();
            return;
        }
        GuideState now = ReadState(player, state, fh, fleet, flown, g, facts);
        guideFor = fh;
        step = FirstHourGuide.For(g, now);
        Wanted = g.Kind == FirstHourGoal.BuyMachines || g.Kind == FirstHourGoal.BuildMachines ? CouncilGift.Machines
               : g.Kind == FirstHourGoal.MakePart || g.Kind == FirstHourGoal.BuildGift ? CouncilGift.Parts : Array.Empty<PartKind>();
        glowing = GuideTag.Find(step.Glow);
        if (glowing != null) UiPulse.Keep(glowing, Glow);
        FleetMarkers.BlinkId = step.BlinkGrinder ? now.GrinderId : 0;
        DrawMark(fh, fleet, flown, now);
    }

    GuideState ReadState(Player player, PlayerState state, FirstHour fh, FleetManager fleet, Ship flown, Goal g, in FirstHourFacts facts)
    {
        FleetRoster roster = fleet.Roster;
        VesselRecord grinder = null, clamp = null;
        foreach (VesselRecord v in Everyone(roster))
        {
            if (v.Design == null) continue;
            if (v.Design.Find(PartKind.Grinder) != null) { if (grinder == null || v.Name == StarterFleet.GrinderName) grinder = v; continue; }
            if (v.Design.Find(PartKind.MooringClamp) == null) continue;
            // To be flown: the one flown now, else Clamp 1. To be ordered: one that isn't flown.
            bool own = v == roster.Piloted;
            if (g.Kind == FirstHourGoal.FetchOrder ? !own && (clamp == null || v.Name == StarterFleet.ClampName) : own || clamp == null || (v.Name == StarterFleet.ClampName && clamp != roster.Piloted)) clamp = v;
        }
        Ship grinderShip = grinder != null ? fleet.LiveShip(grinder.Id) : null;
        bool docked = player.Dock == DockStatus.Ready;
        var s = new GuideState
        {
            Tried = fh.Tried,
            GrinderId = grinder != null ? grinder.Id : 0,
            ClampId = clamp != null ? clamp.Id : 0,
            ClampName = clamp?.Name,
            FlyingGrinder = grinder != null && grinder == roster.Piloted,
            FlyingClamp = PartOf(flown, PartKind.MooringClamp) != null,
            HoldingRock = facts.FlownClamping || facts.FlownTowing,
            CanAnchor = grinderShip != null && grinderShip.Anchor != null && grinderShip.Anchor.Refusal() == null,
            AtTradeStation = player.CanBuyMatter,
            AtQuestStation = docked && player.Station is QuestStation,
            Building = flown.Build != null && flown.Build.Active,
        };
        s.GrinderFull = g.Kind == FirstHourGoal.Grind && WatchHold(grinderShip);
        if (g.Kind == FirstHourGoal.Undock) FindClampArm(fleet, roster, clamp, ref s);
        s.Want = WantedPart(g.Kind, fh, fleet);
        s.WantInHand = s.Building && s.Want == flown.Build.Selected;
        if (g.Kind == FirstHourGoal.MakePart && !fh.GiftGiven) s.RoomNeeded = Mathf.Max(0f, CouncilGift.Mass() - GiftHold(flown).Free);
        if (g.Kind == FirstHourGoal.SurveyCamp) s.Order = NextSurveyOrder(state, roster);
        return s;
    }

    /// <summary>Whether the grinder's hold is full. When it fills up a notice says so and the objective glows again: the player may be away flying a Clamp ship.</summary>
    bool WatchHold(Ship ship)
    {
        IMatterStore hold = ship != null ? ship.Storage : null;
        bool was = grinderFull;
        grinderFull = hold != null && hold.Capacity > 0f && FetchRules.HoldFull(was, hold.Free, hold.Capacity);
        if (!grinderFull || was) return grinderFull;
        seenAt = -1f;
        if (HudStrip.Instance != null) HudStrip.Instance.Toast("GRINDER 1 IS FULL", "It has stopped grinding. Sell some of its ore to make room.", Ui.Amber, ToastSeconds, true);
        return true;
    }

    /// <summary>The part of the goal to see to next: the first that isn't owned, placed or ordered yet.</summary>
    static PartKind? WantedPart(FirstHourGoal goal, FirstHour fh, FleetManager fleet)
    {
        switch (goal)
        {
            case FirstHourGoal.BuyMachines:
                foreach (PartKind k in CouncilGift.Machines) if (OnShips(fleet, k, true) == 0 && !InAHold(k)) return k;
                return null;
            case FirstHourGoal.BuildMachines:
                foreach (PartKind k in CouncilGift.Machines) if (OnShips(fleet, k, true) == 0) return k;
                return null;
            case FirstHourGoal.MakePart:
                if (!fh.SensorMade && !Ordered(fleet.Roster, PartKind.SensorArray)) return PartKind.SensorArray;
                if (!fh.DrillMade && !Ordered(fleet.Roster, PartKind.Drill)) return PartKind.Drill;
                return null;
            case FirstHourGoal.BuildGift:
                if (OnShips(fleet, PartKind.SensorArray, true) <= fh.SensorBase) return PartKind.SensorArray;
                if (OnShips(fleet, PartKind.Drill, true) <= fh.DrillBase) return PartKind.Drill;
                return null;
            default: return null;
        }
    }

    static bool Ordered(FleetRoster roster, PartKind kind)
    {
        foreach (VesselRecord v in Everyone(roster))
            foreach (CraftOrder o in v.Crafting.Orders) if (o.IsPart && o.Part.Kind == kind) return true;
        return false;
    }

    /// <summary>The next material to order for the Survey camp. Asked for even when some is in the hold: ordering materials is what the goal teaches.</summary>
    Matter? NextSurveyOrder(PlayerState state, FleetRoster roster)
    {
        foreach (VesselRecord v in Everyone(roster))
            foreach (CraftOrder o in v.Crafting.Orders) if (!o.IsPart) ordered.Add(o.Subject);
        EngineProject engine = state.Stations.Engine;
        IReadOnlyList<EngineNeed> needs = EngineRules.Of(EngineSection.SurveyCamp).Needs;
        foreach (Matter m in FirstHourGuide.SurveyMatter)
        {
            if (ordered.Contains(m)) continue;
            bool given = false;
            for (int i = 0; i < needs.Count && engine != null; i++) if (needs[i].Takes(m) && engine.Given(EngineSection.SurveyCamp, i) > 0.0) given = true;
            if (!given) return m;
        }
        return null;
    }

    // ------------------------------------------------------------------ the marks

    Ship armShip;
    ShipPart arm;

    /// <summary>The docking arm that holds a Clamp ship to the grinder, on both ships: either's Undock button does.</summary>
    void FindClampArm(FleetManager fleet, FleetRoster roster, VesselRecord first, ref GuideState s)
    {
        armShip = null;
        arm = null;
        DockGroups docks = DockGroups.Active;
        if (docks == null || first == null) return;
        Ship ship = fleet.LiveShip(first.Id);
        if (ship == null || ship.Assembly == null || ship.Assembly.Design == null) return;
        foreach (ShipPart p in ship.Assembly.Design.Parts)
        {
            if (p.Kind != PartKind.DockingArm) continue;
            DockLink link = docks.LinkAt(ship, p);
            if (link == null) continue;
            armShip = ship;
            arm = p;
            s.ArmKeyA = FirstHourGuide.UndockKey(ship.Id, p.Id);
            Ship other = fleet.LiveShip(link.Other(first.Id));
            ShipPart otherArm = other != null && other.Assembly != null && other.Assembly.Design != null ? other.Assembly.Design.PartAt(link.CellOf(link.Other(first.Id))) : null;
            if (otherArm != null) s.ArmKeyB = FirstHourGuide.UndockKey(other.Id, otherArm.Id);
            return;
        }
    }

    void DrawMark(FirstHour fh, FleetManager fleet, Ship flown, in GuideState s)
    {
        if (step.Mark != GuideMark.Rock) rock = null;
        switch (step.Mark)
        {
            case GuideMark.Rock: MarkRock(fh, flown); return;
            case GuideMark.ClampArm:
            {
                PartView view = armShip != null && armShip.Assembly != null ? armShip.Assembly.ViewOf(arm) : null;
                if (view != null) marker.MarkArm(view.transform, Mathf.Max(0.8f, view.ApproxRadius), "DOCKING ARM", armShip, arm); else marker.Clear();
                return;
            }
            case GuideMark.ClampShip: MarkShip(fleet.LiveShip(s.ClampId), PartKind.Cockpit, "CLAMP 1"); return;
            case GuideMark.GrinderShip: MarkShip(fleet.LiveShip(s.GrinderId), PartKind.Grinder, "GRINDER 1"); return;
            case GuideMark.GrinderMouth:
            {
                Ship g = fleet.LiveShip(s.GrinderId);
                if (g != null && g.Grinder != null && g.Grinder.HarvestZone != null) marker.MarkOn(g.Grinder.HarvestZone, 2.5f, "FEED IT HERE");
                else marker.Clear();
                return;
            }
            case GuideMark.TradeStation: MarkStation("Trade station", GalaxyRules.TradeStationAt, s.AtTradeStation); return;
            case GuideMark.QuestStation: MarkStation("Quest station", GalaxyRules.QuestStationAt, s.AtQuestStation); return;
            case GuideMark.EngineSite:
            {
                EngineRunner engine = EngineRunner.Active;
                if (engine != null && engine.PlanetKnown) marker.MarkPlace("Engine site", engine.SiteAt, 0.0); else marker.Clear();
                return;
            }
            case GuideMark.HomePlanet:
                if (FindHome()) marker.MarkPlace("Home planet", home.Position, BodyResolution.RadiusOfMass(home.Mass)); else marker.Clear();
                return;
            default: marker.Clear(); return;
        }
    }

    void MarkStation(string name, Double3 at, bool there)
    {
        if (there) marker.Clear(); else marker.MarkPlace(name, new GalacticPosition(Long3.Zero, at), 0.0);
    }

    void MarkShip(Ship ship, PartKind on, string name) => MarkPart(ship, PartOf(ship, on), name);

    void MarkPart(Ship ship, ShipPart part, string name)
    {
        PartView view = ship != null && ship.Assembly != null ? ship.Assembly.ViewOf(part) : null;
        if (view != null) marker.MarkOn(view.transform, Mathf.Max(0.8f, view.ApproxRadius), name); else marker.Clear();
    }

    /// <summary>The rock to grab: the one put near the start for this while it will do, then the nearest that will. Any other rock counts too.</summary>
    void MarkRock(FirstHour fh, Ship flown)
    {
        Vector3 at = flown.transform.position;
        AsteroidBody placed = PlacedRock(fh);
        if (placed != null && Suits(placed, at)) rock = placed;
        else if (rock == null || !Suits(rock, at))
        {
            rock = null;
            float bestSq = RockRange * RockRange;
            IReadOnlyList<AsteroidBody> all = AsteroidBody.All;
            for (int i = 0; i < all.Count; i++)
            {
                AsteroidBody b = all[i];
                if (b == null || !Suits(b, at)) continue;
                float d = (b.transform.position - at).sqrMagnitude;
                if (d < bestSq) { bestSq = d; rock = b; }
            }
        }
        marker.MarkBody(rock);
    }

    static AsteroidBody PlacedRock(FirstHour fh)
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        return streamer != null && BodyId.TryParse(fh.Rock, out BodyId id) && streamer.TryGetRock(id, out StreamRock found) ? found.Body : null;
    }

    static bool Suits(AsteroidBody b, Vector3 at)
    {
        if (b == null || !b.isActiveAndEnabled) return false;
        float m = b.VisibleMass;
        return m >= RockMin && m <= RockMax && !BodyWeld.IsHeld(b) && (b.transform.position - at).sqrMagnitude <= RockRange * RockRange;
    }

    // ------------------------------------------------------------------ the council's gift

    /// <summary>The hold the gift goes into: the flown ship's, unless the Factory stands on another ship nearby.</summary>
    static ShipHold GiftHold(Ship flown)
    {
        if (PartOf(flown, PartKind.Factory) != null) return flown.Hold;
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].isActiveAndEnabled && all[i].Hold != null && PartOf(all[i], PartKind.Factory) != null) return all[i].Hold;
        return flown.Hold;
    }

    void OfferGift(Player player, PlayerState state, FirstHour fh, FleetManager fleet, Ship flown, float now)
    {
        if (giftUp || fh.GiftGiven || fh.Done || fh.Current.Kind != FirstHourGoal.MakePart || StoryCard.IsOpen || ConfirmDialog.IsOpen || MapScreen.IsOpen) return;
        if (GiftHold(flown).Free < CouncilGift.Mass()) return; // the hint asks for room meanwhile
        giftUp = true;
        StoryCard.Show(GiftTitle, GiftBody, "Thank you", () =>
        {
            giftUp = false;
            PlayerState s = Player.Active != null ? Player.Active.State : null;
            if (s == null || s.FirstHour != fh || fh.GiftGiven || Pilot.Ship == null) return;
            ShipHold hold = GiftHold(Pilot.Ship);
            if (hold.Free < CouncilGift.Mass()) return; // it filled up meanwhile: offered again once there is room
            fh.GiftGiven = true;
            foreach (PartKind k in CouncilGift.Parts) s.Blueprints.Unlock(k, 1);
            foreach (KeyValuePair<Matter, float> kv in CouncilGift.Elements()) hold.Deposit(kv.Key, kv.Value);
            Player.Active.Save();
        });
    }
}
