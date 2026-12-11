using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the heaters (milestone 17). A Combustion heater burns Propellant from the ship's tank (the one ShipFlight uses: PropellantSource, else the player's
/// storage; creative mode burns nothing) while a Thermal generator touches it, it has fuel and is not shut down; its burn follows its own temperature
/// (ThermalRules.Throttle) so it holds near 350 C. A Radioisotope heater makes its constant heat whenever it is not shut down. Both put their heat into
/// their own part (IShipHeat.Produce); ShipThermal then conducts it to the generators. Everything here is per part, local to the ship: nothing holds a
/// world position, so an origin shift changes nothing. Put it on the ship root (player's and vessels'; the builder adds it).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class HeatGenerators : MonoBehaviour
{
    ShipAssembly assembly;
    PlayerShip player;
    ShipFlight flight;
    FleetVessel vessel;
    readonly List<ShipPart> heaters = new List<ShipPart>();
    readonly List<ShipPart> isotopes = new List<ShipPart>();
    readonly Dictionary<int, bool> touches = new Dictionary<int, bool>();

    /// <summary>Propellant the heaters burn now, per second (the HUD's fuel panel may add it to the thrusters' burn).</summary>
    public float BurnPerSecond { get; private set; }
    void Awake() { assembly = GetComponent<ShipAssembly>(); player = GetComponent<PlayerShip>(); flight = GetComponent<ShipFlight>(); vessel = GetComponent<FleetVessel>(); }
    void OnEnable() { if (assembly != null) { assembly.Changed += Rescan; Rescan(); } }
    void OnDisable() { if (assembly != null) assembly.Changed -= Rescan; }

    void Rescan()
    {
        heaters.Clear(); isotopes.Clear(); touches.Clear();
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart p in assembly.Design.Parts)
        {
            if (!p.Built) continue;
            if (p.Kind == PartKind.CombustionHeater) { heaters.Add(p); touches[p.Id] = ThermalRules.TouchesGenerator(assembly.Design, p); }
            else if (p.Kind == PartKind.RadioisotopeHeater) isotopes.Add(p);
        }
    }

    void FixedUpdate()
    {
        BurnPerSecond = 0f;
        IShipHeat heat = assembly != null ? assembly.Heat : null;
        if (heat == null) return;
        float dt = Time.fixedDeltaTime;
        foreach (ShipPart p in isotopes)
            if (!heat.IsShutdown(p)) heat.Produce(p, ThermalRules.RadioKW * p.OutputScale);
        if (heaters.Count == 0) return;
        // A ship docked as a member of a group has its systems dormant (DockGroups): its heaters wait. The isotope above is not a system; it always decays.
        if (vessel != null && vessel.Docked) return;
        ShipStorage tank = flight?.PropellantSource ?? (player != null && player.State != null && !player.Creative ? player.State.Storage : null);
        foreach (ShipPart p in heaters)
        {
            float burnable = tank == null ? float.MaxValue : ThermalRules.Burnable(tank.Amount(Matter.Propellant));   // the last 10 stay for the thrusters
            bool hasFuel = burnable > 0f;
            float throttle = ThermalRules.HeaterThrottle(heat.Temperature(p), hasFuel, heat.IsShutdown(p), touches[p.Id]);
            if (throttle <= 0f) continue;
            float wanted = ThermalRules.Burn(throttle, p.OutputScale, dt);
            wanted = Mathf.Min(wanted, burnable);
            float given = tank != null ? tank.Take(Matter.Propellant, wanted) : wanted;
            float kJ = ThermalRules.HeaterHeatKJ(throttle, p.OutputScale, dt, wanted, given);
            if (kJ > 0f) heat.Produce(p, kJ / dt);
            BurnPerSecond += given / dt;
        }
    }
}
