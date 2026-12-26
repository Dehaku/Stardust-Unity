using System;
using UnityEngine;

/// <summary>
/// Runs the dying home star in a game (DyingSun, SunClock): lets it age with play time, puts the star as it is now in the galaxy
/// (StarLayout.HomeOverride, so its light, heat, scooping, the map and the HUD all follow), freezes the home planet over as the light goes, and tells the
/// player of each stage and each flare. What a flare does to a ship is ShipFlare's. Only directions and galactic positions are kept, so an origin shift
/// changes nothing. Added by the asteroid streamer, so no scene needs changing.
/// </summary>
[DefaultExecutionOrder(-60)]
public sealed class SunRunner : MonoBehaviour
{
    public static SunRunner Active { get; private set; }
    public static SunRunner Ensure(GameObject host) => host.TryGetComponent(out SunRunner own) ? own : host.AddComponent<SunRunner>();

    /// <summary>Debug (Settings): how many times faster than play time it ages. Never saved.</summary>
    public static float AgeRate = 1f;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { AgeRate = 1f; Active = null; }

    /// <summary>The sun's clock in the game being played, or null.</summary>
    public static SunClock Clock => Player.Active != null && Player.Active.State != null ? Player.Active.State.Sun : null;
    /// <summary>How the home star is now (Known: a game is running and it has been worked out).</summary>
    public static SunLook Look => Active != null ? Active.look : default;
    public static bool Known => Active != null && Active.known;
    /// <summary>The id of the home star, or 0.</summary>
    public static long HomeId => Known ? Active.healthy.Id : 0;
    public static bool IsHome(Star star) => star != null && star.Id == HomeId;
    /// <summary>The home star's light now against the healthy one's (1 for any other star).</summary>
    public static float LightShare(Star star) => IsHome(star) ? (float)Active.look.Light : 1f;
    /// <summary>The flare's strength now at a place, as far as distance goes (0 with none): SunShadow says what shelters it.</summary>
    public static float FlareAt(GalacticPosition at) => Known ? Active.level * FlareRules.Reach(GalacticPosition.Distance(at, Active.healthy.Centre)) : 0f;
    /// <summary>The flare's level now, near the sun.</summary>
    public static float FlareLevel => Known ? Active.level : 0f;
    /// <summary>How brightly the flare shows now near the sun (looks only: a harmless one shows clearly), and how big its eruption is, which starts with the warning.</summary>
    public static float FlareSight => Known && Clock != null ? Clock.FlareSight : 0f;
    public static float Eruption => Known && Clock != null ? Clock.Eruption : 0f;
    /// <summary>The coming or blowing flare is strong enough here to matter, and no other star is closer (in another system nothing is said of it: the user, 2026-12-25).</summary>
    public static bool FlareMatters(GalacticPosition at) =>
        Known && Clock != null && (Clock.Warning || Clock.Striking) && Clock.FlareStrength * FlareRules.Reach(GalacticPosition.Distance(at, Active.healthy.Centre)) >= 0.05f
        && IsHome(Active.layout.Nearest(at));
    /// <summary>The home star as the galaxy has it now.</summary>
    public static Star Home => Known ? Active.now : null;

    static readonly int FrostId = Shader.PropertyToID("_BodyFrost"), FrostAmountId = Shader.PropertyToID("_BodyFrostAmount");

    SunLook look;
    bool known;
    Star healthy, now;
    StarLayout layout;
    double nearest;
    float level;
    GeneratedAsteroid planet;
    bool planetKnown;
    double planetRadius;
    BodyId planetId;
    float cardAt = -1f;
    int cardStage;

    /// <summary>0 to 1: how far the home planet has frozen over.</summary>
    public static float Frost => Known ? Mathf.Clamp01((1f - (float)Active.look.Light) / 0.6f) : 0f;
    /// <summary>The home planet's id, for its look from far away.</summary>
    public static bool IsHomePlanet(BodyId id) => Known && Active.planetKnown && Active.planetId.Equals(id);

    void OnEnable() { Active = this; }

    void OnDisable()
    {
        Clear();
        if (Active == this) Active = null;
    }

    void Clear()
    {
        if (layout != null) layout.HomeOverride = null;
        layout = null;
        known = planetKnown = false;
        level = 0f;
        cardAt = -1f;
        Shader.SetGlobalFloat(FrostAmountId, 0f);
    }

    void Update()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        SunClock clock = Clock;
        StarLayout stars = Envelopes.Stars;
        if (streamer == null || !streamer.Initialised || clock == null || stars == null) { if (known) Clear(); return; }
        if (stars != layout) Meet(stars, streamer);

        // The debug clock's switches show in Creative mode only, so a sun left held or sped up goes back to normal with it.
        if ((clock.Paused || AgeRate != 1f) && Player.Active != null && !Player.Active.Creative) { clock.Paused = false; AgeRate = 1f; }

        SunNews news = clock.Advance(Time.deltaTime, streamer.Seed, AgeRate);
        SunLook was = look;
        look = DyingSun.LookAt(clock.Age, healthy.Radius, nearest);
        level = clock.FlareLevel;
        if (now == null || Moved(was, look)) { now = DyingSun.Make(healthy, look, nearest); layout.HomeOverride = now; }
        else look = was; // the galaxy has this one: nothing to see has changed since
        known = true;

        if (EngineRunner.Project != null) EngineRunner.Project.SunStage = clock.Stage;
        ShowFrost();
        Tell(news, clock);
    }

    /// <summary>A galaxy just met: its healthy star, and how near home comes to it.</summary>
    void Meet(StarLayout stars, AsteroidStreamer streamer)
    {
        Clear();
        layout = stars;
        stars.HomeOverride = null;
        healthy = stars.InCell(Long3.Zero);
        now = null;
        nearest = GalacticPosition.Distance(healthy.Centre, GalacticPosition.Zero) - 500.0;
        planetKnown = streamer.BigBodies != null && streamer.BigBodies.HomePlanet(out planet);
        if (!planetKnown) return;
        planetId = planet.Id;
        planetRadius = BodyResolution.RadiusOfMass(planet.Mass);
        nearest = Math.Min(nearest, GalacticPosition.Distance(healthy.Centre, planet.Position) - planetRadius);
    }

    static bool Moved(SunLook a, SunLook b) =>
        a.Stage != b.Stage || a.Collapsed != b.Collapsed || !ReferenceEquals(a.Name, b.Name) || Math.Abs(a.Radius - b.Radius) > 1.0 || Math.Abs(a.Light - b.Light) > 0.0005
        || Math.Abs(a.Flash - b.Flash) > 0.001f || Math.Abs(a.G - b.G) > 0.001f || Math.Abs(a.Flicker - b.Flicker) > 0.001f;

    /// <summary>Tells the body shader where the home planet is this frame, so its ground goes white (AsteroidOre.shader).</summary>
    void ShowFrost()
    {
        float frost = planetKnown ? Frost : 0f;
        Shader.SetGlobalFloat(FrostAmountId, frost);
        if (frost <= 0f) return;
        Vector3 at = WorldOrigin.ToUnity(planet.Position);
        Shader.SetGlobalVector(FrostId, new Vector4(at.x, at.y, at.z, (float)planetRadius * 1.25f));
    }

    // ------------------------------------------------------------------ what the player is told

    static readonly string[] headlines =
    {
        "", "THE SUN IS FLICKERING", "THE SUN IS TURNING ORANGE", "THE SUN IS SWELLING", "THE SUN IS A RED GIANT", "THE SUN HAS AN HOUR LEFT", "THE SUN IS COLLAPSING",
    };
    static readonly string[] details =
    {
        "", "The council: our world is growing colder. Expect solar flares.", "The council: the first ice is forming. The engine needs all you can bring.",
        "The council: a third of the light is gone. Contracts pay more from today.", "The council: the seas are freezing. Hurry.",
        "The council: this is its last stage. Shelter everything you can.", "Get behind a planet or raise a shield: its last blast is on the way.",
    };
    const string FirstTitle = "The sun is flickering";
    const string FirstBody =
        "The council writes: it has begun. The sun is dimming faster than anyone feared, about a stage every hour. It will swell, turn red, and in the end it will collapse.\n\n" +
        "Solar generators near home will make less and less. Look to fission, fusion or heat for power.\n\n" +
        "It will also flare. You will have a minute's warning. A flare heats every part that faces the sun and drains batteries: get behind a planet, a moon or a big rock, or switch on a Shield generator. " +
        "Nothing is lost for good, and a brave ship with solar generators or Scoops can profit from one.";
    const string LastTitle = "The sun is gone";
    const string LastBody =
        "Where our sun was there is a neutron star, smaller than a moon. It gives almost no light, and our world is under ice.\n\n" +
        "The council writes: we are alive, under the ice, on the engine's heat and what you bring. The Celestial Engine is the only way left. Finish it, and take us to a new star.\n\n" +
        "The dead star has one gift: Scoops gather Neutronium near it. It burns ten times as long as Uranium in a Fission generator.";

    void Tell(SunNews news, SunClock clock)
    {
        GalacticPosition here = Pilot.Ship != null ? WorldOrigin.ToGalactic(Pilot.Ship.transform.position) : GalacticPosition.Zero;
        HudStrip strip = HudStrip.Instance;
        if ((news & SunNews.Stage) != 0 && clock.Stage < headlines.Length)
        {
            GameSounds.Interface(GameSounds.SunStage);
            Juice.SunStage(clock.Stage);
            if (strip != null) strip.Toast(headlines[clock.Stage], details[clock.Stage], clock.Stage >= 4 ? new Color(1f, 0.45f, 0.35f) : Ui.Amber, 12f);
            if (clock.Stage == 1) { cardStage = 1; cardAt = Time.unscaledTime + 4f; }
            if (Player.Active != null) Player.Active.Save();
        }
        if ((news & SunNews.Collapsed) != 0) { cardStage = DyingSun.CollapseStage; cardAt = Time.unscaledTime + 45f; if (Player.Active != null) Player.Active.Save(); }
        if ((news & SunNews.FlareWarning) != 0 && FlareMatters(here) && strip != null)
        {
            bool harmless = clock.FlareStrength < FlareRules.HarmlessBelow;
            GameSounds.Interface(GameSounds.FlareWarning, harmless ? 0.5f : 1f, harmless ? 3f : 7f);
            strip.Toast("SOLAR FLARE IN " + Mathf.CeilToInt((float)clock.FlareIn) + " SECONDS", harmless ? "A harmless one. Look at the sun to watch it erupt" :
                        "A " + FlareRules.Word(clock.FlareStrength) + " one: get behind a planet, a moon or a big rock, or have a Shield generator on", harmless ? Ui.Accent : Ui.Amber, 10f);
        }
        if ((news & SunNews.FlareStrikes) != 0 && FlareMatters(here))
        {
            float power = Mathf.Clamp01((float)clock.FlareStrength);
            GameSounds.Interface(GameSounds.FlareStrike, Mathf.Lerp(0.4f, 1f, power));
            Juice.FlareStrikes(power);
        }
        // The letters wait for a moment with nothing else up, and for a flare to pass.
        if (cardAt < 0f || Time.unscaledTime < cardAt || StoryCard.IsOpen || ConfirmDialog.IsOpen || Pilot.Ship == null || clock.Warning || clock.Striking) return;
        cardAt = -1f;
        StoryCard.Show(cardStage == 1 ? FirstTitle : LastTitle, cardStage == 1 ? FirstBody : LastBody, "Carry on", null);
    }
}
