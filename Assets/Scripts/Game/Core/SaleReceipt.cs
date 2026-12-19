using System.Collections.Generic;

/// <summary>What a sale paid, line by line (one line per kind of matter sold).</summary>
public sealed class SaleReceipt
{
    public struct Line
    {
        public Matter Matter;
        public float Mass;
        public int Credits;
    }

    public readonly List<Line> Lines = new List<Line>();
    public float BuyRate;
    public float TotalMass;
    /// <summary>The sum of the lines' credits.</summary>
    public int TotalCredits;
    public bool IsEmpty => Lines.Count == 0;
    /// <summary>What selling everything offered would have paid, when the station's credit pool held less (else the same as TotalCredits).</summary>
    public int CreditsAsked;
    /// <summary>True when the station ran out of credits and part of the cargo wasn't sold.</summary>
    public bool PoolShort;
    /// <summary>When the pool was short: seconds until it could pay for the rest.</summary>
    public double SecondsToRefill;

    /// <summary>What to tell the player when the pool was short ("The station is out of credits: sold 1,240 of 3,000 cr. Refills in 18 min"), else null.</summary>
    public string ShortNote => !PoolShort ? null
        : "The station is out of credits: sold " + TotalCredits.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " of "
          + CreditsAsked.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " cr. Refills in " + TradeRules.Duration(SecondsToRefill);
}
