using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The ship's heat (IDEAS.md Heat): runs Stardust.Core's ShipThermal on the ship's built parts and is the ship's IShipHeat
/// (ShipAssembly.Heat). Parts that work call Produce with the kW they make each physics step (the thrusters, the gyroscopes, the
/// machines, and ShipPower for the grinder and TowingTether for the tractor); this component makes the heat of the parts nobody
/// else owns: the battery (by how much power the ship draws), the solar generators (by how much they make) and the builder bays and
/// cockpit (by how much their drones draw). Heat spreads to neighbouring parts, leaks into space through exposed faces, and leaves
/// through radiators while they are on (N). A part that reaches its shutdown temperature (PartHeat) stops working until it has cooled
/// to near ambient. The thermal graph is rebuilt whenever the design changes, keeping each surviving part's heat by its Id. Every part
/// shows its heat on its look (PartView.SetHeat) a few times a second. The heat view (O, the Ship map's HeatOverlay action, in flight and in build
/// mode) steps through Off (no glow), Hot glow (the shells) and Detailed: the overlay draws every built part in a flat glowing colour by how far it is toward its shutdown temperature (HeatPalette): the
/// grinder's rig is hidden meanwhile, and its part's own box coloured in its place. Put it on the ship root.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipHeat : MonoBehaviour, IShipHeat, IPartPanelSource
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Ship map's Radiators action (N) switches the radiators on and off, and its HeatOverlay action (O) the heat overlay. Empty: the settings' copy of the asset.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;
    [Tooltip("Off for a fleet vessel: N and M belong to the player's ship, so a vessel never reads them. Its radiators are on.")]
    [SerializeField] bool readKeys = true;

    [Header("Simulation")]
    [Tooltip("Seconds between heat steps. The heat the parts make in between is added up, so a longer step only makes the changes coarser.")]
    [SerializeField, Range(0.02f, 0.5f)] float tickSeconds = 0.1f;
    [Tooltip("How many times a second the parts' glow is brought up to date.")]
    [SerializeField, Range(1f, 30f)] float lookRate = 10f;
    [Tooltip("The power the ship draws, in kW, at which the battery makes its full heat.")]
    [SerializeField, Min(1f)] float batteryFullKW = 500f;

    readonly ShipThermal thermal = new ShipThermal();
    readonly List<ShipPart> owned = new List<ShipPart>();
    readonly List<ShipPart> radiators = new List<ShipPart>();
    readonly HashSet<int> announced = new HashSet<int>();
    readonly Dictionary<string, int> newlyDown = new Dictionary<string, int>();
    ShipAssembly assembly;
    Ship ship;
    ShipPower power;
    ShipControls actions;
    InputAction aRadiators, aOverlay;
    readonly List<Renderer> hiddenRig = new List<Renderer>();
    Transform rig;
    float dockPowerUse, stepPending, lookTimer, sunTimer;
    bool dirty = true, overlayOn, sunCoupled;
    readonly List<EnvelopeBody> nearBodies = new List<EnvelopeBody>();
    string heatSource;

    /// <summary>How often (seconds) the way to a star and every part's exposure to it are measured again.</summary>
    const float SunCheckSeconds = 0.5f;

    /// <summary>The temperature of the space around the ship now, in °C: ambient far from any star (BodyEnvelope).</summary>
    public float EnvironmentC => thermal.EnvironmentC;
    /// <summary>The star (or other envelope body) whose heat the ship is in, or null.</summary>
    public string HeatSource => heatSource;

    /// <summary>The simulation, for the HUD (hottest part, shut-down count, what the radiators shed).</summary>
    public ShipThermal Thermal => thermal;
    /// <summary>The radiators shed heat only while this is on.</summary>
    public bool RadiatorsOn => radiators.Count > 0 ? RadiatorsSwitchedOn > 0 : thermal.RadiatorsOn;
    /// <summary>How many of the ship's radiators are switched on.</summary>
    public int RadiatorsSwitchedOn { get { int n = 0; foreach (ShipPart p in radiators) if (ship == null || ship.IsOn(p)) n++; return n; } }
    /// <summary>The radiator is on: radiators as a whole are on and this one is switched on.</summary>
    public bool IsRadiatorOn(ShipPart part) => thermal.IsRadiatorOn(part);
    /// <summary>True while the heat overlay colours every part by its temperature (the Detailed heat view, on the flown ship).</summary>
    public bool OverlayOn => overlayOn;

    const string ViewPref = "Stardust.HeatView";
    static HeatView? view;
    /// <summary>The heat view M steps through (Off, Hot glow, Detailed, Specific), the same for every ship and kept between sessions.</summary>
    public static HeatView View
    {
        get { if (view == null) view = HeatViews.FromSaved(Prefs.GetInt(ViewPref, (int)HeatViews.Default)); return view.Value; }
    }
    /// <summary>Sets the heat view and saves it; each ship's looks follow within a moment.</summary>
    public static void SetView(HeatView value)
    {
        view = value;
        Prefs.SetInt(ViewPref, (int)value);
        Prefs.Save();
    }

    /// <summary>Something about the heat worth telling the player (radiators switched, a part shut down or back on).</summary>
    public event Action<string> Notice;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        power = GetComponent<ShipPower>();
        ship = GetComponent<Ship>();
    }

    void OnEnable()
    {
        if (assembly == null) return;
        assembly.Heat = this;
        if (ship != null) thermal.PartOff = ship.IsOff; // an Off radiator sheds nothing
        assembly.Changed += OnPartsChanged;
        assembly.WasReset += OnShipReset;
        dirty = true;
        actions = ShipControls.Shared(controls != null ? controls : GameSettings.Controls, actionMap);
        if (actions == null) return;
        aRadiators = actions["Radiators"];
        aOverlay = actions.FindAction("HeatOverlay");
        actions.Enable();
    }

    void OnDisable()
    {
        if (assembly == null) return;
        if (overlayOn) SetOverlay(false);
        assembly.Changed -= OnPartsChanged;
        assembly.WasReset -= OnShipReset;
        if (assembly.Heat == (IShipHeat)this) assembly.Heat = null;
        actions?.Dispose();
        actions = null;
        aRadiators = null;
        aOverlay = null;
    }

    void OnPartsChanged()
    {
        dirty = true;
        if (overlayOn) ShowHeat(); // a part just built or placed joins the overlay at once
    }

    void OnShipReset()
    {
        thermal.Clear();
        dirty = true;
    }

    // ------------------------------------------------------------------ IShipHeat

    /// <summary>The part makes this much heat this physics step, in kW.</summary>
    public void Produce(ShipPart part, float kW) => thermal.AddHeat(part, kW * Time.deltaTime);

    public bool IsShutdown(ShipPart part) => thermal.IsShutdown(part);
    public float Temperature(ShipPart part) => thermal.Temperature(part);
    public float Extract(ShipPart part, float kJ) => thermal.Extract(part, kJ);

    // ------------------------------------------------------------------ radiators

    /// <summary>Switches every radiator on or off (each one's own switch) and says so.</summary>
    public void SetRadiators(bool on)
    {
        thermal.RadiatorsOn = true;
        if (ship != null) ship.SetAllOn(PartKind.Radiator, on);
        if (!on) Notice?.Invoke("Radiators off: no heat leaves the ship");
        else if (thermal.RadiatorCount == 0) Notice?.Invoke("Radiators on, but none has a clear view of space");
        else Notice?.Invoke("Radiators on");
    }

    /// <summary>The N key: every radiator goes to the opposite of the majority (more than half on: all off, otherwise all on).</summary>
    public void ToggleRadiators()
    {
        bool? next = ship != null ? ship.ToggleRadiators() : null;
        if (next == null) { Notice?.Invoke("No radiators"); return; }
        thermal.RadiatorsOn = true;
        if (!next.Value) Notice?.Invoke("Radiators off: no heat leaves the ship");
        else if (thermal.RadiatorCount == 0) Notice?.Invoke("Radiators on, but none has a clear view of space");
        else Notice?.Invoke("Radiators on");
    }

    // ------------------------------------------------------------------ the overlay

    /// <summary>Switches the heat overlay (the Detailed view) on or off.</summary>
    public void SetOverlay(bool on)
    {
        if (overlayOn == on) return;
        overlayOn = on;
        ShowHeat();
        ShowRig(!on);
    }

    /// <summary>
    /// The built grinder is drawn by the ship's grinder rig, not its part's look. While the overlay is on the rig's body is hidden (its
    /// harvest zone stays) and the grinder part's own box, coloured like any other part, is shown in its place (PartView.SetVisible keeps it
    /// on while the overlay draws it); off, the rig is shown again exactly as it was.
    /// </summary>
    void ShowRig(bool shown)
    {
        if (!shown)
        {
            if (rig == null) rig = transform.Find("Grinder Rig");
            if (rig == null) return;
            hiddenRig.Clear();
            Transform zone = rig.Find("Harvest Zone");
            foreach (Renderer r in rig.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || (zone != null && r.transform.IsChildOf(zone))) continue;
                r.enabled = false;
                hiddenRig.Add(r);
            }
            return;
        }
        foreach (Renderer r in hiddenRig) if (r != null) r.enabled = true;
        hiddenRig.Clear();
    }

    /// <summary>The O key (and the HUD strip's heat view chip): the next heat view, with its notice.</summary>
    public void CycleView()
    {
        SetView(HeatViews.Next(View));
        Notice?.Invoke(HeatViews.Notice(View));
        ShowHeat();
    }

    void Update()
    {
        if (!readKeys) return;
        if (ship != null && !ship.IsPiloted) { if (overlayOn) SetOverlay(false); return; } // only the flown ship reads the keys and shows the overlay
        if (aRadiators != null && aRadiators.WasPressedThisFrame()) ToggleRadiators();
        if (aOverlay != null && aOverlay.WasPressedThisFrame()) CycleView();
        bool detailed = HeatViews.IsOverlay(View);
        if (detailed != overlayOn) SetOverlay(detailed);
    }

    // ------------------------------------------------------------------ the simulation

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Heat.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (assembly == null || assembly.Design == null) return;
        if (dirty) Rebuild();

        ProduceOwned();
        UpdateSunHeat();
        stepPending += Time.fixedDeltaTime;
        if (stepPending >= tickSeconds)
        {
            thermal.Step(stepPending);
            stepPending = 0f;
            AnnounceShutdowns();
        }

        lookTimer -= Time.fixedDeltaTime;
        if (lookTimer <= 0f)
        {
            lookTimer = 1f / lookRate;
            ShowHeat();
        }
    }

    /// <summary>
    /// A star's heat (BodyEnvelope, EnvelopeRules): every half second, the hottest envelope around the ship sets the environment's
    /// temperature, and each part's faces that look toward it (in the ship's present turn, clear of the ship's own parts) set how strongly
    /// it is pulled toward that temperature. Far from any star nothing comes in. Galactic doubles throughout, so a forced shift changes nothing.
    /// </summary>
    void UpdateSunHeat()
    {
        sunTimer -= Time.fixedDeltaTime;
        if (sunTimer > 0f) return;
        sunTimer = SunCheckSeconds;
        GalacticPosition at = WorldOrigin.ToGalactic(transform.position);
        Envelopes.Near(at, nearBodies);
        double env = EnvelopeRules.EnvironmentC(at, nearBodies, out Double3 toward, out int source);
        // A planet, a moon or a gas giant in the way keeps a star's heat off.
        if (source >= 0 && StarLayout.IsStarId(nearBodies[source].Id))
            env = PartHeat.AmbientC + (env - PartHeat.AmbientC) * (1.0 - SunShadow.Hidden(at, nearBodies[source].Centre, nearBodies[source].Radius));
        thermal.EnvironmentC = (float)env;
        heatSource = source >= 0 ? nearBodies[source].Name : null;
        if (env < PartHeat.AmbientC + BodyEnvelope.NegligibleC)
        {
            if (sunCoupled) foreach (ShipPart p in thermal.Parts) thermal.SetSunCoupling(p, 0f);
            sunCoupled = false;
            return;
        }
        Vec3 local = (Quaternion.Inverse(transform.rotation) * new Vector3((float)toward.X, (float)toward.Y, (float)toward.Z)).ToVec3();
        foreach (ShipPart p in thermal.Parts) thermal.SetSunCoupling(p, EnvelopeRules.SunCoupling(assembly.Design, p, local));
        sunCoupled = true;
    }

    /// <summary>Builds the thermal graph for the design and lists the parts whose heat is made here.</summary>
    void Rebuild()
    {
        dirty = false;
        sunTimer = 0f; // the new graph has no star couplings yet: measure them at once
        thermal.Rebuild(assembly.Design);
        owned.Clear();
        radiators.Clear();
        dockPowerUse = 0f;
        announced.Clear();
        foreach (ShipPart p in thermal.Parts)
        {
            if (p.Kind == PartKind.Radiator) radiators.Add(p);
            if (p.Kind == PartKind.Battery || p.Kind == PartKind.SolarGenerator) owned.Add(p);
            else if (p.Def.HoldsDrones) { owned.Add(p); dockPowerUse += p.PowerUse; }
            if (thermal.IsShutdown(p)) announced.Add(p.Id); // already down: not news
        }
    }

    /// <summary>The heat of the parts no other script owns, from how hard the ship's electricity is working.</summary>
    void ProduceOwned()
    {
        if (power == null || owned.Count == 0) return;
        float batteryShare = Mathf.Clamp01(power.Consumption / batteryFullKW);
        float solarShare = power.SolarMax > 0f ? power.SolarFraction : 0f;
        float dockShare = dockPowerUse > 0f && power.StateOf(PowerUser.BuilderBays) == PowerState.On ? Mathf.Clamp01(power.AskedBy(PowerUser.BuilderBays) / dockPowerUse) : 0f;
        foreach (ShipPart p in owned)
        {
            if (thermal.IsShutdown(p) || (ship != null && ship.IsOff(p))) continue; // a part that is down, or switched off, works no more
            float share = p.Kind == PartKind.Battery ? batteryShare : p.Kind == PartKind.SolarGenerator ? solarShare : dockShare;
            if (share > 0f) Produce(p, PartHeat.WorkKW(p) * share);
        }
    }

    /// <summary>Tells the player which parts have just shut down, and when everything is back.</summary>
    void AnnounceShutdowns()
    {
        newlyDown.Clear();
        int back = 0;
        foreach (ShipPart p in thermal.Parts)
        {
            bool down = thermal.IsShutdown(p);
            if (down && announced.Add(p.Id)) newlyDown[p.Label] = newlyDown.TryGetValue(p.Label, out int n) ? n + 1 : 1;
            else if (!down && announced.Remove(p.Id)) back++;
        }
        if (newlyDown.Count > 0)
        {
            var sb = new System.Text.StringBuilder();
            foreach (KeyValuePair<string, int> pair in newlyDown)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(pair.Key);
                if (pair.Value > 1) sb.Append(" x").Append(pair.Value);
            }
            Notice?.Invoke($"Too hot, shut down: {sb}");
            if (ship != null && ship.IsPiloted) { GameSounds.Interface(GameSounds.Overheat, 1f, 3f, 3f); Juice.Warning(Ui.Amber, 0.8f); }
        }
        else if (back > 0 && announced.Count == 0) Notice?.Invoke("Everything has cooled and is back on");
    }

    // ------------------------------------------------------------------ part panels (every part: its temperature and state; radiators and heaters)

    /// <summary>Before the others: the heat read-outs head every panel.</summary>
    public int PanelOrder => -10;

    public void Describe(ShipPart part, PartPanel panel)
    {
        panel.Section("Heat");
        panel.Readout("Temperature", () => TemperatureText(part));
        panel.Readout("State", () => StateText(part));
        panel.Readout("From the star", () => thermal.Tracks(part) && thermal.SunKW(part) > 0.05f ? "<color=#FFB45A>" + Kw(thermal.SunKW(part)) + "</color>" : "none");
        switch (part.Kind)
        {
            case PartKind.Radiator:
                panel.Readout("Radiator", () => ship != null && ship.IsOff(part) ? "<color=#FFB45A>Off</color>" : "On");
                panel.Readout("Shedding", () => thermal.Tracks(part) ? Kw(thermal.RadiatorKW(part)) : "-");
                panel.Readout("View of space", () => thermal.Tracks(part) ? Mathf.RoundToInt(thermal.Exposure(part) * 100f) + "%" : "-");
                break;
            case PartKind.CombustionHeater:
                {
                    HeatGenerators burn = GetComponent<HeatGenerators>();
                    panel.Readout("Heat", () => Kw(thermal.MadeKW(part)));
                    panel.Readout("Propellant use", () => (burn != null ? burn.BurnPerSecond : 0f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " /s (all heaters)");
                    break;
                }
            case PartKind.RadioisotopeHeater:
                panel.Readout("Heat", () => Kw(thermal.MadeKW(part)));
                break;
        }
    }

    string TemperatureText(ShipPart part)
    {
        if (!thermal.Tracks(part)) return "-";
        return Mathf.RoundToInt(thermal.Temperature(part)) + " °C  <size=80%><color=#7B8794>of " + Mathf.RoundToInt(PartHeat.ShutdownC(part.Kind)) + "</color></size>";
    }

    string StateText(ShipPart part)
    {
        if (!part.Built || !thermal.Tracks(part)) return "<color=#7B8794>scaffold, no heat yet</color>";
        bool down = thermal.IsShutdown(part);
        string state = PanelText.HeatState(thermal.Fraction(part), down);
        return down ? "<color=#FF6B6B>" + state + "</color>" : state == "hot" ? "<color=#FFB45A>" + state + "</color>" : state;
    }

    static string Kw(float kW) => (kW >= 100f ? kW.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : kW.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) + " kW";

    /// <summary>Hands each built part's look its heat: the glow shell, and the overlay colour (or the end of the overlay).</summary>
    void ShowHeat()
    {
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            PartView view = assembly.ViewOf(p);
            if (view == null) continue;
            bool down = thermal.IsShutdown(p);
            bool glow = View != HeatView.Off; // Off: no heat on the looks at all
            view.SetHeat(glow ? thermal.Glow(p) : 0f, glow && down);
            if (overlayOn) view.SetOverlayHeat(View == HeatView.Specific ? HeatPalette.SpecificFraction(thermal.Temperature(p)) : thermal.Fraction(p), down);
            view.SetHeatOverlay(overlayOn);
        }
    }
}
