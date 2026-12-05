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
}
