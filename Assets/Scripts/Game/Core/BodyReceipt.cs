using System;
using System.Collections.Generic;

public enum DeliveryKind { Cargo, Quest, Ground }

/// <summary>What a delivered body paid, with the lines of what it was made of (largest value first).</summary>
public sealed class BodyReceipt
{
    public struct Line
    {
        public Matter Matter;
        public float Mass;
        /// <summary>Mass x base price, before the multiplier.</summary>
        public float Value;
    }

    public string BodyName;
    public DeliveryKind Kind;
    public readonly List<Line> Lines = new List<Line>();
    public float TotalMass;
    /// <summary>The body's value: the sum of the lines.</summary>
    public float BaseValue;
    /// <summary>What the station pays of the value: 0.8 at the Mining station, 2 for a Quest.</summary>
    public float Multiplier;
    /// <summary>Credits paid: BaseValue x Multiplier, rounded to the nearest credit.</summary>
    public int TotalCredits;
    /// <summary>The request a Quest delivery met (null for Cargo).</summary>
    public BodyRequest Request;
    /// <summary>What became of the body, in place of the usual line (null for none).</summary>
    public string Note;
}

/// <summary>Prices whole bodies for the two stations that take them.</summary>
public static class BodyDelivery
{
    /// <summary>What the Mining station pays for a whole body: 0.8 x its value.</summary>
    public static BodyReceipt Cargo(string bodyName, BodyContents contents)
        => Make(bodyName, contents, DeliveryKind.Cargo, Economy.CargoBuyRate, null);

    /// <summary>What the Quest station pays for a body that meets the request: 2 x its value, more with standing (StandingRules.BodyPay). Null if it doesn't meet it.</summary>
    public static BodyReceipt Quest(string bodyName, BodyContents contents, BodyRequest request, float multiplier = Economy.QuestPayMultiplier)
    {
        if (request == null || !request.Matches(contents)) return null;
        return Make(bodyName, contents, DeliveryKind.Quest, multiplier, request);
    }

    /// <summary>A body fed to the Celestial Engine's ground grinder: no pay, what was in it goes to the vault.</summary>
    public static BodyReceipt Ground(string bodyName, BodyContents contents) => Make(bodyName, contents, DeliveryKind.Ground, 0f, null);

    static BodyReceipt Make(string bodyName, BodyContents contents, DeliveryKind kind, float multiplier, BodyRequest request)
    {
        var receipt = new BodyReceipt { BodyName = bodyName, Kind = kind, Multiplier = multiplier, Request = request };
        if (contents == null) return receipt;
        var lines = new List<KeyValuePair<Matter, float>>();
        contents.Lines(lines);
        foreach (var entry in lines)
            receipt.Lines.Add(new BodyReceipt.Line { Matter = entry.Key, Mass = entry.Value, Value = entry.Value * Economy.BasePrice(entry.Key) });
        receipt.TotalMass = contents.TotalMass;
        receipt.BaseValue = contents.Value;
        receipt.TotalCredits = Economy.Credits(receipt.BaseValue * multiplier);
        return receipt;
    }
}
