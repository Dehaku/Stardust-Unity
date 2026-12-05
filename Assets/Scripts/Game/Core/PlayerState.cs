using System;

/// <summary>
/// What the player owns this session: credits and the ship's storage. Plain C# with no scene references, so a
/// save system can read and write it later.
/// </summary>
public sealed class PlayerState
{
    public int Credits { get; private set; }
    public ShipStorage Storage { get; }
    /// <summary>The ship's own Mass (without cargo).</summary>
    public float HullMass { get; set; }
    /// <summary>Hull plus cargo: what the rank follows.</summary>
    public float ShipMass => HullMass + Storage.Used;
    public RankStatus Rank => Ranks.Evaluate(ShipMass);

    public PlayerState(float storageCapacity = ShipStorage.DefaultCapacity, int credits = Economy.StartingCredits, float hullMass = 0f)
    {
        Storage = new ShipStorage(storageCapacity);
        Credits = credits;
        HullMass = hullMass;
    }

    public void AddCredits(int amount) => Credits += amount;

    /// <summary>Pays out a delivered body's receipt. A null receipt pays nothing.</summary>
    public void Accept(BodyReceipt receipt)
    {
        if (receipt != null && receipt.TotalCredits > 0) Credits += receipt.TotalCredits;
    }

    /// <summary>What selling everything in storage at this buy rate would pay.</summary>
    public int QuoteSellAll(float buyRate = Economy.StationBuyRate)
    {
        int total = 0;
        for (int i = 0; i < ShipStorage.MatterCount; i++) total += Economy.SaleValue((Matter)i, Storage.Amount((Matter)i), buyRate);
        return total;
    }

    /// <summary>Sells all stored matter: empties the storage and adds the credits. An empty bay gives an empty receipt.</summary>
    public SaleReceipt SellAll(float buyRate = Economy.StationBuyRate)
    {
        var receipt = new SaleReceipt { BuyRate = buyRate };
        for (int i = 0; i < ShipStorage.MatterCount; i++)
        {
            Matter matter = (Matter)i;
            float mass = Storage.Amount(matter);
            if (!(mass > 0f)) continue;
            int credits = Economy.SaleValue(matter, mass, buyRate);
            receipt.Lines.Add(new SaleReceipt.Line { Matter = matter, Mass = mass, Credits = credits });
            receipt.TotalMass += mass;
            receipt.TotalCredits += credits;
        }
        // Largest earners first.
        receipt.Lines.Sort((a, b) => b.Credits.CompareTo(a.Credits));
        Storage.Clear();
        Credits += receipt.TotalCredits;
        return receipt;
    }
}
