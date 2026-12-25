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
/// A solar generator makes, for every star in view, its full output x its exposure to that star x the cosine of the angle between its face and the
/// star (ShipExposure) x that star's light strength here (EnvelopeRules.Starlight: the old close-in value near a star, the inverse square of the distance
/// far away), and adds them all up: the stars within the sun view's range (200 km), the strongest 12 at most. Directions are galactic (doubles), kept
/// as directions only, so a floating-origin shift changes nothing. With no galaxy (a test scene) the one star is the scene's sun, the direction toward
/// the directional light, at strength 1. That depends on how the ship is turned, so the panels are measured again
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
    float starCheckTimer, lightMultiplier = 1f, shaded;
    // The stars in view (EnvelopeRules.Starlight, refreshed a few times a second) and the same lights in the ship's frame (rebuilt as it turns).
    readonly List<Star> nearStars = new List<Star>();
    readonly List<EnvelopeBody> nearBodies = new List<EnvelopeBody>();
    readonly List<EnvelopeRules.StarLight> lights = new List<EnvelopeRules.StarLight>();
    readonly List<ShipExposure.LightRay> rays = new List<ShipExposure.LightRay>();
    int raysFrame = -1;
    bool haveGalaxy;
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
    /// <summary>What this ship's own generators make now without starlight, in kW.</summary>
    public float SunlessGeneration => thermalKW;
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

    /// <summary>As one part of this ship, takes up to most kW this step: what is left after everything else, so it never starves the ship (PowerNetwork.DrawUpTo). Returns the kW it got.</summary>
    public float DrawUpTo(PowerUser user, int partId, float most, bool spareOnly)
    {
        PowerNetwork n = Network;
        return n == null ? most : n.DrawUpTo(user, RequesterId(ShipId, partId), most, spareOnly);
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
        sunWaysStale = true;
    }

    bool IsShutdown(ShipPart part) => assembly.Heat != null && assembly.Heat.IsShutdown(part);
    bool IsOn(ShipPart part) => ship == null || ship.IsOn(part);

    /// <summary>
    /// How many times their usual output the Solar generators make here, all the stars in view added up, for a panel square on to each: about 1 in
    /// a star's light range (60 km for a yellow star), more near it (EnvelopeRules.Starlight), falling as the inverse square far away.
    /// </summary>
    public float LightMultiplier { get { CheckStar(); return lightMultiplier; } }
    /// <summary>0 to 1: the share of the starlight that planets, moons and gas giants keep off the ship.</summary>
    public float Shaded { get { CheckStar(); return shaded; } }
    /// <summary>How many stars are lighting the ship now.</summary>
    public int LightingStars { get { CheckStar(); return lights.Count; } }

    /// <summary>Finds the stars in view a few times a second: the way to each and how bright it is here (galactic doubles, so far stars are exact).</summary>
    void CheckStar()
    {
        if (Time.time < starCheckTimer) return;
        starCheckTimer = Time.time + 0.25f;
        StarLayout layout = Envelopes.Stars;
        haveGalaxy = layout != null;
        lights.Clear();
        lightMultiplier = 1f;
        raysFrame = -1;
        if (!haveGalaxy) return;
        GalacticPosition at = WorldOrigin.ToGalactic(transform.position);
        layout.Around(at, nearStars);
        nearBodies.Clear();
        foreach (Star s in nearStars) nearBodies.Add(s.AsBody);
        EnvelopeRules.Starlight(at, nearBodies, lights);
        // What stands in the way takes its share, and a flare from the home star makes the panels surge.
        double total = 0.0, open = 0.0;
        for (int i = lights.Count - 1; i >= 0; i--)
        {
            EnvelopeRules.StarLight l = lights[i];
            Star star = null;
            foreach (Star s in nearStars) if (s.Id == l.Id) { star = s; break; }
            double strength = l.Strength * (1.0 - SunShadow.Hidden(at, star));
            open += l.Strength;
            total += strength;
            if (SunRunner.IsHome(star)) strength *= 1.0 + FlareRules.SolarSurge * SunRunner.FlareAt(at);
            if (strength < EnvelopeRules.MinStarlight) lights.RemoveAt(i);
            else lights[i] = new EnvelopeRules.StarLight(l.Id, l.Toward, strength, l.Distance);
        }
        shaded = open > 0.0 ? (float)(1.0 - total / open) : 0f;
        total = 0.0;
        for (int i = 0; i < lights.Count; i++) total += lights[i].Strength;
        lightMultiplier = (float)total;
    }

    /// <summary>The lights on the ship in its own frame (rebuilt once a frame, or when forced): each star's direction turned into the ship's frame, else the sun light (no galaxy yet: a test scene).</summary>
    List<ShipExposure.LightRay> Rays(bool force = false)
    {
        CheckStar();
        if (!force && raysFrame == Time.frameCount) return rays;
        raysFrame = Time.frameCount;
        rays.Clear();
        Quaternion toShip = Quaternion.Inverse(transform.rotation);
        if (haveGalaxy)
        {
            foreach (EnvelopeRules.StarLight l in lights)
                rays.Add(new ShipExposure.LightRay((toShip * new Vector3((float)l.Toward.X, (float)l.Toward.Y, (float)l.Toward.Z)).ToVec3(), (float)l.Strength));
            return rays;
        }
        if (sun == null) sun = RenderSettings.sun;
        if (sun == null)
        {
            foreach (Light l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional && l.isActiveAndEnabled) { sun = l; break; }
        }
        Vector3 dir = sun != null ? -sun.transform.forward : fallbackStarDirection.normalized;
        rays.Add(new ShipExposure.LightRay((toShip * dir).ToVec3(), 1f));
        return rays;
    }

    // ------------------------------------------------------------------ the best way to face

    readonly List<SolarFacing.Way> sunWays = new List<SolarFacing.Way>();
    readonly List<ShipPart> working = new List<ShipPart>();
    int workingKey;
    bool sunWaysStale = true;

    /// <summary>Lists the solar generators that work (switched on, not shut down for heat); true when they aren't the ones the best facing was worked out for.</summary>
    bool RefreshWorking()
    {
        working.Clear();
        int key = 17;
        for (int i = 0; i < panels.Count; i++)
        {
            ShipPart p = panels[i];
            if (IsShutdown(p) || !IsOn(p)) continue;
            working.Add(p);
            key = unchecked(key * 31 + p.Id + 1);
        }
        bool stale = sunWaysStale || key != workingKey;
        workingKey = key;
        return stale;
    }

    /// <summary>
    /// How the ship should be turned for its solar generators to make the most from the strongest star here, with the smallest turn from Present, and what
    /// they would make then in kW. False (and Present) with no working generator or no star in view. The facing itself is kept until the parts change.
    /// </summary>
    public bool SunFacing(Quaternion present, out Quaternion facing, out float kW)
    {
        facing = present; kW = 0f;
        if (assembly == null || assembly.Design == null) return false;
        if (RefreshWorking()) { SolarFacing.Ways(assembly.Design, working, sunWays); sunWaysStale = false; }
        if (sunWays.Count == 0 || !StrongestLight(out Vector3 toward, out float strength)) return false;
        SolarFacing.Way way = SolarFacing.Nearest(sunWays, (Quaternion.Inverse(present) * toward).ToVec3());
        kW = way.Output * strength;
        Quat4 q = SolarFacing.Turn(new Quat4(present.x, present.y, present.z, present.w), way.Toward, toward.ToVec3());
        facing = new Quaternion(q.X, q.Y, q.Z, q.W);
        return true;
    }

    /// <summary>The ship has a solar generator that is switched on and not too hot.</summary>
    public bool HasWorkingPanel
    {
        get
        {
            for (int i = 0; i < panels.Count; i++) if (!IsShutdown(panels[i]) && IsOn(panels[i])) return true;
            return false;
        }
    }

    /// <summary>The way to the star that lights the ship most (a world direction) and its strength, after what stands in the way.</summary>
    bool StrongestLight(out Vector3 toward, out float strength)
    {
        CheckStar();
        toward = default; strength = 0f;
        if (!haveGalaxy)
        {
            Rays(); // finds the scene's sun
            toward = sun != null ? -sun.transform.forward : fallbackStarDirection.normalized;
            strength = 1f;
            return true;
        }
        for (int i = 0; i < lights.Count; i++)
        {
            EnvelopeRules.StarLight l = lights[i];
            if (l.Strength <= strength) continue;
            strength = (float)l.Strength;
            toward = new Vector3((float)l.Toward.X, (float)l.Toward.Y, (float)l.Toward.Z);
        }
        return strength > 0f;
    }

    /// <summary>0 to 1: how full this ship's own batteries are (Fraction is the whole network's, which counts the ships docked to it).</summary>
    public float OwnFraction
    {
        get
        {
            if (assembly == null || assembly.Design == null) return 0f;
            float held = 0f, room = 0f;
            IReadOnlyList<ShipPart> parts = assembly.Design.Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                ShipPart p = parts[i];
                if (p.Kind != PartKind.Battery || !p.Built || !IsOn(p)) continue;
                held += ChargeOf(p);
                room += p.EnergyCapacity;
            }
            return room > 0f ? held / room : 0f;
        }
    }

    /// <summary>Measures every panel's exposure to the stars from the ship's present turn and adds up what they make.</summary>
    void MeasureSolar()
    {
        List<ShipExposure.LightRay> lit = Rays(true);
        float output = 0f;
        exposureSum = 0f;
        foreach (ShipPart p in panels)
        {
            if (!IsShutdown(p) && IsOn(p)) output += ShipExposure.SolarOutput(assembly.Design, p, lit); // an Off panel makes nothing
            exposureSum += ShipExposure.Star(assembly.Design, p, lit);
        }
        solarKW = output;
    }

    // ------------------------------------------------------------------ part panels (battery, solar generator, thermal generator)

    /// <summary>What one Solar generator makes now, in kW (0 while it is a scaffold or shut down for heat).</summary>
    public float SolarKWOf(ShipPart part)
    {
        if (part == null || !part.Built || IsShutdown(part) || !IsOn(part) || assembly.Design == null) return 0f;
        return ShipExposure.SolarOutput(assembly.Design, part, Rays());
    }

    /// <summary>How squarely one Solar generator faces the stars now, 0 to 1 (clear of anything shading it; the stars' exposures averaged by their strength).</summary>
    public float SolarExposureOf(ShipPart part)
    {
        if (part == null || !part.Built || assembly.Design == null) return 0f;
        return ShipExposure.Star(assembly.Design, part, Rays());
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
                panel.Readout("Facing the stars", () => part.Built ? Mathf.RoundToInt(SolarExposureOf(part) * 100f) + "%" : "-");
                panel.Readout("Starlight", () => "x" + LightMultiplier.ToString("0.0", culture) + (Shaded > 0.05f ? "  <size=80%><color=#FFB45A>" + Mathf.RoundToInt(Shaded * 100f) + "% shaded by a body in the way</color></size>" : LightMultiplier > 1.05f ? "  <size=80%><color=#7B8794>near a star</color></size>" : LightingStars > 1 ? "  <size=80%><color=#7B8794>" + LightingStars + " stars</color></size>" : ""));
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
