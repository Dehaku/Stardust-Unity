using System;
using System.Collections.Generic;

/// <summary>
/// Building the storage of a network from ships' designs and part states: which parts are bays, how much each holds and where its centre is in
/// the network's frame. Plain C#, so the rules are tested.
/// </summary>
public static class NetworkBuild
{
    /// <summary>Adds each built storage bay of a ship to the network, its centre moved to the network's frame by the ship's pose in it (the identity for the network's own root).</summary>
    public static void AddBays(BayNetwork net, int shipId, ShipDesign design, PartStates states, DockPose pose)
    {
        foreach (ShipPart p in design.Parts)
        {
            if (!p.Built || p.Kind != PartKind.StorageBay) continue;
            net.Add(shipId, PartKey.Of(p), states.Get(p), p.Storage, pose.Apply(p.Center));
        }
    }

    /// <summary>A network of this one ship's bays, in the ship's own frame: how a ship is held while it is only data.</summary>
    public static BayNetwork SoloBays(int shipId, ShipDesign design, PartStates states)
    {
        var net = new BayNetwork();
        AddBays(net, shipId, design, states, DockPose.Identity);
        return net;
    }

    /// <summary>Adds each built battery of a ship to the power network (a battery shut down for heat, or Off, is left out).</summary>
    public static void AddBatteries(PowerNetwork net, ShipDesign design, PartStates states, Func<ShipPart, bool> isShutdown)
    {
        foreach (ShipPart p in design.Parts)
        {
            if (!p.Built || p.Kind != PartKind.Battery) continue;
            net.AddBattery(states.Get(p), p.EnergyCapacity, isShutdown != null && isShutdown(p));
        }
    }

    /// <summary>
    /// A storage bay was taken off (not destroyed): what it held goes into the rest of the network first, the bays nearest where it was filling first. What
    /// does not fit stays in the removed state's Matter and is returned (the game spills it as chips).
    /// </summary>
    public static float Rehome(PartState removed, IMatterStore into, Vec3 at)
    {
        if (removed == null || removed.Matter == null) return 0f;
        float left = 0f;
        for (int i = 0; i < removed.Matter.Length; i++)
        {
            if (!(removed.Matter[i] > 0f)) continue;
            if (into != null) removed.Matter[i] -= into.Deposit((Matter)i, removed.Matter[i], at);
            if (removed.Matter[i] < 1e-4f) removed.Matter[i] = 0f;
            left += removed.Matter[i];
        }
        return left;
    }

    /// <summary>A storage bay was taken off: its parts go into the rest of the network, whole, even past its room (Force), so none is lost.</summary>
    public static void RehomeParts(PartState removed, IPartStore into, Vec3 at)
    {
        if (removed == null || removed.Stock == null) return;
        for (int slot = 0; slot < removed.Stock.Length; slot++)
        {
            int n = removed.Stock[slot];
            if (n <= 0 || !PartType.TryFromSlot(slot, out PartType part)) continue;
            if (into != null && into.DepositPart(part, n, at, true)) removed.TakeParts(part, n);
        }
    }

    /// <summary>A storage bay was destroyed: each part it held turns into the materials it is made of (bought-only parts into Steel), added to its matter to spill.</summary>
    public static void ScrapParts(PartState state)
    {
        if (state == null || state.Stock == null) return;
        for (int slot = 0; slot < state.Stock.Length; slot++)
        {
            int n = state.Stock[slot];
            if (n <= 0 || !PartType.TryFromSlot(slot, out PartType part)) continue;
            IReadOnlyList<RecipePart> r = PartRecipes.For(part.Kind);
            float mass = part.Mass * n;
            if (r == null) state.SetAmount(Matter.Steel, state.Amount(Matter.Steel) + mass);
            else foreach (RecipePart p in r) state.SetAmount(p.Matter, state.Amount(p.Matter) + mass * p.Share);
        }
        state.ClearParts();
    }

    /// <summary>What a ship's own bays hold and can hold (its Fleet menu line; the bays of ships docked to it are not counted).</summary>
    public static void OwnCargo(ShipDesign design, PartStates states, out float used, out float capacity)
    {
        used = 0f; capacity = 0f;
        foreach (ShipPart p in design.Parts)
        {
            if (!p.Built || p.Kind != PartKind.StorageBay) continue;
            capacity += p.Storage;
            used += states.Get(p).Used;
        }
    }

    /// <summary>The Mass a ship's parts hold in all (every bay of its states).</summary>
    public static float MatterHeld(PartStates states)
    {
        float t = 0f;
        foreach (var kv in states.All) t += kv.Value.Used;
        return t;
    }

    /// <summary>The kJ a ship's batteries hold in all (a battery never set counts as 0 here).</summary>
    public static float ChargeHeld(PartStates states)
    {
        float t = 0f;
        foreach (var kv in states.All) if (kv.Key.Kind == PartKind.Battery && kv.Value.ChargeKJ > 0f) t += kv.Value.ChargeKJ;
        return t;
    }
}

/// <summary>What a destroyed storage bay spills: its matter as chips. Plain C#.</summary>
public static class MatterSpill
{
    /// <summary>The chips of one kind of matter and how much each carries.</summary>
    public struct Chip { public Matter Matter; public float Mass; }

    /// <summary>
    /// Fills Into with the chips a bay's matter makes: for each kind, a few chips (CannonChips.CountFor / 4, between 1 and 6) whose Masses add up to
    /// what the bay held of it exactly (a kind under CannonChips.MinMass is too little to make a chip and is dropped). Next01 gives 0 up to 1.
    /// </summary>
    public static void Chips(float[] amounts, List<Chip> into, Func<float> next01)
    {
        into.Clear();
        if (amounts == null) return;
        var masses = new float[6];
        for (int i = 0; i < amounts.Length; i++)
        {
            float a = amounts[i];
            if (!(a >= CannonChips.MinMass)) continue;
            int n = Math.Max(1, Math.Min(6, CannonChips.CountFor(a) / 4));
            while (n > 1 && a / n < CannonChips.MinMass) n--;
            if (n == 1) { into.Add(new Chip { Matter = (Matter)i, Mass = a }); continue; }
            var part = new float[n];
            CannonChips.Split(a, part, next01);
            for (int k = 0; k < n; k++) into.Add(new Chip { Matter = (Matter)i, Mass = part[k] });
        }
    }
}
