/// <summary>How hot a kind of part may get before it shuts down (PARTS.md Shutdown temperatures).</summary>
public enum HeatGroup
{
    /// <summary>Shuts down at 150°C.</summary>
    Electronics,
    /// <summary>Shuts down at 400°C.</summary>
    Machinery,
    /// <summary>Shuts down at 500°C.</summary>
    Structure,
    /// <summary>Shuts down at 1,000°C.</summary>
    HotParts,
}

/// <summary>
/// Heat facts per kind of part (PARTS.md): its shutdown group and the heat it makes while working. A part that works calls
/// IShipHeat.Produce(part, PartHeat.WorkKW(kind) * share) each physics step, with share the fraction of full output it ran at.
/// </summary>
public static class PartHeat
{
    /// <summary>Ambient temperature: where parts start and what a shut-down part must cool back to, in °C.</summary>
    public const float AmbientC = 21f;

    /// <summary>Heat made at full work by a part with Low, Medium or High heat in PARTS.md, in kW (tuned so the starter ship is safe with radiators on and overheats in a minute or two without them).</summary>
    public const float LowKW = 5f, MediumKW = 20f, HighKW = 40f;
    /// <summary>The grinder makes all of its 100 kW of electricity as heat, more than a High part.</summary>
    public const float GrinderKW = 100f;
    /// <summary>
    /// A Laser cutter's heat while cutting. Most of its 1 MW leaves in the beam; what stays is far more than any other part's, so a long cut
    /// needs radiators (High heat in PARTS.md). A starting value for the LASER work to tune.
    /// </summary>
    public const float LaserKW = 150f;
    /// <summary>A Hyperdrive's heat while it runs, per block, in kW (High in PARTS.md, but running for a whole jump: tuned so a ship with its radiators blocked can make about a 40 km trip).</summary>
    public const float HyperKW = 40f;

    public static HeatGroup Group(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.Gyroscope: case PartKind.Battery: case PartKind.TowingTether: case PartKind.TractorProjector: case PartKind.ShieldGenerator: case PartKind.BuilderBay: case PartKind.Cockpit:
            case PartKind.PhotonThruster: case PartKind.Fabricator: case PartKind.Assembler: case PartKind.Electrolysis: case PartKind.Factory:
            case PartKind.MooviumOmniThruster: case PartKind.PhotonOmniThruster: case PartKind.MooviumThruster:
            case PartKind.MooviumProducer: case PartKind.GravititeProducer: case PartKind.Helium3Producer: case PartKind.CryoniteProducer:
            case PartKind.LaserCutter: case PartKind.Hyperdrive: case PartKind.WarpDrive: case PartKind.TransportBay: case PartKind.SensorArray: case PartKind.OozeBeam:
                return HeatGroup.Electronics;
            case PartKind.SolarGenerator: case PartKind.Grinder: case PartKind.Refinery: case PartKind.CargoBay: case PartKind.MooringClamp:
            case PartKind.MassCannon: case PartKind.ChargeLauncher: case PartKind.Drill:
            case PartKind.RadioisotopeHeater: case PartKind.Scoop:
                return HeatGroup.Machinery;
            case PartKind.Thruster: case PartKind.ReinforcedHull: case PartKind.CombustionHeater: case PartKind.PropellantOmniThruster:
            case PartKind.ThermalGenerator: case PartKind.FissionGenerator: case PartKind.FusionGenerator: case PartKind.CoolantPump: case PartKind.CryoniteCoolantPump:
            case PartKind.FusionConverter: case PartKind.FissionConverter:
                return HeatGroup.HotParts;
            default:
                return HeatGroup.Structure;
        }
    }

    /// <summary>The temperature the part shuts down at, in °C.</summary>
    public static float ShutdownC(PartKind kind)
    {
        switch (Group(kind))
        {
            case HeatGroup.Electronics: return 150f;
            case HeatGroup.Machinery: return 400f;
            case HeatGroup.HotParts: return 1000f;
            default: return 500f;
        }
    }

    /// <summary>Heat a block of an ordinary part holds per Mass, per °C (kJ). A 10 Mass block holds 2 kJ per degree.</summary>
    public const float SpecificHeat = 0.2f;
    /// <summary>A heat sink holds this many times as much as an ordinary part of the same Mass.</summary>
    public const float HeatSinkFactor = 10f;
    /// <summary>The Grinder and Refinery are 5 x 5 x 5 housings round a small working core, so they hold only this share of what their Mass would suggest.</summary>
    public const float BigMachineFactor = 0.15f;

    /// <summary>The heat a tier 1 part holds per degree, in kJ per °C: its Mass times the specific heat (a heat sink: ten times that, a big machine: far less).</summary>
    public static float Capacity(PartDef def) => Capacity(def, 1);

    /// <summary>The heat a part of this tier holds per degree, in kJ per °C: the same rule on its Mass, and a heat sink also gets the size bonus.</summary>
    public static float Capacity(PartDef def, int tier)
    {
        float mass = def.MassAt(tier);
        if (def.Kind == PartKind.HeatSink) return mass * SpecificHeat * HeatSinkFactor * PartDef.BonusAt(def.ClampTier(tier));
        bool bigMachine = def.Kind == PartKind.Grinder || def.Kind == PartKind.Refinery;
        return mass * SpecificHeat * (bigMachine ? BigMachineFactor : 1f);
    }

    /// <summary>The heat a placed part holds per degree, in kJ per °C.</summary>
    public static float Capacity(ShipPart part) => Capacity(part.Def, part.Tier);

    /// <summary>Heat a placed part makes while working at full output, in kW: the tier 1 figure times its blocks (the Hyperdrive: its tier).</summary>
    public static float WorkKW(ShipPart part) => WorkKW(part.Kind) * part.UseScale;

    /// <summary>Heat the part makes while working at full output (tier 1), in kW. 0 for parts that make none.</summary>
    public static float WorkKW(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.Thruster: return HighKW;
            case PartKind.Grinder: return GrinderKW;
            case PartKind.LaserCutter: return LaserKW;
            case PartKind.OozeBeam: return HighKW;
            case PartKind.Hyperdrive: return HyperKW;
            case PartKind.WarpDrive: return HighKW;
            case PartKind.MassCannon: case PartKind.ChargeLauncher: return LowKW;
            case PartKind.PhotonThruster: case PartKind.Fabricator: case PartKind.Assembler: case PartKind.Refinery: case PartKind.Drill: case PartKind.Factory: return MediumKW;
            case PartKind.MooviumThruster: case PartKind.ShieldGenerator: return MediumKW;
            case PartKind.FusionConverter: case PartKind.FissionConverter: return ConverterRules.FullHeatKW;
            // An omni-thruster, each way it pushes: its share of its normal thruster's heat.
            case PartKind.PropellantOmniThruster: return HighKW * PartDef.OmniShare;
            case PartKind.MooviumOmniThruster: case PartKind.PhotonOmniThruster: return MediumKW * PartDef.OmniShare;
            case PartKind.TowingTether: case PartKind.TractorProjector: case PartKind.BuilderBay: case PartKind.Cockpit: case PartKind.Electrolysis: case PartKind.Battery: case PartKind.SensorArray:
            case PartKind.SolarGenerator: case PartKind.Gyroscope:
            case PartKind.MooviumProducer: case PartKind.GravititeProducer: case PartKind.Helium3Producer: case PartKind.CryoniteProducer:
                return LowKW;
            default: return 0f;
        }
    }
}
