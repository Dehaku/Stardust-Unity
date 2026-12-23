using System;
using System.Collections.Generic;

/// <summary>
/// One asteroid or comet the tractor array is reeling in. It is only data: the world has it as used up from the moment it is picked, and this is what is left of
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

    const string CometId = "comet-";
    public bool IsComet => Id != null && Id.StartsWith(CometId, StringComparison.Ordinal);

    /// <summary>A comet as a haul, from where it is now: its Mass, and the shares of matter its body is made with.</summary>
    public static EngineHaul OfComet(CometPlan comet, GalacticPosition at)
    {
        double[] shares = CometRules.SharesOf(comet.Spec);
        var elements = new Matter[shares.Length - 1];
        var richness = new float[elements.Length];
        double left = 1.0;
        for (int i = 0; i < elements.Length; i++)
        {
            elements[i] = (Matter)comet.Spec.palette[i + 1];
            richness[i] = (float)(shares[i + 1] / Math.Max(1e-6, left) / Math.Max(0.01, StandInLook.AbundanceOf(elements[i]))); // the richness that gives this share (AsteroidMakeup.Shares)
            left -= shares[i + 1];
        }
        return new EngineHaul
        {
            Id = CometId + comet.Seed.ToString("x16"), Position = at, Mass = comet.Mass, Radius = (float)comet.Radius, Variant = (int)(comet.Seed & 0xFF),
            Makeup = new AsteroidMakeup((Matter)comet.Spec.palette[0], elements, richness),
        };
    }

    /// <summary>"Regolith with Gold": its rock and the ore it has the most of ("Comet: Water ice with Ammonia" for a comet).</summary>
    public string Name
    {
        get
        {
            float[] shares = Makeup.Shares();
            int best = 0;
            for (int i = 1; i < shares.Length; i++) if (best == 0 || shares[i] > shares[best]) best = i;
            string rock = (IsComet ? "Comet: " : "") + MatterInfo.DisplayName(Makeup.Natural);
            return best > 0 ? rock + " with " + MatterInfo.DisplayName(Makeup.Elements[best - 1]) : rock;
        }
    }
}

/// <summary>
/// The tractor array: beams that reel asteroids and comets in to the ground grinder by themselves, wherever the player is. They move as data (galactic
/// positions), so nothing is loaded for it, and nothing has to be in sight: what is behind the planet comes round it. Choosing them is ArraySearch's; the game draws them and tells the world they are used up (EngineRunner.Array).
/// </summary>
public sealed partial class EngineProject
{
    /// <summary>How many beams there are, and how far from the site they reach, in metres: more with every project done after the array.</summary>
    public int ArrayBeams => EngineRules.ArrayBeams(ProjectsDone);
    public double ArrayReach => EngineRules.ArrayReach(ProjectsDone);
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
    /// <summary>It takes the small ones first; else the big ones.</summary>
    public bool ArraySmallestFirst { get; set; }
    /// <summary>The Mass it has brought in, in all.</summary>
    public double ArrayMass { get; private set; }

    /// <summary>The Mass on its way: the vault must keep room for it.</summary>
    public double HaulMass { get { double sum = 0.0; foreach (EngineHaul h in hauls) sum += h.Mass; return sum; } }
    /// <summary>A beam is free, it is on, and what it feeds is built.</summary>
    public bool ArrayReady => ArrayOn && hauls.Count < ArrayBeams && Done(EngineSection.TractorArray) && Done(EngineSection.GroundGrinder) && Done(EngineSection.Vault);

    /// <summary>A beam takes this asteroid. The caller has already told the world that it is used up.</summary>
    public EngineHaul Haul(GeneratedAsteroid rock, int variant) =>
        Haul(new EngineHaul { Id = rock.Id.Key, Position = rock.Position, Mass = rock.Mass, Radius = rock.BoundingRadius, Variant = variant, Makeup = rock.Makeup() });

    public EngineHaul Haul(EngineHaul h) { hauls.Add(h); return h; }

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
        data.arraySmallestFirst = ArraySmallestFirst;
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
        ArraySmallestFirst = data.arraySmallestFirst;
        ArrayMass = Math.Max(0.0, data.arrayMass);
        if (data.hauls == null) return;
        foreach (EngineHaulSave s in data.hauls)
        {
            if (s == null || hauls.Count >= EngineRules.ArrayBeams(EngineRules.Sections.Count) || !(s.mass > 0.0) || s.matter == null || s.matter.Length == 0 || s.richness == null || s.richness.Length != s.matter.Length) continue;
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
        ArraySmallestFirst = false;
        ArrayWants = null;
        ArrayMass = 0.0;
    }
}

public sealed partial class EngineSave
{
    public bool arrayOn, arraySmallestFirst;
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
/// over them all three times, for the big ones, the middling and the small (or the other way round): most are tiny (half are under 250 Mass), and a beam's
/// trip is as long for any of them. Only distance counts, never what is in the way.
/// Its list of sectors is made a few field cells at a time (Build), and holds only those that a field or a planet's satellites are in. What a sector was
/// found to hold is remembered, so later rounds pass over it when it has nothing of the size looked for. Nothing is loaded. Plain C#.
/// </summary>
public sealed class ArraySearch
{
    /// <summary>The least Mass of a big and of a middling asteroid. The rest are small.</summary>
    const double Big = 5000.0, Middling = 500.0;
    const int Sizes = 3;
    const byte Looked = 1 << Sizes;

    readonly long seed;
    readonly GalacticPosition site;
    readonly Func<Long3, GeneratedAsteroid[]> satellites;
    readonly List<Long3> cells = new List<Long3>();
    readonly HashSet<Long3> found = new HashSet<Long3>();
    readonly Comparison<GeneratedAsteroid> nearer;
    Long3[] sectors;
    /// <summary>For each sector: Looked once it has been generated, and a bit for each size of asteroid in it.</summary>
    byte[] holds;
    GeneratedAsteroid[] rocks = Array.Empty<GeneratedAsteroid>();
    int nextCell, nextSector, nextRock, pass, supplying = -1;

    /// <summary>How far from the site it looks, in metres (to the middle of a sector).</summary>
    public double Reach { get; }
    public bool SmallestFirst { get; }

    /// <param name="satellites">The asteroids round the planet of a field cell (AsteroidGenerator.SatellitesOfCell).</param>
    public ArraySearch(long seed, GalacticPosition site, double reach, bool smallestFirst, Func<Long3, GeneratedAsteroid[]> satellites)
    {
        this.seed = seed;
        this.site = site;
        this.satellites = satellites;
        Reach = reach;
        SmallestFirst = smallestFirst;
        nearer = (a, b) => (a.Position - site).SqrLength.CompareTo((b.Position - site).SqrLength);
        long r = (long)Math.Ceiling(reach / GalacticPosition.SectorSize);
        Long3 lo = GalaxyLayout.CellOf(site.Sector - new Long3(r, r, r)), hi = GalaxyLayout.CellOf(site.Sector + new Long3(r, r, r));
        for (long x = lo.X; x <= hi.X; x++)
            for (long y = lo.Y; y <= hi.Y; y++)
                for (long z = lo.Z; z <= hi.Z; z++) cells.Add(new Long3(x, y, z)); // a few hundred at the most
    }

    double Far(Long3 sector) => (GalacticPosition.CentreOf(sector) - site).Length;

    // ------------------------------------------------------------------ the list of sectors

    /// <summary>Its list of sectors is made.</summary>
    public bool Ready => sectors != null;
    public int SectorCount => sectors != null ? sectors.Length : 0;

    /// <summary>Looks through some more field cells for sectors worth generating. Call until it is Ready.</summary>
    public void Build(int count)
    {
        if (Ready) return;
        for (; count > 0 && nextCell < cells.Count; count--) LookInCell(cells[nextCell++]);
        if (nextCell < cells.Count) return;
        sectors = new Long3[found.Count];
        found.CopyTo(sectors);
        found.Clear();
        var far = new double[sectors.Length];
        for (int i = 0; i < far.Length; i++) far[i] = Far(sectors[i]);
        Array.Sort(far, sectors);
        holds = new byte[sectors.Length];
    }

    void LookInCell(Long3 cell)
    {
        GalaxyField field = GalaxyLayout.FieldOfCell(seed, cell);
        if (field != null)
            foreach (FieldLobe lobe in field.Lobes)
            {
                GalacticPosition middle = field.Centre + lobe.Offset;
                var span = new Double3(lobe.Radius, lobe.Radius, lobe.Radius);
                Long3 lo = (middle - span).Sector, hi = (middle + span).Sector;
                for (long x = lo.X; x <= hi.X; x++)
                    for (long y = lo.Y; y <= hi.Y; y++)
                        for (long z = lo.Z; z <= hi.Z; z++)
                        {
                            var sector = new Long3(x, y, z);
                            if (Touches(sector, middle, lobe.Radius)) Add(sector, cell);
                        }
            }
        if (satellites == null) return;
        foreach (GeneratedAsteroid a in satellites(cell)) Add(a.Position.Sector, cell);
    }

    /// <summary>What is in a sector comes from its own cell, so only a sector of the cell counts.</summary>
    void Add(Long3 sector, Long3 cell) { if (GalaxyLayout.CellOf(sector) == cell && Far(sector) <= Reach) found.Add(sector); }

    /// <summary>Whether a ball reaches into a sector.</summary>
    static bool Touches(Long3 sector, GalacticPosition middle, double radius)
    {
        Double3 d = middle - GalacticPosition.CentreOf(sector);
        double half = GalacticPosition.SectorSize * 0.5;
        double x = Math.Max(0.0, Math.Abs(d.X) - half), y = Math.Max(0.0, Math.Abs(d.Y) - half), z = Math.Max(0.0, Math.Abs(d.Z) - half);
        return x * x + y * y + z * z < radius * radius;
    }

    // ------------------------------------------------------------------ going through them

    /// <summary>Every sector in reach has been looked through.</summary>
    public bool Finished => Ready && pass == Sizes - 1 && nextSector >= sectors.Length && nextRock >= rocks.Length;

    /// <summary>How far through it is, 0 to 1.</summary>
    public double Progress => !Ready ? 0.0 : sectors.Length == 0 ? 1.0 : Math.Min(1.0, (pass * (double)sectors.Length + nextSector) / (Sizes * (double)sectors.Length));

    /// <summary>The last time it went through everything there was nothing (more) to take, and nothing has been found since.</summary>
    public bool NothingFound { get; private set; }

    /// <summary>Starts again from the nearest. Anew: something else is looked for, so what the last round came to says nothing.</summary>
    public void Restart(bool anew = false)
    {
        nextSector = nextRock = pass = 0;
        supplying = -1;
        rocks = Array.Empty<GeneratedAsteroid>();
        if (anew) NothingFound = false;
    }

    /// <summary>The caller found it Finished, or took something that it didn't hand out (a comet).</summary>
    public void Note(bool nothingFound) => NothingFound = nothingFound;

    /// <summary>The size this pass is for: 0 big, 1 middling, 2 small.</summary>
    int Size => SmallestFirst ? Sizes - 1 - pass : pass;
    static int SizeOf(double mass) => mass >= Big ? 0 : mass >= Middling ? 1 : 2;

    /// <summary>The next sector to generate, when the last one's asteroids are used up; false for none (or none within this many looks: ask again).</summary>
    public bool NextSector(out Long3 sector, int looks = 200)
    {
        sector = default;
        if (!Ready || nextRock < rocks.Length) return false;
        if (nextSector >= sectors.Length && pass < Sizes - 1) { pass++; nextSector = 0; }
        for (; looks > 0 && nextSector < sectors.Length; looks--)
        {
            int i = nextSector++;
            if ((holds[i] & Looked) != 0 && (holds[i] & (1 << Size)) == 0) continue;
            sector = sectors[i];
            supplying = i;
            return true;
        }
        return false;
    }

    /// <summary>What the sector handed out holds (null: it couldn't be made). The array is the search's from now on: it sorts it.</summary>
    public void Supply(GeneratedAsteroid[] made)
    {
        rocks = made ?? Array.Empty<GeneratedAsteroid>();
        nextRock = 0;
        if (rocks.Length > 1) Array.Sort(rocks, nearer);
        if (made == null || supplying < 0) return;
        byte sizes = Looked;
        foreach (GeneratedAsteroid a in made) sizes |= (byte)(1 << SizeOf(a.Mass));
        holds[supplying] = sizes;
        supplying = -1;
    }

    /// <summary>The next asteroid that holds the matter (null: any) and that the caller will have.</summary>
    public bool NextRock(Matter? wants, Func<GeneratedAsteroid, bool> take, out GeneratedAsteroid rock)
    {
        while (nextRock < rocks.Length)
        {
            rock = rocks[nextRock++];
            if (SizeOf(rock.Mass) != Size || (wants.HasValue && !Holds(rock.Makeup(), wants)) || !take(rock)) continue;
            NothingFound = false;
            return true;
        }
        rock = default;
        return false;
    }

    /// <summary>Whether something of this makeup is wanted.</summary>
    public static bool Holds(AsteroidMakeup makeup, Matter? wants) => !wants.HasValue || makeup.Natural == wants.Value || Array.IndexOf(makeup.Elements, wants.Value) >= 0;
}

/// <summary>What the tractor array is doing.</summary>
public enum ArrayState
{
    Off,
    /// <summary>Off, with something still on its beams.</summary>
    Finishing,
    /// <summary>There is no grinder or no vault to feed.</summary>
    NothingToFeed,
    VaultFull,
    Busy,
    Looking,
    /// <summary>It has looked through everything and waits before it looks again.</summary>
    NoneLeft,
    /// <summary>The same, but there was something, too big for the vault's room.</summary>
    TooBig,
}

/// <summary>The array's state in a few words, for its page.</summary>
public static class ArrayWords
{
    /// <param name="progress">How far through its range the search is, 0 to 1.</param>
    /// <param name="nothingFound">The last search came up empty: it keeps saying so while it looks again.</param>
    /// <param name="again">Seconds until it looks again.</param>
    public static string Say(ArrayState state, Matter? wants, double reach, double progress, bool nothingFound, double again)
    {
        int percent = (int)(Math.Max(0.0, Math.Min(1.0, progress)) * 100.0), seconds = (int)Math.Ceiling(Math.Max(0.0, again));
        string km = (int)Math.Round(reach / 1000.0) + " km", what = wants.HasValue ? MatterInfo.DisplayName(wants.Value) : null;
        string none = what != null ? $"No asteroid or comet with {what} within {km}." : $"No asteroids or comets left within {km}.";
        switch (state)
        {
            case ArrayState.Off: return "Off";
            case ArrayState.Finishing: return "Off: bringing in what it holds";
            case ArrayState.NothingToFeed: return "It needs the Ground grinder and the Planet vault";
            case ArrayState.VaultFull: return "The vault is full: hand matter over or take some out";
            case ArrayState.Busy: return "Every beam is busy";
            case ArrayState.NoneLeft: return $"{none} Looks again in {seconds} s";
            case ArrayState.TooBig: return $"What is left within {km} is too big for the vault's free room. Looks again in {seconds} s";
            default: return nothingFound ? $"{none} Looking again: {percent}%" : $"Looking for {what ?? "asteroids and comets"}: {percent}% of its range";
        }
    }
}
