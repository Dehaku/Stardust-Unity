using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Celestial Engine's site: a round deck on a hollow shaft out of the home planet, on the side that faces the start (EngineRules.SitePosition). It is a Station,
/// so the HUD marks it and the ship docks there as at any other; its business is in EnginePanel. Its sections stand on the deck and grow as they are
/// built (EngineSite.Model.cs). Made and removed by EngineRunner; its place is galactic data.
/// </summary>
public sealed partial class EngineSite : Station
{
    public const string SiteName = "Celestial Engine";
    const float DockMetres = 300f; // far past the deck (SiteLayout.DeckRadius)
    /// <summary>Its colour on the HUD and the map.</summary>
    public static readonly Color Marker = new Color(1f, 0.78f, 0.4f);

    public override StationKind Kind => StationKind.Engine;

    /// <summary>The site's own up, away from the planet.</summary>
    public Vector3 Up => transform.up;

    public static EngineSite Make(GeneratedAsteroid planet, GalacticPosition at)
    {
        Double3 up = EngineRules.SiteUp(planet);
        var go = new GameObject(SiteName);
        go.SetActive(false); // the station registers once it is all set
        go.transform.SetPositionAndRotation(WorldOrigin.ToUnity(at), Quaternion.FromToRotation(Vector3.up, new Vector3((float)up.X, (float)up.Y, (float)up.Z)));
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var site = go.AddComponent<EngineSite>();
        site.SetName(SiteName);
        site.GeneratedId = EngineRules.SiteId;
        site.DockRadius = DockMetres;
        site.SetMarkerColor(Marker);
        site.BuildModel(planet.BoundingRadius, (float)BodyResolution.RadiusOfMass(planet.Mass));
        go.SetActive(true);
        return site;
    }

    /// <summary>Puts it back at its exact place (after an origin shift).</summary>
    public void Place(GalacticPosition at)
    {
        Vector3 exact = WorldOrigin.ToUnity(at);
        transform.position = exact;
        if (TryGetComponent(out Rigidbody rb)) rb.position = exact;
    }

    void Update() { UpdateModel(Time.deltaTime); UpdateGrinder(Time.deltaTime); }

    /// <summary>What the HUD's prompt says while docked here.</summary>
    public void Prompt(Player player, out string main, out string sub)
    {
        EngineProject p = EngineRunner.Project;
        main = "[T]  CELESTIAL ENGINE";
        if (p == null) { sub = null; return; }
        sub = null;
        if (GrinderPrompt(player.Delivery, ref main, ref sub)) return;
        int stage = p.OpenStage;
        double have = 0.0, all = 0.0;
        foreach (EngineSectionDef d in EngineRules.Sections) if (d.Stage == stage) { all += d.Mass; have += d.Mass * p.Progress(d.Section); }
        sub = stage > EngineRules.StageCount ? "Every stage up to the Power core is done"
            : $"Stage {stage}, {EngineRules.StageName(stage)}: {have.ToString("N0", Ui.Culture)} / {all.ToString("N0", Ui.Culture)} Mass. Deposit matter, take contracts";
    }
}
