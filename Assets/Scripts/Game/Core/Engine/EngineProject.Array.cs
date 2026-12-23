using System;
using System.Collections.Generic;

/// <summary>
/// One asteroid the tractor array is reeling in. It is only data: the world has it as used up from the moment it is picked, and this is what is left of
/// it (where it is, its Mass and what it is made of) until the ground grinder has it.
/// </summary>
public sealed class EngineHaul
{
    public string Id;
    public GalacticPosition Position;
    public double Mass;
    public float Radius;
    public int Variant;
    public AsteroidMakeup Makeup;
    /// <summary>It is at the grinder and the vault has no room for it.</summary>
    public bool Waiting;
    /// <summary>How far it has sunk into the grinder's mouth, 0 to 1.</summary>
    public float Sunk;

    /// <summary>"Regolith with Gold": its rock and the ore it has the most of.</summary>
    public string Name
    {
        get
        {
            float[] shares = Makeup.Shares();
            int best = 0;
            for (int i = 1; i < shares.Length; i++) if (best == 0 || shares[i] > shares[best]) best = i;
            string rock = MatterInfo.DisplayName(Makeup.Natural);
            return best > 0 ? rock + " with " + MatterInfo.DisplayName(Makeup.Elements[best - 1]) : rock;
        }
    }
}

/// <summary>
/// The tractor array: beams that reel asteroids in to the ground grinder by themselves, wherever the player is. They move as data (galactic positions), so
/// nothing is loaded for it. Choosing them is ArraySearch's; the game draws them and tells the world they are used up (EngineRunner.Array).
/// </summary>
public sealed partial class EngineProject
{
    public const int ArrayBeams = 4;
    /// <summary>Metres a second along the way, and down into the mouth.</summary>
    public const double HaulSpeed = 80.0, SinkSpeed = 14.0;
    /// <summary>They stop this high over the mouth, then sink to this far under it. On the way they keep this clear of the planet.</summary>
    public const double HoverHeight = 160.0, SinkDepth = 44.0, PlanetClearance = 90.0;

    readonly List<EngineHaul> hauls = new List<EngineHaul>();
    public IReadOnlyList<EngineHaul> Hauls => hauls;
    /// <summary>Switched on by the player. Off, it brings in what it holds and takes no more.</summary>
    public bool ArrayOn { get; set; }
    /// <summary>It takes only asteroids that hold this matter (null: any).</summary>
    public Matter? ArrayWants { get; set; }
    /// <summary>The Mass it has brought in, in all.</summary>
    public double ArrayMass { get; private set; }

    /// <summary>The Mass on its way: the vault must keep room for it.</summary>
    public double HaulMass { get { double sum = 0.0; foreach (EngineHaul h in hauls) sum += h.Mass; return sum; } }
    /// <summary>A beam is free, it is on, and what it feeds is built.</summary>
    public bool ArrayReady => ArrayOn && hauls.Count < ArrayBeams && Done(EngineSection.TractorArray) && Done(EngineSection.GroundGrinder) && Done(EngineSection.Vault);

    /// <summary>A beam takes this asteroid. The caller has already told the world that it is used up.</summary>
    public EngineHaul Haul(GeneratedAsteroid rock, int variant)
    {
        var h = new EngineHaul { Id = rock.Id.Key, Position = rock.Position, Mass = rock.Mass, Radius = rock.BoundingRadius, Variant = variant, Makeup = rock.Makeup() };
        hauls.Add(h);
        return h;
    }

    /// <summary>
    /// Moves what the beams hold for some seconds: round the planet (never through it) to over the mouth, then down into it, where it is ground into the vault.
    /// Up is the way out of the planet at the site. Returns how many were ground.
    /// </summary>
    public int StepArray(double seconds, GalacticPosition planet, GalacticPosition mouth, Double3 up)
    {
        if (!(seconds > 0.0)) return 0;
        int ground = 0;
        double surface = (mouth - planet).Length;
        GalacticPosition hover = mouth + up * HoverHeight;
        for (int i = hauls.Count - 1; i >= 0; i--)
        {
            EngineHaul h = hauls[i];
            double left = seconds;
            if (h.Sunk <= 0f)
            {
                double far = Math.Max(0.0, (hover - h.Position).Length);
                double step = Math.Min(far, HaulSpeed * left);
                h.Position = Toward(h.Position, hover, step, planet, surface + PlanetClearance);
                if ((hover - h.Position).Length > 0.5) continue;
                left = Math.Max(0.0, left - far / HaulSpeed);
                h.Position = hover;
                h.Waiting = WhyNotGrind(h.Mass) != null;
                if (h.Waiting) continue;
            }
            h.Sunk = (float)Math.Min(1.0, h.Sunk + left * SinkSpeed / (HoverHeight + SinkDepth) + 1e-6);
            h.Position = mouth + up * (HoverHeight - h.Sunk * (HoverHeight + SinkDepth));
            if (h.Sunk < 1f) continue;
            if (!(Grind(h.Makeup, h.Mass) > 0.0)) { h.Sunk = 0f; h.Waiting = true; h.Position = hover; continue; } // the vault filled meanwhile
            ArrayMass += h.Mass;
            hauls.RemoveAt(i);
            ground++;
        }
        return ground;
    }

    /// <summary>One step of the way to a place, round a ball that is in the way: straight when the line is clear of it, else along the ball (and in to it).</summary>
    static GalacticPosition Toward(GalacticPosition from, GalacticPosition to, double step, GalacticPosition ball, double radius)
    {
        Double3 line = to - from;
        double length = line.Length;
        if (length < 1e-6 || step >= length) return to;
        Double3 along = line * (1.0 / length), out_ = from - ball;
        double height = out_.Length;
        double nearest = -out_.Dot(along); // how far along the line it comes nearest to the ball's middle
        bool blocked = nearest > 0.0 && nearest < length && (out_ + along * nearest).Length < radius;
        if (!blocked || height < 1e-6) return from + along * step;
        Double3 outward = out_ * (1.0 / height);
        Double3 side = along - outward * along.Dot(outward);
        if (side.Length < 1e-3) // straight over the far side: any way round will do
        {
            Double3 any = Math.Abs(outward.X) < 0.9 ? new Double3(1, 0, 0) : new Double3(0, 1, 0);
            side = any - outward * any.Dot(outward);
        }
        side = side * (1.0 / side.Length);
        double down = Math.Max(-1.0, Math.Min(1.0, (height - radius) / Math.Max(50.0, radius * 0.5)));
        Double3 way = side - outward * down;
        return from + way * (step / way.Length);
    }

    partial void SaveArray(EngineSave data)
    {
        data.arrayOn = ArrayOn;
        data.arrayWants = ArrayWants.HasValue ? ArrayWants.Value.ToString() : "";
        data.arrayMass = ArrayMass;
        data.hauls = new EngineHaulSave[hauls.Count];
        for (int i = 0; i < hauls.Count; i++)
        {
            EngineHaul h = hauls[i];
            Matter[] palette = h.Makeup.Palette();
            var names = new string[palette.Length];
            for (int m = 0; m < names.Length; m++) names[m] = palette[m].ToString();
            data.hauls[i] = new EngineHaulSave { id = h.Id, at = h.Position.ToData(), mass = h.Mass, radius = h.Radius, variant = h.Variant, sunk = h.Sunk, matter = names, richness = h.Makeup.PaletteRichness() };
        }
    }

    partial void LoadArray(EngineSave data)
    {
        ArrayOn = data.arrayOn;
        ArrayWants = Enum.TryParse(data.arrayWants, out Matter wants) && Enum.IsDefined(typeof(Matter), wants) ? wants : (Matter?)null;
        ArrayMass = Math.Max(0.0, data.arrayMass);
        if (data.hauls == null) return;
        foreach (EngineHaulSave s in data.hauls)
        {
            if (s == null || hauls.Count >= ArrayBeams || !(s.mass > 0.0) || s.matter == null || s.matter.Length == 0 || s.richness == null || s.richness.Length != s.matter.Length) continue;
            var palette = new Matter[s.matter.Length];
            bool known = true;
            for (int m = 0; m < palette.Length; m++) known &= Enum.TryParse(s.matter[m], out palette[m]);
            if (!known) continue;
            var elements = new Matter[palette.Length - 1];
            var richness = new float[elements.Length];
            Array.Copy(palette, 1, elements, 0, elements.Length);
            Array.Copy(s.richness, 1, richness, 0, richness.Length);
            hauls.Add(new EngineHaul { Id = s.id, Position = s.at.ToPosition(), Mass = s.mass, Radius = s.radius, Variant = Math.Max(0, s.variant), Sunk = Math.Max(0f, Math.Min(1f, s.sunk)), Makeup = new AsteroidMakeup(palette[0], elements, richness) });
        }
    }

    partial void ClearArray()
    {
        hauls.Clear();
        ArrayOn = false;
        ArrayWants = null;
        ArrayMass = 0.0;
    }
}

public sealed partial class EngineSave
{
    public bool arrayOn;
    public string arrayWants;
    public double arrayMass;
    public EngineHaulSave[] hauls;
}

[Serializable]
public sealed class EngineHaulSave
{
    public string id;
    public GalacticPositionData at;
    public double mass;
    public float radius, sunk;
    public int variant;
    public string[] matter;
    public float[] richness;
}

/// <summary>
/// Finds asteroids for the tractor array: it hands out the sectors in reach to generate, one at a time and nearest first, and then their asteroids. It goes
/// over them all three times, for the big ones, the middling and the rest: most are tiny (half are under 250 Mass), and a beam's trip is as long for any of
/// them. Nothing is loaded, and empty space is passed over cheaply. Plain C#.
/// </summary>
public sealed class ArraySearch
{
    /// <summary>How far from the site the beams reach, in metres.</summary>
    public const double Reach = 12000.0;
    /// <summary>The least Mass it takes on each pass.</summary>
    static readonly double[] passes = { 5000.0, 500.0, 0.0 };

    readonly long seed;
    readonly GalacticPosition site;
    readonly List<Long3> sectors = new List<Long3>();
    GeneratedAsteroid[] rocks = Array.Empty<GeneratedAsteroid>();
    int nextSector, nextRock, pass;

    public ArraySearch(long seed, GalacticPosition site)
    {
        this.seed = seed;
        this.site = site;
        long r = (long)Math.Ceiling(Reach / GalacticPosition.SectorSize);
        for (long x = -r; x <= r; x++)
            for (long y = -r; y <= r; y++)
                for (long z = -r; z <= r; z++)
                {
                    Long3 key = site.Sector + new Long3(x, y, z);
                    if (Far(key) <= Reach) sectors.Add(key);
                }
        sectors.Sort((a, b) => Far(a).CompareTo(Far(b)));
    }

    double Far(Long3 sector) => (GalacticPosition.CentreOf(sector) - site).Length;

    /// <summary>Every sector in reach has been looked through.</summary>
    public bool Finished => pass == passes.Length - 1 && nextSector >= sectors.Count && nextRock >= rocks.Length;

    /// <summary>Starts again from the nearest.</summary>
    public void Restart() { nextSector = nextRock = pass = 0; rocks = Array.Empty<GeneratedAsteroid>(); }

    /// <summary>The next sector to generate, when the last one's asteroids are used up; false for none (or none within this many looks: ask again).</summary>
    public bool NextSector(out Long3 sector, int looks = 60)
    {
        sector = default;
        if (nextRock < rocks.Length) return false;
        if (nextSector >= sectors.Count && pass < passes.Length - 1) { pass++; nextSector = 0; }
        for (; looks > 0 && nextSector < sectors.Count; looks--)
        {
            sector = sectors[nextSector++];
            if (GalaxyLayout.CellOf(sector) == GalaxyLayout.CellOf(site.Sector)) return true; // the planet's own cell: it has satellites
            GalaxyField field = GalaxyLayout.FieldOfSector(seed, sector);
            if (field != null && (GalacticPosition.CentreOf(sector) - field.Centre).Length <= field.Reach + GalacticPosition.SectorSize * 0.87) return true;
        }
        return false;
    }

    /// <summary>What the sector handed out holds.</summary>
    public void Supply(GeneratedAsteroid[] found)
    {
        rocks = (GeneratedAsteroid[])(found ?? Array.Empty<GeneratedAsteroid>()).Clone();
        Array.Sort(rocks, (a, b) => (a.Position - site).SqrLength.CompareTo((b.Position - site).SqrLength));
        nextRock = 0;
    }

    /// <summary>The next asteroid that holds the matter (null: any) and that the caller will have.</summary>
    public bool NextRock(Matter? wants, Func<GeneratedAsteroid, bool> take, out GeneratedAsteroid rock)
    {
        while (nextRock < rocks.Length)
        {
            rock = rocks[nextRock++];
            if (rock.Mass >= passes[pass] && Holds(rock, wants) && take(rock)) return true;
        }
        rock = default;
        return false;
    }

    static bool Holds(GeneratedAsteroid rock, Matter? wants)
    {
        if (!wants.HasValue) return true;
        AsteroidMakeup makeup = rock.Makeup();
        return makeup.Natural == wants.Value || Array.IndexOf(makeup.Elements, wants.Value) >= 0;
    }
}
