using System.Collections.Generic;

/// <summary>
/// The build palette split into pages of at most ten parts, so keys 1 to 9 and 0 reach every part. Pages are grouped by what the
/// parts are for. Every part is on exactly one page.
/// </summary>
public static class PalettePages
{
    /// <summary>Parts on one page, the keys 1 to 9 and 0.</summary>
    public const int PageSize = 10;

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
        new Page("Flight and power", PartKind.Thruster, PartKind.PhotonThruster, PartKind.Gyroscope, PartKind.Battery,
            PartKind.SolarGenerator, PartKind.Radiator, PartKind.HeatSink, PartKind.Insulation, PartKind.Hyperdrive),
        new Page("Mining", PartKind.Grinder, PartKind.TowingTether, PartKind.MassCannon, PartKind.LaserCutter, PartKind.ChargeLauncher,
            PartKind.Drill, PartKind.OozeBeam),
        new Page("Industry", PartKind.Fabricator, PartKind.Assembler, PartKind.Refinery, PartKind.Electrolysis, PartKind.Factory),
        new Page("Thermal", PartKind.ThermalGenerator, PartKind.CombustionHeater, PartKind.RadioisotopeHeater),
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

    /// <summary>The part on a key (0 is the first key, 9 the key marked 0) of a page, or false when the page has no part there.</summary>
    public static bool TryKindAt(int page, int slot, out PartKind kind)
    {
        IReadOnlyList<PartKind> kinds = Get(page).Kinds;
        bool found = slot >= 0 && slot < kinds.Count;
        kind = found ? kinds[slot] : PartKind.Hull;
        return found;
    }

    /// <summary>The key label of a slot: 1 to 9, then 0.</summary>
    public static int KeyLabel(int slot) => (slot + 1) % PageSize;
}
