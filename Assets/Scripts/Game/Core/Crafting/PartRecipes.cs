using System;
using System.Collections.Generic;

/// <summary>One kind of part at one tier: what a Factory makes, an order or stock rule asks for, and a bay holds. Plain C#.</summary>
public readonly struct PartType : IEquatable<PartType>
{
    public readonly PartKind Kind;
    public readonly int Tier;

    public PartType(PartKind kind, int tier) { Kind = kind; Tier = PartDef.Of(kind).ClampTier(tier); }

    /// <summary>An index unique to the kind and tier, for arrays and saved setups: kind * TierCount + tier - 1.</summary>
    public int Slot => (int)Kind * PartDef.TierCount + Tier - 1;
    /// <summary>Every kind of part. Shared: only read it. Enum.GetValues makes a new array and an object for every kind each time, so never call that in a loop or every frame.</summary>
    public static readonly PartKind[] Kinds = (PartKind[])Enum.GetValues(typeof(PartKind));
    /// <summary>How many slots there are. Worked out once: loops ask for it on every step (counting the kinds each time made 20 MB of garbage a second in the Cargo tab).</summary>
    public static readonly int SlotCount = Kinds.Length * PartDef.TierCount;
    public static bool TryFromSlot(int slot, out PartType type)
    {
        type = default;
        if (slot < 0 || slot >= SlotCount) return false;
        var kind = (PartKind)(slot / PartDef.TierCount);
        int tier = slot % PartDef.TierCount + 1;
        if (tier > PartDef.Of(kind).MaxTier) return false;
        type = new PartType(kind, tier);
        return true;
    }

    public PartDef Def => PartDef.Of(Kind);
    /// <summary>The part's Mass: what it weighs in a bay, and the Mass of materials it takes to make.</summary>
    public float Mass => PartDef.Of(Kind).MassAt(Tier);
    public string Name => PartDef.Of(Kind).NameAt(Tier);

    public bool Equals(PartType o) => Kind == o.Kind && Tier == o.Tier;
    public override bool Equals(object obj) => obj is PartType o && Equals(o);
    public override int GetHashCode() => Slot;
    public static bool operator ==(PartType a, PartType b) => a.Equals(b);
    public static bool operator !=(PartType a, PartType b) => !a.Equals(b);
    public override string ToString() => Name;
}

/// <summary>
/// What each part is made of (PARTS.md, Cost to make): its Mass of materials (10 per block, the part's own Mass per block where it differs),
/// split equally across its listed materials. Where PARTS.md offers alternatives the first is used, as with Kinetic ammo. Parts PARTS.md
/// doesn't list (Cockpit, Towing tether, Docking arm, the heaters, Ooze beam, Factory, the omni-thrusters) have recipes in the same style. A Factory makes them (CraftMachine.Factory), with the part's blueprint.
/// Plain C#.
/// </summary>
public static class PartRecipes
{
    static readonly RecipePart[][] byKind = Build();

    static RecipePart[][] Build()
    {
        var t = new RecipePart[Enum.GetValues(typeof(PartKind)).Length][];
        void Set(PartKind k, params Matter[] m)
        {
            var parts = new RecipePart[m.Length];
            for (int i = 0; i < m.Length; i++) parts[i] = new RecipePart(m[i], 1f / m.Length);
            t[(int)k] = parts;
        }
        Set(PartKind.Hull, Matter.TitaniumAlloy, Matter.CarbonFiber);
        Set(PartKind.Thruster, Matter.TitaniumAlloy, Matter.CeramicTile);
        Set(PartKind.Gyroscope, Matter.Bearing, Matter.Steel);
        Set(PartKind.StorageBay, Matter.TitaniumAlloy, Matter.Polymer);
        Set(PartKind.Battery, Matter.Lithium, Matter.CopperWire, Matter.Polymer);
        Set(PartKind.SolarGenerator, Matter.Glass, Matter.CircuitBoard, Matter.Silicon);
        Set(PartKind.Grinder, Matter.Steel, Matter.Bearing);
        Set(PartKind.TowingTether, Matter.Steel, Matter.CarbonFiber, Matter.Actuator); // ordinary matter so it stays cheap, not PARTS.md's Moovium (the user, 2026-12-22)
        Set(PartKind.BuilderBay, Matter.Steel, Matter.Actuator, Matter.CircuitBoard);
        Set(PartKind.Cockpit, Matter.TitaniumAlloy, Matter.Glass, Matter.CircuitBoard);
        Set(PartKind.PhotonThruster, Matter.Glass, Matter.CircuitBoard);
        Set(PartKind.Radiator, Matter.RadiatorPanel, Matter.Steel);
        Set(PartKind.HeatSink, Matter.Graphite, Matter.CeramicTile);
        Set(PartKind.Insulation, Matter.Aerogel, Matter.Tungsten);
        Set(PartKind.Fabricator, Matter.Steel, Matter.Actuator, Matter.CopperWire);
        Set(PartKind.Assembler, Matter.CircuitBoard, Matter.Actuator, Matter.Steel);
        Set(PartKind.Refinery, Matter.Steel, Matter.Actuator, Matter.CeramicTile);
        Set(PartKind.Electrolysis, Matter.CopperWire, Matter.TitaniumAlloy);
        Set(PartKind.CargoBay, Matter.Steel);
        Set(PartKind.MooringClamp, Matter.Steel, Matter.Actuator);
        Set(PartKind.ReinforcedHull, Matter.ArmorPlating);
        Set(PartKind.MassCannon, Matter.Steel, Matter.CopperWire);
        Set(PartKind.LaserCutter, Matter.Glass, Matter.CopperWire, Matter.CircuitBoard);
        Set(PartKind.ChargeLauncher, Matter.Steel, Matter.Actuator);
        Set(PartKind.Drill, Matter.Tungsten, Matter.Steel);
        Set(PartKind.Scoop, Matter.TitaniumAlloy, Matter.CarbonFiber);
        Set(PartKind.TransportBay, Matter.Steel, Matter.Actuator, Matter.CircuitBoard);
        Set(PartKind.SensorArray, Matter.Glass, Matter.CircuitBoard, Matter.Silicon);
        Set(PartKind.DockingArm, Matter.Steel, Matter.Actuator);
        Set(PartKind.ThermalGenerator, Matter.CopperWire, Matter.TitaniumAlloy, Matter.Graphite);
        Set(PartKind.CombustionHeater, Matter.CeramicTile, Matter.TitaniumAlloy);
        Set(PartKind.RadioisotopeHeater, Matter.Lead, Matter.Boron, Matter.Steel);
        // The Ooze beam runs on Organic Goo, made only by warping: a tenth of its Mass is Goo, the other three share the rest.
        t[(int)PartKind.OozeBeam] = new[] { new RecipePart(Matter.OrganicGoo, 0.1f), new RecipePart(Matter.Glass, 0.3f), new RecipePart(Matter.CircuitBoard, 0.3f), new RecipePart(Matter.CeramicTile, 0.3f) };
        Set(PartKind.Factory, Matter.Steel, Matter.Actuator, Matter.CircuitBoard);
        Set(PartKind.Hyperdrive, Matter.Moovium, Matter.CircuitBoard);
        Set(PartKind.PropellantOmniThruster, Matter.TitaniumAlloy, Matter.CeramicTile, Matter.Actuator);
        Set(PartKind.MooviumOmniThruster, Matter.Moovium, Matter.Gravitite);
        Set(PartKind.PhotonOmniThruster, Matter.Glass, Matter.CircuitBoard, Matter.Actuator);
        Set(PartKind.MooviumThruster, Matter.Moovium, Matter.TitaniumAlloy);
        Set(PartKind.FissionGenerator, Matter.Lead, Matter.Boron, Matter.Steel);
        Set(PartKind.FusionGenerator, Matter.SuperconductorCoil, Matter.CeramicTile);
        Set(PartKind.CoolantPump, Matter.Actuator, Matter.CopperWire, Matter.Ammonia);
        Set(PartKind.CryoniteCoolantPump, Matter.Actuator, Matter.CopperWire, Matter.Cryonite);
        Set(PartKind.WarpDrive, Matter.Moovium, Matter.SuperconductorCoil);
        Set(PartKind.FusionConverter, Matter.SuperconductorCoil, Matter.CircuitBoard, Matter.Tungsten);
        Set(PartKind.FissionConverter, Matter.SuperconductorCoil, Matter.Boron, Matter.Lead);
        Set(PartKind.TractorProjector, Matter.Moovium);
        Set(PartKind.ShieldGenerator, Matter.SuperconductorCoil, Matter.Voidglass);
        return t;
    }

    /// <summary>The part's materials, each a share of its Mass (the shares add up to 1), or null when it can't be made (only bought).</summary>
    public static IReadOnlyList<RecipePart> For(PartKind kind) => (uint)kind < (uint)byKind.Length ? byKind[(int)kind] : null;

    /// <summary>A Factory can make it (with its blueprint).</summary>
    public static bool CanMake(PartKind kind) => For(kind) != null;

    /// <summary>The Mass of one material a part of a tier takes (0 when it isn't in the recipe).</summary>
    public static float Needs(PartType part, Matter m)
    {
        IReadOnlyList<RecipePart> r = For(part.Kind);
        if (r == null) return 0f;
        float share = 0f;
        foreach (RecipePart p in r) if (p.Matter == m) share += p.Share;
        return share * part.Mass;
    }

    /// <summary>How many of the part the cargo has the materials for now.</summary>
    public static int MakeableFrom(PartType part, IMatterStore storage)
    {
        IReadOnlyList<RecipePart> r = For(part.Kind);
        if (r == null || storage == null) return 0;
        double n = double.MaxValue;
        foreach (RecipePart p in r) n = Math.Min(n, storage.Amount(p.Matter) / (p.Share * part.Mass) + 1e-4);
        return n >= int.MaxValue ? int.MaxValue : (int)Math.Floor(n);
    }
}

/// <summary>Saved blueprint: a part by name and the highest tier unlocked.</summary>
[Serializable]
public struct BlueprintData
{
    public string kind;
    public int tier;
}

/// <summary>
/// The part blueprints the player owns (ECONOMY.md Blueprints, IDEAS.md Unlocking tiers): a blueprint lets a Factory make that part at that
/// tier and every tier below it. Buying finished parts never needs one. A blueprint costs 10x the part's price at its tier, at a Quest
/// station (BlueprintStock). A new game starts with the Hull up to tier 3. Plain C#.
/// </summary>
public sealed class Blueprints
{
    /// <summary>A blueprint costs this many times the part's price at the same tier.</summary>
    public const int PriceFactor = 10;

    readonly int[] top = new int[Enum.GetValues(typeof(PartKind)).Length];

    public event Action Changed;

    public Blueprints() => Reset();

    /// <summary>Back to a new game's blueprints: the Hull up to tier 3.</summary>
    public void Reset()
    {
        Array.Clear(top, 0, top.Length);
        top[(int)PartKind.Hull] = 3;
        Changed?.Invoke();
    }

    /// <summary>The highest tier of the part a Factory may make (0: none).</summary>
    public int Top(PartKind kind) => top[(int)kind];

    /// <summary>A Factory may make the part at this tier.</summary>
    public bool Has(PartKind kind, int tier) => tier >= 1 && top[(int)kind] >= tier;
    public bool Has(PartType part) => Has(part.Kind, part.Tier);

    /// <summary>Unlocks the part up to the tier (never lowers it).</summary>
    public void Unlock(PartKind kind, int tier)
    {
        tier = PartDef.Of(kind).ClampTier(tier);
        if (top[(int)kind] >= tier) return;
        top[(int)kind] = tier;
        Changed?.Invoke();
    }

    /// <summary>What a Quest station asks for the blueprint of a part at a tier: 10x the part's price at that tier, in whole credits.</summary>
    public static int Price(PartKind kind, int tier) => PartShop.BuyPrice(kind, tier) * PriceFactor;

    /// <summary>Whether a station sells this blueprint at all: the part can be made, and the tier isn't owned yet.</summary>
    public bool ForSale(PartKind kind, int tier) => PartRecipes.CanMake(kind) && tier >= 1 && tier <= PartDef.Of(kind).MaxTier && !Has(kind, tier);

    /// <summary>
    /// Buys a blueprint: takes the credits and unlocks the part up to the tier. With the station's blueprint shop it must sell that blueprint
    /// (OutOfStock when it doesn't, or it is a locked slot not revealed yet), and the price joins its credit pool. Changes nothing unless Ok.
    /// </summary>
    public ShopResult Buy(PlayerState state, PartKind kind, int tier, StationTrade trade = null)
    {
        if (!ForSale(kind, tier)) return ShopResult.NotForSale;
        if (trade != null && !trade.SellsBlueprint(kind, tier)) return ShopResult.OutOfStock;
        int price = trade != null ? trade.BlueprintPrice(kind, tier) : Price(kind, tier);
        if (state.Credits < price) return ShopResult.CannotAfford;
        state.AddCredits(-price);
        if (trade != null) { trade.Earn(price); trade.AddTraded(PartDef.Of(kind).MassAt(tier)); }
        Unlock(kind, tier);
        return ShopResult.Ok;
    }

    public BlueprintData[] ToData()
    {
        var list = new List<BlueprintData>();
        for (int k = 0; k < top.Length; k++) if (top[k] > 0) list.Add(new BlueprintData { kind = ((PartKind)k).ToString(), tier = top[k] });
        return list.ToArray();
    }

    /// <summary>Restores saved blueprints. Null (a save from before blueprints) gives a new game's: the Hull up to tier 3.</summary>
    public void Apply(BlueprintData[] data)
    {
        Reset();
        if (data == null) return;
        Array.Clear(top, 0, top.Length);
        foreach (BlueprintData b in data)
            if (PartKindNames.TryParse(b.kind, out PartKind k)) top[(int)k] = Math.Max(top[(int)k], PartDef.Of(k).ClampTier(b.tier));
        Changed?.Invoke();
    }
}
