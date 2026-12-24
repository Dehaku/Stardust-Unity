using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>One noteworthy number of a part: its name, its value at a tier, and the rule it follows across tiers.</summary>
public readonly struct PartFact
{
    public readonly string Label;
    /// <summary>The value at the tier asked for, with its unit.</summary>
    public readonly string Value;
    /// <summary>How it grows with the tier, for the Archives ("3 kN × blocks × size bonus").</summary>
    public readonly string Formula;

    public PartFact(string label, string value, string formula) { Label = label; Value = value; Formula = formula; }

    public override string ToString() => Label + " " + Value;
}

/// <summary>
/// Every noteworthy number of a part at a tier, read from the rules the game runs on (PartDef, PartHeat, DrillRules, HyperRules and the rest),
/// never typed out, so the build menu, the Parts tab and the Archives can't drift from what a part really does. Each fact also carries its
/// formula. "Blocks" in a formula is how many tier 1 parts' worth of blocks the part holds (PartDef.ScaleAt); the size bonus is
/// +5% per tier above the first (PartDef.BonusAt). Plain C#.
/// </summary>
public static class PartFacts
{
    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    /// <summary>A number for people: thousands separated, at most two decimals, trailing zeros dropped.</summary>
    public static string Num(double v)
    {
        double a = Math.Abs(v);
        string f = a >= 100 ? "N0" : a >= 10 ? "#,0.#" : "#,0.##";
        return v.ToString(f, C);
    }

    const string Out = " × blocks × size bonus";
    const string Use = " × blocks";

    /// <summary>The facts of a part at a tier (clamped to the tiers it comes in), most telling first.</summary>
    public static List<PartFact> At(PartKind kind, int tier)
    {
        PartDef d = PartDef.Of(kind);
        tier = d.ClampTier(tier);
        var f = new List<PartFact>();
        float o = d.OutputScaleAt(tier), u = d.UseScaleAt(tier);
        int blocks = d.CellsAt(tier);
        void Add(string label, string value, string formula) => f.Add(new PartFact(label, value, formula));

        // What it does.
        switch (kind)
        {
            case PartKind.Thruster:
                Add("Thrust", Num(d.Thrust * o / 1000f) + " kN", Num(d.Thrust / 1000f) + " kN" + Out);
                Add("Propellant", Num(ShipFuel.FullBurnPerSecond * o) + " a second at full push", Num(ShipFuel.FullBurnPerSecond) + Out);
                break;
            case PartKind.PhotonThruster:
                Add("Thrust", Num(d.Thrust * o / 1000f) + " kN", Num(d.Thrust / 1000f) + " kN" + Out + " (a twentieth of a Thruster)");
                break;
            case PartKind.MooviumThruster:
                Add("Thrust", Num(d.Thrust * o / 1000f) + " kN", Num(d.Thrust / 1000f) + " kN" + Out + " (three times a Thruster)");
                break;
            case PartKind.PropellantOmniThruster:
                Add("Thrust", Num(d.Thrust * o / 1000f) + " kN each way", Num(d.Thrust / 1000f) + " kN" + Out + ", in all six directions");
                Add("Propellant", Num(ShipFuel.FullBurnPerSecond * d.Thrust / PartDef.ThrusterForce * o) + " a second for each way at full push",
                    "a Thruster's burn × its share of a Thruster's push" + Out);
                break;
            case PartKind.MooviumOmniThruster: case PartKind.PhotonOmniThruster:
                Add("Thrust", Num(d.Thrust * o / 1000f) + " kN each way", Num(d.Thrust / 1000f) + " kN" + Out + ", in all six directions");
                break;
            case PartKind.Gyroscope:
                Add("Torque", Num(d.Torque * o / 1000f) + " kNm", Num(d.Torque / 1000f) + " kNm" + Out);
                break;
            case PartKind.StorageBay:
                Add("Cargo room", Num(d.Storage * o) + " Mass", Num(d.Storage) + " Mass" + Out);
                break;
            case PartKind.Battery:
                Add("Charge", Num(d.EnergyCapacity * o) + " kJ", Num(d.EnergyCapacity) + " kJ" + Out);
                break;
            case PartKind.SolarGenerator:
                Add("Makes", Num(d.PowerOutput * o) + " kW facing the star, unshaded", Num(d.PowerOutput) + " kW" + Out + " × how clear its face is");
                break;
            case PartKind.Grinder:
                Add("Melt speed", Num(tier) + "x tier 1", "the tier (a full voxel melts in " + Num(10) + " s ÷ tier)");
                Add("Mouth", Grid(d.SizeAt(tier)), "its size: the rock in front of its face");
                break;
            case PartKind.BuilderBay:
            case PartKind.Cockpit:
                Add("Builder drones", d.DronesAt(tier).ToString(C), kind == PartKind.BuilderBay ? "blocks + tier" : "always 1");
                Add("Drone tier", tier.ToString(C), "the part's tier: a drone builds parts of its tier at tier 1 speed, lower ones in " + Num(PartDef.OutTieredSeconds) + " s");
                break;
            case PartKind.Radiator:
                Add("Sheds", Num(ShipThermal.RadiatorFullKWPerC * o) + " kW for each °C above space", Num(ShipThermal.RadiatorFullKWPerC) + " kW per °C" + Out + " × how clear its face is");
                break;
            case PartKind.HeatSink:
                Add("Conducts", Num(ShipThermal.HeatSinkConductFactor) + "x a normal part", "always " + Num(ShipThermal.HeatSinkConductFactor) + "x");
                break;
            case PartKind.Insulation:
                Add("Lets through", Num(ShipThermal.InsulationFactor * 100f) + "% of the heat", "always " + Num(ShipThermal.InsulationFactor * 100f) + "%");
                break;
            case PartKind.Fabricator: case PartKind.Assembler: case PartKind.Electrolysis: case PartKind.Factory:
                Add("Works at", Num(CraftingMachine.RateOf(CraftMachine.Fabricator, blocks)) + " Mass a second", "1 Mass a second × blocks");
                break;
            case PartKind.Refinery:
                Add("Works at", Num(CraftingMachine.RateOf(CraftMachine.Refinery, blocks, tier)) + " Mass a second", "an Assembler of the same tier's speed");
                break;
            case PartKind.TractorProjector:
                Add("Pushes", "with " + Num(TractorRules.Force(o)) + " N, on the target only", Num(TractorRules.BaseForce) + " N" + Out + "; no weight limit, heavy things just move slowly");
                Add("Range", Num(TractorRules.Range(tier)) + " m", Num(TractorRules.BaseRange) + " m + " + Num(TractorRules.RangePerTier) + " m per tier above 1");
                break;
            case PartKind.ShieldGenerator:
                Add("Covers", "everything within " + Num(ShieldRules.Range(tier)) + " m", Num(ShieldRules.Range(1)) + " m + " + Num(ShieldRules.Range(2) - ShieldRules.Range(1)) + " m per tier above 1; other ships too");
                Add("Stops", "a solar flare's heat and drain", "comes up by itself " + Num((float)ShieldRules.ReadySeconds) + " s before a flare arrives");
                break;
            case PartKind.CargoBay:
                Add("Holds a body up to", Grid(PartDef.Inner(d.SizeAt(tier))), "its size less one block each side (hollow inside)");
                break;
            case PartKind.MooringClamp:
                Add("Reach", Num(ClampBeam.MaxLength) + " m", "always " + Num(ClampBeam.MaxLength) + " m");
                break;
            case PartKind.MassCannon:
                Add("Crater", Num(CannonRules.CraterMass(blocks, CannonAmmo.Kinetic)) + " Mass a shot (Kinetic ammo)", Num(CannonRules.CraterMassPerBlock) + " Mass × blocks; Regolith slugs " + Num(CannonRules.SlugEffect * 100f) + "%");
                Add("Ammo", Num(CannonRules.AmmoPerShot(blocks)) + " a shot", Num(CannonRules.AmmoPerBlock) + " × blocks");
                Add("Fires", "a shot every " + Num(CannonRules.ShotSeconds) + " s at " + Num(CannonRules.MuzzleSpeed) + " m/s", "always");
                break;
            case PartKind.LaserCutter:
                Add("Cuts", Num(LaserCutting.AreaPerBlockSecond * blocks) + " m² of the plane a second", Num(LaserCutting.AreaPerBlockSecond) + " m² a second × blocks");
                break;
            case PartKind.ChargeLauncher:
                Add("Blast radius", Num(ChargeRules.RadiusFor(blocks)) + " m", Num(ChargeRules.TierOneRadius) + " m × cube root of blocks");
                Add("Charge cost", Num(ChargeRules.CostFor(blocks)) + " Explosive charge", "grows with the blast's area; Vein 2x, Seam 4x");
                Add("Fuse and range", Num(ChargeRules.FuseSeconds) + " s, " + Num(ChargeRules.FlightRange) + " m", "always");
                break;
            case PartKind.Hyperdrive:
                Add("Top speed", Num(HyperRules.TopSpeed(blocks)) + " m/s", Num(HyperRules.TopSpeedPerBlock) + " m/s × square root of the drive blocks on the ship, up to " + Num(HyperRules.MaxSpeed));
                Add("Spool up", Num(HyperRules.SpoolSecondsAt(tier)) + " s", Num(HyperRules.SpoolSeconds) + " s ÷ tier");
                break;
            case PartKind.Drill:
                Add("Drills", Num(DrillRules.Rate(d, tier)) + " Mass a second", Num(DrillRules.MassPerSecond) + " Mass a second" + Out);
                break;
            case PartKind.TransportBay:
                Add("Load", Num(TransportRules.LoadAt(d, tier)) + " Mass a launch", Num(TransportRules.LoadPerLaunch) + " Mass" + Out);
                Add("Launch cost", Num(TransportRules.BaseCostKJ) + " kJ up to " + Num(TransportRules.FlatRangeMetres) + " m",
                    "doubles every " + Num(TransportRules.DoublingMetres) + " m past that; one launch every " + Num(TransportRules.CooldownSeconds) + " s");
                break;
            case PartKind.SensorArray:
                Add("Range", Num(SensorRules.Range) + " m", "always " + Num(SensorRules.Range) + " m");
                break;
            case PartKind.DockingArm:
                Add("Reach", Num(DockRules.Reach(tier)) + " m", Num(DockRules.ReachBase) + " m + " + Num(DockRules.ReachPerTier) + " m per tier above 1");
                break;
            case PartKind.ThermalGenerator:
                Add("Takes heat", "up to " + Num(ThermalRules.GenCapKW * o) + " kW", Num(ThermalRules.GenCapKW) + " kW" + Out + "; none under " + Num(ThermalRules.GenStartC) + " °C, all from " + Num(ThermalRules.GenFullC) + " °C");
                Add("Makes", "up to " + Num(ThermalRules.GenCapKW * ThermalRules.ConversionEfficiency * o) + " kW", Num(ThermalRules.ConversionEfficiency * 100f) + "% of the heat it takes");
                break;
            case PartKind.CombustionHeater:
                Add("Heat", "up to " + Num(ThermalRules.HeaterKW * o) + " kW", Num(ThermalRules.HeaterKW) + " kW" + Out + ", only with a Thermal generator touching it");
                Add("Propellant", Num(ThermalRules.HeaterBurnPerSecond * o) + " a second at full heat", Num(ThermalRules.HeaterBurnPerSecond) + Out + "; leaves " + Num(ThermalRules.HeaterReserve) + " for the thrusters");
                Add("Holds", Num(ThermalRules.HoldLowC) + " to " + Num(ThermalRules.HoldHighC) + " °C", "always");
                break;
            case PartKind.RadioisotopeHeater:
                Add("Heat", Num(ThermalRules.RadioKW * o) + " kW, always", Num(ThermalRules.RadioKW) + " kW" + Out);
                break;
            case PartKind.FissionGenerator:
            case PartKind.FusionGenerator:
                Add("Heat", "up to " + Num(ReactorRules.FullKW(kind) * o) + " kW", Num(ReactorRules.FullKW(kind)) + " kW" + Out + ", only as much as is taken away");
                Add(MatterInfo.DisplayName(ReactorRules.Fuel(kind)), Num(ReactorRules.FuelPerSecond(kind) * o * 3600f) + " an hour at full heat",
                    Num(ReactorRules.FuelPerSecond(kind)) + " a second" + Out + ", in step with the heat");
                if (kind == PartKind.FissionGenerator)
                    Add("Neutronium", Num(ReactorRules.FuelPerSecond(kind) * o * 3600f / ReactorRules.NeutroniumRichness) + " an hour, when the Uranium is gone", "a Mass of it gives " + Num(ReactorRules.NeutroniumRichness) + "x as much heat");
                if (ReactorRules.NeedsIgnition(kind))
                    Add("Ignition", Num(ReactorRules.IgnitionKJ * o) + " kJ from the batteries", Num(ReactorRules.IgnitionKJ) + " kJ" + Out + ", again after it goes out");
                Add("Holds", Num(ThermalRules.HoldLowC) + " to " + Num(ThermalRules.HoldHighC) + " °C", "always");
                break;
            case PartKind.CoolantPump:
            case PartKind.CryoniteCoolantPump:
                Add("Moves heat", "up to " + Num(ReactorRules.PumpCapKW(kind) * o) + " kW", Num(ReactorRules.PumpCapKW(kind)) + " kW" + Out + "; a line of pumps moves its weakest pump's");
                Add("Stops at", Num(ReactorRules.OutletMarginC) + " °C under the front part's limit", "slows over the " + Num(ReactorRules.FadeC) + " °C before");
                break;
            case PartKind.Scoop:
                Add("Gathers", Num((float)EnvelopeRules.TraceScoopRate * o * 3600f) + " Mass an hour in open space", Num((float)EnvelopeRules.TraceScoopRate * 3600f) + " an hour" + Out);
                Add("Near a star", "up to " + Num((float)StarKindDef.Of(StarKind.Yellow).ScoopMax * o) + " Mass a second at a Yellow star's surface", "falls off with altitude; hotter stars give more, and more Helium-3");
                break;
            case PartKind.MooviumProducer:
            case PartKind.GravititeProducer:
            case PartKind.Helium3Producer:
            case PartKind.CryoniteProducer:
                Add("Makes", Num(ProducerRules.RateFor(blocks)) + " Mass a second of " + MatterInfo.DisplayName(SpecializedProducers.MaterialOf(kind)),
                    Num(ProducerRules.MassPerBlockPerSecond) + " Mass a second × blocks (the material's recipe inputs from the hold)");
                Add("Found", "derelict ships and Quest jobs", "it can't be built or bought");
                break;
            case PartKind.FusionConverter:
            case PartKind.FissionConverter:
                Add("Converts", "up to " + Num(ConverterRules.RateAt(kind, tier)) + " Mass a second", Num(ConverterRules.FullRate) + " Mass a second" + Out + " × its share of full power");
                Add("Heavy results", Num(Conversions.HeavySpeed * 100f) + "% speed above Iron, " + Num(Conversions.PreciousSpeed * 100f) + "% for Platinum, Gold and Uranium", "always: they take more energy a Mass");
                Add("Recipes", Conversions.For(kind).Count + ", picked on its panel", "only the converters run them: no order or other machine does");
                break;
            case PartKind.WarpDrive:
                Add("Range", WarpRules.Describe(WarpRules.RangeMetres(tier)) + " (tier " + tier + "); each tier reaches " + Num(WarpRules.RangeFactor) + "x further",
                    Num(WarpRules.BaseRangeMetres / 1000.0) + " km × " + Num(WarpRules.RangeFactor) + " to the power of (tier - 1)");
                Add("Charge energy", Num(WarpRules.EnergyPerStepKJ) + " kJ per 5x step on a " + Num(WarpRules.ReferenceMass) + " Mass ship",
                    Num(WarpRules.EnergyPerStepKJ) + " kJ × steps × square root of (warped Mass ÷ " + Num(WarpRules.ReferenceMass) + "), at least " + Num(WarpRules.MinMassFactor) + "; 25 km is 1 step, 125 km 2, 625 km 3");
                Add("Charge rate", Num(WarpRules.ChargeRateKW(tier) / 1000f) + " MW", Num(PartDef.WarpDrivePowerUse / 1000f) + " MW × tier, summed over the working drives");
                Add("Warp Brake", Num(WarpRules.BrakeEnergyKJ) + " kJ, " + Num(WarpRules.BrakeChargeSeconds) + " s: stops the ship dead", "always");
                Add("Organic Goo", Num(WarpRules.GooShare * 100f) + "% of every matter in every storage bay, each warp", "always; the Goo can't be sold, and the Ooze beam runs on it");
                break;
            case PartKind.OozeBeam:
                Add("Melts", Num(OozeRules.RateFor(blocks)) + " Mass a second", Num(OozeRules.RatePerBlock) + " Mass a second × blocks");
                Add("Range", Num(OozeRules.Range) + " m", "always " + Num(OozeRules.Range) + " m");
                Add("Organic Goo", Num(OozeRules.GooPerBlockPerSecond * blocks) + " a second while melting", Num(OozeRules.GooPerBlockPerSecond) + " a second × blocks; only warping makes Goo");
                break;
        }

        // What it costs to run.
        float power = d.HoldsDrones ? PartDef.PowerPerDrone * d.DronesAt(tier) : d.PowerUse * u;
        if (power > 0f)
            Add("Power", (Conversions.IsConverter(kind) ? "up to " + ConverterRules.PowerText(power) + ", or as little as you give it" : Num(power) + " kW " + PowerWhen(kind)),
                d.HoldsDrones ? Num(PartDef.PowerPerDrone) + " kW × drones" : kind == PartKind.Hyperdrive || kind == PartKind.WarpDrive ? Num(d.PowerUse) + " kW × tier" : Num(d.PowerUse) + " kW" + Use);
        float heat = PartHeat.WorkKW(kind) * u;
        if (heat > 0f) Add("Heat made", Num(heat) + " kW while working", Num(PartHeat.WorkKW(kind)) + " kW" + (kind == PartKind.Hyperdrive || kind == PartKind.WarpDrive ? " × tier" : Use));
        Add("Heat held", Num(PartHeat.Capacity(d, tier)) + " kJ per °C, shuts down at " + Num(PartHeat.ShutdownC(kind)) + " °C",
            kind == PartKind.HeatSink ? "Mass × " + Num(PartHeat.SpecificHeat) + " × " + Num(PartHeat.HeatSinkFactor) + " × size bonus" : "Mass × " + Num(PartHeat.SpecificHeat));

        // Its body.
        Add("Size", Grid(d.SizeAt(tier)) + (d.Hollow ? " (hollow)" : ""), SizeFormula(d));
        Add("Mass", Num(d.MassAt(tier)), Num(d.MassPerBlock) + " a block × " + (d.Hollow ? "the shell's blocks" : "blocks") + " (" + blocks.ToString("N0", C) + " here)");
        Add("Build time", Num(d.BuildSecondsAt(tier)) + " s", Num(d.BuildSeconds) + " s × tier, with a drone of its tier");
        if (d.Unique) Add("Limit", "one per ship", "always");
        return f;
    }

    /// <summary>The facts at a tier as one line each, "Label  value", leaving out any whose label is in skip (shown elsewhere).</summary>
    public static string Lines(PartKind kind, int tier, string labelOpen = "", string labelClose = "", params string[] skip)
    {
        var sb = new System.Text.StringBuilder();
        foreach (PartFact p in At(kind, tier))
        {
            if (skip != null && Array.IndexOf(skip, p.Label) >= 0) continue;
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(labelOpen).Append(p.Label).Append(labelClose).Append("  ").Append(p.Value);
        }
        return sb.ToString();
    }

    static string PowerWhen(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.Thruster: case PartKind.PhotonThruster: case PartKind.MooviumThruster: case PartKind.MooviumOmniThruster: case PartKind.PhotonOmniThruster: return "while pushing";
            case PartKind.PropellantOmniThruster: return "";
            case PartKind.Gyroscope: return "while turning";
            case PartKind.BuilderBay: case PartKind.Cockpit: return "while its drones are out";
            case PartKind.Grinder: return "while grinding";
            case PartKind.TowingTether: return "while latched";
            case PartKind.TractorProjector: return "while gripping";
            case PartKind.ShieldGenerator: return "while its shield is up";
            case PartKind.MooringClamp: return "while clamped";
            case PartKind.CargoBay: return "";
            case PartKind.LaserCutter: return "while cutting";
            case PartKind.Hyperdrive: return "while on";
            case PartKind.WarpDrive: return "while charging";
            case PartKind.Drill: return "while drilling";
            case PartKind.SensorArray: return "while reading";
            case PartKind.DockingArm: return "while engaged or linked";
            case PartKind.OozeBeam: return "while melting";
            case PartKind.CoolantPump: case PartKind.CryoniteCoolantPump: return "while pumping";
            case PartKind.Scoop: return "while scooping";
            case PartKind.MooviumProducer: case PartKind.GravititeProducer: case PartKind.Helium3Producer: case PartKind.CryoniteProducer: return "while producing";
            default: return "while working";
        }
    }

    static string Grid(Int3 s) => s.X + " x " + s.Y + " x " + s.Z;

    static string SizeFormula(PartDef d)
    {
        if (d.MaxTier <= 1) return "one size";
        string step = d.WidthStep == 1 ? "1 block" : d.WidthStep + " blocks";
        return Grid(d.Size) + " at tier 1, +" + step + " a tier" + (d.Flat ? " in width (it stays " + d.Size.Z + " deep)" : " on every side");
    }
}
