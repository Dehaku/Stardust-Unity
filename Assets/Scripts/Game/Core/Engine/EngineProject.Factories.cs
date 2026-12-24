using System;
using System.Collections.Generic;

/// <summary>One order of the vault factories: a material by Mass, or a part by count.</summary>
public sealed class EngineOrder
{
    public bool IsPart;
    public Matter Matter;
    public PartType Part;
    /// <summary>How much is wanted and made: Mass of a material, or parts.</summary>
    public double Want, Made;
    /// <summary>Work done on the part being made, in Mass.</summary>
    public double Progress;
    /// <summary>Why it stands still ("Short of Copper"), or null while it runs.</summary>
    public string Stuck;

    public string Name => IsPart ? Part.Name : MatterInfo.DisplayName(Matter);
    public bool Done => Made >= Want - 1e-6;
}

/// <summary>
/// The engine site's works that use the vault: the planet-sized Refinery and Electrolysis (Recipes.Breaking), the vault factories (materials and parts,
/// making what goes into them on the way) and the home shipyard. All of it runs on the vault's matter and puts what it makes back.
/// </summary>
public sealed partial class EngineProject
{
    /// <summary>Mass a second each natural material is broken down at.</summary>
    public const double BreakRate = 500.0;
    /// <summary>Mass a second each factory makes, and how many there are (one order each).</summary>
    public const double FactoryRate = 400.0;
    public const int FactoryCount = 3;

    readonly bool[] breaking = new bool[Recipes.Breaking.Count];
    readonly List<EngineOrder> orders = new List<EngineOrder>();
    double[] stock, tryStock;
    readonly double[] shortage = new double[MatterInfo.Count];

    public IReadOnlyList<EngineOrder> Orders => orders;

    /// <summary>Whether a natural material (by its place in Recipes.Breaking) is being broken down. Off until the player turns it on.</summary>
    public bool Breaking(int recipe) => breaking[recipe];
    public void SetBreaking(int recipe, bool on) => breaking[recipe] = on;

    // ------------------------------------------------------------------ making from the vault

    /// <summary>
    /// Takes Mass of a matter from a stock: what is there first, then, for the rest, what it is made from (and what that is made from). What can't be had
    /// is added to Short. Nothing is lost: a recipe's inputs weigh what it makes.
    /// </summary>
    static void Draw(double[] from, Matter matter, double mass, double[] missing, int depth = 0)
    {
        int m = (int)matter;
        double take = Math.Min(mass, from[m]);
        from[m] -= take;
        mass -= take;
        if (mass <= 1e-9) return;
        Recipe r = depth < 8 ? Recipes.For(matter) : null;
        if (r == null) { missing[m] += mass; return; }
        foreach (RecipePart p in r.Parts) Draw(from, p.Matter, mass * p.Share, missing, depth + 1);
    }

    static bool Any(double[] missing) { foreach (double v in missing) if (v > 1e-6) return true; return false; }

    /// <summary>"Short of Copper, Gold": the matters missing the most.</summary>
    static string ShortText(double[] missing)
    {
        string text = "";
        for (int n = 0; n < 3; n++)
        {
            int best = -1;
            for (int i = 0; i < missing.Length; i++) if (missing[i] > 1e-6 && (best < 0 || missing[i] > missing[best])) best = i;
            if (best < 0) break;
            text += (n == 0 ? "Short of " : ", ") + MatterInfo.DisplayName((Matter)best);
            missing[best] = 0.0;
        }
        return text;
    }

    void ReadStock() { stock = Vault.CopyHeld(stock); }

    /// <summary>Makes up to Mass of a material from the vault; returns how much. Shortage says what was missing when it is nothing.</summary>
    double MakeMatter(Matter product, double mass)
    {
        Recipe r = Recipes.For(product);
        if (r == null) return 0.0;
        for (int i = 0; i < 6; i++, mass *= 0.25) // a small try uses up the last of an input
        {
            ReadStock();
            Array.Clear(shortage, 0, shortage.Length);
            foreach (RecipePart p in r.Parts) Draw(stock, p.Matter, mass * p.Share, shortage);
            if (Any(shortage)) continue;
            stock[(int)product] += mass;
            Vault.SetHeld(stock);
            return mass;
        }
        return 0.0;
    }

    /// <summary>Told each part the Works finishes: they are the player's own Factories, so craft orders count them.</summary>
    public Action<PartType> PartMade { get; set; }

    bool MakePart(PartType part)
    {
        IReadOnlyList<RecipePart> needs = PartRecipes.For(part.Kind);
        if (needs == null) return false;
        ReadStock();
        Array.Clear(shortage, 0, shortage.Length);
        foreach (RecipePart p in needs) Draw(stock, p.Matter, part.Mass * (double)p.Share, shortage);
        if (Any(shortage)) return false;
        Vault.SetHeld(stock);
        Vault.DepositPart(part, 1, Vec3.Zero, true); // it weighs what it was made of
        PartMade?.Invoke(part);
        return true;
    }

    // ------------------------------------------------------------------ orders

    /// <summary>Orders a material. False when every factory is busy or no recipe makes it.</summary>
    public bool Order(Matter matter, double mass)
    {
        if (orders.Count >= FactoryCount || !(mass > 0.0) || Recipes.For(matter) == null) return false;
        orders.Add(new EngineOrder { Matter = matter, Want = mass });
        return true;
    }

    /// <summary>Orders parts (the caller checks the blueprint). False when every factory is busy.</summary>
    public bool Order(PartType part, int count)
    {
        if (orders.Count >= FactoryCount || count <= 0 || !PartRecipes.CanMake(part.Kind)) return false;
        orders.Add(new EngineOrder { IsPart = true, Part = part, Want = count });
        return true;
    }

    public void CancelOrder(EngineOrder order) => orders.Remove(order);

    /// <summary>Runs the works for some seconds. CanBuild says whether the player has a part's blueprint.</summary>
    public void StepWorks(double seconds, Func<PartType, bool> canBuild)
    {
        if (!(seconds > 0.0)) return;
        if (Done(EngineSection.Refinery))
            for (int i = 0; i < breaking.Length; i++)
            {
                if (!breaking[i]) continue;
                Recipe r = Recipes.Breaking[i];
                double took = Vault.Remove(r.Subject, BreakRate * seconds);
                foreach (RecipePart p in r.Parts) if (took > 0.0) Vault.Add(p.Matter, took * p.Share);
            }
        if (!Done(EngineSection.VaultFactories)) return;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            EngineOrder o = orders[i];
            double work = FactoryRate * seconds;
            o.Stuck = null;
            if (!o.IsPart)
            {
                double made = MakeMatter(o.Matter, Math.Min(work, o.Want - o.Made));
                o.Made += made;
                if (made <= 0.0) o.Stuck = ShortText(shortage);
            }
            else if (canBuild != null && !canBuild(o.Part)) o.Stuck = "No blueprint";
            else
            {
                o.Progress = Math.Min(o.Progress + work, Math.Max(work, o.Part.Mass));
                while (!o.Done && o.Progress >= o.Part.Mass)
                {
                    if (!MakePart(o.Part)) { o.Stuck = ShortText(shortage); break; }
                    o.Progress -= o.Part.Mass;
                    o.Made += 1.0;
                }
            }
            if (o.Done) { orders.RemoveAt(i); OrderDone?.Invoke(o); }
        }
    }

    /// <summary>A vault factory finished an order.</summary>
    public event Action<EngineOrder> OrderDone;

    // ------------------------------------------------------------------ the home shipyard

    /// <summary>
    /// What stops the yard building a ship with these parts (ShipCatalog.Bill), or null when it can: finished parts in the vault are used first, the rest are
    /// made there, which needs their blueprints as any factory does. With Build true it also takes everything out of the vault.
    /// </summary>
    public string Yard(List<(PartKind kind, int tier, int count)> bill, Func<PartType, bool> canBuild, bool build)
    {
        if (!Done(EngineSection.HomeShipyard)) return "The home shipyard isn't built yet";
        if (bill == null || bill.Count == 0) return "This design has no parts";
        ReadStock();
        Array.Clear(shortage, 0, shortage.Length);
        var fromStock = new List<(PartType part, int count)>();
        string blueprints = null;
        int noBlueprint = 0;
        foreach ((PartKind kind, int tier, int count) in bill)
        {
            var part = new PartType(kind, tier);
            int have = Math.Min(count, Vault.PartCount(part));
            if (have > 0) fromStock.Add((part, have));
            int make = count - have;
            if (make == 0) continue;
            IReadOnlyList<RecipePart> needs = PartRecipes.For(kind);
            if (needs == null || (canBuild != null && !canBuild(part)))
            {
                if (noBlueprint++ < 3) blueprints += (blueprints == null ? "" : ", ") + part.Name;
                continue;
            }
            foreach (RecipePart p in needs) Draw(stock, p.Matter, part.Mass * (double)p.Share * make, shortage);
        }
        if (blueprints != null) return "No blueprint, and none in the vault: " + blueprints + (noBlueprint > 3 ? $" and {noBlueprint - 3} more" : "");
        if (Any(shortage))
        {
            double all = 0.0;
            foreach (double v in shortage) all += v;
            return ShortText(shortage) + $" ({all:#,0} Mass in all)";
        }
        if (!build) return null;
        Vault.SetHeld(stock);
        foreach ((PartType part, int count) in fromStock) Vault.TakePart(part, count, Vec3.Zero);
        return null;
    }

    // ------------------------------------------------------------------ saving

    partial void SaveWorks(EngineSave data)
    {
        data.breaking = (bool[])breaking.Clone();
        data.orders = new EngineOrderSave[orders.Count];
        for (int i = 0; i < orders.Count; i++)
        {
            EngineOrder o = orders[i];
            data.orders[i] = new EngineOrderSave { matter = o.IsPart ? "" : o.Matter.ToString(), part = o.IsPart ? o.Part.Kind.ToString() : "", tier = o.IsPart ? o.Part.Tier : 0, want = o.Want, made = o.Made };
        }
        SaveArray(data);
    }

    partial void LoadWorks(EngineSave data)
    {
        for (int i = 0; data.breaking != null && i < data.breaking.Length && i < breaking.Length; i++) breaking[i] = data.breaking[i];
        if (data.orders != null)
            foreach (EngineOrderSave s in data.orders)
            {
                if (s == null || !(s.want > 0.0) || orders.Count >= FactoryCount) continue;
                var o = new EngineOrder { Want = s.want, Made = Math.Max(0.0, s.made) };
                if (!string.IsNullOrEmpty(s.part)) { if (!PartKindNames.TryParse(s.part, out PartKind kind)) continue; o.IsPart = true; o.Part = new PartType(kind, s.tier); }
                else if (Enum.TryParse(s.matter, out Matter m) && Recipes.For(m) != null) o.Matter = m;
                else continue;
                orders.Add(o);
            }
        LoadArray(data);
    }

    partial void ClearWorks()
    {
        Array.Clear(breaking, 0, breaking.Length);
        orders.Clear();
        ClearArray();
    }

    partial void SaveArray(EngineSave data);
    partial void LoadArray(EngineSave data);
    partial void ClearArray();
}

public sealed partial class EngineSave
{
    public bool[] breaking;
    public EngineOrderSave[] orders;
}

[Serializable]
public sealed class EngineOrderSave { public string matter, part; public int tier; public double want, made; }
