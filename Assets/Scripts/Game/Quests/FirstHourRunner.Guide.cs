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

    /// <summary>The First Hour of the game being played while it goes on; null with none, once it is done, or while the player has hidden it.</summary>
    static FirstHour Going
    {
        get
        {
            FirstHour fh = Player.Active != null && Player.Active.State != null ? Player.Active.State.FirstHour : null;
            return fh == null || fh.Done || fh.Hidden ? null : fh;
        }
    }
    static bool On(FirstHourGoal goal) => Going?.Current.Kind == goal;

    /// <summary>The Parts tab pays no heed to a Trade station: the goal is to order parts, and a shop would hide that.</summary>
    public static bool HidesShop => On(FirstHourGoal.MakePart);
    /// <summary>The blueprint the goal is to buy: first in a Quest station's list, and picked.</summary>
    public static PartKind? WantedBlueprint => On(FirstHourGoal.BuyBlueprint) ? PartKind.Electrolysis : (PartKind?)null;
    /// <summary>What the goal is to scan for: the Scan tab picks it.</summary>
    public static Matter? WantedScan => Going is FirstHour fh ? FirstHourGuide.ScanFor(fh.Current.Kind) : null;
    /// <summary>The Celestial Engine's marker stays off until the home planet was visited: before that it says nothing to the player.</summary>
    public static bool HidesEngine => Hides(FirstHourSight.Engine);
    /// <summary>The HUD's markers of such things stay off for now: the First Hour hasn't come to them yet (FirstHour.Shows).</summary>
    public static bool Hides(FirstHourSight what)
    {
        FirstHour fh = Going;
        if (fh == null) return false;
        JobLog jobs = Player.Active.State.Jobs;
        return !fh.Shows(what, jobs.AcceptedCount > 0 || jobs.Active.Count > 0);
    }
    /// <summary>The goal is to order materials: the Make tab lists every recipe, or the one to order may not be there.</summary>
    public static bool ShowsAllRecipes => guideFor != null && ordering && On(FirstHourGoal.SurveyCamp);
    /// <summary>Hard hits break no parts of the player's ships while the First Hour goes on.</summary>
    public static bool ProtectsShips => Going != null;
    /// <summary>The title and hint for the map's own banner (the tracker is hidden there), or null for no First Hour.</summary>
    public static bool MapLines(out string title, out string hint)
    {
        FirstHour fh = Going;
        title = fh?.Current.Title;
        hint = fh != null ? HintFor(fh) ?? fh.Current.Hint : null;
        return fh != null;
    }
    /// <summary>The home planet, while it is what the goal is about: the map opens on it.</summary>
    public static bool MapHome(out GeneratedAsteroid planet)
    {
        planet = default;
        if (instance == null || !On(FirstHourGoal.VisitHome) || !instance.FindHome()) return false;
        planet = instance.home;
        return true;
    }

    static FirstHour guideFor;
    static GuideStep step;
    static bool ordering;

    static void ForgetGuide() { Facts = default; Wanted = Array.Empty<PartKind>(); guideFor = null; step = default; ordering = false; }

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
    // The line shows by itself for a moment when another control starts glowing (a menu was opened, or the next thing to press in it).
    const float FlashSeconds = 1.5f, FlashFade = 0.6f, FlashAgain = 1.5f;
    string glowingKey;
    float flashFrom = -100f, glowGoneAt = -100f;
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
        glowingKey = null;
        flashFrom = glowGoneAt = -100f;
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
        bool hovered = strip.FirstHourHovered;
        float flash = now - flashFrom;
        if (!hovered && flash < FlashSeconds + FlashFade && glowing != null && glowing.gameObject.activeInHierarchy)
        {
            RectTransform from = MapScreen.IsOpen ? MapScreen.GuideRect : strip.FirstHourRect;
            Vector2 at = GuideTag.Centre(glowing);
            if (from != null && from.gameObject.activeInHierarchy) marker.Pointer = (EdgeToward(from, at), at);
            marker.PointerAlpha = Mathf.Clamp01((FlashSeconds + FlashFade - flash) / FlashFade);
        }
        else marker.PointerAlpha = 1f;
        if (hovered)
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

    static readonly PartKind[] electrolysis = { PartKind.Electrolysis };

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
        ordering = now.Order != null;
        Wanted = g.Kind == FirstHourGoal.BuyMachines || g.Kind == FirstHourGoal.BuildMachines ? CouncilGift.Machines
               : g.Kind == FirstHourGoal.MakePart || g.Kind == FirstHourGoal.BuildGift ? CouncilGift.Parts
               : g.Kind == FirstHourGoal.BuildElectrolysis ? electrolysis : Array.Empty<PartKind>();
        glowing = GuideTag.Find(step.Glow, out string key);
        if (glowing != null) UiPulse.Keep(glowing, Glow);
        float at = Time.unscaledTime;
        if (key == null) { if (glowingKey != null && at - glowGoneAt > FlashAgain) glowingKey = null; } // a list made again is without it for a moment: no new flash for that
        else
        {
            glowGoneAt = at;
            if (!StoryCard.IsOpen) // behind a card it would go by unseen
            {
                if (key != glowingKey) flashFrom = at;
                glowingKey = key;
            }
        }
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
            SharesGrinder = grinder != null && TransportBays.SharesFlownHold(fleet, grinder.Id),
            OpsTab = CraftingWindow.TabShown,
            Scanning = Charging(),
            HasIce = facts.ElectrolysisBuilt && InHolds(Matter.WaterIce) > 0.5,
            MapOpen = MapScreen.IsOpen,
            Aligning = flown.TryGetComponent(out ShipAlign align) && align.IsActive,
        };
        s.GrinderFull = g.Kind == FirstHourGoal.Grind && WatchHold(grinderShip);
        if (g.Kind == FirstHourGoal.Undock) FindClampArm(fleet, roster, clamp, ref s);
        s.Want = WantedPart(g.Kind, fh, fleet);
        s.WantInHand = s.Building && s.Want == flown.Build.Selected;
        if (g.Kind == FirstHourGoal.BuildElectrolysis)
        {
            s.PartHeld = InAHold(PartKind.Electrolysis);
            s.PartOrdered = Ordered(roster, PartKind.Electrolysis);
            s.PartStuck = s.PartOrdered && Idle();
        }
        if (g.Kind == FirstHourGoal.MakePart && !fh.GiftGiven) s.RoomNeeded = Mathf.Max(0f, CouncilGift.Mass() - GiftHold(flown).Free);
        if (g.Kind == FirstHourGoal.SurveyCamp) s.Order = NextSurveyOrder(state, roster);
        return s;
    }

    const float StuckAfter = 6f;
    float workedAt = -100f;

    /// <summary>No Fabricator, Assembler or Factory has worked for a few seconds: what is ordered waits for something.</summary>
    bool Idle()
    {
        float now = Time.time;
        if (workedAt < 0f || workedAt > now) workedAt = now;
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null || !all[i].isActiveAndEnabled || !all[i].TryGetComponent(out ShipCrafting c)) continue;
            foreach (CraftingMachine m in c.Machines) if (m.Status == MachineStatus.Working && m.ForOrder >= 0) { workedAt = now; return false; }
        }
        return now - workedAt > StuckAfter;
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
            case FirstHourGoal.BuildElectrolysis: return OnShips(fleet, PartKind.Electrolysis, true) == 0 ? PartKind.Electrolysis : (PartKind?)null;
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
