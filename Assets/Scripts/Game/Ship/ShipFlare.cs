using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What a solar flare does to one ship (FlareRules), and the ship's Shield generators (ShieldRules). While a flare blows, the parts that face the sun heat
/// up and the batteries drain, less by whatever stands between the ship and the sun (SunShadow), and not at all for parts inside a raised shield,
/// whichever ship it is on. The shields come up by themselves just before a flare arrives, if they are on, cool and powered. The surge of the Solar
/// generators is ShipPower's and the Scoops' extra is ShipScoops'. Keeps no world position, so an origin shift changes nothing. On every ship, flown or
/// not (added by HeatGenerators).
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipFlare : MonoBehaviour, IPartPanelSource
{
    const float LookSeconds = 0.25f;
    static readonly List<ShipFlare> all = new List<ShipFlare>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    readonly List<ShipPart> shields = new List<ShipPart>(), batteries = new List<ShipPart>();
    /// <summary>The shields that are up now, by part id, and how far up each is drawn (0 to 1).</summary>
    readonly HashSet<int> up = new HashSet<int>();
    readonly Dictionary<int, float> shown = new Dictionary<int, float>();
    /// <summary>The parts taking heat from the flare: how much area each turns to the sun, as of the last look.</summary>
    readonly List<(ShipPart Part, float Area)> hit = new List<(ShipPart, float)>();
    ShipAssembly assembly;
    Ship vessel;
    ShipHeat heat;
    ShipPower power;
    float lookIn, drainable;
    bool scanned;

    /// <summary>How much of the flare gets past planets, moons and rocks to this ship, 0 to 1 (while one is near or blowing).</summary>
    public float Open { get; private set; } = 1f;
    /// <summary>The share of the ship's parts inside a raised shield.</summary>
    public float Shielded { get; private set; }
    /// <summary>The ship has a Shield generator that can work.</summary>
    public bool HasShield { get { foreach (ShipPart p in shields) if (Ready(p)) return true; return false; } }

    void Awake() { assembly = GetComponent<ShipAssembly>(); vessel = GetComponent<Ship>(); heat = GetComponent<ShipHeat>(); power = GetComponent<ShipPower>(); }
    void OnEnable() { all.Add(this); if (assembly != null) { assembly.Changed += Rescan; Rescan(); } }
    void OnDisable() { all.Remove(this); up.Clear(); if (assembly != null) assembly.Changed -= Rescan; }

    void Rescan()
    {
        shields.Clear(); batteries.Clear(); hit.Clear(); up.Clear();
        lookIn = 0f;
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            if (p.Kind == PartKind.ShieldGenerator) shields.Add(p);
            else if (p.Kind == PartKind.Battery) batteries.Add(p);
        }
    }

    bool Ready(ShipPart p) => (vessel == null || vessel.IsOn(p)) && (assembly.Heat == null || !assembly.Heat.IsShutdown(p));

    void FixedUpdate()
    {
        if (assembly == null || assembly.Design == null) return;
        SunClock clock = SunRunner.Known ? SunRunner.Clock : null;
        if (clock == null || !clock.HasFlare || clock.FlareIn > FlareRules.WarningSeconds) { Idle(); return; }
        GalacticPosition at = WorldOrigin.ToGalactic(transform.position);
        float reach = FlareRules.Reach(GalacticPosition.Distance(at, SunRunner.Home.Centre));
        if (clock.FlareStrength * reach < 0.05f) { Idle(); return; }

        RaiseShields(clock);
        lookIn -= Time.fixedDeltaTime;
        if (lookIn <= 0f) { lookIn = LookSeconds; Look(at); }

        float harm = FlareRules.Harm(clock.FlareLevel, clock.FlareStrength) * reach * Open;
        if (Away()) harm *= FlareRules.AwayShare;
        if (harm <= 0f) return;
        float dt = Time.fixedDeltaTime;
        if (heat != null && heat.Thermal != null)
            foreach ((ShipPart part, float area) in hit) heat.Thermal.AddHeat(part, area * FlareRules.HeatKWPerSquareMetre * harm * dt);
        if (drainable > 0f && power != null)
        {
            float drain = Mathf.Min(drainable * FlareRules.DrainPerSecond * harm * dt, power.Stored - power.Capacity * FlareRules.DrainLeaves);
            if (drain > 0f) power.TrySpend(drain);
        }
    }

    void Idle()
    {
        if (scanned || up.Count > 0) { scanned = false; up.Clear(); hit.Clear(); drainable = 0f; Open = 1f; Shielded = 0f; lookIn = 0f; }
    }

    /// <summary>One of the player's ships with no one near it.</summary>
    bool Away()
    {
        Ship flown = Pilot.Ship;
        return flown != null && flown != vessel && Vector3.Distance(flown.transform.position, transform.position) > FlareRules.AwayMetres;
    }

    void RaiseShields(SunClock clock)
    {
        if (shields.Count == 0) return;
        bool wanted = clock.FlareIn <= ShieldRules.ReadySeconds && clock.FlareStrength >= FlareRules.HarmlessBelow;
        foreach (ShipPart p in shields)
        {
            bool on = wanted && Ready(p) && (power == null || power.Draw(PowerUser.Shields, p.Id, p.PowerUse));
            if (on) { up.Add(p.Id); assembly.Heat?.Produce(p, PartHeat.WorkKW(p)); } else up.Remove(p.Id);
        }
    }

    /// <summary>Looks at what stands in the way, which way the sun is and which parts no shield covers.</summary>
    void Look(GalacticPosition at)
    {
        scanned = true;
        Star sun = SunRunner.Home;
        Open = 1f - SunShadow.Sheltered(at, sun, vessel != null ? vessel.Radius : 1f);
        hit.Clear();
        drainable = 0f;
        Vector3 toward = WorldOrigin.ToVector3((sun.Centre - at).Normalized);
        Vec3 local = (Quaternion.Inverse(transform.rotation) * toward).ToVec3();
        int parts = 0, covered = 0;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            parts++;
            if (Covered(transform.TransformPoint(p.Center.ToVector3()))) { covered++; continue; }
            if (p.Kind == PartKind.Battery) drainable += p.EnergyCapacity;
            float area = EnvelopeRules.SunCoupling(assembly.Design, p, local) / EnvelopeRules.SunKWPerCPerSquareMetre;
            if (area > 0.01f) hit.Add((p, area));
        }
        Shielded = parts > 0 ? covered / (float)parts : 0f;
    }

    /// <summary>Whether a raised shield, on any ship, covers a place.</summary>
    static bool Covered(Vector3 world)
    {
        foreach (ShipFlare f in all)
        {
            if (f.up.Count == 0) continue;
            foreach (ShipPart s in f.shields)
            {
                if (!f.up.Contains(s.Id)) continue;
                float range = ShieldRules.Range(s.Tier);
                if ((f.transform.TransformPoint(s.Center.ToVector3()) - world).sqrMagnitude <= range * range) return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ the look

    static Material bubble;
    static Mesh sphere;
    static MaterialPropertyBlock block;
    static readonly int StrengthId = Shader.PropertyToID("_Strength");

    void LateUpdate()
    {
        if (shields.Count == 0) return;
        foreach (ShipPart p in shields)
        {
            shown.TryGetValue(p.Id, out float s);
            float target = up.Contains(p.Id) ? 1f : 0f;
            if (s <= 0f && target <= 0f) continue;
            s = Mathf.MoveTowards(s, target, Time.deltaTime * 1.5f);
            shown[p.Id] = s;
            assembly.ViewOf(p)?.SetFlame(s);
            if (s <= 0f) continue;
            if (bubble == null) bubble = SunView.LoadMaterial("Sun/ShieldBubble", "Stardust/ShieldBubble");
            if (sphere == null) sphere = SunView.MakeSphere(48, 24);
            if (bubble == null) return;
            block ??= new MaterialPropertyBlock();
            block.SetFloat(StrengthId, s * (0.45f + 0.8f * Mathf.Clamp01(SunRunner.FlareLevel)));
            var parameters = new RenderParams(bubble) { matProps = block, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
            Vector3 at = transform.TransformPoint(p.Center.ToVector3());
            Graphics.RenderMesh(parameters, sphere, 0, Matrix4x4.TRS(at, transform.rotation, Vector3.one * (ShieldRules.Range(p.Tier) * Mathf.SmoothStep(0.3f, 1f, s))));
        }
    }

    // ------------------------------------------------------------------ the part panel

    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.ShieldGenerator) return;
        panel.Section("Shield generator");
        panel.Readout("State", () => !part.Built ? "Not built yet" : vessel != null && !vessel.IsOn(part) ? "Off" : assembly.Heat != null && assembly.Heat.IsShutdown(part) ? "<color=#FF6A5A>Shut down: too hot</color>"
            : up.Contains(part.Id) ? "<color=#7FE0FF>Shield up</color>" : SunRunner.Clock != null && SunRunner.Clock.Striking && scanned && SunRunner.Clock.FlareStrength >= FlareRules.HarmlessBelow ? "<color=#FF6A5A>No power</color>" : "Ready: comes up by itself for a flare");
        panel.Readout("Covers", () => PartFacts.Num(ShieldRules.Range(part.Tier)) + " m around it, other ships too");
    }
}
