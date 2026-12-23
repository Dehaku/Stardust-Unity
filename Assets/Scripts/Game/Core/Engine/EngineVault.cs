using System;
using System.Collections.Generic;

/// <summary>
/// The planet vault: matter and parts kept at the engine site, in doubles (it holds millions of Mass). It is a matter store and a part store like a
/// ship's hold, so crafting, grinding and transfers work on it as they do on a ship; places inside it mean nothing. Plain C#.
/// </summary>
public sealed class EngineVault : IMatterStore, IPartStore
{
    readonly Func<double> capacity;
    readonly double[] held = new double[MatterInfo.Count];
    readonly Dictionary<PartType, int> parts = new Dictionary<PartType, int>();

    /// <summary>Goes up with every change, for lists that redraw only then.</summary>
    public int Version { get; private set; }

    public EngineVault(Func<double> capacity) { this.capacity = capacity; }

    public double Room => Math.Max(0.0, capacity());
    /// <summary>The Mass of everything in it, parts too.</summary>
    public double Total
    {
        get
        {
            double sum = 0.0;
            foreach (double v in held) sum += v;
            foreach (KeyValuePair<PartType, int> p in parts) sum += p.Key.Mass * (double)p.Value;
            return sum;
        }
    }
    public double FreeRoom => Math.Max(0.0, Room - Total);

    public float Capacity => (float)Room;
    public float Used => (float)Total;
    public float Free => (float)FreeRoom;
    public float FreeCapacity => (float)FreeRoom;
    public bool IsFull => FreeRoom < 0.01;
    public bool IsEmpty => Total < 1e-6;
    public float Fraction => Room > 0.0 ? (float)Math.Min(1.0, Total / Room) : 1f;
    public float Amount(Matter matter) => (float)held[(int)matter];
    public double Held(Matter matter) => held[(int)matter];

    /// <summary>A copy of all the matter in it, by Matter (into an array to use again, when given one).</summary>
    public double[] CopyHeld(double[] into)
    {
        into ??= new double[held.Length];
        Array.Copy(held, into, held.Length);
        return into;
    }

    /// <summary>Replaces all its matter: what a work took from and added to a copy.</summary>
    public void SetHeld(double[] from)
    {
        for (int i = 0; i < held.Length; i++) held[i] = from[i] > 1e-6 ? from[i] : 0.0;
        Version++;
    }

    /// <summary>Puts matter in, as much as fits; returns how much did.</summary>
    public double Add(Matter matter, double mass)
    {
        double take = Math.Min(mass, FreeRoom);
        if (!(take > 0.0)) return 0.0;
        held[(int)matter] += take;
        Version++;
        return take;
    }

    /// <summary>Takes matter out, as much as there is; returns how much.</summary>
    public double Remove(Matter matter, double mass)
    {
        double take = Math.Min(mass, held[(int)matter]);
        if (!(take > 0.0)) return 0.0;
        held[(int)matter] -= take;
        if (held[(int)matter] < 1e-6) held[(int)matter] = 0.0;
        Version++;
        return take;
    }

    /// <summary>What a Trade station would pay for all of a matter in it, in credits (as the Cargo page counts worth).</summary>
    public double Worth(Matter matter) => MatterInfo.Tradeable(matter) ? held[(int)matter] * Economy.SellPrice(matter) : 0.0;

    /// <summary>What a Trade station would pay for everything in it, parts too.</summary>
    public double WorthOfAll
    {
        get
        {
            double sum = 0.0;
            for (int i = 0; i < held.Length; i++) if (held[i] > 0.0) sum += Worth((Matter)i);
            foreach (KeyValuePair<PartType, int> p in parts) sum += (double)PartShop.SellValue(p.Key.Kind, Economy.StationBuyRate, p.Key.Tier) * p.Value;
            return sum;
        }
    }

    /// <summary>Destroys matter for good, as much as there is of what is asked; returns how much.</summary>
    public double Trash(Matter matter, double mass) => Remove(matter, mass);

    /// <summary>Destroys parts for good, as many as there are of what is asked; returns how many.</summary>
    public int TrashParts(PartType part, int count)
    {
        count = Math.Min(count, PartCount(part));
        return TakePart(part, count, Vec3.Zero) ? count : 0;
    }

    public float Deposit(Matter matter, float amount) => (float)Add(matter, amount);
    public float Deposit(Matter matter, float amount, Vec3 from) => (float)Add(matter, amount);
    public float Take(Matter matter, float amount) => (float)Remove(matter, amount);
    public float Take(Matter matter, float amount, Vec3 from) => (float)Remove(matter, amount);

    public void Top(List<KeyValuePair<Matter, float>> into, int count)
    {
        into.Clear();
        for (int i = 0; i < held.Length; i++) if (held[i] > 0.0) into.Add(new KeyValuePair<Matter, float>((Matter)i, (float)held[i]));
        into.Sort((a, b) => b.Value.CompareTo(a.Value));
        if (into.Count > count) into.RemoveRange(count, into.Count - count);
    }

    public int PartCount(PartType part) => parts.TryGetValue(part, out int n) ? n : 0;
    public bool HasRoomFor(PartType part, int count = 1) => part.Mass * (double)count <= FreeRoom + 1e-3;

    public bool TakePart(PartType part, int count, Vec3 from)
    {
        if (count <= 0 || PartCount(part) < count) return false;
        int left = parts[part] - count;
        if (left > 0) parts[part] = left; else parts.Remove(part);
        Version++;
        return true;
    }

    public bool DepositPart(PartType part, int count, Vec3 from, bool force = false)
    {
        if (count <= 0 || (!force && !HasRoomFor(part, count))) return false;
        parts[part] = PartCount(part) + count;
        Version++;
        return true;
    }

    public void PartsHeld(List<KeyValuePair<PartType, int>> into)
    {
        into.Clear();
        foreach (KeyValuePair<PartType, int> p in parts) into.Add(p);
        into.Sort((a, b) => a.Key.Slot.CompareTo(b.Key.Slot));
    }

    /// <summary>Moves matter between a ship's hold and the vault, as much as there is and fits; returns how much moved. Nothing is lost on the way.</summary>
    public static double Move(IMatterStore from, IMatterStore to, Matter matter, double mass, Vec3 door)
    {
        float want = (float)Math.Min(mass, Math.Min(from.Amount(matter), to.Free));
        if (!(want > 0f)) return 0.0;
        float took = from.Take(matter, want, door);
        float put = to.Deposit(matter, took, door);
        if (put < took) from.Deposit(matter, took - put, door);
        return put;
    }

    /// <summary>Moves parts between a hold and the vault: as many of Count as are held and fit; returns how many moved.</summary>
    public static int MoveParts(IPartStore from, IPartStore to, PartType part, int count, Vec3 door)
    {
        count = Math.Min(count, from.PartCount(part));
        while (count > 0 && !to.HasRoomFor(part, count)) count = count > 64 ? count / 2 : count - 1;
        if (count <= 0 || !from.TakePart(part, count, door)) return 0;
        if (to.DepositPart(part, count, door)) return count;
        from.DepositPart(part, count, door, true);
        return 0;
    }

    public void Clear() { Array.Clear(held, 0, held.Length); parts.Clear(); Version++; }

    public void Save(EngineSave data)
    {
        var matter = new List<EngineMatterSave>();
        for (int i = 0; i < held.Length; i++) if (held[i] > 0.0) matter.Add(new EngineMatterSave { matter = ((Matter)i).ToString(), mass = held[i] });
        data.vaultMatter = matter.ToArray();
        var list = new List<EnginePartSave>();
        foreach (KeyValuePair<PartType, int> p in parts) list.Add(new EnginePartSave { kind = p.Key.Kind.ToString(), tier = p.Key.Tier, count = p.Value });
        data.vaultParts = list.ToArray();
    }

    public void Load(EngineSave data)
    {
        Clear();
        if (data.vaultMatter != null)
            foreach (EngineMatterSave m in data.vaultMatter)
                if (m != null && Enum.TryParse(m.matter, out Matter matter) && Enum.IsDefined(typeof(Matter), matter)) held[(int)matter] = Math.Max(0.0, m.mass);
        if (data.vaultParts != null)
            foreach (EnginePartSave p in data.vaultParts)
                if (p != null && p.count > 0 && PartKindNames.TryParse(p.kind, out PartKind kind)) parts[new PartType(kind, p.tier)] = p.count;
    }
}

/// <summary>When throwing things out of the vault asks first: always, but for a minute after the player has said yes. Time is in seconds of any clock.</summary>
public sealed class TrashGuard
{
    public const double QuietSeconds = 60.0;
    double quietUntil = double.NegativeInfinity;
    public bool Asks(double now) => now >= quietUntil;
    /// <summary>The player said yes to the question.</summary>
    public void Confirmed(double now) => quietUntil = now + QuietSeconds;
}

[Serializable]
public sealed class EngineMatterSave { public string matter; public double mass; }

[Serializable]
public sealed class EnginePartSave { public string kind; public int tier, count; }

public sealed partial class EngineSave
{
    public EngineMatterSave[] vaultMatter;
    public EnginePartSave[] vaultParts;
}
