using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The ship's heat (IDEAS.md Heat): runs Stardust.Core's ShipThermal on the ship's built parts and is the ship's IShipHeat
/// (ShipAssembly.Heat). Parts that work call Produce with the kW they make each physics step (the thrusters, the gyroscopes, the
/// machines, and ShipPower for the grinder and TractorBeam for the tractor); this component makes the heat of the parts nobody
/// else owns: the battery (by how much power the ship draws), the solar generators (by how much they make) and the builder bays and
/// cockpit (by how much their drones draw). Heat spreads to neighbouring parts, leaks into space through exposed faces, and leaves
/// through radiators while they are on (N). A part that reaches its shutdown temperature (PartHeat) stops working until it has cooled
/// to near ambient. The thermal graph is rebuilt whenever the design changes, keeping each surviving part's heat by its Id. Every part
/// shows its heat on its look (PartView.SetHeat) a few times a second. Put it on the ship root.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipHeat : MonoBehaviour, IShipHeat
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Ship map's Radiators action (N) switches the radiators on and off. Empty: N by raw polling.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Simulation")]
    [Tooltip("Seconds between heat steps. The heat the parts make in between is added up, so a longer step only makes the changes coarser.")]
    [SerializeField, Range(0.02f, 0.5f)] float tickSeconds = 0.1f;
    [Tooltip("How many times a second the parts' glow is brought up to date.")]
    [SerializeField, Range(1f, 30f)] float lookRate = 10f;
    [Tooltip("The power the ship draws, in kW, at which the battery makes its full heat.")]
    [SerializeField, Min(1f)] float batteryFullKW = 500f;

    readonly ShipThermal thermal = new ShipThermal();
    readonly List<ShipPart> owned = new List<ShipPart>();
    readonly HashSet<int> announced = new HashSet<int>();
    readonly Dictionary<string, int> newlyDown = new Dictionary<string, int>();
    ShipAssembly assembly;
    ShipPower power;
    ShipControls actions;
    InputAction aRadiators;
    float dockPowerUse, stepPending, lookTimer;
    bool dirty = true;

    /// <summary>The simulation, for the HUD (hottest part, shut-down count, what the radiators shed).</summary>
    public ShipThermal Thermal => thermal;
    /// <summary>The radiators shed heat only while this is on.</summary>
    public bool RadiatorsOn => thermal.RadiatorsOn;

    /// <summary>Something about the heat worth telling the player (radiators switched, a part shut down or back on).</summary>
    public event Action<string> Notice;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        power = GetComponent<ShipPower>();
    }

    void OnEnable()
    {
        if (assembly == null) return;
        assembly.Heat = this;
        assembly.Changed += OnPartsChanged;
        assembly.WasReset += OnShipReset;
        dirty = true;
        if (controls == null) return;
        actions = new ShipControls(controls, actionMap);
        aRadiators = actions["Radiators"];
        actions.Enable();
    }

    void OnDisable()
    {
        if (assembly == null) return;
        assembly.Changed -= OnPartsChanged;
        assembly.WasReset -= OnShipReset;
        if (assembly.Heat == (IShipHeat)this) assembly.Heat = null;
        actions?.Dispose();
        actions = null;
        aRadiators = null;
    }

    void OnPartsChanged() => dirty = true;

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

    // ------------------------------------------------------------------ radiators

    /// <summary>Switches the radiators on or off and says so.</summary>
    public void SetRadiators(bool on)
    {
        thermal.RadiatorsOn = on;
        if (!on) Notice?.Invoke("Radiators off: no heat leaves the ship");
        else if (thermal.RadiatorCount == 0) Notice?.Invoke("Radiators on, but none has a clear view of space");
        else Notice?.Invoke("Radiators on");
    }

    void Update()
    {
        bool pressed;
        if (aRadiators != null) pressed = aRadiators.WasPressedThisFrame();
        else { Keyboard k = Keyboard.current; pressed = k != null && k.nKey.wasPressedThisFrame; }
        if (pressed) SetRadiators(!thermal.RadiatorsOn);
    }

    // ------------------------------------------------------------------ the simulation

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Heat.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (assembly == null || assembly.Design == null) return;
        if (dirty) Rebuild();

        ProduceOwned();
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

    /// <summary>Builds the thermal graph for the design and lists the parts whose heat is made here.</summary>
    void Rebuild()
    {
        dirty = false;
        thermal.Rebuild(assembly.Design);
        owned.Clear();
        dockPowerUse = 0f;
        announced.Clear();
        foreach (ShipPart p in thermal.Parts)
        {
            if (p.Kind == PartKind.Battery || p.Kind == PartKind.SolarGenerator) owned.Add(p);
            else if (p.Def.HoldsDrones) { owned.Add(p); dockPowerUse += p.Def.PowerUse; }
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
            if (thermal.IsShutdown(p)) continue; // a part that is down works no more
            float share = p.Kind == PartKind.Battery ? batteryShare : p.Kind == PartKind.SolarGenerator ? solarShare : dockShare;
            if (share > 0f) Produce(p, PartHeat.WorkKW(p.Kind) * share);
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
            if (down && announced.Add(p.Id)) newlyDown[p.Def.Name] = newlyDown.TryGetValue(p.Def.Name, out int n) ? n + 1 : 1;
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
        }
        else if (back > 0 && announced.Count == 0) Notice?.Invoke("Everything has cooled and is back on");
    }

    /// <summary>Hands each part's look its heat.</summary>
    void ShowHeat()
    {
        foreach (ShipPart p in thermal.Parts)
        {
            PartView view = assembly.ViewOf(p);
            if (view != null) view.SetHeat(thermal.Glow(p), thermal.IsShutdown(p));
        }
    }
}
