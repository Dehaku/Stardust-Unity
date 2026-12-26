using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the First Hour in a game: a few times a second it reads what the game knows (FirstHourFacts), lets the plain-logic FirstHour advance, pays and
/// announces each goal it completes, and saves. It also shows the opening story card once, and guides the player to what a goal is about (FirstHourRunner.Guide.cs: the marks, the glowing controls and the hint). One object lives for the
/// whole run of the program and only works while the active Player has a First Hour and a ship is flown. Nothing here keeps a world position: the home
/// planet is a galactic place and the marked rock is a body object.
/// </summary>
public sealed partial class FirstHourRunner : MonoBehaviour
{
    const float Every = 0.25f, Grace = 2f, IntroDelay = 1.5f, SaveEvery = 10f;
    // The marked rock: Clamp 1 pushes with 150 N, so a heavy one hardly moves. Any other rock completes the goal too.
    const float RockMin = 50f, RockMax = 500f, RockRange = 2000f;
    /// <summary>A done goal stays up this long; a click sends it away.</summary>
    const float ToastSeconds = 30f;
    const string IntroTitle = "Our star is dying";
    const string IntroBody =
        "Our sun has begun to fail. The astronomers once gave our world a few generations; now they count in hours. It will redden, swell and flare, and then it will go out.\n\n" +
        "The council has one plan left: build the Celestial Engine, and fly the home planet to a new star.\n\n" +
        "It starts small. A grinder, two clamp ships to feed it, a tug to move them, a field of rocks, and a trade station in sight. Turn rock into credits, credits into ships, and ships into the engine that saves us.";

    const string EndTitle = "A message from the council";
    const string EndBody =
        "Our work now begins. As for you...\n\n" +
        "Explore the universe to find valuable resources, experiment with new parts and technology, and help save our planet.\n\n" +
        "We'll help you however we can, so come back often. We'll always have work for you, and there's always more to build here.\n\n" +
        "Do not neglect your own ships: there are a lot of bigger and more powerful parts out there!";
    const float EndDelay = 2.5f;

    static FirstHourRunner instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; ForgetGuide(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (instance != null) return;
        var go = new GameObject("First Hour");
        DontDestroyOnLoad(go);
        go.AddComponent<FirstHourRunner>();
    }

    readonly List<Goal> completed = new List<Goal>();
    FirstHourMarker marker;

    PlayerState attachedState;
    JobLog attachedJobs;
    float readySince = -1f, nextTick, introAt = -1f, endAt = -1f, lastSaveAt = -100f;
    double lastGround;
    long lastSales;
    int lastJobs, lastSensors, lastDrills;
    double savedCounted;

    long homeSeed;
    bool homeKnown;
    GeneratedAsteroid home;

    void Awake()
    {
        instance = this;
        marker = gameObject.AddComponent<FirstHourMarker>();
    }

    void OnDestroy() { StopWatching(); if (instance == this) instance = null; }

    void Update()
    {
        Player player = Player.Active;
        PlayerState state = player != null ? player.State : null;
        FirstHour fh = state != null ? state.FirstHour : null;
        FleetManager fleet = FleetManager.Active;
        Ship flown = Pilot.Ship;
        if (fh == null || fleet == null || flown == null || fleet.Roster.Piloted == null)
        {
            readySince = -1f;
            introAt = endAt = -1f;
            attachedState = null;
            StopGuiding();
            StopWatching();
            return;
        }
        float now = Time.unscaledTime;
        if (readySince < 0f)
        {
            readySince = now;
            nextTick = now + Grace;
            introAt = fh.IntroShown ? -1f : now + IntroDelay;
        }
        if (attachedState != state || attachedJobs != state.Jobs)
        {
            // A new game, or a loaded one: the running totals start from where they are now.
            attachedState = state; attachedJobs = state.Jobs;
            lastGround = HarvestLog.TotalGround; lastSales = CargoSale.TotalCredits; lastJobs = state.Jobs.AcceptedCount;
            lastSensors = state.Jobs.MadeOf(PartKind.SensorArray); lastDrills = state.Jobs.MadeOf(PartKind.Drill);
            StartGuiding();
            savedCounted = fh.Counted;
        }

        if (introAt >= 0f && now >= introAt && !StoryCard.IsOpen && !ConfirmDialog.IsOpen)
        {
            introAt = -1f;
            StoryCard.Show(IntroTitle, IntroBody, "Begin", () =>
            {
                FirstHour f = Player.Active != null && Player.Active.State != null ? Player.Active.State.FirstHour : null;
                if (f == null) return;
                f.IntroShown = true;
                Player.Active.Save();
            });
        }

        if (!fh.Done || fh.EndShown || fh.Hidden) endAt = -1f;
        else if (endAt < 0f) endAt = now + EndDelay;
        else if (now >= endAt && !StoryCard.IsOpen && !ConfirmDialog.IsOpen && !MapScreen.IsOpen)
        {
            StoryCard.Show(EndTitle, EndBody, "Onward", () =>
            {
                FirstHour f = Player.Active != null && Player.Active.State != null ? Player.Active.State.FirstHour : null;
                if (f == null || !f.Done) return;
                f.EndShown = true;
                Player.Active.Save();
            });
        }

        GuideFrame(fh, now);
        WatchControls(fh);
        if (now < nextTick) return;
        nextTick = now + Every;
        Tick(player, state, fh, fleet, flown, now);
    }

    void Tick(Player player, PlayerState state, FirstHour fh, FleetManager fleet, Ship flown, float now)
    {
        FirstHourFacts facts = Read(state, fleet, flown, fh);
        completed.Clear();
        int n = fh.Advance(facts, completed);
        if (n > 0)
        {
            int reward = 0;
            foreach (Goal g in completed) { state.AddCredits(g.Reward); reward += g.Reward; }
            Announce(fh, reward);
            Save(player, fh, now);
        }
        else if (fh.Counted - savedCounted >= 1.0 && now - lastSaveAt >= SaveEvery) Save(player, fh, now);
        OfferGift(player, state, fh, fleet, flown, now);
        Guide(player, state, fh, fleet, flown, facts);
    }

    void Save(Player player, FirstHour fh, float now)
    {
        player.Save();
        lastSaveAt = now;
        savedCounted = fh.Counted;
    }

    static void Announce(FirstHour fh, int reward)
    {
        GameSounds.Interface(GameSounds.GoalDone);
        Juice.Celebrate(fh.Done ? 1f : 0.5f, fh.Done ? Ui.Amber : Ui.Accent);
        HudStrip strip = HudStrip.Instance;
        if (strip == null) return;
        if (fh.Done) strip.Toast("THE FIRST HOUR IS DONE  ·  +" + reward.ToString("N0") + " cr", "The Celestial Engine has begun. Its Foundations are next, at the same site.", Ui.Amber, ToastSeconds, true);
        else strip.Toast("GOAL DONE  ·  +" + reward.ToString("N0") + " cr", "Next: " + fh.Current.Title, Ui.Accent, ToastSeconds, true);
    }

    // ------------------------------------------------------------------ the facts

    FirstHourFacts Read(PlayerState state, FleetManager fleet, Ship flown, FirstHour fh)
    {
        double ground = HarvestLog.TotalGround;
        long sales = CargoSale.TotalCredits;
        int jobs = state.Jobs.AcceptedCount, sensors = state.Jobs.MadeOf(PartKind.SensorArray), drills = state.Jobs.MadeOf(PartKind.Drill);
        EngineProject engine = state.Stations.Engine;
        var f = new FirstHourFacts
        {
            ClampLoose = ClampLoose(fleet),
            FlownTowing = (flown.Tether != null && flown.Tether.Latched) || (flown.Beam != null && flown.Beam.HeldBody != null),
            FlownClamping = AnyHolding(),
            FlyingClamp = PartOf(flown, PartKind.MooringClamp) != null,
            RockAtGrinder = RockAtGrinder(),
            GrinderHolding = GrinderHolding(fleet),
            Flown = flownControls,
            AnyFetchOrder = AnyFetchOrder(fleet.Roster),
            AnyAnchored = AnyAnchored(),
            MassGroundDelta = ground - lastGround,
            SalesDelta = sales - lastSales,
            JobsTakenDelta = jobs - lastJobs,
            SensorMade = sensors > lastSensors,
            DrillMade = drills > lastDrills,
            ElectrolysisKnown = state.Blueprints.Top(PartKind.Electrolysis) > 0 || Player.Active.Creative,
            ElectrolysisBuilt = OnShips(fleet, PartKind.Electrolysis, false) > 0,
            SiliconScanned = ScannedFor(Matter.Silicon),
            OxygenHeld = InHolds(Matter.Oxygen),
            HomePlanetKm = HomeKm(flown),
            SurveyDone = engine != null && engine.Done(EngineSection.SurveyCamp),
            SurveyGiven = SurveyGiven(engine),
        };
        lastGround = ground; lastSales = sales; lastJobs = jobs; lastSensors = sensors; lastDrills = drills;
        flownControls = FlightControl.None;
        CountParts(fleet, ref f);
        Facts = f;
        return f;
    }

    // ------------------------------------------------------------------ the controls goal

    /// <summary>A mouse button must be held this long to count: a quick right-click opens a panel instead.</summary>
    const float HeldFor = 0.35f;
    ShipControls keys;
    float lookFor, steerFor;
    FlightControl flownControls;

    /// <summary>Every frame while the controls are the goal: notes which were used, through the ship's own key map, so rebound keys count and keys a window has taken don't.</summary>
    void WatchControls(FirstHour fh)
    {
        if (fh.Done || fh.Current.Kind != FirstHourGoal.Controls) { StopWatching(); return; }
        if (keys == null && (keys = ShipControls.Shared(GameSettings.Controls)) == null) return;
        Vector2 move = keys["Move"].ReadValue<Vector2>();
        float vertical = keys["Vertical"].ReadValue<float>(), roll = keys["Roll"].ReadValue<float>();
        if (move.y > 0.5f) flownControls |= FlightControl.Forward;
        if (move.y < -0.5f) flownControls |= FlightControl.Back;
        if (move.x < -0.5f) flownControls |= FlightControl.Left;
        if (move.x > 0.5f) flownControls |= FlightControl.Right;
        if (vertical > 0.5f) flownControls |= FlightControl.Up;
        if (vertical < -0.5f) flownControls |= FlightControl.Down;
        if (roll > 0.5f) flownControls |= FlightControl.RollLeft;
        if (roll < -0.5f) flownControls |= FlightControl.RollRight;
        bool free = !PartPanels.LookBlocked;
        lookFor = free && keys["LookAround"].IsPressed() ? lookFor + Time.unscaledDeltaTime : 0f;
        steerFor = free && keys["LookHold"].IsPressed() ? steerFor + Time.unscaledDeltaTime : 0f;
        if (lookFor >= HeldFor) flownControls |= FlightControl.Look;
        if (steerFor >= HeldFor) flownControls |= FlightControl.Steer;
    }

    void StopWatching()
    {
        keys?.Dispose();
        keys = null;
        lookFor = steerFor = 0f;
        flownControls = FlightControl.None;
    }

    /// <summary>The Mass handed over for the Survey camp so far (all of it once it stands).</summary>
    public static double SurveyGiven(EngineProject engine)
    {
        if (engine == null) return 0.0;
        double sum = 0.0;
        int needs = EngineRules.Of(EngineSection.SurveyCamp).Needs.Count;
        for (int i = 0; i < needs; i++) sum += engine.Given(EngineSection.SurveyCamp, i);
        return sum;
    }

    /// <summary>Any ship's Sensor Array sent its last scan pulse out for this.</summary>
    static bool ScannedFor(Matter matter)
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
        {
            SensorArray s = all[i] != null && all[i].isActiveAndEnabled ? all[i].Sensor : null;
            if (s != null && s.HasScanned && s.LastScan.Matter == matter) return true;
        }
        return false;
    }

    static bool Charging()
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].isActiveAndEnabled && all[i].Sensor != null && all[i].Sensor.Scanning) return true;
        return false;
    }

    /// <summary>How much of a matter the ships near enough to be simulated hold; docked ships that share one hold are one (the most any hold has).</summary>
    static double InHolds(Matter matter)
    {
        double most = 0.0;
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].isActiveAndEnabled && all[i].Hold != null) most = Math.Max(most, all[i].Hold.Amount(matter));
        return most;
    }

    static bool AnyFetchOrder(FleetRoster roster)
    {
        VesselRecord piloted = roster.Piloted;
        if (piloted != null && piloted.Order.Kind == OrderKind.FetchForGrinder) return true;
        IReadOnlyList<VesselRecord> vessels = roster.Vessels;
        for (int i = 0; i < vessels.Count; i++) if (vessels[i].Order.Kind == OrderKind.FetchForGrinder) return true;
        return false;
    }

    static bool AnyAnchored()
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
        {
            Ship s = all[i];
            if (s != null && s.isActiveAndEnabled && s.Anchor != null && s.Anchor.Anchored) return true;
        }
        return false;
    }

    /// <summary>A ship with mooring clamps that isn't docked to a grinder's group (from the records, whoever flies it).</summary>
    static bool ClampLoose(FleetManager fleet)
    {
        foreach (VesselRecord v in Everyone(fleet.Roster))
            if (v.Design != null && v.Design.Find(PartKind.MooringClamp) != null && !fleet.HasGrinder(v.Id)) return true;
        return false;
    }

    static readonly List<VesselRecord> everyone = new List<VesselRecord>();

    /// <summary>Every ship of the fleet, the flown one first. The list is used again by the next call.</summary>
    static List<VesselRecord> Everyone(FleetRoster roster)
    {
        everyone.Clear();
        if (roster.Piloted != null) everyone.Add(roster.Piloted);
        for (int i = 0; i < roster.Vessels.Count; i++) everyone.Add(roster.Vessels[i]);
        return everyone;
    }

    static bool AnyHolding()
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].isActiveAndEnabled && Holding(all[i])) return true;
        return false;
    }

    /// <summary>How near a grinder a clamped rock must be to count as brought there, in metres from the ship holding it.</summary>
    const float BesideGrinder = 45f;

    static bool RockAtGrinder()
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null || !all[i].isActiveAndEnabled || !Holding(all[i])) continue;
            Vector3 at = all[i].transform.position;
            for (int k = 0; k < all.Count; k++)
            {
                Ship g = all[k];
                if (k == i || g == null || !g.isActiveAndEnabled || PartOf(g, PartKind.Grinder) == null) continue;
                if ((g.transform.position - at).sqrMagnitude <= BesideGrinder * BesideGrinder) return true;
            }
        }
        return false;
    }

    /// <summary>The ship's first built part of a kind, or null.</summary>
    static ShipPart PartOf(Ship s, PartKind kind)
    {
        ShipDesign d = s != null && s.Assembly != null ? s.Assembly.Design : null;
        if (d == null) return null;
        for (int i = 0; i < d.Parts.Count; i++) if (d.Parts[i].Kind == kind && d.Parts[i].Built) return d.Parts[i];
        return null;
    }

    /// <summary>How many of a kind stand on the fleet's ships: built ones, or scaffolds too.</summary>
    static int OnShips(FleetManager fleet, PartKind kind, bool scaffolds)
    {
        int n = 0;
        foreach (VesselRecord v in Everyone(fleet.Roster))
        {
            if (v.Design == null) continue;
            for (int i = 0; i < v.Design.Parts.Count; i++) if (v.Design.Parts[i].Kind == kind && (scaffolds || v.Design.Parts[i].Built)) n++;
        }
        return n;
    }

    /// <summary>Whether a ship near enough to be simulated has the part in its hold, at any tier.</summary>
    static bool InAHold(PartKind kind)
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null || !all[i].isActiveAndEnabled || all[i].Hold == null) continue;
            for (int t = 1; t <= PartDef.Of(kind).MaxTier; t++) if (all[i].Hold.PartCount(new PartType(kind, t)) > 0) return true;
        }
        return false;
    }

    static void CountParts(FleetManager fleet, ref FirstHourFacts f)
    {
        foreach (PartKind k in CouncilGift.Machines)
        {
            if (OnShips(fleet, k, false) > 0) { f.MachinesBuilt++; f.MachinesOwned++; }
            else if (OnShips(fleet, k, true) > 0 || InAHold(k)) f.MachinesOwned++;
        }
        f.SensorsBuilt = OnShips(fleet, PartKind.SensorArray, false);
        f.DrillsBuilt = OnShips(fleet, PartKind.Drill, false);
    }

    static bool Holding(Ship s) => s != null && s.Clamps != null && s.Clamps.HeldBodies > 0;

    /// <summary>
    /// Whether a body is held in the clamps of any ship with a grinder, or of a ship docked with one. Every ship has a Grinder component, fitted or not, so
    /// this asks the fleet, which looks at the parts.
    /// </summary>
    static bool GrinderHolding(FleetManager fleet)
    {
        List<Ship> all = Ship.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].isActiveAndEnabled && Holding(all[i]) && fleet.HasGrinder(all[i].Id)) return true;
        return false;
    }

    /// <summary>The distance in km from the flown ship to the home planet's surface (the planet of the home cell), or -1 until it is known. Worked out in doubles from galactic places.</summary>
    double HomeKm(Ship flown)
    {
        if (!FindHome()) return -1.0;
        GalacticPosition from = WorldOrigin.ToGalactic(flown.transform.position);
        double surface = (home.Position - from).Length - BodyResolution.RadiusOfMass(home.Mass);
        return Math.Max(0.0, surface) / 1000.0;
    }

    /// <summary>Looks up the home planet once a game (Home); false until the galaxy is ready.</summary>
    bool FindHome()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        BigBodyLayout layout = streamer != null && streamer.Initialised ? streamer.BigBodies : null;
        if (layout == null) return false;
        if (homeKnown && homeSeed == layout.Seed) return true;
        homeKnown = layout.HomePlanet(out home);
        homeSeed = layout.Seed;
        return homeKnown;
    }
}
