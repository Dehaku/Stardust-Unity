using System;
using System.Collections.Generic;

/// <summary>One recipe's saved auto-production setting.</summary>
[Serializable]
public struct RecipeSetting
{
    /// <summary>The Matter the recipe makes, as its enum index.</summary>
    public int matter;
    public bool on;
    public float min, max;
}

/// <summary>The auto-production settings as save data. Saves from before crafting don't have it: Saved is false and the defaults apply.</summary>
[Serializable]
public sealed class CraftingSaveData
{
    public bool saved;
    public RecipeSetting[] recipes;
    public bool refineryOn, electrolysisOn;
}

/// <summary>
/// The player's auto-production setup (IDEAS.md, Crafting menu, simplified): for each recipe a Fabricator or Assembler makes, an on/off
/// switch and a min and a max stock target. Stock at or below the min starts the recipe; it makes it until the stock reaches the max.
/// The Refinery and Electrolysis only have an on/off switch: they break down whatever natural matter is in cargo while on.
/// Saved with the player's state. Plain C#.
/// </summary>
public sealed class CraftingSettings
{
    /// <summary>The most a stock target can be set to.</summary>
    public const float MaxTarget = 5000f;
    /// <summary>What a click on + or - moves a target by: a right click moves it by FineStep, a Shift click by BigStep.</summary>
    public const float Step = 10f, FineStep = 1f, BigStep = 100f;
    /// <summary>The targets every recipe starts with, except the ones set in Reset.</summary>
    const float DefaultMin = 10f, DefaultMax = 100f;

    readonly bool[] on = new bool[MatterInfo.Count];
    readonly float[] min = new float[MatterInfo.Count];
    readonly float[] max = new float[MatterInfo.Count];
    readonly bool[] making = new bool[MatterInfo.Count];
    readonly bool[] machineOn = new bool[Enum.GetValues(typeof(CraftMachine)).Length];

    /// <summary>A switch or a target changed (not raised as stock moves the recipes on and off).</summary>
    public event Action Changed;

    public CraftingSettings() => Reset();

    /// <summary>Back to the defaults: Propellant on, 50 to 200; Electrolysis on; everything else off.</summary>
    public void Reset()
    {
        Array.Clear(making, 0, making.Length);
        Array.Clear(on, 0, on.Length);
        Array.Clear(machineOn, 0, machineOn.Length);
        foreach (Recipe r in Recipes.Making) { min[(int)r.Subject] = DefaultMin; max[(int)r.Subject] = DefaultMax; }
        on[(int)Matter.Propellant] = true;
        min[(int)Matter.Propellant] = 50f;
        max[(int)Matter.Propellant] = 200f;
        machineOn[(int)CraftMachine.Electrolysis] = true;
        Changed?.Invoke();
    }

    public bool IsOn(Matter matter) => on[(int)matter];
    public float Min(Matter matter) => min[(int)matter];
    public float Max(Matter matter) => max[(int)matter];
    /// <summary>The recipe is running now: its stock fell to the min and has not yet reached the max.</summary>
    public bool IsMaking(Matter matter) => making[(int)matter];

    /// <summary>Whether a Refinery or Electrolysis is switched on. A Fabricator or Assembler has no switch of its own (true).</summary>
    public bool MachineOn(CraftMachine machine) => machine == CraftMachine.Fabricator || machine == CraftMachine.Assembler || machineOn[(int)machine];

    /// <summary>Switches a Refinery or Electrolysis on or off.</summary>
    public void SetMachineOn(CraftMachine machine, bool value)
    {
        if (machine == CraftMachine.Fabricator || machine == CraftMachine.Assembler || machineOn[(int)machine] == value) return;
        machineOn[(int)machine] = value;
        Changed?.Invoke();
    }

    public void SetOn(Matter matter, bool value)
    {
        if (Recipes.For(matter) == null || on[(int)matter] == value) return;
        on[(int)matter] = value;
        if (!value) making[(int)matter] = false;
        Changed?.Invoke();
    }

    /// <summary>Sets the min, kept between 0 and the max.</summary>
    public void SetMin(Matter matter, float value)
    {
        if (Recipes.For(matter) == null) return;
        value = Math.Max(0f, Math.Min(value, max[(int)matter]));
        if (value == min[(int)matter]) return;
        min[(int)matter] = value;
        Changed?.Invoke();
    }

    /// <summary>Sets the max, kept between the min and MaxTarget.</summary>
    public void SetMax(Matter matter, float value)
    {
        if (Recipes.For(matter) == null) return;
        value = Math.Max(min[(int)matter], Math.Min(value, MaxTarget));
        if (value == max[(int)matter]) return;
        max[(int)matter] = value;
        Changed?.Invoke();
    }

    /// <summary>
    /// Starts or stops each recipe from the stock: an enabled recipe starts when its stock is at or below the min and stops once it
    /// reaches the max. Between the two it carries on as it was.
    /// </summary>
    public void Refresh(IMatterStore storage)
    {
        foreach (Recipe r in Recipes.Making)
        {
            int i = (int)r.Subject;
            float stock = storage.Amount(r.Subject);
            if (!on[i]) making[i] = false;
            else if (stock <= min[i]) making[i] = true;
            else if (stock >= max[i]) making[i] = false;
        }
    }

    public CraftingSaveData ToData()
    {
        var recipes = new List<RecipeSetting>();
        foreach (Recipe r in Recipes.Making)
        {
            int i = (int)r.Subject;
            recipes.Add(new RecipeSetting { matter = i, on = on[i], min = min[i], max = max[i] });
        }
        return new CraftingSaveData
        {
            saved = true,
            recipes = recipes.ToArray(),
            refineryOn = machineOn[(int)CraftMachine.Refinery],
            electrolysisOn = machineOn[(int)CraftMachine.Electrolysis],
        };
    }

    /// <summary>Restores saved settings. Missing data (a save from before crafting) gives the defaults. Entries for unknown recipes are skipped.</summary>
    public void Apply(CraftingSaveData data)
    {
        Reset();
        if (data == null || !data.saved) return;
        if (data.recipes != null)
        {
            foreach (RecipeSetting s in data.recipes)
            {
                if (s.matter < 0 || s.matter >= MatterInfo.Count || Recipes.For((Matter)s.matter) == null) continue;
                int i = s.matter;
                on[i] = s.on;
                max[i] = Math.Max(0f, Math.Min(s.max, MaxTarget));
                min[i] = Math.Max(0f, Math.Min(s.min, max[i]));
            }
        }
        machineOn[(int)CraftMachine.Refinery] = data.refineryOn;
        machineOn[(int)CraftMachine.Electrolysis] = data.electrolysisOn;
    }
}
