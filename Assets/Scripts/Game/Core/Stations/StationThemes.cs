using System;

/// <summary>What a Quest station specializes in: it shapes the blueprints it sells and the jobs it gives. The home station is General.</summary>
public enum StationTheme { General, Mining, Power, Propulsion, Industry }

/// <summary>Which theme a station has (from its id alone, so the map knows it without a visit) and which parts belong to each.</summary>
public static class StationThemes
{
    static readonly PartKind[] none = new PartKind[0];
    static readonly PartKind[] mining =
    {
        PartKind.Drill, PartKind.Grinder, PartKind.LaserCutter, PartKind.OozeBeam, PartKind.ChargeLauncher, PartKind.MassCannon, PartKind.MooringClamp,
        PartKind.TowingTether, PartKind.TractorProjector, PartKind.SensorArray, PartKind.StorageBay, PartKind.CargoBay,
    };
    static readonly PartKind[] power =
    {
        PartKind.Battery, PartKind.SolarGenerator, PartKind.ThermalGenerator, PartKind.CombustionHeater, PartKind.RadioisotopeHeater, PartKind.FissionGenerator,
        PartKind.FusionGenerator, PartKind.Radiator, PartKind.HeatSink, PartKind.CoolantPump, PartKind.CryoniteCoolantPump, PartKind.Insulation,
        PartKind.FusionConverter, PartKind.FissionConverter, PartKind.ShieldGenerator,
    };
    static readonly PartKind[] propulsion =
    {
        PartKind.Thruster, PartKind.PhotonThruster, PartKind.PropellantOmniThruster, PartKind.PhotonOmniThruster, PartKind.Gyroscope, PartKind.Hyperdrive,
        PartKind.Scoop, PartKind.Hull, PartKind.ReinforcedHull,
    };
    static readonly PartKind[] industry =
    {
        PartKind.Fabricator, PartKind.Assembler, PartKind.Factory, PartKind.Refinery, PartKind.Electrolysis, PartKind.BuilderBay, PartKind.TransportBay,
        PartKind.DockingArm, PartKind.StorageBay, PartKind.CargoBay,
    };

    /// <summary>A station's theme. Id 0 is the home station.</summary>
    public static StationTheme Of(long generatedId) =>
        generatedId == 0 ? StationTheme.General : (StationTheme)(1 + (int)(SeedHash.Hash(generatedId, 0x5448454D45) % 4UL));

    /// <summary>The parts of a theme (none for General: anything goes).</summary>
    public static PartKind[] Parts(StationTheme theme)
    {
        switch (theme)
        {
            case StationTheme.Mining: return mining;
            case StationTheme.Power: return power;
            case StationTheme.Propulsion: return propulsion;
            case StationTheme.Industry: return industry;
            default: return none;
        }
    }

    public static bool Has(StationTheme theme, PartKind kind) => Array.IndexOf(Parts(theme), kind) >= 0;

    /// <summary>The theme in a word, for the map and the station window ("Mining"); empty for General.</summary>
    public static string Name(StationTheme theme) => theme == StationTheme.General ? "" : theme.ToString();
}
