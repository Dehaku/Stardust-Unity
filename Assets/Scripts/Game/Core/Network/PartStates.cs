using System;
using System.Collections.Generic;

/// <summary>
/// A part's stable identity: its origin cell and kind. Part ids are re-issued on every load, but a part cannot be placed on the same
/// origin as another without removing it first, so (Origin, Kind) survives save and load. Plain C#.
/// </summary>
public readonly struct PartKey : IEquatable<PartKey>
{
    public readonly Int3 Origin;
    public readonly PartKind Kind;

    public PartKey(Int3 origin, PartKind kind) { Origin = origin; Kind = kind; }
    public static PartKey Of(ShipPart part) => new PartKey(part.Origin, part.Kind);

    public bool Equals(PartKey o) => Origin == o.Origin && Kind == o.Kind;
    public override bool Equals(object obj) => obj is PartKey o && Equals(o);
    public override int GetHashCode() => unchecked((((Origin.X * 397) ^ Origin.Y) * 397 ^ Origin.Z) * 31 + (int)Kind);
    public static bool operator ==(PartKey a, PartKey b) => a.Equals(b);
    public static bool operator !=(PartKey a, PartKey b) => !a.Equals(b);
    public override string ToString() => $"{Kind}@({Origin.X},{Origin.Y},{Origin.Z})";
}

/// <summary>
/// A crafting machine's own recipe. Manual: it keeps its one recipe stocked between Min and Max on its own (a Refinery or Electrolysis
/// breaks down its one matter whenever there is some). Not Manual (Auto, the default): it shares the ship's orders and stock rules with the
/// other Auto machines. The recipe and limits are kept while it is on Auto, so switching back restores them. Plain C#.
/// </summary>
public sealed class MachineSetup
{
    public const float DefaultMin = 10f, DefaultMax = 100f;

    public bool Manual;
    /// <summary>The Matter the recipe makes (or breaks down), as its enum index; -1 when none is picked. A Factory's is the part it makes, as its PartType.Slot.</summary>
    public int Recipe = -1;
    public float Min = DefaultMin, Max = DefaultMax;
    /// <summary>Running: the stock fell to Min and has not reached Max yet (not saved: worked out again from the stock).</summary>
    public bool Making;

    public bool HasRecipe => Recipe >= 0;
    public Matter Subject => (Matter)Recipe;
    /// <summary>A Factory's part (only meaningful on a Factory's setup).</summary>
    public bool TryPart(out PartType part) => PartType.TryFromSlot(Recipe, out part);

    /// <summary>Sets the min, kept between 0 and the max.</summary>
    public void SetMin(float value) => Min = Math.Max(0f, Math.Min(value, Max));
    /// <summary>Sets the max, kept between the min and CraftingSettings.MaxTarget.</summary>
    public void SetMax(float value) => Max = Math.Max(Min, Math.Min(value, CraftingSettings.MaxTarget));

    public MachineSetup Copy() => new MachineSetup { Manual = Manual, Recipe = Recipe, Min = Min, Max = Max };
}

/// <summary>What one part remembers: its switches, a battery's charge, a storage bay's matter and a crafting machine's setup. Plain C#.</summary>
public sealed class PartState
{
    /// <summary>The part is switched on (default). A battery that is Off is left out of its network and keeps its charge.</summary>
    public bool On = true;
    /// <summary>A drill's dampener field is on (default). The drill's own On switch also has to be on.</summary>
    public bool DampenerOn = true;
    /// <summary>A Tractor beam turns the rock it feeds to a grinder (default: off).</summary>
    public bool Lathe;
    /// <summary>A docking arm lets power and storage flow through its link (default). Off splits the two ships into separate networks.</summary>
    public bool Crossfeed = true;
    /// <summary>A cargo bay's door is open.</summary>
    public bool DoorOpen;
    /// <summary>A Fission or Fusion generator's Max power setting, 0 to 1 of its full heat (default: all of it).</summary>
    public float MaxPower = 1f;
    /// <summary>A Combustion heater's or reactor's Override: it runs at its full setting without holding its temperature.</summary>
    public bool Override;
    /// <summary>A battery's charge in kJ. Negative means "never set": the network fills a new battery to its capacity the first time it sees it.</summary>
    public float ChargeKJ = -1f;
    /// <summary>A storage bay's Mass per Matter (index = the enum value). Null until something is stored.</summary>
    public float[] Matter;
    /// <summary>A crafting machine's recipe, Manual or Auto. Null: never set (Auto).</summary>
    public MachineSetup Machine;
    /// <summary>A Fusion or Fission converter's recipe, power and stock limits. Null: never set (it does nothing).</summary>
    public ConverterSetup Converter;
    /// <summary>A storage bay's parts, a count per PartType.Slot. Null until a part is stored. Each weighs its Mass (see PartsMass).</summary>
    public int[] Stock;
    /// <summary>A Factory's part in progress (its PartType.Slot, -1: none) and the Mass of work done on it.</summary>
    public int JobSlot = -1;
    public float JobDone;

    float partsMass;

    /// <summary>What is held of one kind of matter.</summary>
    public float Amount(Matter m) => Matter == null ? 0f : Matter[(int)m];

    /// <summary>The Mass of the parts held.</summary>
    public float PartsMass => partsMass;

    /// <summary>The total Mass held: matter and parts.</summary>
    public float Used
    {
        get
        {
            float t = partsMass;
            if (Matter == null) return t;
            for (int i = 0; i < Matter.Length; i++) t += Matter[i];
            return t;
        }
    }

    /// <summary>How many of a part the bay holds.</summary>
    public int PartCount(PartType part) => Stock == null ? 0 : Stock[part.Slot];

    /// <summary>Puts parts in the bay (no room check: the network checks).</summary>
    public void AddParts(PartType part, int count)
    {
        if (count <= 0) return;
        if (Stock == null) Stock = new int[PartType.SlotCount];
        Stock[part.Slot] += count;
        partsMass += part.Mass * count;
    }

    /// <summary>Takes parts out if the bay holds that many; otherwise takes none.</summary>
    public bool TakeParts(PartType part, int count)
    {
        if (count < 0 || PartCount(part) < count) return false;
        Stock[part.Slot] -= count;
        partsMass = Math.Max(0f, partsMass - part.Mass * count);
        if (partsMass < 1e-4f && !HoldsParts) partsMass = 0f;
        return true;
    }

    /// <summary>The bay holds at least one part.</summary>
    public bool HoldsParts { get { if (Stock == null) return false; foreach (int n in Stock) if (n > 0) return true; return false; } }

    /// <summary>Drops every part (the caller has taken them elsewhere).</summary>
    public void ClearParts() { if (Stock != null) Array.Clear(Stock, 0, Stock.Length); partsMass = 0f; }

    /// <summary>Sets what is held of one kind of matter (the array is made when first needed).</summary>
    public void SetAmount(Matter m, float amount)
    {
        if (Matter == null) { if (!(amount > 0f)) return; Matter = new float[ShipStorage.MatterCount]; }
        Matter[(int)m] = amount > 0f ? amount : 0f;
    }

    /// <summary>Drops all matter.</summary>
    public void ClearMatter() { if (Matter != null) Array.Clear(Matter, 0, Matter.Length); }

    /// <summary>It holds matter or parts.</summary>
    public bool HoldsAnyMatter => Used > 0f;
}

/// <summary>One part's saved state (JsonUtility friendly). The key is x, y, z and the kind's name; matter is sparse, by name.</summary>
[Serializable]
public sealed class PartStateData
{
    public int x, y, z;
    public string kind;
    public bool on = true, crossfeed = true, doorOpen, dampenerOn = true, lathe;
    public float chargeKJ = -1f;
    /// <summary>A reactor's Max power (PartState.MaxPower); 1 when missing.</summary>
    public float maxPower = 1f;
    /// <summary>PartState.Override.</summary>
    public bool overrideOn;
    public MatterAmountData[] matter;
    /// <summary>A crafting machine's setup (MachineSetup); hasMachine false: none (Auto). The recipe is saved by the matter's name.</summary>
    public bool hasMachine, manual;
    public string recipe;
    public float min = MachineSetup.DefaultMin, max = MachineSetup.DefaultMax;
    /// <summary>A storage bay's parts.</summary>
    public PartCountData[] parts;
    /// <summary>A Factory's Manual part (its kind's name and tier), and its part in progress with the work done on it.</summary>
    public string recipePart;
    public int recipeTier;
    public string jobPart;
    public int jobTier;
    public float jobDone;
    /// <summary>A converter's setup (ConverterSetup); the recipe is its Conversion.Id, empty when none is picked.</summary>
    public bool hasConverter;
    public string conversion;
    public float convertPower, convertStopAt = ConverterSetup.DefaultStopAt, convertKeep = ConverterSetup.DefaultKeep;
}

/// <summary>A count of one part at one tier, saved by the kind's name.</summary>
[Serializable]
public struct PartCountData
{
    public string kind;
    public int tier;
    public int count;
}

/// <summary>An amount of one matter, saved by the matter's name so a reordered Matter enum doesn't corrupt a save.</summary>
[Serializable]
public struct MatterAmountData
{
    public string matter;
    public float amount;
}

/// <summary>
/// The state of every part of one ship, by PartKey. Sync keeps it in step with the design: parts that appeared get a default state and parts
/// that are gone are dropped and handed back, so the game can spill a destroyed bay's matter and lose a destroyed battery's charge.
/// </summary>
public sealed class PartStates
{
    readonly Dictionary<PartKey, PartState> states = new Dictionary<PartKey, PartState>();
    readonly List<PartKey> scratch = new List<PartKey>();
    readonly HashSet<PartKey> alive = new HashSet<PartKey>();

    public int Count => states.Count;
    public IEnumerable<KeyValuePair<PartKey, PartState>> All => states;

    /// <summary>The state of a part, made with the defaults when there is none yet.</summary>
    public PartState Get(PartKey key)
    {
        if (!states.TryGetValue(key, out PartState s)) { s = new PartState(); states[key] = s; }
        return s;
    }

    public PartState Get(ShipPart part) => Get(PartKey.Of(part));
    public bool TryGet(PartKey key, out PartState state) => states.TryGetValue(key, out state);
    public bool Contains(PartKey key) => states.ContainsKey(key);

    /// <summary>Adds a default state for each part of the design that has none and drops those of parts that are gone; the dropped states are added to Removed (when not null).</summary>
    public void Sync(ShipDesign design, List<KeyValuePair<PartKey, PartState>> removed = null)
    {
        alive.Clear();
        foreach (ShipPart p in design.Parts) { PartKey k = PartKey.Of(p); alive.Add(k); Get(k); }
        scratch.Clear();
        foreach (var kv in states) if (!alive.Contains(kv.Key)) scratch.Add(kv.Key);
        for (int i = 0; i < scratch.Count; i++)
        {
            removed?.Add(new KeyValuePair<PartKey, PartState>(scratch[i], states[scratch[i]]));
            states.Remove(scratch[i]);
        }
    }

    /// <summary>Drops a part's state and hands it back (false when there was none): the part was destroyed or taken off.</summary>
    public bool Remove(PartKey key, out PartState state)
    {
        if (!states.TryGetValue(key, out state)) return false;
        states.Remove(key);
        return true;
    }

    public void Clear() => states.Clear();

    public PartStateData[] ToData()
    {
        var list = new List<PartStateData>(states.Count);
        foreach (var kv in states)
        {
            PartState s = kv.Value;
            var d = new PartStateData
            {
                x = kv.Key.Origin.X, y = kv.Key.Origin.Y, z = kv.Key.Origin.Z, kind = kv.Key.Kind.ToString(),
                on = s.On, dampenerOn = s.DampenerOn, crossfeed = s.Crossfeed, doorOpen = s.DoorOpen, chargeKJ = s.ChargeKJ, maxPower = s.MaxPower, overrideOn = s.Override, lathe = s.Lathe,
            };
            if (s.Matter != null)
            {
                var m = new List<MatterAmountData>();
                for (int i = 0; i < s.Matter.Length; i++)
                    if (s.Matter[i] > 0f) m.Add(new MatterAmountData { matter = ((Matter)i).ToString(), amount = s.Matter[i] });
                if (m.Count > 0) d.matter = m.ToArray();
            }
            if (s.Machine != null)
            {
                d.hasMachine = true; d.manual = s.Machine.Manual; d.min = s.Machine.Min; d.max = s.Machine.Max;
                if (kv.Key.Kind == PartKind.Factory)
                {
                    if (s.Machine.TryPart(out PartType rp)) { d.recipePart = rp.Kind.ToString(); d.recipeTier = rp.Tier; }
                }
                else d.recipe = s.Machine.HasRecipe ? ((Matter)s.Machine.Recipe).ToString() : null;
            }
            if (s.Converter != null)
            {
                d.hasConverter = true; d.conversion = s.Converter.Recipe; d.convertPower = s.Converter.Power; d.convertStopAt = s.Converter.StopAt; d.convertKeep = s.Converter.Keep;
            }
            if (s.Stock != null)
            {
                var p = new List<PartCountData>();
                for (int i = 0; i < s.Stock.Length; i++)
                    if (s.Stock[i] > 0 && PartType.TryFromSlot(i, out PartType t)) p.Add(new PartCountData { kind = t.Kind.ToString(), tier = t.Tier, count = s.Stock[i] });
                if (p.Count > 0) d.parts = p.ToArray();
            }
            if (PartType.TryFromSlot(s.JobSlot, out PartType job)) { d.jobPart = job.Kind.ToString(); d.jobTier = job.Tier; d.jobDone = s.JobDone; }
            list.Add(d);
        }
        return list.ToArray();
    }

    /// <summary>Replaces everything with saved states. Broken entries (unknown kind, NaN) are skipped; unknown matter names are dropped.</summary>
    public void FromData(PartStateData[] data)
    {
        states.Clear();
        if (data == null) return;
        foreach (PartStateData d in data)
        {
            if (d == null || !PartKindNames.TryParse(d.kind, out PartKind kind) || !Enum.IsDefined(typeof(PartKind), kind)) continue;
            var s = new PartState { On = d.on, DampenerOn = d.dampenerOn, Crossfeed = d.crossfeed, DoorOpen = d.doorOpen };
            s.ChargeKJ = Fine(d.chargeKJ) && d.chargeKJ >= 0f ? d.chargeKJ : -1f;
            s.MaxPower = Fine(d.maxPower) ? Math.Max(0f, Math.Min(1f, d.maxPower)) : 1f;
            s.Override = d.overrideOn;
            s.Lathe = d.lathe;
            if (d.matter != null)
                foreach (MatterAmountData m in d.matter)
                    if (Enum.TryParse(m.matter, out Matter mk) && Enum.IsDefined(typeof(Matter), mk) && Fine(m.amount) && m.amount > 0f)
                        s.SetAmount(mk, s.Amount(mk) + m.amount);
            if (d.hasMachine)
            {
                var setup = new MachineSetup { Manual = d.manual };
                if (kind == PartKind.Factory)
                {
                    if (!string.IsNullOrEmpty(d.recipePart) && PartKindNames.TryParse(d.recipePart, out PartKind rk) && PartRecipes.CanMake(rk)) setup.Recipe = new PartType(rk, d.recipeTier).Slot;
                }
                else if (!string.IsNullOrEmpty(d.recipe) && Enum.TryParse(d.recipe, out Matter rm) && Enum.IsDefined(typeof(Matter), rm)) setup.Recipe = (int)rm;
                setup.Max = Fine(d.max) ? Math.Max(0f, Math.Min(d.max, CraftingSettings.MaxTarget)) : MachineSetup.DefaultMax;
                setup.Min = Fine(d.min) ? Math.Max(0f, Math.Min(d.min, setup.Max)) : Math.Min(MachineSetup.DefaultMin, setup.Max);
                s.Machine = setup;
            }
            if (d.hasConverter)
                s.Converter = new ConverterSetup
                {
                    Recipe = Conversions.Find(kind, d.conversion)?.Id, // an unknown recipe: none
                    Power = Fine(d.convertPower) ? Math.Max(0f, Math.Min(1f, d.convertPower)) : 0f,
                    StopAt = Fine(d.convertStopAt) ? Math.Max(0f, d.convertStopAt) : ConverterSetup.DefaultStopAt,
                    Keep = Fine(d.convertKeep) ? Math.Max(0f, d.convertKeep) : ConverterSetup.DefaultKeep,
                };
            if (d.parts != null)
                foreach (PartCountData p in d.parts)
                    if (PartKindNames.TryParse(p.kind, out PartKind pk) && p.count > 0) s.AddParts(new PartType(pk, p.tier), p.count);
            if (!string.IsNullOrEmpty(d.jobPart) && PartKindNames.TryParse(d.jobPart, out PartKind jk) && Fine(d.jobDone))
            { s.JobSlot = new PartType(jk, d.jobTier).Slot; s.JobDone = Math.Max(0f, d.jobDone); }
            states[new PartKey(new Int3(d.x, d.y, d.z), kind)] = s;
        }
    }

    static bool Fine(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
}
