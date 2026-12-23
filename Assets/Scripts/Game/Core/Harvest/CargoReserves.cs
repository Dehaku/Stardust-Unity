using System;
using System.Collections.Generic;

/// <summary>One matter's reserve in ships.json, by the matter's name (so a new kind of matter never shifts it).</summary>
[Serializable]
public struct ReserveData
{
    public string matter;
    public float keep;
}

/// <summary>
/// How much of each matter the player wants kept in one ship's bays ("Keep in Reserve" on the Cargo tab). "Sell all but reserves" sells down to it
/// (CargoSale.Spare), and docked ships fill theirs from each other (ReserveRefill); every other sale does just what it says. Each ship has its own,
/// saved with it (VesselRecord.Reserves; ask VesselRecord.ReserveOf, which knows the default). Plain C#.
/// </summary>
public sealed class CargoReserves
{
    /// <summary>The slider moves in steps of this much Mass (the number field takes any amount).</summary>
    public const float Step = 10f;
    /// <summary>The most that can be kept of one matter.</summary>
    public const float Max = 1000000f;
    /// <summary>The slider of a big hold ends here unless more is held or kept, so its steps stay easy to hit.</summary>
    const float SliderReach = 1000f;

    /// <summary>The Propellant a ship that burns it keeps until the player says otherwise.</summary>
    public const float DefaultPropellant = 100f;

    const float Unset = -1f;
    readonly float[] keep = new float[ShipStorage.MatterCount];

    public CargoReserves() => Clear();

    /// <summary>The player chose an amount for it (0 counts).</summary>
    public bool IsSet(Matter matter) => (uint)matter < (uint)keep.Length && keep[(int)matter] >= 0f;

    /// <summary>The Mass of a matter the player chose to keep (0: none, or nothing chosen).</summary>
    public float Of(Matter matter) => IsSet(matter) ? keep[(int)matter] : 0f;

    /// <summary>What a ship keeps of a matter when the player chose nothing: some Propellant if it has a part that burns it and a bay to keep it in.</summary>
    public static float DefaultFor(Matter matter, ShipDesign design)
    {
        if (matter != Matter.Propellant || design == null) return 0f;
        bool burns = false, bay = false;
        foreach (ShipPart p in design.Parts)
        {
            if (!p.Built) continue;
            burns |= p.Kind == PartKind.Thruster || p.Kind == PartKind.PropellantOmniThruster || p.Kind == PartKind.CombustionHeater;
            bay |= p.Kind == PartKind.StorageBay;
            if (burns && bay) return DefaultPropellant;
        }
        return 0f;
    }

    /// <summary>Sets the Mass to keep, from 0 to Max (a bad number keeps none).</summary>
    public void Set(Matter matter, float mass)
    {
        if ((uint)matter >= (uint)keep.Length) return;
        keep[(int)matter] = mass > 0f ? Math.Min(mass, Max) : 0f;
    }

    /// <summary>Back to nothing chosen.</summary>
    public void Clear() { for (int i = 0; i < keep.Length; i++) keep[i] = Unset; }

    /// <summary>
    /// Where a matter's slider ends: the storage's capacity, but no more than 1,000 for a big hold unless more is held or kept already.
    /// Always whole steps (hundreds above 1,000, so it doesn't creep while the hold fills).
    /// </summary>
    public static float SliderTop(float capacity, float held, float reserve)
    {
        float top = Math.Max(Math.Min(capacity, SliderReach), Math.Max(held, reserve));
        float step = top > SliderReach ? 100f : Step;
        return Math.Max(Step, (float)Math.Ceiling(top / step) * step);
    }

    // ------------------------------------------------------------------ saving

    public ReserveData[] ToData()
    {
        var list = new List<ReserveData>();
        for (int i = 0; i < keep.Length; i++) if (keep[i] >= 0f) list.Add(new ReserveData { matter = ((Matter)i).ToString(), keep = keep[i] });
        return list.ToArray();
    }

    /// <summary>Restores saved reserves; null (a save from before them) leaves nothing chosen.</summary>
    public void Apply(ReserveData[] data)
    {
        Clear();
        if (data == null) return;
        foreach (ReserveData d in data)
            if (Enum.TryParse(d.matter, out Matter m) && Enum.IsDefined(typeof(Matter), m)) Set(m, d.keep);
    }
}
