using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The ship's electricity (PARTS.md): batteries store it, solar generators make it, and the gyroscopes, the tractor, the grinder and
/// the builder bays use it. This component runs Stardust.Core's PowerGrid from what the parts add up to: the batteries' capacity
/// (kJ) and the solar output (kW). It is the ship's IPowerSource: the users call Draw once per physics step, and each step the
/// stored energy moves by (generation - granted draw) x dt. The batteries start full; the level isn't saved.
///
/// A solar generator makes its full output x its exposure to the star x the cosine of the angle between its face and the star
/// (ShipExposure), where the star is the scene's sun, the direction toward the directional light. That depends on how the ship is
/// turned, so the panels are measured again a few times a second (10 Hz) and whenever the parts change.
///
/// It also decides the grinder's electricity: while a body is in the grinder's zone the grinder draws 100 kW, and without power it
/// harvests nothing (Grinder.Powered). The grinder makes heat while it grinds (the ship's IShipHeat), and stops, like a solar generator
/// or a battery, while its part is shut down for being too hot: a shut-down solar generator makes nothing, and a shut-down battery's
/// capacity drops out of the grid until it starts again. Put it on the ship root; ShipFlight and TowingTether find it there.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ShipPower : MonoBehaviour, IPowerSource
{
    [Header("Star")]
    [Tooltip("The light the ship's solar generators look toward. Empty: the scene's sun (Lighting settings), or any directional light.")]
    [SerializeField] Light sun;
    [Tooltip("The direction toward the star in the world, when the scene has no directional light.")]
    [SerializeField] Vector3 fallbackStarDirection = new Vector3(0.5f, 0.6f, -0.6f);
    [Tooltip("How many times a second the solar generators' exposure is measured again, while the ship turns.")]
    [SerializeField, Range(1f, 30f)] float exposureRate = 10f;

    readonly PowerGrid grid = new PowerGrid();
    readonly List<ShipPart> panels = new List<ShipPart>();
    readonly List<ShipPart> batteries = new List<ShipPart>();
    readonly List<ShipPart> thermals = new List<ShipPart>();
    float solarKW, thermalKW, thermalMax;
    ShipAssembly assembly;
    ShipPart grinderPart;
    Grinder grinder;
    float exposureTimer;
    bool dirty = true;
    float exposureSum, solarMax;

    /// <summary>What the batteries hold, in kJ.</summary>
    public float Stored => grid.Stored;
    /// <summary>What the batteries hold at most, in kJ.</summary>
    public float Capacity => grid.Capacity;
    /// <summary>0 to 1: how full the batteries are.</summary>
    public float Fraction => grid.Fraction;
    /// <summary>What the solar generators make now, in kW.</summary>
    public float Generation => grid.Generation;
    /// <summary>What the Thermal generators make now, in kW of electricity (they need heat in their part).</summary>
    public float ThermalKW => thermalKW;
    /// <summary>What the Thermal generators would make at their caps, in kW.</summary>
    public float ThermalMax => thermalMax;
    /// <summary>The ship's Thermal generators.</summary>
    public int ThermalGenerators => thermals.Count;
    /// <summary>What the users drew in the last physics step, in kW.</summary>
    public float Consumption => grid.Consumption;
    /// <summary>What the users asked for in the last physics step, in kW (more than Consumption while some are refused).</summary>
    public float Demand => grid.Demand;
    /// <summary>What the solar generators would make at full exposure facing the star, in kW.</summary>
    public float SolarMax => solarMax;
    /// <summary>0 to 1: the share of the panels' rays that get out toward the star (average over the panels; 0 with none).</summary>
    public float SolarExposure => panels.Count > 0 ? exposureSum / panels.Count : 0f;
    /// <summary>0 to 1: what the panels make now as a share of their full output (exposure and angle together).</summary>
    public float SolarFraction => solarMax > 0f ? Mathf.Clamp01(solarKW / solarMax) : 0f;
    /// <summary>The ship's solar generators.</summary>
    public int SolarPanels => panels.Count;

    /// <summary>What a user did in the last physics step: off (idle), on, or refused for lack of power.</summary>
    public PowerState StateOf(PowerUser user) => grid.StateOf(user);
    /// <summary>What a user asked for in the last physics step, in kW.</summary>
    public float AskedBy(PowerUser user) => grid.AskedBy(user);

    /// <summary>Asks for kW this physics step: true if the user is powered. See PowerGrid.</summary>
    public bool Draw(PowerUser user, float kW) => grid.Draw(user, kW);

    /// <summary>Takes a lump of energy from the batteries (a Transport bay launch). False, and nothing taken, when they hold less.</summary>
    public bool TrySpend(float kJ)
    {
        if (!(kJ > 0f)) return true;
        if (grid.Stored < kJ) return false;
        grid.Stored -= kJ;
        return true;
    }

    /// <summary>
    /// Sets the charge (a save, or a Pilot swap: the charge goes with the ship). It applies at once to the capacity now and again when the parts next change, so a
    /// design that is about to be put in (SwitchDesign, SetDesign) gets it too; a negative value is ignored (unknown: the batteries stay as they are).
    /// </summary>
    public void RestoreStored(float kJ)
    {
        if (!(kJ >= 0f) || float.IsInfinity(kJ)) return;
        pendingStored = kJ;
        if (grid.Capacity > 0f) grid.Stored = kJ;
    }
    float pendingStored = -1f;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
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
        batteries.Clear();
        thermals.Clear();
        ShipStats stats = assembly.Stats;
        if (stats == null) return;
        grinderPart = assembly.Design.Find(PartKind.Grinder);
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            if (p.Kind == PartKind.SolarGenerator) panels.Add(p);
            else if (p.Kind == PartKind.Battery) batteries.Add(p);
            else if (p.Kind == PartKind.ThermalGenerator) thermals.Add(p);
        }
        solarMax = stats.SolarOutput;
        thermalMax = stats.ThermalOutput;
        SetCapacity();
        if (pendingStored >= 0f) { grid.Stored = pendingStored; pendingStored = -1f; }
        dirty = true;
    }

    bool IsShutdown(ShipPart part) => assembly.Heat != null && assembly.Heat.IsShutdown(part);

    /// <summary>The batteries' capacity: every battery that isn't shut down for heat.</summary>
    void SetCapacity()
    {
        float capacity = 0f;
        foreach (ShipPart p in batteries) if (!IsShutdown(p)) capacity += p.EnergyCapacity;
        grid.SetSources(capacity, grid.Generation);
    }

    /// <summary>The direction toward the star in the world: from the ship toward the sun light.</summary>
    Vector3 StarDirection()
    {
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
            if (!IsShutdown(p)) output += ShipExposure.SolarOutput(assembly.Design, p, star);
            exposureSum += ShipExposure.Star(assembly.Design, p, star);
        }
        solarKW = output;
        grid.Generation = solarKW + thermalKW;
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
            SetCapacity(); // a battery may have shut down or come back
        }

        // The grinder draws while it is harvesting (Grinder.Working: Mass taken in the last moment), and works only when the power says so and its
        // part isn't too hot. It makes heat while it works. Unpowered it harvests nothing, so it keeps asking for as long as it did.
        if (grinder != null)
        {
            bool wants = grinder.Working;
            bool hot = wants && grinderPart != null && IsShutdown(grinderPart);
            grinder.Powered = !wants || (!hot && grid.Draw(PowerUser.Grinder, grinderPart != null ? grinderPart.PowerUse : PartDef.Of(PartKind.Grinder).PowerUse));
            if (wants && grinder.Powered && grinderPart != null) assembly.Heat?.Produce(grinderPart, PartHeat.WorkKW(grinderPart));
        }

        MakeThermal(dt);
        grid.Step(dt);
    }

    /// <summary>
    /// The Thermal generators: each takes heat out of its own part (ThermalRules.Convert) and half of it becomes electricity this step. A shut-down
    /// generator, or one with no heat in it, makes nothing. Runs on every ship with its own heat and battery (docked members too, like solar).
    /// </summary>
    void MakeThermal(float dt)
    {
        float kw = 0f;
        ShipHeat heat = assembly.Heat as ShipHeat;
        if (heat != null && thermals.Count > 0 && dt > 0f)
            foreach (ShipPart g in thermals)
            {
                if (heat.IsShutdown(g)) continue;
                ThermalRules.Convert(heat.Temperature(g), ThermalRules.GenCapKW * g.OutputScale, dt, heat.Thermal.StoredKJ(g), out float take, out _, out _);
                float got = heat.Extract(g, take);
                kw += got * ThermalRules.ConversionEfficiency / dt;
            }
        thermalKW = kw;
        grid.Generation = solarKW + thermalKW;
    }
}
