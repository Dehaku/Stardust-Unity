using System.Collections.Generic;

/// <summary>
/// The build palette's pages (its category filters), grouped by what the parts are for, as many parts as a page needs. Every part is on
/// exactly one page.
/// </summary>
public static class PalettePages
{
    /// <summary>One page: a name and the parts on it, in key order.</summary>
    public sealed class Page
    {
        public string Name { get; }
        public IReadOnlyList<PartKind> Kinds { get; }
        public Page(string name, params PartKind[] kinds) { Name = name; Kinds = kinds; }
    }

    static readonly Page[] pages =
    {
        new Page("Structure", PartKind.Hull, PartKind.ReinforcedHull, PartKind.Cockpit, PartKind.StorageBay, PartKind.CargoBay,
            PartKind.MooringClamp, PartKind.BuilderBay, PartKind.TransportBay, PartKind.SensorArray, PartKind.DockingArm),
        new Page("Flight and power", PartKind.Thruster, PartKind.PhotonThruster, PartKind.MooviumThruster, PartKind.PropellantOmniThruster,
            PartKind.PhotonOmniThruster, PartKind.MooviumOmniThruster,
            PartKind.Gyroscope, PartKind.Battery, PartKind.SolarGenerator, PartKind.Hyperdrive, PartKind.WarpDrive),
        new Page("Mining", PartKind.Grinder, PartKind.TowingTether, PartKind.TractorProjector, PartKind.MassCannon, PartKind.LaserCutter, PartKind.ChargeLauncher,
            PartKind.Drill, PartKind.OozeBeam, PartKind.Scoop),
        new Page("Industry", PartKind.Fabricator, PartKind.Assembler, PartKind.Refinery, PartKind.Electrolysis, PartKind.Factory,
            PartKind.MooviumProducer, PartKind.GravititeProducer, PartKind.Helium3Producer, PartKind.CryoniteProducer,
            PartKind.FusionConverter, PartKind.FissionConverter),
        new Page("Heat and power", PartKind.Radiator, PartKind.HeatSink, PartKind.Insulation, PartKind.ThermalGenerator, PartKind.CombustionHeater, PartKind.RadioisotopeHeater, PartKind.FissionGenerator,
            PartKind.FusionGenerator, PartKind.CoolantPump, PartKind.CryoniteCoolantPump, PartKind.ShieldGenerator),
    };

    public static int Count => pages.Length;

    public static Page Get(int page) => pages[Wrap(page)];

    /// <summary>The page number, wrapped into range: before the first is the last, after the last is the first.</summary>
    public static int Wrap(int page) => ((page % pages.Length) + pages.Length) % pages.Length;

    /// <summary>The page a part is on.</summary>
    public static int PageOf(PartKind kind)
    {
        for (int p = 0; p < pages.Length; p++)
            for (int i = 0; i < pages[p].Kinds.Count; i++)
                if (pages[p].Kinds[i] == kind) return p;
        return 0;
    }
}
