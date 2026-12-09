using System;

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
    /// <summary>
    /// The widest bounding radius an asteroid can have, in metres. Two asteroids further apart than MinGap plus twice this never conflict,
    /// and the generator only compares neighbouring cells, so it must stay under (2 - Jitter) * CellSize / 2 - MinGap / 2 (47.5 m).
    /// The biggest, lumpiest asteroid reaches about 32 m.
    /// </summary>
    public const double MaxBoundingRadius = 40.0;

    // ---- spin
    /// <summary>The chance an asteroid spins at all.</summary>
    public const double SpinChance = 0.10;
    /// <summary>A spinning asteroid turns this slowly, in degrees a second.</summary>
    public const double MinSpin = 0.3, MaxSpin = 3.0;

    // ---- shape
    // Small bodies haven't the gravity to pull themselves round, so an asteroid's roughness runs from smooth (MinLump to MaxLump, with
    // MinLumpsPerRadius to MaxLumpsPerRadius lumps) to as rough as the home asteroids (HomeLump, HomeLumpsPerRadius), and the smaller it
    // is the rougher it tends to be: see Roughness.
    /// <summary>How far the noise pushes a smooth asteroid's surface in and out, as a fraction of its radius.</summary>
    public const double MinLump = 0.05, MaxLump = 0.14;
    /// <summary>How many lumps a smooth asteroid has from its centre to its surface (the noise's cycles per radius).</summary>
    public const double MinLumpsPerRadius = 0.6, MaxLumpsPerRadius = 1.2;
    /// <summary>The home asteroids' shape (Body Shape: Radius 0.236, Lumpiness 0.186, Lump Frequency 7.9): lumps of 0.79 of the radius, 1.86 per radius.</summary>
    public const double HomeLump = 0.186 / 0.236, HomeLumpsPerRadius = 7.9 * 0.236;
    /// <summary>Noise layers: a smooth asteroid's, and the roughest's (as the home asteroids').</summary>
    public const int SmoothDetailLayers = 3, RoughDetailLayers = 5;

    /// <summary>
    /// How rough an asteroid is, 0 (smooth) to 1 (as rough as the home asteroids), from a random roll (0 to 1) and its Mass: the smallest
    /// come out 0.25 to 1, the biggest 0 to 0.7.
    /// </summary>
    public static double Roughness(double roll, double mass)
    {
        double smallness = 1.0 - (System.Math.Log10(System.Math.Max(MinMass, mass)) - System.Math.Log10(MinMass)) / (System.Math.Log10(MaxMass) - System.Math.Log10(MinMass));
        smallness = System.Math.Max(0.0, System.Math.Min(1.0, smallness));
        return System.Math.Max(0.0, System.Math.Min(1.0, roll * 0.85 + smallness * 0.4 - 0.15));
    }

    /// <summary>Noise layers for a lump fraction: more for rougher asteroids.</summary>
    public static int DetailLayersFor(double lumpFraction)
    {
        double t = (lumpFraction - MaxLump) / (HomeLump - MaxLump);
        t = System.Math.Max(0.0, System.Math.Min(1.0, t));
        return SmoothDetailLayers + (int)System.Math.Round(t * (RoughDetailLayers - SmoothDetailLayers));
    }

    // ---- the home area
    /// <summary>
    /// The home area is galactic zero, where the ship starts, with the three stations of the Stardust scene around it. Everything else
    /// at home is generated (the home field is centred on zero), so only these are kept clear: nothing is generated with its bounding
    /// sphere nearer than StartClearance to zero, or than StationClearance to a station's centre, in metres.
    /// </summary>
    public const double StartClearance = 60.0;
    /// <summary>From a station's centre to an asteroid's bounding sphere (the stations are about 80 m across), in metres.</summary>
    public const double StationClearance = 100.0;
    /// <summary>Where the home stations are, from galactic zero, in metres (the scene builder places them here).</summary>
    public static readonly Double3 TradeStationAt = new Double3(240.0, 20.0, 150.0);
    public static readonly Double3 CargoStationAt = new Double3(-250.0, -20.0, 60.0);
    public static readonly Double3 QuestStationAt = new Double3(20.0, 140.0, 340.0);
    /// <summary>The home stations' places, for the clearance.</summary>
    public static readonly Double3[] HomeStations = { TradeStationAt, CargoStationAt, QuestStationAt };
    /// <summary>Only this near zero can anything be inside the home area's clearance, in metres.</summary>
    public const double HomeAreaReach = 600.0;

    /// <summary>A body at this place (from galactic zero) with this bounding radius stays clear of the start and the home stations.</summary>
    public static bool ClearOfHome(double x, double y, double z, double bound)
    {
        if (Math.Sqrt(x * x + y * y + z * z) - bound < StartClearance) return false;
        foreach (Double3 s in HomeStations)
        {
            double dx = x - s.X, dy = y - s.Y, dz = z - s.Z;
            if (Math.Sqrt(dx * dx + dy * dy + dz * dz) - bound < StationClearance) return false;
        }
        return true;
    }

    // ---- fields and voids (see GalaxyLayout)
    /// <summary>Width of a field cell, in sectors. Odd, so a field cell is centred on a sector.</summary>
    public const int FieldCellSectors = 7;
    /// <summary>The chance a field cell holds a field. The rest is void.</summary>
    public const double FieldChance = 0.7;
    /// <summary>Space kept empty inside every field cell's edge, in metres: fields in neighbouring cells are at least twice this apart.</summary>
    public const double FieldKeepOut = 1500.0;
}
