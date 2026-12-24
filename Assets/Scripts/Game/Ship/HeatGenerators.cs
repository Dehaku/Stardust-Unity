using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the heaters (milestone 17), the reactors and the coolant pumps (milestone 18). A Combustion heater burns Propellant from the ship's tank (the
/// one ShipFlight uses: PropellantSource, else the player's storage; creative mode burns nothing) while a Thermal generator touches it, it has fuel
/// and is not shut down; its burn follows its own temperature (ThermalRules.Throttle) so it holds near 350 C. A Radioisotope heater makes its constant
/// heat whenever it is not shut down. A Fission or Fusion generator burns Uranium or Helium-3 from the hold the same way (in creative mode too), capped by its Max power
/// setting; a Fusion generator first takes a lump of battery power to ignite (ReactorRules). All of them put their heat into their own part
/// (IShipHeat.Produce); ShipThermal then conducts it on. Coolant pumps move heat along their lines (ReactorRules.Lines) from the intake part to the
/// outlet part, on electricity (PowerUser.CoolantPumps). Everything here is per part, local to the ship: nothing holds a world position, so an
/// origin shift changes nothing. Put it on the ship root (player's and vessels'; the builder adds it).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class HeatGenerators : MonoBehaviour, IPartPanelSource
{
    ShipAssembly assembly;

    ShipFlight flight;
    Ship vessel;
    ShipPower power;
    readonly List<ShipPart> heaters = new List<ShipPart>();
    readonly List<ShipPart> isotopes = new List<ShipPart>();
    readonly List<ShipPart> reactors = new List<ShipPart>();
    readonly Dictionary<int, bool> touches = new Dictionary<int, bool>();
    List<ReactorRules.PumpLine> lines = new List<ReactorRules.PumpLine>();
    readonly Dictionary<int, ReactorRules.PumpLine> lineOf = new Dictionary<int, ReactorRules.PumpLine>();
    readonly Dictionary<ReactorRules.PumpLine, float> lineKW = new Dictionary<ReactorRules.PumpLine, float>();
    readonly Dictionary<ReactorRules.PumpLine, string> lineState = new Dictionary<ReactorRules.PumpLine, string>();

    // Reactors: kept by PartKey (where the part is), so a rescan keeps a Fusion generator lit.
    readonly HashSet<PartKey> ignited = new HashSet<PartKey>();
    readonly Dictionary<PartKey, float> ignitionWait = new Dictionary<PartKey, float>();
    readonly Dictionary<PartKey, float> reactorKW = new Dictionary<PartKey, float>();
    readonly Dictionary<PartKey, float> reactorFuel = new Dictionary<PartKey, float>();
    readonly Dictionary<PartKey, string> reactorState = new Dictionary<PartKey, string>();

    /// <summary>Propellant the heaters burn now, per second (the HUD's fuel panel may add it to the thrusters' burn).</summary>
    public float BurnPerSecond { get; private set; }
    /// <summary>The heat every reactor on the ship is making now, in kW.</summary>
    public float ReactorKW { get; private set; }
    void Awake()
    {
        assembly = GetComponent<ShipAssembly>(); flight = GetComponent<ShipFlight>(); vessel = GetComponent<Ship>(); power = GetComponent<ShipPower>();
        if (GetComponent<ShipScoops>() == null) gameObject.AddComponent<ShipScoops>(); // every ship that runs heat parts runs its Scoops too
        if (GetComponent<ShipProducers>() == null) gameObject.AddComponent<ShipProducers>(); // and its Specialized producers
        if (GetComponent<ShipFlare>() == null) gameObject.AddComponent<ShipFlare>(); // and feels the sun's flares
        if (GetComponent<ShipConverters>() == null) gameObject.AddComponent<ShipConverters>(); // and its Fusion and Fission converters
    }
    void OnEnable() { if (assembly != null) { assembly.Changed += Rescan; Rescan(); } }
    void OnDisable() { if (assembly != null) assembly.Changed -= Rescan; }

    void Rescan()
    {
        heaters.Clear(); isotopes.Clear(); reactors.Clear(); touches.Clear(); lineOf.Clear(); lineKW.Clear(); lineState.Clear();
        reactorKW.Clear(); reactorFuel.Clear(); reactorState.Clear(); // a removed reactor's readouts go with it (a lit one keeps its ignition by PartKey)
        lines = new List<ReactorRules.PumpLine>();
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            if (p.Kind == PartKind.CombustionHeater) { heaters.Add(p); touches[p.Id] = ThermalRules.TouchesGenerator(assembly.Design, p); }
            else if (p.Kind == PartKind.RadioisotopeHeater) isotopes.Add(p);
            else if (ReactorRules.IsReactor(p.Kind)) reactors.Add(p);
        }
        lines = ReactorRules.Lines(assembly.Design);
        foreach (ReactorRules.PumpLine line in lines)
            foreach (ShipPart p in line.Pumps) lineOf[p.Id] = line;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.HeatGenerators.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        BurnPerSecond = 0f;
        ReactorKW = 0f;
        IShipHeat heat = assembly != null ? assembly.Heat : null;
        if (heat == null) return;
        float dt = Time.fixedDeltaTime;
        foreach (ShipPart p in isotopes)
            if (!heat.IsShutdown(p) && (vessel == null || vessel.IsOn(p))) heat.Produce(p, ThermalRules.RadioKW * p.OutputScale); // an Off heater makes none
        IMatterStore tank = vessel != null ? vessel.FuelTank : null;
        foreach (ShipPart p in heaters)
        {
            if (vessel != null && vessel.IsOff(p)) continue; // switched off: no burn, no heat
            float burnable = tank == null ? float.MaxValue : ThermalRules.Burnable(tank.Amount(Matter.Propellant));   // the last 10 stay for the thrusters
            bool hasFuel = burnable > 0f;
            float throttle = ThermalRules.HeaterThrottle(heat.Temperature(p), hasFuel, heat.IsShutdown(p), touches[p.Id], OverrideOf(p));
            if (throttle <= 0f) continue;
            float wanted = ThermalRules.Burn(throttle, p.OutputScale, dt);
            wanted = Mathf.Min(wanted, burnable);
            float given = tank != null ? tank.Take(Matter.Propellant, wanted) : wanted;
            float kJ = ThermalRules.HeaterHeatKJ(throttle, p.OutputScale, dt, wanted, given);
            if (kJ > 0f) heat.Produce(p, kJ / dt);
            BurnPerSecond += given / dt;
        }
        RunReactors(heat, vessel != null ? vessel.Storage : null, dt); // reactors burn from the hold even in creative mode, so their fuel can be tested
        RunPumps(heat as ShipHeat, dt);
    }

    bool OverrideOf(ShipPart p) =>
        vessel != null && vessel.Record != null && vessel.Record.Parts.TryGet(PartKey.Of(p), out PartState s) && s.Override;

    float MaxPowerOf(ShipPart p) =>
        vessel != null && vessel.Record != null && vessel.Record.Parts.TryGet(PartKey.Of(p), out PartState s) ? ReactorRules.ClampMaxPower(s.MaxPower) : 1f;

    void RunReactors(IShipHeat heat, IMatterStore tank, float dt)
    {
        foreach (ShipPart p in reactors)
        {
            PartKey key = PartKey.Of(p);
            reactorKW[key] = 0f; reactorFuel[key] = 0f;
            Matter fuel = ReactorRules.FuelFrom(p.Kind, tank, out float rich); // a Mass of Neutronium goes further
            float held = tank == null ? float.MaxValue : tank.Amount(fuel);
            bool on = vessel == null || vessel.IsOn(p), shutdown = heat.IsShutdown(p), hasFuel = held > 0f;
            if (!on || shutdown || !hasFuel)
            {
                if (ignited.Remove(key) && on && vessel != null && vessel.IsPiloted)
                    assembly.Announce(p.Label + " went out: " + (shutdown ? "too hot" : "no " + MatterInfo.DisplayName(fuel) + " in the hold"));
                reactorState[key] = !on ? "Off" : shutdown ? "<color=#FF6A5A>Shut down: too hot</color>" : "<color=#FFB45A>No " + MatterInfo.DisplayName(fuel) + " in the hold</color>";
                Show(p, 0f);
                continue;
            }
            bool running = true;
            if (ReactorRules.NeedsIgnition(p.Kind) && !ignited.Contains(key))
            {
                ignitionWait.TryGetValue(key, out float wait);
                wait -= dt;
                if (wait <= 0f)
                {
                    wait = ReactorRules.IgnitionRetrySeconds;
                    float kJ = ReactorRules.IgnitionKJFor(p.Kind, p.OutputScale);
                    if (tank == null || power == null || power.TrySpend(kJ)) // creative mode lights it for free
                    {
                        ignited.Add(key);
                        if (vessel != null && vessel.IsPiloted) assembly.Announce(p.Label + " ignited");
                    }
                }
                ignitionWait[key] = wait;
                running = ignited.Contains(key);
                if (!running)
                {
                    reactorState[key] = "<color=#FFB45A>Waiting for " + PartFacts.Num(ReactorRules.IgnitionKJFor(p.Kind, p.OutputScale)) + " kJ in the batteries to ignite</color>";
                    Show(p, 0f);
                    continue;
                }
            }
            bool overridden = OverrideOf(p);
            float throttle = ReactorRules.Throttle(heat.Temperature(p), MaxPowerOf(p), hasFuel, running, shutdown, overridden);
            float wanted = Mathf.Min(ReactorRules.FuelWanted(p.Kind, throttle, p.OutputScale, dt) / rich, held);
            float given = tank != null ? tank.Take(fuel, wanted) : wanted;
            float made = ReactorRules.HeatKJ(p.Kind, throttle, p.OutputScale, dt, ReactorRules.FuelWanted(p.Kind, throttle, p.OutputScale, dt), given * rich);
            if (made > 0f) heat.Produce(p, made / dt);
            reactorKW[key] = made / dt;
            reactorFuel[key] = given / dt;
            ReactorKW += made / dt;
            reactorState[key] = overridden ? "<color=#FFB45A>Overridden: full power, no hold</color>" : throttle > 0f ? "Running" : "Holding: nothing is taking its heat";
            // The core glows with the heat it makes, and dimly while it idles lit (a Fusion generator's plasma, a Fission core held hot).
            Show(p, Mathf.Max(0.1f, made / dt / Mathf.Max(1f, ReactorRules.FullKW(p.Kind) * p.OutputScale)));
        }
    }

    void RunPumps(ShipHeat heat, float dt)
    {
        if (heat == null) return;
        ShipThermal thermal = heat.Thermal;
        foreach (ReactorRules.PumpLine line in lines)
        {
            lineKW[line] = 0f;
            float shown = PumpLine(thermal, line, dt);
            foreach (ShipPart p in line.Pumps) Show(p, shown);
        }
    }

    /// <summary>Runs one line for this step; returns how hard it pumps, 0 to 1 (its sight glasses glow by it).</summary>
    float PumpLine(ShipThermal thermal, ReactorRules.PumpLine line, float dt)
    {
        if (!line.Connected) { lineState[line] = "<color=#FFB45A>Needs a part behind the line and another in front</color>"; return 0f; }
        string stop = null;
        foreach (ShipPart p in line.Pumps)
        {
            if (vessel != null && vessel.IsOff(p)) { stop = "Off"; break; }
            if (thermal.IsShutdown(p)) { stop = "<color=#FF6A5A>A pump is shut down: too hot</color>"; break; }
        }
        if (stop != null) { lineState[line] = stop; return 0f; }
        float kJ = ReactorRules.PumpKJ(line.CapKW, dt, thermal.StoredKJ(line.Intake), thermal.Temperature(line.Outlet), PartHeat.ShutdownC(line.Outlet.Kind));
        if (!(kJ > 0f))
        {
            lineState[line] = ReactorRules.OutletFactor(thermal.Temperature(line.Outlet), PartHeat.ShutdownC(line.Outlet.Kind)) <= 0f
                ? "<color=#FFB45A>Paused: the part in front is near its limit</color>" : "Idle: nothing to move";
            return 0f;
        }
        bool powered = true;
        foreach (ShipPart p in line.Pumps)
            if (power != null && !power.Draw(PowerUser.CoolantPumps, p.Id, p.PowerUse)) powered = false;
        if (!powered) { lineState[line] = "<color=#FF6A5A>No power</color>"; return 0f; }
        float got = thermal.Extract(line.Intake, kJ);
        thermal.AddHeat(line.Outlet, got);
        lineKW[line] = got / dt;
        lineState[line] = "Pumping";
        return Mathf.Clamp01(Mathf.Max(0.2f, got / dt / Mathf.Max(1f, line.CapKW)));
    }

    void Show(ShipPart p, float level) => assembly.ViewOf(p)?.SetFlame(level);

    // ------------------------------------------------------------------ the part panel

    public void Describe(ShipPart part, PartPanel panel)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (ReactorRules.IsReactor(part.Kind))
        {
            PartKey key = PartKey.Of(part);
            Matter fuel = ReactorRules.Fuel(part.Kind);
            panel.Section(part.Def.Name);
            panel.Readout("State", () => !part.Built ? "Not built yet" : reactorState.TryGetValue(key, out string s) ? s : "-");
            panel.Readout("Heat", () => part.Built ? Get(reactorKW, key).ToString("0", culture) + " kW  <size=80%><color=#7B8794>of " +
                (ReactorRules.FullKW(part.Kind) * part.OutputScale * MaxPowerOf(part)).ToString("0", culture) + "</color></size>" : "-");
            panel.Readout(MatterInfo.DisplayName(fuel), () =>
            {
                if (!part.Built) return "-";
                IMatterStore tank = vessel != null ? vessel.Storage : null;
                string rate = (Get(reactorFuel, key) * 3600f).ToString("0.#", culture) + " an hour";
                if (tank != null && ReactorRules.FuelFrom(part.Kind, tank, out _) != fuel) return rate + "  <size=80%><color=#7B8794>of Neutronium, " + tank.Amount(Matter.Neutronium).ToString("0.#", culture) + " in the hold</color></size>";
                return tank == null ? rate + " (free)" : rate + "  <size=80%><color=#7B8794>" + tank.Amount(fuel).ToString("0.#", culture) + " in the hold</color></size>";
            });
            if (ReactorRules.NeedsIgnition(part.Kind))
                panel.Readout("Ignition", () => ignited.Contains(key) ? "Lit" : PartFacts.Num(ReactorRules.IgnitionKJFor(part.Kind, part.OutputScale)) + " kJ from the batteries");
            if (vessel != null && vessel.Record != null)
            {
                var options = new List<string>();
                foreach (float f in ReactorRules.MaxPowerSteps) options.Add(Mathf.RoundToInt(f * 100f) + "%");
                panel.Choice("Max power", () => options, () => ReactorRules.MaxPowerStep(MaxPowerOf(part)),
                             i => { vessel.Record.Parts.Get(part).MaxPower = ReactorRules.MaxPowerSteps[i]; vessel.Fleet?.NoteChanged(); });
                OverrideToggle(part, panel);
            }
        }
        else if (part.Kind == PartKind.CombustionHeater && vessel != null && vessel.Record != null)
        {
            panel.Section("Combustion heater");
            OverrideToggle(part, panel);
        }
        else if (ReactorRules.IsPump(part.Kind))
        {
            panel.Section(part.Def.Name);
            panel.Readout("State", () => !part.Built ? "Not built yet" : lineOf.TryGetValue(part.Id, out var l) && lineState.TryGetValue(l, out string s) ? s : "-");
            panel.Readout("Moving", () => lineOf.TryGetValue(part.Id, out var l)
                ? Get(lineKW, l).ToString("0", culture) + " kW  <size=80%><color=#7B8794>of " + l.CapKW.ToString("0", culture) + "</color></size>" : "-");
            panel.Readout("From", () => lineOf.TryGetValue(part.Id, out var l) ? PartText(l.Intake) : "-");
            panel.Readout("To", () => lineOf.TryGetValue(part.Id, out var l) ? PartText(l.Outlet) : "-");
            panel.Readout("Pumps in line", () => lineOf.TryGetValue(part.Id, out var l) ? l.Pumps.Count.ToString(culture) : "-");
        }
    }

    /// <summary>The Override switch: the part stops holding its temperature and runs flat out (at its Max power) until it shuts down.</summary>
    void OverrideToggle(ShipPart part, PartPanel panel) =>
        panel.Toggle("Override: no temperature hold", () => OverrideOf(part), on => { vessel.Record.Parts.Get(part).Override = on; vessel.Fleet?.NoteChanged(); });

    string PartText(ShipPart p)
    {
        if (p == null) return "nothing";
        IShipHeat heat = assembly != null ? assembly.Heat : null;
        return heat == null ? p.Label : p.Label + "  <size=80%><color=#7B8794>" + Mathf.RoundToInt(heat.Temperature(p)) + " °C</color></size>";
    }

    static float Get<TKey>(Dictionary<TKey, float> d, TKey key) => d.TryGetValue(key, out float v) ? v : 0f;
}
