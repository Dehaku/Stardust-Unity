using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the First Hour in a game: a few times a second it reads what the game knows (FirstHourFacts), lets the plain-logic FirstHour advance, pays and
/// announces each goal it completes, and saves. It also shows the opening story card once, and marks the rock, station, planet or site a goal is about. One object lives for the
/// whole run of the program and only works while the active Player has a First Hour and a ship is flown. Nothing here keeps a world position: the home
/// planet is a galactic place and the marked rock is a body object.
/// </summary>
public sealed class FirstHourRunner : MonoBehaviour
{
    const float Every = 0.25f, Grace = 2f, IntroDelay = 1.5f, SaveEvery = 10f;
    // Small rocks only: Clamp 1 pushes with 150 N, so a heavy rock hardly moves (and a wide one bumps the grinder while docking).
    const float RockMin = 50f, RockMax = 500f, RockRange = 2000f;
    const string IntroTitle = "Our star is dying";
    const string IntroBody =
        "Our sun has begun to fail. The astronomers once gave our world a few generations; now they count in hours. It will redden, swell and flare, and then it will go out.\n\n" +
        "The council has one plan left: build the Celestial Engine, and fly the home planet to a new star.\n\n" +
        "It starts small. A grinder, a clamp ship to feed it, a tug to move them, a field of rocks, and a trade station in sight. Turn rock into credits, credits into ships, and ships into the engine that saves us.";

    static FirstHourRunner instance;
    static readonly PartKind[] partKinds = (PartKind[])Enum.GetValues(typeof(PartKind));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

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
    float readySince = -1f, nextTick, introAt = -1f, lastSaveAt = -100f;
    double lastHarvested, lastGround;
    long lastSales;
    int lastJobs, lastParts;
    double savedCounted;

    long homeSeed;
    bool homeKnown;
    GeneratedAsteroid home;

    void Awake()
    {
        instance = this;
        marker = gameObject.AddComponent<FirstHourMarker>();
    }

    void OnDestroy() { if (instance == this) instance = null; }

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
            introAt = -1f;
            attachedState = null;
            marker.Clear();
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
            lastHarvested = HarvestLog.TotalHarvested; lastGround = HarvestLog.TotalGround; lastSales = CargoSale.TotalCredits; lastJobs = state.Jobs.AcceptedCount; lastParts = state.Jobs.PartsMade;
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
        UpdateMarker(fh, flown);
    }

    void Save(Player player, FirstHour fh, float now)
    {
        player.Save();
        lastSaveAt = now;
        savedCounted = fh.Counted;
    }

    static void Announce(FirstHour fh, int reward)
    {
        HudStrip strip = HudStrip.Instance;
        if (strip == null) return;
        if (fh.Done) strip.Toast("THE FIRST HOUR IS DONE  ·  +" + reward.ToString("N0") + " cr", "The Celestial Engine has begun. Its Foundations are next, at the same site.", Ui.Amber, 8f);
        else strip.Toast("GOAL DONE  ·  +" + reward.ToString("N0") + " cr", fh.Current.Title, Ui.Accent, 6f);
    }

    // ------------------------------------------------------------------ the facts

    FirstHourFacts Read(PlayerState state, FleetManager fleet, Ship flown, FirstHour fh)
    {
        double harvested = HarvestLog.TotalHarvested, ground = HarvestLog.TotalGround;
        long sales = CargoSale.TotalCredits;
        int jobs = state.Jobs.AcceptedCount, parts = state.Jobs.PartsMade;
        EngineProject engine = state.Stations.Engine;
        var f = new FirstHourFacts
        {
            FlownDocked = fleet.IsDocked(fleet.Roster.PilotedId),
            FlownTowing = (flown.Tether != null && flown.Tether.Latched) || (flown.Beam != null && flown.Beam.HeldBody != null),
            FlownClamping = Holding(flown),
            GrinderHolding = GrinderHolding(fleet),
            AnyFetchOrder = AnyFetchOrder(fleet.Roster),
            AnyAnchored = AnyAnchored(),
            MassGroundDelta = ground - lastGround,
            MassHarvestedDelta = harvested - lastHarvested,
            SalesDelta = sales - lastSales,
            JobsTakenDelta = jobs - lastJobs,
            PartsMadeDelta = parts - lastParts,
            BlueprintTiers = BlueprintTiers(state),
            HomePlanetKm = HomeKm(flown),
            SurveyDone = engine != null && engine.Done(EngineSection.SurveyCamp),
            SurveyGiven = SurveyGiven(engine),
        };
        lastHarvested = harvested; lastGround = ground; lastSales = sales; lastJobs = jobs; lastParts = parts;
        return f;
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

    static int BlueprintTiers(PlayerState state)
    {
        int sum = 0;
        foreach (PartKind k in partKinds) sum += state.Blueprints.Top(k);
        return sum;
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

    // ------------------------------------------------------------------ what is marked

    AsteroidBody rock;

    void UpdateMarker(FirstHour fh, Ship flown)
    {
        Goal g = fh.Current;
        if (g == null || fh.Hidden || flown.Body == null) { rock = null; marker.Clear(); return; }
        if (g.Kind != FirstHourGoal.Tow && g.Kind != FirstHourGoal.ClampAtGrinder)
        {
            rock = null;
            MarkPlaceOf(g.Kind);
            return;
        }
        marker.Clear();
        Vector3 at = flown.transform.position;
        if (g.Kind == FirstHourGoal.ClampAtGrinder)
        {
            if (Holding(flown)) { rock = null; marker.Target = null; return; } // it is in the clamps: nothing left to point at
            AsteroidBody towed = flown.Tether != null ? flown.Tether.LatchedBody : null;
            if (towed == null && flown.Beam != null) towed = flown.Beam.HeldBody;
            if (towed != null) { rock = towed; marker.Target = towed; return; } // the rock being brought to the grinder by tractor
        }
        AsteroidBody placed = PlacedRock(fh); // the rock put near the start for this, while it is still what the goal asks for
        if (placed != null && Suits(placed, at)) { rock = placed; marker.Target = placed; return; }
        if (rock != null && Suits(rock, at)) { marker.Target = rock; return; }
        AsteroidBody best = null;
        float bestSq = RockRange * RockRange;
        IReadOnlyList<AsteroidBody> all = AsteroidBody.All;
        for (int i = 0; i < all.Count; i++)
        {
            AsteroidBody b = all[i];
            if (b == null || !Suits(b, at)) continue;
            float d = (b.transform.position - at).sqrMagnitude;
            if (d < bestSq) { bestSq = d; best = b; }
        }
        rock = best;
        marker.Target = best;
    }

    /// <summary>Marks the quest station, the home planet or the engine site for the goals about them, or nothing.</summary>
    void MarkPlaceOf(FirstHourGoal kind)
    {
        EngineRunner engine = EngineRunner.Active;
        if (kind == FirstHourGoal.AcceptJob || kind == FirstHourGoal.BuyBlueprint)
            marker.MarkPlace("Quest station", new GalacticPosition(Long3.Zero, GalaxyRules.QuestStationAt), 0.0);
        else if (kind == FirstHourGoal.SurveyCamp && engine != null && engine.PlanetKnown) marker.MarkPlace("Engine site", engine.SiteAt, 0.0);
        else if (kind == FirstHourGoal.VisitHome && FindHome()) marker.MarkPlace("Home planet", home.Position, BodyResolution.RadiusOfMass(home.Mass));
        else marker.Clear();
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
}
