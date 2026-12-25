using System;

/// <summary>What one stage of the dying sun is like (DyingSun.Stages).</summary>
public sealed class SunStage
{
    /// <summary>The star's kind as the HUD and the map show it ("Red giant").</summary>
    public readonly string Name;
    public readonly float R, G, B;
    /// <summary>Its radius against the healthy sun's (held under a cap near a close home planet: DyingSun.MostRadius).</summary>
    public readonly double Swell;
    /// <summary>Its light against the healthy sun's: Solar generators near home make this share.</summary>
    public readonly double Light;
    /// <summary>The space at its surface, in °C: it cools as it swells, so home never cooks.</summary>
    public readonly double SurfaceC;
    /// <summary>Dark spots and flicker, 0 to 1 (looks only).</summary>
    public readonly float Spots, Flicker;
    /// <summary>How strong its flares are (FlareRules) and the seconds between them, at least and at most. 0: it has none.</summary>
    public readonly float Flare;
    public readonly double FlareGapMin, FlareGapMax;

    public SunStage(string name, float r, float g, float b, double swell, double light, double surfaceC, float spots, float flicker, float flare, double gapMin, double gapMax)
    {
        Name = name; R = r; G = g; B = b; Swell = swell; Light = light; SurfaceC = surfaceC; Spots = spots; Flicker = flicker;
        Flare = flare; FlareGapMin = gapMin; FlareGapMax = gapMax;
    }
}

/// <summary>How the sun is at one moment: a blend of two stages, or a moment of its collapse.</summary>
public struct SunLook
{
    public int Stage;
    public string Name;
    public float R, G, B, Spots, Flicker;
    /// <summary>The centre's surface radius in metres, and the healthy sun's light it still gives (1: all of it).</summary>
    public double Radius, Light, SurfaceC;
    /// <summary>It is a neutron star now.</summary>
    public bool Collapsed;
    /// <summary>The flash of the collapse, 1 at its brightest (looks only).</summary>
    public float Flash;
}

/// <summary>
/// The story's dying home star ("Our star is dying"; the user, 2026-12-24): it ages with play time, a stage an hour. It turns from yellow to a huge dark
/// red, its light fades and its flares grow, and after the last stage it collapses into a neutron star. Nothing ends there: the game goes on.
/// Only the home star does this. Pure functions of the sun's age; SunClock keeps the age, StarLayout.HomeOverride puts the result in the galaxy.
/// </summary>
public static class DyingSun
{
    /// <summary>Seconds of play a stage lasts.</summary>
    public const double StageSeconds = 3600.0;
    /// <summary>A new stage's look comes in over this long.</summary>
    public const double BlendSeconds = 150.0;

    public static readonly SunStage[] Stages =
    {
        new SunStage("Yellow star",      1.00f, 0.88f, 0.62f, 1.0, 1.00, 5500, 0.75f, 0.00f, 0.00f, 0, 0),
        new SunStage("Flickering star",  1.00f, 0.78f, 0.46f, 1.1, 0.95, 5200, 0.85f, 0.25f, 0.15f, 600, 900),
        new SunStage("Orange star",      1.00f, 0.64f, 0.30f, 1.3, 0.85, 4800, 0.90f, 0.30f, 0.35f, 840, 1200),
        new SunStage("Deep orange star", 1.00f, 0.49f, 0.18f, 1.7, 0.70, 4400, 0.95f, 0.35f, 0.55f, 600, 900),
        new SunStage("Red giant",        1.00f, 0.32f, 0.12f, 2.3, 0.55, 3900, 1.00f, 0.45f, 0.80f, 480, 720),
        new SunStage("Dying red giant",  0.85f, 0.17f, 0.07f, 3.0, 0.40, 3500, 1.00f, 0.60f, 1.00f, 300, 480),
    };

    /// <summary>The stage number after the last one: the collapse, and the neutron star it leaves.</summary>
    public static int CollapseStage => Stages.Length;
    /// <summary>The age at which it collapses.</summary>
    public static double CollapseAge => Stages.Length * StageSeconds;
    /// <summary>The collapse, in seconds from CollapseAge: it shudders, falls in, and at ImplodeEnd flashes; the blast leaves then.</summary>
    public const double ImplodeStart = 6.0, ImplodeEnd = 12.0, FlashSeconds = 25.0;
    /// <summary>The neutron star it leaves: how big, and the share of the old sunlight it gives (almost none: solar power is over).</summary>
    public const double NeutronRadius = 200.0, NeutronLight = 0.08;

    public static int StageAt(double age) => age <= 0 ? 0 : (int)Math.Min(CollapseStage, Math.Floor(age / StageSeconds));
    /// <summary>The seconds until the next stage begins (infinity once it has collapsed).</summary>
    public static double UntilNext(double age) => StageAt(age) >= CollapseStage ? double.PositiveInfinity : (StageAt(age) + 1) * StageSeconds - Math.Max(0, age);

    /// <summary>Swelling stops here, so it never comes near what is at home: a share of the way from its centre to the nearest of those things.</summary>
    public const double MostShareOfWay = 0.6;
    /// <summary>The largest radius it may have, when the nearest thing at home (its surface) is this far from its centre.</summary>
    public static double MostRadius(double healthyRadius, double nearestHome) => Math.Max(healthyRadius, nearestHome * MostShareOfWay);

    /// <summary>How the sun is at an age, from the healthy star's radius and how near home comes to its centre.</summary>
    public static SunLook LookAt(double age, double healthyRadius, double nearestHome)
    {
        int stage = StageAt(age);
        if (stage >= CollapseStage) return Collapsing(age - CollapseAge, healthyRadius, nearestHome);
        double t = stage == 0 ? 1.0 : Smooth((age - stage * StageSeconds) / BlendSeconds);
        return Blend(Stages[Math.Max(0, stage - 1)], Stages[stage], t, stage, healthyRadius, nearestHome);
    }

    static SunLook Blend(SunStage a, SunStage b, double t, int stage, double healthyRadius, double nearestHome)
    {
        double most = MostRadius(healthyRadius, nearestHome);
        float f = (float)t;
        return new SunLook
        {
            Stage = stage, Name = b.Name, R = Lerp(a.R, b.R, f), G = Lerp(a.G, b.G, f), B = Lerp(a.B, b.B, f),
            Spots = Lerp(a.Spots, b.Spots, f), Flicker = Lerp(a.Flicker, b.Flicker, f),
            Light = a.Light + (b.Light - a.Light) * t, SurfaceC = a.SurfaceC + (b.SurfaceC - a.SurfaceC) * t,
            Radius = Math.Min(most, healthyRadius * (a.Swell + (b.Swell - a.Swell) * t)),
        };
    }

    static SunLook Collapsing(double since, double healthyRadius, double nearestHome)
    {
        SunStage last = Stages[Stages.Length - 1];
        SunLook look = Blend(last, last, 1.0, CollapseStage, healthyRadius, nearestHome);
        if (since < ImplodeEnd)
        {
            // It shudders, then falls in on itself faster and faster, whitening as it goes.
            double fall = Math.Max(0.0, (since - ImplodeStart) / (ImplodeEnd - ImplodeStart));
            double k = fall * fall * fall;
            look.Name = "Collapsing star";
            look.Flicker = 1f;
            look.Radius += (NeutronRadius - look.Radius) * k;
            look.R = Lerp(look.R, 1f, (float)k); look.G = Lerp(look.G, 0.9f, (float)k); look.B = Lerp(look.B, 0.85f, (float)k);
            return look;
        }
        StarKindDef dead = StarKindDef.Of(StarKind.NeutronStar);
        double flash = Math.Exp(-(since - ImplodeEnd) / (FlashSeconds / 4.0));
        look.Name = dead.Name; look.Collapsed = true;
        look.R = dead.R; look.G = dead.G; look.B = dead.B; look.Spots = 0f; look.Flicker = 0f;
        look.Radius = NeutronRadius;
        look.Light = NeutronLight;
        look.SurfaceC = dead.SurfaceC;
        look.Flash = flash < 0.002 ? 0f : (float)flash;
        return look;
    }

    /// <summary>The most the space at home may be warmed by the swollen sun, in °C, unless the healthy one already warmed it more.</summary>
    public const double HomeLimitC = 45.0;

    /// <summary>
    /// The star as it is at this moment, in the healthy one's place (same id, name and centre). Its light is the healthy star's at the same place times
    /// look.Light. Its heat reaches no further than leaves home at HomeLimitC, however much it has swollen.
    /// </summary>
    public static Star Make(Star healthy, SunLook look, double nearestHome)
    {
        StarKindDef old = healthy.Def, kind = StarKindDef.Of(look.Collapsed ? StarKind.NeutronStar : StarKind.Yellow);
        double hard = look.Collapsed ? kind.HardAltitude : HardAltitude(healthy, look, nearestHome);
        var def = new StarKindDef(kind.Kind, look.Name, 0, look.Radius, look.Radius, look.SurfaceC, hard, old.LightBoost, look.Collapsed ? kind.ScoopMax : old.ScoopMax,
                                  look.Collapsed ? kind.Helium3Share : old.Helium3Share, look.R, look.G, look.B, old.LightRange);
        var mix = look.Collapsed ? StarLayout.NeutronMix() : healthy.Envelope.Mix;
        var env = new BodyEnvelope(def.SurfaceC, hard, def.LightBoost, def.ScoopMax, StarLayout.ScoopFalloff(def), mix, def.LightRange, healthy.Envelope, look.Radius - healthy.Radius, look.Light);
        return new Star(healthy.Id, kind.Kind, healthy.Centre, look.Radius, env, healthy.Cell, healthy.NameCode, def, healthy.ClearRadius);
    }

    /// <summary>The altitude where the space reaches HardC, for a swollen sun: the healthy star's, or less where home would warm past its limit.</summary>
    static double HardAltitude(Star healthy, SunLook look, double nearestHome)
    {
        double was = healthy.Envelope.EnvironmentC(nearestHome - healthy.Radius);
        double limit = Math.Max(HomeLimitC, was), over = look.SurfaceC - PartHeat.AmbientC;
        double altitude = Math.Max(500.0, nearestHome - look.Radius);
        double falloff = altitude / Math.Log(Math.Max(1.5, over / (limit - PartHeat.AmbientC)));
        double most = falloff * Math.Log(over / (BodyEnvelope.HardC - PartHeat.AmbientC));
        return Math.Max(300.0, Math.Min(healthy.Def.HardAltitude, most));
    }

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
    static double Smooth(double t) { t = Math.Max(0.0, Math.Min(1.0, t)); return t * t * (3.0 - 2.0 * t); }
}

/// <summary>The sun's saved state (PlayerData.sun). A save from before it has none: its sun starts healthy.</summary>
[Serializable]
public sealed class SunClockData
{
    public bool saved;
    public double age;
    public bool paused;
    public double flareIn;
    public float flareStrength;
    public bool flareRolled;
    public int flares, announced;
    public bool blastSent;
}

/// <summary>What happened in SunClock.Advance that the game tells the player.</summary>
[Flags]
public enum SunNews { None = 0, Stage = 1, FlareWarning = 2, FlareStrikes = 4, FlareOver = 8, Collapsed = 16 }

/// <summary>
/// The dying sun's age, counted in play time and saved with the player, and its flares: when the next one arrives, its warning, and how strong it is
/// now. Flares keep coming while the age is held still (the settings' debug controls can pause it). Plain C#.
/// </summary>
public sealed class SunClock
{
    /// <summary>The seconds of play the sun has aged.</summary>
    public double Age { get; private set; }
    /// <summary>The sun stops ageing (debug).</summary>
    public bool Paused { get; set; }
    /// <summary>The seconds until the next flare arrives; below 0 while it is blowing. Only means something while HasFlare.</summary>
    public double FlareIn { get; private set; }
    /// <summary>How strong that flare is at its height (FlareRules).</summary>
    public float FlareStrength { get; private set; }
    /// <summary>A flare has been rolled (it may be long off).</summary>
    public bool HasFlare { get; private set; }
    /// <summary>The highest stage the player has been told of.</summary>
    public int Announced { get; set; }
    int flares;
    bool blastSent;

    public int Stage => DyingSun.StageAt(Age);
    public bool Collapsed => Age >= DyingSun.CollapseAge + DyingSun.ImplodeEnd;
    /// <summary>The next flare is near enough to warn of, and not here yet.</summary>
    public bool Warning => HasFlare && FlareIn > 0 && FlareIn <= FlareRules.WarningSeconds;
    /// <summary>A flare is blowing now.</summary>
    public bool Striking => HasFlare && FlareIn <= 0;
    /// <summary>How strong the flare is at this moment (0 with none): it comes up fast, holds and dies away.</summary>
    public float FlareLevel => Striking ? FlareStrength * FlareRules.Shape(-FlareIn) : 0f;
    /// <summary>How brightly the flare shows at this moment (looks only): a harmless one is still clearly seen.</summary>
    public float FlareSight => Striking ? FlareRules.Sight(FlareStrength) * FlareRules.Shape(-FlareIn) : 0f;
    /// <summary>How big its eruption at the star is now (looks only), from the first moment of the warning.</summary>
    public float Eruption => HasFlare ? FlareRules.Sight(FlareStrength) * FlareRules.Eruption(FlareIn) : 0f;

    /// <summary>
    /// Lets time pass; says what is new. The seed only spreads the flares differently in each game. AgeRate (debug) ages it faster, but never through the
    /// collapse: that, and every flare, takes its own time.
    /// </summary>
    public SunNews Advance(double dt, long seed, double ageRate = 1.0)
    {
        if (!(dt > 0)) return SunNews.None;
        SunNews news = SunNews.None;
        bool was = Collapsed;
        if (!Paused)
        {
            double slowFrom = DyingSun.CollapseAge - FlareRules.WarningSeconds;
            Age = ageRate > 1.0 && Age < slowFrom ? Math.Max(Age + dt, Math.Min(slowFrom, Age + dt * ageRate)) : Age + dt;
        }
        if (Stage > Announced) { Announced = Stage; news |= SunNews.Stage; }
        if (Collapsed && !was) news |= SunNews.Collapsed;

        // The last blast leaves as the star falls in, with the usual warning. No other flare gets in its way.
        double blastIn = DyingSun.CollapseAge + DyingSun.ImplodeEnd - Age;
        if (!blastSent && blastIn <= FlareRules.WarningSeconds)
        {
            blastSent = true;
            Set(Math.Max(0.001, blastIn), FlareRules.BlastStrength);
            return news | SunNews.FlareWarning;
        }
        if (!HasFlare) Roll(seed, blastIn);
        else
        {
            bool warned = Warning, struck = Striking;
            FlareIn -= dt;
            if (!warned && Warning) news |= SunNews.FlareWarning;
            if (!struck && Striking) news |= SunNews.FlareStrikes;
            if (FlareIn <= -FlareRules.Seconds) { HasFlare = false; news |= SunNews.FlareOver; }
        }
        return news;
    }

    void Roll(long seed, double blastIn)
    {
        int stage = Stage;
        if (stage >= DyingSun.CollapseStage) return;
        SunStage s = DyingSun.Stages[stage];
        if (s.Flare <= 0f) return;
        var rng = new Rng(SeedHash.Hash(seed, 0x464C415245, flares));
        double gap = rng.Range(s.FlareGapMin, s.FlareGapMax);
        if (!Paused && gap + FlareRules.Seconds + FlareRules.WarningSeconds >= blastIn) return; // the blast is next
        flares++;
        Set(gap, s.Flare * (float)rng.Range(0.85, 1.15));
    }

    void Set(double arrivesIn, float strength) { HasFlare = true; FlareIn = arrivesIn; FlareStrength = strength; }

    // ---- debug (Settings)

    /// <summary>Puts the sun at the start of a stage, or just before its collapse's blast for the stage after the last. Later news comes again.</summary>
    public void SkipTo(int stage)
    {
        stage = Math.Max(0, Math.Min(DyingSun.CollapseStage, stage));
        Age = stage >= DyingSun.CollapseStage ? DyingSun.CollapseAge - 10.0 : stage > 0 ? stage * DyingSun.StageSeconds + DyingSun.BlendSeconds : 0.0; // already looking the part
        Announced = Math.Min(Announced, Math.Max(0, stage - 1));
        HasFlare = false;
        blastSent = false;
    }

    /// <summary>Sends a flare that arrives in this many seconds: the present stage's, at least a middling one.</summary>
    public void SendFlare(double arrivesIn)
    {
        float s = Stage < DyingSun.CollapseStage ? DyingSun.Stages[Stage].Flare : 0f;
        SendFlare(arrivesIn, Math.Max(s, DyingSun.Stages[3].Flare));
    }

    /// <summary>The same of a given strength (0.15 is a harmless one).</summary>
    public void SendFlare(double arrivesIn, float strength) => Set(Math.Max(0.1, arrivesIn), strength);

    // ---- saves

    public void Reset() => Apply(null);

    public SunClockData ToData() => new SunClockData { saved = true, age = Age, paused = Paused, flareIn = FlareIn, flareStrength = FlareStrength, flareRolled = HasFlare,
        flares = flares, announced = Announced, blastSent = blastSent };

    public void Apply(SunClockData d)
    {
        if (d == null || !d.saved) d = new SunClockData();
        Age = d.age > 0 && !double.IsInfinity(d.age) ? d.age : 0;
        Paused = d.paused; FlareIn = d.flareIn; FlareStrength = Math.Max(0f, d.flareStrength); HasFlare = d.flareRolled;
        flares = Math.Max(0, d.flares); Announced = Math.Max(0, Math.Min(DyingSun.CollapseStage, d.announced)); blastSent = d.blastSent;
    }
}
