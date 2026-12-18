using System;

/// <summary>
/// The Thermal generator and the heat generators (milestone 17). Pure numbers and rules; the Unity side (ShipPower takes the extracted heat as
/// electricity, HeatGenerators runs the heaters) only calls these.
///
/// Thermal generator: each step it takes heat out of its own part at a rate that rises with the part's temperature (TakeKW: nothing below
/// GenStartC, its full cap at GenFullC, a smoothstep between). Half the heat taken becomes electricity (ConversionEfficiency 0.5, the user's choice) and
/// the other half is rejected to space through the generator's cold side: the part cools by the whole amount, heat taken = electricity + rejected.
/// Combustion heater: burns Propellant for heat, throttled between HoldLowC and HoldHighC so it holds its own temperature near 350 C, and runs only
/// while it has fuel, is not shut down and a Thermal generator touches it. Radioisotope heater: a small constant heat, no fuel.
/// </summary>
public static class ThermalRules
{
    // ---- Thermal generator
    /// <summary>Below this part temperature (C) a Thermal generator takes nothing.</summary>
    public const float GenStartC = 60f;
    /// <summary>At this part temperature (C) and above a Thermal generator takes its full cap.</summary>
    public const float GenFullC = 300f;
    /// <summary>A tier 1 Thermal generator's cap on the heat it takes, in kW (times the tier's output scale). Its electricity is half of that: 25 kW.</summary>
    public const float GenCapKW = 50f;
    /// <summary>Share of the heat taken that becomes electricity; the rest is rejected to space.</summary>
    public const float ConversionEfficiency = 0.5f;
    /// <summary>The most electricity a tier 1 generator makes, in kW.</summary>
    public const float GenElectricKW = GenCapKW * ConversionEfficiency;

    /// <summary>The heat a generator takes at this part temperature, in kW, for a cap (GenCapKW x scale): 0 below GenStartC, the cap from GenFullC, a smoothstep between.</summary>
    public static float TakeKW(float partC, float capKW)
    {
        if (capKW <= 0f || partC <= GenStartC) return 0f;
        if (partC >= GenFullC) return capKW;
        float s = (partC - GenStartC) / (GenFullC - GenStartC);
        return capKW * s * s * (3f - 2f * s);
    }

    /// <summary>
    /// One step of a generator: how much heat it takes out of its part (kJ), how much electricity that makes (kJ) and what is rejected. The heat taken
    /// never exceeds what the part holds above ambient (heldKJ), so the part never goes below ambient: conservation holds, heat = electricity + rejected.
    /// </summary>
    public static void Convert(float partC, float capKW, float dt, float heldKJ, out float heatTakenKJ, out float electricityKJ, out float rejectedKJ)
    {
        float wantHeat = TakeKW(partC, capKW) * Math.Max(0f, dt);
        heatTakenKJ = Math.Max(0f, Math.Min(wantHeat, heldKJ));
        electricityKJ = heatTakenKJ * ConversionEfficiency;
        rejectedKJ = heatTakenKJ - electricityKJ;
    }

    // ---- Combustion heater
    /// <summary>A tier 1 Combustion heater's heat at full burn, in kW.</summary>
    public const float HeaterKW = 150f;
    /// <summary>Propellant a tier 1 heater burns a second at full burn: 1,500 kJ of heat per unit. A thruster burns 1/18 a second at full push.</summary>
    public const float HeaterBurnPerSecond = 0.1f;
    /// <summary>Full burn below this part temperature (C)...</summary>
    public const float HoldLowC = 330f;
    /// <summary>...none at or above this one: the heater holds itself near 350 C.</summary>
    public const float HoldHighC = 380f;

    /// <summary>0 to 1: how hard the heater burns at this part temperature, from the hold band alone.</summary>
    public static float Throttle(float partC)
    {
        if (partC <= HoldLowC) return 1f;
        if (partC >= HoldHighC) return 0f;
        return 1f - (partC - HoldLowC) / (HoldHighC - HoldLowC);
    }

    /// <summary>The heater's throttle this step: 0 unless it has fuel, is not shut down and a Thermal generator touches it; else the hold band's
    /// (with overrideHold, full: it ignores the band and burns flat out until it runs dry or shuts down).</summary>
    public static float HeaterThrottle(float partC, bool hasFuel, bool shutdown, bool touchesGenerator, bool overrideHold = false) =>
        hasFuel && !shutdown && touchesGenerator ? (overrideHold ? 1f : Throttle(partC)) : 0f;

    /// <summary>Propellant a heater (scale = its output scale) burns in dt seconds at this throttle.</summary>
    public static float Burn(float throttle, float scale, float dt) => HeaterBurnPerSecond * scale * Math.Max(0f, throttle) * Math.Max(0f, dt);

    /// <summary>The heat a heater makes in dt seconds when it was given only fuelGiven of the wantedFuel it asked for: in proportion.</summary>
    public static float HeaterHeatKJ(float throttle, float scale, float dt, float wantedFuel, float fuelGiven)
    {
        if (!(wantedFuel > 0f)) return 0f;
        float share = Math.Max(0f, Math.Min(1f, fuelGiven / wantedFuel));
        return HeaterKW * scale * Math.Max(0f, throttle) * Math.Max(0f, dt) * share;
    }

    // ---- Radioisotope heater
    /// <summary>A tier 1 Radioisotope heater's constant heat, in kW (times the tier's output scale). No fuel; it stops only while shut down.</summary>
    public const float RadioKW = 15f;

    /// <summary>The heater stops burning when the Propellant left is at or below this, so the thrusters keep a reserve.</summary>
    public const float HeaterReserve = 10f;

    /// <summary>Propellant the heater may burn out of what the tank holds: nothing at or below the reserve.</summary>
    public static float Burnable(float held) => Math.Max(0f, held - HeaterReserve);

    /// <summary>Whether any cell of this part shares a face with a built Thermal generator.</summary>
    public static bool TouchesGenerator(ShipDesign design, ShipPart part)
    {
        foreach (Int3 cell in part.Cells())
            foreach (Int3 step in Faces)
            {
                ShipPart q = design.PartAt(cell + step);
                if (q != null && q != part && q.Built && q.Kind == PartKind.ThermalGenerator) return true;
            }
        return false;
    }

    static readonly Int3[] Faces =
    {
        new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };
}
