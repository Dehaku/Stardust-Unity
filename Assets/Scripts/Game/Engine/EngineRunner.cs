using System;
using UnityEngine;

/// <summary>
/// Runs the player's Celestial Engine (EngineProject, ENDGAME.md) while a game is played: makes the site on the home planet when the ship is near,
/// takes it away when it is far, and does what goes on by itself (the council's contracts, and the works in the other partial files). What a finished
/// section gives is handed out here. Added by the asteroid streamer, so no scene needs changing.
/// </summary>
public sealed partial class EngineRunner : MonoBehaviour
{
    const double SpawnRange = 25000.0, DespawnRange = 30000.0;
    const float LookSeconds = 0.5f;

    public static EngineRunner Active { get; private set; }
    public static EngineRunner Ensure(GameObject host) => host.TryGetComponent(out EngineRunner own) ? own : host.AddComponent<EngineRunner>();

    /// <summary>The project of the game being played, or null.</summary>
    public static EngineProject Project
    {
        get
        {
            Player player = Player.Active;
            return player != null && player.State != null ? player.State.Stations.Engine : null;
        }
    }

    /// <summary>Whether a section of the engine is done in the game being played.</summary>
    public static bool Has(EngineSection section) { EngineProject p = Project; return p != null && p.Done(section); }

    /// <summary>The site, while the ship is near enough for it to be there.</summary>
    public EngineSite Site { get; private set; }
    /// <summary>The home planet's data, once the galaxy is known.</summary>
    public GeneratedAsteroid Planet { get; private set; }
    public bool PlanetKnown { get; private set; }
    /// <summary>The middle of the site's deck (when PlanetKnown).</summary>
    public GalacticPosition SiteAt { get; private set; }

    EngineProject listening;
    long seed;
    float nextLook;

    void OnEnable() { Active = this; WorldOrigin.Shifted += OnShifted; }

    void OnDisable()
    {
        WorldOrigin.Shifted -= OnShifted;
        if (Active == this) Active = null;
        Listen(null);
        RemoveSite();
        PlanetKnown = false;
        seed = 0;
    }

    void Update()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        EngineProject project = Project;
        if (streamer == null || !streamer.Initialised || project == null) { RemoveSite(); return; }
        if (seed != streamer.Seed || !PlanetKnown)
        {
            RemoveSite();
            seed = streamer.Seed;
            PlanetKnown = streamer.BigBodies != null && streamer.BigBodies.HomePlanet(out GeneratedAsteroid planet) && Know(planet);
            if (!PlanetKnown) return;
        }
        if (listening != project) Listen(project);
        TickWorks(project, Time.deltaTime);
        NoteVault(project);
        if (Time.unscaledTime < nextLook) return;
        nextLook = Time.unscaledTime + LookSeconds;

        project.TickContracts(seed, StationBook.Now());
        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        double far = GalacticPosition.Distance(WorldOrigin.ToGalactic(focus.position), SiteAt);
        if (Site == null && far < SpawnRange) Site = EngineSite.Make(Planet, SiteAt);
        else if (Site != null && far > DespawnRange) RemoveSite();
    }

    const float WorksSeconds = 0.25f;
    float worksFor;

    /// <summary>The site works wherever the player is, as long as the game runs.</summary>
    void TickWorks(EngineProject project, float dt)
    {
        TickArray(project, dt);
        worksFor += dt;
        if (worksFor < WorksSeconds) return;
        project.StepWorks(worksFor, HasBlueprint);
        worksFor = 0f;
    }

    /// <summary>What the vault held over the last minute, for the rates on its page. Noted whether the page is open or not.</summary>
    public MinuteHistory VaultMinute { get; } = new MinuteHistory(MatterInfo.Count);
    float nextVaultNote;

    void NoteVault(EngineProject project)
    {
        if (Time.time < nextVaultNote || !project.Done(EngineSection.Vault)) return; // game time: nothing moves while the game is paused
        nextVaultNote = Time.time + 1f;
        project.Vault.CopyHeld(VaultMinute.Next());
    }

    static readonly System.Func<PartType, bool> HasBlueprint = part => Player.Active != null && (Player.Active.Creative || Player.Active.State.Blueprints.Has(part));

    static void OnOrderDone(EngineOrder o)
    {
        if (Player.Active != null) Player.Active.Say($"Vault factories: {Ui.Num((float)o.Want)} {o.Name} made");
    }

    bool Know(GeneratedAsteroid planet)
    {
        Planet = planet;
        SiteAt = EngineRules.SitePosition(planet);
        return true;
    }

    void RemoveSite()
    {
        if (Site != null) Destroy(Site.gameObject);
        Site = null;
    }

    /// <summary>The origin moved: the site is a root object and moved with everything, so it only needs its exact place again.</summary>
    void OnShifted(Vector3 delta) { if (Site != null) Site.Place(SiteAt); }

    // ------------------------------------------------------------------ what a finished section gives

    void Listen(EngineProject project)
    {
        if (listening != null) { listening.SectionDone -= OnSectionDone; listening.OrderDone -= OnOrderDone; }
        listening = project;
        VaultMinute.Clear();
        if (project == null) return;
        project.SectionDone += OnSectionDone;
        project.OrderDone += OnOrderDone;
        foreach (EngineSectionDef d in EngineRules.Sections) if (project.Done(d.Section)) GiveBlueprint(d.Section); // again after a load: it never lowers one
    }

    void OnSectionDone(EngineSection section)
    {
        EngineSectionDef d = EngineRules.Of(section);
        GiveBlueprint(section);
        Player player = Player.Active;
        if (player == null) return;
        GameSounds.Interface(GameSounds.EngineSection);
        Juice.Celebrate(1f, Ui.Gold);
        EngineProject p = Project;
        player.Say($"Celestial Engine: the {d.Name} is done. {d.Gives}.");
        if (p != null && p.StagesDone == d.Stage)
            player.Say(d.Stage < EngineRules.StageCount ? $"{EngineRules.StageName(d.Stage)} complete. The next stage opens: {EngineRules.StageName(d.Stage + 1)}." : "The Power core is complete. Only the Ignition is left.");
    }

    static void GiveBlueprint(EngineSection section)
    {
        PartKind? kind = EngineRules.BlueprintOf(section);
        Player player = Player.Active;
        if (kind.HasValue && player != null && player.State != null) player.State.Blueprints.Unlock(kind.Value, PartDef.Of(kind.Value).MaxTier);
    }

    // ------------------------------------------------------------------ handing over

    /// <summary>How much of a matter may leave a store: all of the vault's, and what a ship's hold has above the reserves kept in it (as when selling to a station).</summary>
    public static double MayGive(Player player, IMatterStore from, Matter matter)
    {
        if (from == null) return 0.0;
        double held = from.Amount(matter);
        return from is EngineVault || player == null ? held : Math.Max(0.0, held - player.Reserved(matter));
    }

    /// <summary>Hands matter from a store (the flown ship's hold, or the vault) to the project: takes it out, pays the player and saves. Returns what was done.</summary>
    public static EngineDelivery HandOver(IMatterStore from, Matter matter, double mass)
    {
        Player player = Player.Active;
        EngineProject project = Project;
        if (player == null || project == null || from == null) return default;
        mass = Math.Min(mass, MayGive(player, from, matter));
        double takes = project.Quote(matter, mass).Taken;
        float took = takes > 0.0 ? from.Take(matter, (float)takes) : 0f;
        if (!(took > 0f)) return default;
        EngineDelivery done = project.HandOver(matter, took);
        if (done.Credits > 0) player.State.AddCredits(done.Credits);
        player.Say($"Handed over {Ui.Num(took)} {MatterInfo.DisplayName(matter)}" + (done.Credits > 0 ? $" for {done.Credits.ToString("N0", Ui.Culture)} cr" : ""));
        if (done.ContractFilled) player.Say($"Council contract filled: {MatterInfo.DisplayName(matter)}");
        player.Save();
        return done;
    }
}
