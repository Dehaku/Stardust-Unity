using System;
using System.Collections.Generic;

/// <summary>
/// The Fission and Fusion generators and the Coolant pumps (milestone 18: a powerful heat-based power generator). Pure numbers and rules; the
/// Unity side (HeatGenerators) only calls these.
///
/// Reactors make heat only: Thermal generators touching them (or fed by Coolant pumps) turn it into electricity. Each one holds itself in
/// ThermalRules' band (HoldLowC to HoldHighC), so it makes only the heat that is taken away, and its Max power setting (PartState.MaxPower)
/// caps it; Override (PartState.Override) drops the hold, so it runs at its Max power until it shuts down at 1000 C. Fission burns Uranium, Fusion burns Helium-3, both from the hold, in
/// proportion to the heat they make; Fusion must first be ignited with a lump of battery power (IgnitionKJ) and goes out when it runs dry, shuts
/// down or is switched off. Past 1000 C (HotParts) a reactor shuts down like any hot part: no meltdown.
///
/// A Coolant pump moves heat from the part behind it (its intake) to the part in front (its outlet), even from a colder part to a hotter one.
/// Pumps facing the same way in a line are one pipe (PumpLine): heat goes from the first pump's intake to the last pump's outlet, at the
/// weakest pump's rate. A pump stops before it overheats its outlet (OutletMarginC under that part's shutdown, fading over FadeC).
/// </summary>
public static class ReactorRules
{
    // ---- Reactors
    /// <summary>A tier 1 Fission generator's full heat, in kW (times the tier's output scale).</summary>
    public const float FissionKW = 2000f;
    /// <summary>A tier 1 Fusion generator's full heat, in kW (times the tier's output scale).</summary>
    public const float FusionKW = 8000f;
    /// <summary>Uranium a tier 1 Fission generator burns at full heat, per second (36 Mass an hour).</summary>
    public const float FissionFuelPerSecond = 0.01f;
    /// <summary>Helium-3 a tier 1 Fusion generator burns at full heat, per second (7.2 Mass an hour).</summary>
    public const float FusionFuelPerSecond = 0.002f;
    /// <summary>Battery energy a tier 1 Fusion generator needs to ignite, in kJ (times the tier's output scale): one full tier 1 Battery.</summary>
    public const float IgnitionKJ = 10000f;
    /// <summary>How often a Fusion generator that wants to run tries again to ignite when the batteries held too little, in seconds.</summary>
    public const float IgnitionRetrySeconds = 1f;
    /// <summary>The Max power settings a reactor's panel offers, as fractions of its full heat.</summary>
    public static readonly float[] MaxPowerSteps = { 0.25f, 0.5f, 0.75f, 1f };

    public static bool IsReactor(PartKind kind) => kind == PartKind.FissionGenerator || kind == PartKind.FusionGenerator;

    /// <summary>A tier 1 reactor's full heat in kW (0 for anything else).</summary>
    public static float FullKW(PartKind kind) => kind == PartKind.FissionGenerator ? FissionKW : kind == PartKind.FusionGenerator ? FusionKW : 0f;

    /// <summary>What the reactor burns: Uranium for Fission, Helium-3 for Fusion.</summary>
    public static Matter Fuel(PartKind kind) => kind == PartKind.FusionGenerator ? Matter.Helium3 : Matter.Uranium;

    /// <summary>A Mass of Neutronium gives this many times the heat of a Mass of Uranium.</summary>
    public const float NeutroniumRichness = 10f;

    /// <summary>What the reactor burns from a hold with this much of each: its own fuel, or for Fission Neutronium once the Uranium is gone. Richness: how many times its own fuel's heat a Mass gives.</summary>
    public static Matter FuelFrom(PartKind kind, IMatterStore tank, out float richness)
    {
        richness = 1f;
        Matter own = Fuel(kind);
        if (kind != PartKind.FissionGenerator || tank == null || tank.Amount(own) > 0f || !(tank.Amount(Matter.Neutronium) > 0f)) return own;
        richness = NeutroniumRichness;
        return Matter.Neutronium;
    }

    /// <summary>A tier 1 reactor's fuel per second at full heat.</summary>
    public static float FuelPerSecond(PartKind kind) => kind == PartKind.FusionGenerator ? FusionFuelPerSecond : kind == PartKind.FissionGenerator ? FissionFuelPerSecond : 0f;

    /// <summary>Fusion needs igniting; Fission starts on its own.</summary>
    public static bool NeedsIgnition(PartKind kind) => kind == PartKind.FusionGenerator;

    /// <summary>The Max power setting clamped to 0..1 (NaN: full).</summary>
    public static float ClampMaxPower(float maxPower) => float.IsNaN(maxPower) ? 1f : Math.Max(0f, Math.Min(1f, maxPower));

    /// <summary>The Max power step nearest a setting (an index into MaxPowerSteps).</summary>
    public static int MaxPowerStep(float maxPower)
    {
        float m = ClampMaxPower(maxPower);
        int best = MaxPowerSteps.Length - 1;
        for (int i = 0; i < MaxPowerSteps.Length; i++)
            if (Math.Abs(MaxPowerSteps[i] - m) < Math.Abs(MaxPowerSteps[best] - m)) best = i;
        return best;
    }

    /// <summary>0 to 1: how hard the reactor runs this step. Nothing unless it has fuel, is running (Fusion: ignited) and not shut down; else the
    /// hold band's throttle at its temperature (with overrideHold: full, whatever its temperature), times its Max power setting.</summary>
    public static float Throttle(float partC, float maxPower, bool hasFuel, bool running, bool shutdown, bool overrideHold = false) =>
        hasFuel && running && !shutdown ? (overrideHold ? 1f : ThermalRules.Throttle(partC)) * ClampMaxPower(maxPower) : 0f;

    /// <summary>Fuel the reactor (scale = its output scale) wants for dt seconds at this throttle.</summary>
    public static float FuelWanted(PartKind kind, float throttle, float scale, float dt) => FuelPerSecond(kind) * scale * Math.Max(0f, throttle) * Math.Max(0f, dt);

    /// <summary>The heat the reactor makes in dt seconds when it was given fuelGiven of the wantedFuel it asked for: in proportion.</summary>
    public static float HeatKJ(PartKind kind, float throttle, float scale, float dt, float wantedFuel, float fuelGiven)
    {
        if (!(wantedFuel > 0f)) return 0f;
        float share = Math.Max(0f, Math.Min(1f, fuelGiven / wantedFuel));
        return FullKW(kind) * scale * Math.Max(0f, throttle) * Math.Max(0f, dt) * share;
    }

    /// <summary>The battery energy this reactor (scale = its output scale) needs to ignite, in kJ (0: it needs none).</summary>
    public static float IgnitionKJFor(PartKind kind, float scale) => NeedsIgnition(kind) ? IgnitionKJ * scale : 0f;

    // ---- Coolant pumps
    /// <summary>The most heat a tier 1 Coolant pump moves, in kW (times the tier's output scale).</summary>
    public const float PumpKW = 200f;
    /// <summary>The most heat a tier 1 Cryonite coolant pump moves, in kW: ten times a plain pump's (PARTS.md).</summary>
    public const float CryonitePumpKW = 2000f;
    /// <summary>A pump stops when its outlet is this far under the outlet part's shutdown temperature...</summary>
    public const float OutletMarginC = 25f;
    /// <summary>...and slows down over this many degrees before that.</summary>
    public const float FadeC = 50f;

    public static bool IsPump(PartKind kind) => kind == PartKind.CoolantPump || kind == PartKind.CryoniteCoolantPump;

    /// <summary>A tier 1 pump's most heat moved, in kW (0 for anything else).</summary>
    public static float PumpCapKW(PartKind kind) => kind == PartKind.CoolantPump ? PumpKW : kind == PartKind.CryoniteCoolantPump ? CryonitePumpKW : 0f;

    /// <summary>The temperature a pump stops at, for an outlet part that shuts down at outletShutdownC.</summary>
    public static float OutletStopC(float outletShutdownC) => outletShutdownC - OutletMarginC;

    /// <summary>0 to 1: how much of its rate a pump may move into an outlet at this temperature: all of it up to FadeC under OutletStopC, none at it.</summary>
    public static float OutletFactor(float outletC, float outletShutdownC)
    {
        float stop = OutletStopC(outletShutdownC);
        if (outletC >= stop) return 0f;
        if (outletC <= stop - FadeC) return 1f;
        return (stop - outletC) / FadeC;
    }

    /// <summary>The heat a line moves in dt seconds, in kJ: its rate, no more than the intake holds above ambient, slowed as the outlet nears its limit.</summary>
    public static float PumpKJ(float capKW, float dt, float intakeHeldKJ, float outletC, float outletShutdownC)
    {
        if (!(capKW > 0f) || !(dt > 0f) || !(intakeHeldKJ > 0f)) return 0f;
        return Math.Min(capKW * dt, intakeHeldKJ) * OutletFactor(outletC, outletShutdownC);
    }

    /// <summary>The cell just behind a part's back face, at the middle of that face (a pump's intake).</summary>
    public static Int3 IntakeCell(ShipPart part) => Across(part, -part.Facing);

    /// <summary>The cell just past a part's front face, at the middle of that face (a pump's outlet).</summary>
    public static Int3 OutletCell(ShipPart part) => Across(part, part.Facing);

    static Int3 Across(ShipPart part, Int3 dir)
    {
        Int3 f = part.Footprint;
        Int3 middle = part.Origin + new Int3((f.X - 1) / 2, (f.Y - 1) / 2, (f.Z - 1) / 2);
        int reach = (Math.Abs(dir.Dot(f)) + 1) / 2;
        return middle + dir * reach;
    }

    /// <summary>One pipe: pumps facing the same way in a line, first (the intake end) to last.</summary>
    public sealed class PumpLine
    {
        public readonly List<ShipPart> Pumps = new List<ShipPart>();
        /// <summary>The part heat is taken from (behind the first pump); null when nothing is there.</summary>
        public ShipPart Intake;
        /// <summary>The part heat goes to (in front of the last pump); null when nothing is there.</summary>
        public ShipPart Outlet;
        /// <summary>The line's rate at tier 1 numbers times each pump's output scale: its weakest pump's, in kW.</summary>
        public float CapKW;
        /// <summary>The line has somewhere to take heat from and somewhere else to put it.</summary>
        public bool Connected => Intake != null && Outlet != null && Intake != Outlet && !Pumps.Contains(Intake) && !Pumps.Contains(Outlet);
    }

    /// <summary>The design's built pumps, grouped into lines. A pump whose outlet is a built pump facing the same way, with this pump as that
    /// one's intake, continues into it; every pump is in exactly one line.</summary>
    public static List<PumpLine> Lines(ShipDesign design)
    {
        var lines = new List<PumpLine>();
        if (design == null) return lines;
        var pumps = new List<ShipPart>();
        foreach (ShipPart p in design.Parts) if (p.Built && IsPump(p.Kind)) pumps.Add(p);
        var next = new Dictionary<ShipPart, ShipPart>();
        var hasPrevious = new HashSet<ShipPart>();
        foreach (ShipPart p in pumps)
        {
            ShipPart q = design.PartAt(OutletCell(p));
            if (q == null || q == p || !q.Built || !IsPump(q.Kind) || q.Facing != p.Facing || design.PartAt(IntakeCell(q)) != p) continue;
            next[p] = q;
            hasPrevious.Add(q);
        }
        var seen = new HashSet<ShipPart>();
        foreach (ShipPart head in pumps)
        {
            if (hasPrevious.Contains(head)) continue;
            lines.Add(Walk(design, head, next, seen));
        }
        foreach (ShipPart p in pumps) // a closed ring of pumps has no head: each ring is one line that goes nowhere
            if (!seen.Contains(p)) { PumpLine ring = Walk(design, p, next, seen); ring.Intake = ring.Outlet = null; lines.Add(ring); }
        return lines;
    }

    static PumpLine Walk(ShipDesign design, ShipPart head, Dictionary<ShipPart, ShipPart> next, HashSet<ShipPart> seen)
    {
        var line = new PumpLine { CapKW = float.MaxValue };
        ShipPart p = head;
        while (p != null && seen.Add(p))
        {
            line.Pumps.Add(p);
            line.CapKW = Math.Min(line.CapKW, PumpCapKW(p.Kind) * p.OutputScale);
            p = next.TryGetValue(p, out ShipPart q) ? q : null;
        }
        ShipPart last = line.Pumps[line.Pumps.Count - 1];
        ShipPart intake = design.PartAt(IntakeCell(head)), outlet = design.PartAt(OutletCell(last));
        line.Intake = intake != null && intake.Built ? intake : null;
        line.Outlet = outlet != null && outlet.Built ? outlet : null;
        return line;
    }
}
