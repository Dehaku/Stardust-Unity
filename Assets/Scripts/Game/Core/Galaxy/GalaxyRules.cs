/// <summary>The numbers asteroid generation is built on. Change them here; the generator, the layout and the tests all read them.</summary>
public static class GalaxyRules
{
    // ---- asteroids (BODIES.md: Mass 10 to 100,000)
    public const double MinMass = 10.0;
    public const double MaxMass = 100000.0;

    // ---- spacing
    /// <summary>The least gap between two asteroids' surfaces, in metres.</summary>
    public const double MinGap = 25.0;
    /// <summary>
    /// Width of a generation cell, in metres: at most one asteroid is placed in each. It divides a sector (2 km) into CellsPerSector^3 cells,
    /// and sets how dense a field is: about one asteroid per cell, so the surfaces of neighbours are mostly 25 to 100 m apart.
    /// </summary>
    public const double CellSize = 100.0;
    public const int CellsPerSector = 20; // GalacticPosition.SectorSize / CellSize
    /// <summary>How far, as a fraction of a cell, an asteroid may sit from its cell's centre along each axis (0.8 keeps it in the middle 80%).</summary>
    public const double Jitter = 0.8;
    /// <summary>The widest bounding radius an asteroid can have, in metres. Two asteroids further apart than MinGap plus twice this never conflict.</summary>
    public const double MaxBoundingRadius = 20.0;

    // ---- spin
    /// <summary>The chance an asteroid spins at all.</summary>
    public const double SpinChance = 0.10;
    /// <summary>A spinning asteroid turns this slowly, in degrees a second.</summary>
    public const double MinSpin = 0.3, MaxSpin = 3.0;

    // ---- shape: how far the noise pushes the surface in and out, as a fraction of the radius
    public const double MinLump = 0.05, MaxLump = 0.14;
    /// <summary>How many lumps fit around a body: Body Shape's Lump Frequency.</summary>
    public const double MinLumpFrequency = 2.5, MaxLumpFrequency = 5.0;

    // ---- the home area
    /// <summary>
    /// Everything in the Stardust scene (the stations, the hand-placed asteroids) is the home area, centred on galactic zero. Nothing is
    /// generated nearer than this to it, to the nearest point of the asteroid's bounding sphere, in metres. The furthest station edge is
    /// about 410 m out.
    /// </summary>
    public const double HomeClearance = 650.0;

    // ---- fields and voids (see GalaxyLayout)
    /// <summary>Width of a field cell, in sectors. Odd, so a field cell is centred on a sector.</summary>
    public const int FieldCellSectors = 7;
    /// <summary>The chance a field cell holds a field. The rest is void.</summary>
    public const double FieldChance = 0.7;
    /// <summary>Space kept empty inside every field cell's edge, in metres: fields in neighbouring cells are at least twice this apart.</summary>
    public const double FieldKeepOut = 1500.0;
}
