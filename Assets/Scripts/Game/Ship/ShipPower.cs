using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The ship's electricity (PARTS.md): batteries store it, solar and thermal generators make it, and the gyroscopes, the tractor, the grinder, the
/// drills and everything else use it. Since milestone 18 step 3 the batteries' charge lives in each battery's part state and the electricity itself
/// in the ship's network (ShipNet.Power, a PowerNetwork run by ShipNetworkHub): a ship alone, or ships docked together with crossfeed on. This component
/// is the ship's way in: it measures what this ship's generators make (solar re-measured at 10 Hz, thermal every step) and gives the users their
/// Draw calls, each under a requester id of its own (this ship, and a part where the user works per part), so two drills on a ship each get their own
/// answer. The read-outs (Stored, Capacity, Generation, Consumption, Demand) are the NETWORK's.
///
/// A solar generator makes its full output x its exposure to the star x the cosine of the angle between its face and the star (ShipExposure), where
/// the star is the scene's sun, the direction toward the directional light. That depends on how the ship is turned, so the panels are measured again
/// a few times a second and whenever the parts change. The grinder draws 100 kW while it harvests (Grinder.Powered), makes heat and stops while its
/// part is shut down for being too hot, like a solar generator or a battery. Runs on every ship, piloted or not, docked or not. Put it on the ship root.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ShipPower : MonoBehaviour, IPowerRequester, IPartPanelSource
{
    /// <summary>A requester id from a ship and a part (ids are unique within a network across the ships in it). Part ids start at 0; the ship-wide ids are the top of the range.</summary>
    public static int RequesterId(int shipId, int partId) => unchecked(shipId * 65536 + (partId & 0xFFFF));
    /// <summary>The ship-wide requester ids of the systems that ask for the ship as a whole.</summary>
    public const int WholeShip = 0xFFFF, ChipTowId = 0xFFFE, DampenerId = 0xFFFD, ArmId = 0xFFFC;

    [Header("Star")]
    [Tooltip("The light the ship's solar generators look toward. Empty: the scene's sun (Lighting settings), or any directional light.")]
    [SerializeField] Light sun;
    [Tooltip("The direction toward the star in the world, when the scene has no directional light.")]
    [SerializeField] Vector3 fallbackStarDirection = new Vector3(0.5f, 0.6f, -0.6f);
    [Tooltip("How many times a second the solar generators' exposure is measured again, while the ship turns.")]
    [SerializeField, Range(1f, 30f)] float exposureRate = 10f;

    readonly List<ShipPart> panels = new List<ShipPart>();
    readonly List<ShipPart> thermals = new List<ShipPart>();
    readonly Dictionary<int, float> thermalByPart = new Dictionary<int, float>();
    float solarKW, thermalKW, thermalMax;
    float starCheckTimer, lightMultiplier = 1f;
    Vector3 toStar;
    bool haveStar;
    ShipAssembly assembly;
    Ship ship;
    ShipPart grinderPart;
    Grinder grinder;
    float exposureTimer;
    bool dirty = true;
    float exposureSum, solarMax;

    /// <summary>The ship's network's electricity (null while the ship has no network yet).</summary>
    public PowerNetwork Network { get { ShipNet n = ship != null ? ship.Net : null; return n != null ? n.Power : null; } }
    /// <summary>How many ships share this ship's network (1: it is alone).</summary>
    public int NetworkShips { get { ShipNet n = ship != null ? ship.Net : null; return n != null ? n.Ships.Count : 1; } }

    /// <summary>What the network's batteries hold, in kJ.</summary>
    public float Stored { get { PowerNetwork n = Network; return n != null ? n.Stored : 0f; } }
    /// <summary>What the network's batteries hold at most, in kJ.</summary>
    public float Capacity { get { PowerNetwork n = Network; return n != null ? n.Capacity : 0f; } }
    /// <summary>0 to 1: how full the batteries are.</summary>
    public float Fraction { get { PowerNetwork n = Network; return n != null ? n.Fraction : 0f; } }
    /// <summary>What the network's generators make now, in kW (this ship's own: OwnGeneration).</summary>
    public float Generation { get { PowerNetwork n = Network; return n != null ? n.Generation : OwnGeneration; } }
    /// <summary>What this ship's own generators make now, in kW.</summary>
    public float OwnGeneration => solarKW + thermalKW;
    /// <summary>What the Thermal generators make now, in kW of electricity (they need heat in their part).</summary>
    public float ThermalKW => thermalKW;
    /// <summary>What the Thermal generators would make at their caps, in kW.</summary>
    public float ThermalMax => thermalMax;
    /// <summary>The ship's Thermal generators.</summary>
    public int ThermalGenerators => thermals.Count;
    /// <summary>What the network's users drew in the last physics step, in kW.</summary>
    public float Consumption { get { PowerNetwork n = Network; return n != null ? n.Consumption : 0f; } }
    /// <summary>What the network's users asked for in the last physics step, in kW (more than Consumption while some are refused).</summary>
    public float Demand { get { PowerNetwork n = Network; return n != null ? n.Demand : 0f; } }
    /// <summary>What the solar generators would make at full exposure facing the star, in kW.</summary>
    public float SolarMax => solarMax;
    /// <summary>0 to 1: the share of the panels' rays that get out toward the star (average over the panels; 0 with none).</summary>
    public float SolarExposure => panels.Count > 0 ? exposureSum / panels.Count : 0f;
    /// <summary>0 to 1: what the panels make now as a share of their full output (exposure and angle together).</summary>
    public float SolarFraction => solarMax > 0f ? Mathf.Clamp01(solarKW / solarMax) : 0f;
    /// <summary>The ship's solar generators.</summary>
    public int SolarPanels => panels.Count;

    int ShipId => ship != null ? ship.Id : 0;
    int MinId => RequesterId(ShipId, 0);
    int MaxId => RequesterId(ShipId, 0xFFFF);

    /// <summary>What a user of THIS ship did in the last physics step: off (idle), on, or refused for lack of power.</summary>
    public PowerState StateOf(PowerUser user) { PowerNetwork n = Network; return n != null ? n.StateOfIds(user, MinId, MaxId) : PowerState.Idle; }
    /// <summary>What a user of this ship asked for in the last physics step, in kW.</summary>
    public float AskedBy(PowerUser user) { PowerNetwork n = Network; return n != null ? n.AskedByIds(user, MinId, MaxId) : 0f; }
    /// <summary>What one requester of this ship did in the last step.</summary>
    public PowerState StateOf(PowerUser user, int partId) { PowerNetwork n = Network; return n != null ? n.StateOf(user, RequesterId(ShipId, partId)) : PowerState.Idle; }

    /// <summary>Asks for kW this physics step for the ship as a whole: true if the user is powered. With no network yet it is: true.</summary>
    public bool Draw(PowerUser user, float kW) => Draw(user, WholeShip, kW);

    /// <summary>Asks for kW this physics step as one part (or one system) of this ship: it is granted or refused on its own. True: powered.</summary>
    public bool Draw(PowerUser user, int partId, float kW)
    {
        PowerNetwork n = Network;
        return n == null || n.Draw(user, RequesterId(ShipId, partId), kW);
    }

    /// <summary>Takes a lump of energy from the network's batteries (a Transport bay launch). False, and nothing taken, when they hold less.</summary>
    public bool TrySpend(float kJ)
    {
        PowerNetwork n = Network;
        return n == null || n.TrySpend(kJ);
    }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        ship = GetComponent<Ship>();
        grinder = GetComponent<Grinder>();
    }

    void OnEnable()
    {
        if (assembly == null) return;
        assembly.Power = this;
        assembly.Changed += OnPartsChanged;
        OnPartsChanged();
    }

    void OnDisable()
    {
        if (assembly == null) return;
        assembly.Changed -= OnPartsChanged;
        if (assembly.Power == (IPowerSource)this) assembly.Power = null;
    }

    void OnPartsChanged()
    {
        panels.Clear();
        thermals.Clear();
        thermalByPart.Clear();
        ShipStats stats = assembly.Stats;
        if (stats == null) return;
        grinderPart = assembly.Design.Find(PartKind.Grinder);
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            if (p.Kind == PartKind.SolarGenerator) panels.Add(p);
            else if (p.Kind == PartKind.ThermalGenerator) thermals.Add(p);
        }
        solarMax = stats.SolarOutput;
        thermalMax = stats.ThermalOutput;
        dirty = true;
    }

    bool IsShutdown(ShipPart part) => assembly.Heat != null && assembly.Heat.IsShutdown(part);
    bool IsOn(ShipPart part) => ship == null || ship.IsOn(part);

    /// <summary>How many times their usual output the Solar generators make here: 1 in open space, more near a star (BodyEnvelope.SolarMultiplier).</summary>
    public float LightMultiplier { get { CheckStar(); return lightMultiplier; } }

    /// <summary>Finds the nearest star a few times a second: the way to it and how bright it is here (galactic doubles, so far stars are exact).</summary>
    void CheckStar()
    {
        if (Time.time < starCheckTimer) return;
        starCheckTimer = Time.time + 0.25f;
        GalacticPosition at = WorldOrigin.ToGalactic(transform.position);
        Star star = Envelopes.NearestStar(at);
        haveStar = star != null;
        if (!haveStar) { lightMultiplier = 1f; return; }
        Double3 d = (star.Centre - at).Normalized;
        toStar = new Vector3((float)d.X, (float)d.Y, (float)d.Z);
        lightMultiplier = (float)star.Envelope.SolarMultiplier(star.AsBody.Altitude(at));
    }

    /// <summary>The direction toward the star in the world: toward the nearest star, else the sun light (no galaxy yet: a test scene).</summary>
    Vector3 StarDirection()
    {
        CheckStar();
        if (haveStar) return toStar;
        if (sun == null) sun = RenderSettings.sun;
        if (sun == null)
        {
            foreach (Light l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
        }
        return sun != null ? -sun.transform.forward : fallbackStarDirection.normalized;
    }

    /// <summary>Measures every panel's exposure to the star from the ship's present turn and adds up what they make.</summary>
    void MeasureSolar()
    {
        Vec3 star = (Quaternion.Inverse(transform.rotation) * StarDirection()).ToVec3();
        float output = 0f;
        exposureSum = 0f;
        foreach (ShipPart p in panels)
        {
            if (!IsShutdown(p) && IsOn(p)) output += ShipExposure.SolarOutput(assembly.Design, p, star) * lightMultiplier; // an Off panel makes nothing
            exposureSum += ShipExposure.Star(assembly.Design, p, star);
        }
        solarKW = output;
    }

    // ------------------------------------------------------------------ part panels (battery, solar generator, thermal generator)

    /// <summary>What one Solar generator makes now, in kW (0 while it is a scaffold or shut down for heat).</summary>
    public float SolarKWOf(ShipPart part)
    {
        if (part == null || !part.Built || IsShutdown(part) || !IsOn(part) || assembly.Design == null) return 0f;
        Vec3 star = (Quaternion.Inverse(transform.rotation) * StarDirection()).ToVec3();
        return ShipExposure.SolarOutput(assembly.Design, part, star) * lightMultiplier;
    }

    /// <summary>How squarely one Solar generator faces the star now, 0 to 1 (clear of anything shading it).</summary>
    public float SolarExposureOf(ShipPart part)
    {
        if (part == null || !part.Built || assembly.Design == null) return 0f;
        Vec3 star = (Quaternion.Inverse(transform.rotation) * StarDirection()).ToVec3();
        return ShipExposure.Star(assembly.Design, part, star);
    }

    /// <summary>What one Thermal generator makes now, in kW of electricity (as of the last physics step).</summary>
    public float ThermalKWOf(ShipPart part) => part != null && thermalByPart.TryGetValue(part.Id, out float kw) ? kw : 0f;

    /// <summary>This battery's charge in kJ (a battery whose charge was never set will be filled when the network first sees it).</summary>
    float ChargeOf(ShipPart part)
    {
        if (ship == null || ship.Record == null || !ship.Record.Parts.TryGet(PartKey.Of(part), out PartState s)) return 0f;
        return s.ChargeKJ < 0f ? part.EnergyCapacity : s.ChargeKJ;
    }

    string BatteryNetworkText(ShipPart part)
    {
        if (!part.Built) return "-";
        if (ship.Record == null || !ship.Record.Parts.TryGet(PartKey.Of(part), out PartState s)) return "-";
        if (!s.On) return "<color=#FFB45A>isolated (off)</color>";
        if (IsShutdown(part)) return "<color=#FFB45A>isolated (shut down)</color>";
        return NetworkShips > 1 ? "in network (" + NetworkShips + " ships)" : "in network";
    }

    public void Describe(ShipPart part, PartPanel panel)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        switch (part.Kind)
        {
            case PartKind.Battery:
                panel.Section("Battery");
                panel.Readout("Charge", () => part.Built ? PanelText.Charge(ChargeOf(part), part.EnergyCapacity) : "Not built yet");
                panel.Readout("Network", () => BatteryNetworkText(part));
                break;
            case PartKind.SolarGenerator:
                panel.Section("Solar generator");
                panel.Readout("Output", () => part.Built ? SolarKWOf(part).ToString("0.0", culture) + " kW  <size=80%><color=#7B8794>of " + part.PowerOutput.ToString("0.0", culture) + "</color></size>" : "Not built yet");
                panel.Readout("Facing the star", () => part.Built ? Mathf.RoundToInt(SolarExposureOf(part) * 100f) + "%" : "-");
                panel.Readout("Starlight", () => "x" + LightMultiplier.ToString("0.0", culture) + (LightMultiplier > 1.05f ? "  <size=80%><color=#7B8794>near a star</color></size>" : ""));
                break;
            case PartKind.ThermalGenerator:
                panel.Section("Thermal generator");
                panel.Readout("Output", () => part.Built ? ThermalKWOf(part).ToString("0.0", culture) + " kW  <size=80%><color=#7B8794>of " + (ThermalRules.GenCapKW * part.OutputScale * ThermalRules.ConversionEfficiency).ToString("0.0", culture) + "</color></size>" : "Not built yet");
                break;
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Power.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (assembly == null || assembly.Stats == null) return;
        float dt = Time.fixedDeltaTime;

        exposureTimer -= dt;
        if (dirty || exposureTimer <= 0f)
        {
            dirty = false;
            exposureTimer = 1f / exposureRate;
            MeasureSolar();
        }

        // The grinder draws while it is harvesting (Grinder.Working: Mass taken in the last moment), and works only when the power says so and its
        // part isn't too hot. It makes heat while it works. Unpowered it harvests nothing, so it keeps asking for as long as it did.
        if (grinder != null)
        {
            bool on = grinderPart == null || IsOn(grinderPart);
            grinder.SwitchedOn = on; // an Off grinder harvests nothing, draws nothing and makes no heat
            bool wants = on && grinder.Working;
            bool hot = wants && grinderPart != null && IsShutdown(grinderPart);
            float kw = grinderPart != null ? grinderPart.PowerUse : PartDef.Of(PartKind.Grinder).PowerUse;
            grinder.Powered = on && (!wants || (!hot && Draw(PowerUser.Grinder, grinderPart != null ? grinderPart.Id : WholeShip, kw)));
            if (wants && grinder.Powered && grinderPart != null) assembly.Heat?.Produce(grinderPart, PartHeat.WorkKW(grinderPart));
        }

        MakeThermal(dt);
        // The network's step (ShipNetworkHub) comes after every user of the step has drawn.
    }

    /// <summary>
    /// The Thermal generators: each takes heat out of its own part (ThermalRules.Convert) and half of it becomes electricity this step. A shut-down
    /// generator, or one with no heat in it, makes nothing. Runs on every ship with its own heat (docked members too, like solar); the electricity
    /// goes to the network.
    /// </summary>
    void MakeThermal(float dt)
    {
        float kw = 0f;
        ShipHeat heat = assembly.Heat as ShipHeat;
        if (heat != null && thermals.Count > 0 && dt > 0f)
            foreach (ShipPart g in thermals)
            {
                if (heat.IsShutdown(g) || !IsOn(g)) { thermalByPart[g.Id] = 0f; continue; } // shut down or switched Off: no electricity
                ThermalRules.Convert(heat.Temperature(g), ThermalRules.GenCapKW * g.OutputScale, dt, heat.Thermal.StoredKJ(g), out float take, out _, out _);
                float got = heat.Extract(g, take);
                float made = got * ThermalRules.ConversionEfficiency / dt;
                thermalByPart[g.Id] = made;
                kw += made;
            }
        thermalKW = kw;
    }
}
