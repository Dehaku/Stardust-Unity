using System.Collections.Generic;

/// <summary>
/// Which parts have an On/Off switch (PartState.On), and the rule for the radiators' N key. An Off part draws no power, makes no heat and does nothing
/// (a battery that is Off is left out of its network and keeps its charge). Mooring clamps and docking arms are not switched: they engage and release.
/// Plain C#.
/// </summary>
public static class PartSwitches
{
    /// <summary>The part kind has an On/Off switch.</summary>
    public static bool IsSwitchable(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.Grinder:
            case PartKind.Drill:
            case PartKind.CombustionHeater:
            case PartKind.RadioisotopeHeater:
            case PartKind.Radiator:
            case PartKind.ThermalGenerator:
            case PartKind.SolarGenerator:
            case PartKind.Battery:
            case PartKind.Refinery:
            case PartKind.Electrolysis:
            case PartKind.Fabricator:
            case PartKind.Assembler:
            case PartKind.Factory:
            case PartKind.SensorArray:
            case PartKind.BuilderBay:
            case PartKind.FissionGenerator:
            case PartKind.FusionGenerator:
            case PartKind.CoolantPump:
            case PartKind.CryoniteCoolantPump:
            case PartKind.Scoop:
            case PartKind.MooviumProducer:
            case PartKind.GravititeProducer:
            case PartKind.Helium3Producer:
            case PartKind.CryoniteProducer:
            case PartKind.FusionConverter:
            case PartKind.FissionConverter:
            case PartKind.ShieldGenerator:
                return true;
            default:
                return false;
        }
    }

    /// <summary>What the "All ... on this ship" buttons call the parts: "grinders", "radiators".</summary>
    public static string Plural(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.Grinder: return "grinders";
            case PartKind.Drill: return "drills";
            case PartKind.CombustionHeater: return "combustion heaters";
            case PartKind.RadioisotopeHeater: return "isotope heaters";
            case PartKind.Radiator: return "radiators";
            case PartKind.ThermalGenerator: return "thermal generators";
            case PartKind.SolarGenerator: return "solar panels";
            case PartKind.Battery: return "batteries";
            case PartKind.Refinery: return "refineries";
            case PartKind.Electrolysis: return "electrolysis machines";
            case PartKind.Fabricator: return "fabricators";
            case PartKind.Assembler: return "assemblers";
            case PartKind.Factory: return "factories";
            case PartKind.SensorArray: return "sensor arrays";
            case PartKind.BuilderBay: return "builder bays";
            case PartKind.FissionGenerator: return "fission generators";
            case PartKind.FusionGenerator: return "fusion generators";
            case PartKind.CoolantPump: return "coolant pumps";
            case PartKind.CryoniteCoolantPump: return "cryonite coolant pumps";
            case PartKind.Scoop: return "scoops";
            case PartKind.MooviumProducer: return "Moovium producers";
            case PartKind.GravititeProducer: return "Gravitite producers";
            case PartKind.Helium3Producer: return "Helium-3 producers";
            case PartKind.CryoniteProducer: return "Cryonite producers";
            case PartKind.FusionConverter: return "fusion converters";
            case PartKind.FissionConverter: return "fission converters";
            case PartKind.ShieldGenerator: return "shield generators";
            default: return kind.ToString().ToLowerInvariant() + "s";
        }
    }

    /// <summary>
    /// What the N key does to a set of switchable parts: the opposite of the majority. More than half on: all go Off. Otherwise (half, or fewer on, or
    /// none) all go On. With no parts it says On.
    /// </summary>
    public static bool NextForAll(int on, int total) => !(on * 2 > total);

    /// <summary>Whether the part is on in a ship's states (a part with no state yet is on).</summary>
    public static bool IsOn(PartStates states, ShipPart part) => states == null || !states.TryGet(PartKey.Of(part), out PartState s) || s.On;

    /// <summary>Counts the built parts of a kind in a design, and how many of them are on.</summary>
    public static void Count(ShipDesign design, PartStates states, PartKind kind, out int on, out int total)
    {
        on = 0; total = 0;
        foreach (ShipPart p in design.Parts)
        {
            if (p.Kind != kind || !p.Built) continue;
            total++;
            if (IsOn(states, p)) on++;
        }
    }

    /// <summary>Switches every built part of a kind on or off; returns how many changed.</summary>
    public static int SetAll(ShipDesign design, PartStates states, PartKind kind, bool on)
    {
        int changed = 0;
        foreach (ShipPart p in design.Parts)
        {
            if (p.Kind != kind || !p.Built) continue;
            PartState s = states.Get(p);
            if (s.On == on) continue;
            s.On = on;
            changed++;
        }
        return changed;
    }
}
