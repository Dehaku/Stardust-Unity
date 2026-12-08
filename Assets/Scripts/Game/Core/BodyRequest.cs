using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// A Body delivery request (POIS.md): "a body of at least N Mass containing this matter". The Quest station pays
/// 2x the whole body's value for a body that meets it, "as long as it has some of what they want".
/// </summary>
public sealed class BodyRequest
{
    /// <summary>A body contains a matter when it holds at least this much Mass of it.</summary>
    public const float ContainsThreshold = 1f;

    public int MinMass { get; }
    public Matter Wanted { get; }

    public BodyRequest(int minMass, Matter wanted)
    {
        MinMass = Math.Max(1, minMass);
        Wanted = wanted;
    }

    /// <summary>Whether this body is big enough and holds some of the wanted matter.</summary>
    public bool Matches(BodyContents contents) => contents != null && contents.TotalMass >= MinMass && contents.Contains(Wanted, ContainsThreshold);

    /// <summary>Why a body doesn't meet the request, in a sentence for the player; null when it does.</summary>
    public string WhyNot(BodyContents contents)
    {
        if (contents == null) return "Nothing to deliver";
        var culture = CultureInfo.InvariantCulture;
        if (contents.TotalMass < MinMass)
            return "Too small: needs " + MinMass.ToString("N0", culture) + " Mass, this body has " + contents.TotalMass.ToString("N0", culture);
        if (!contents.Contains(Wanted, ContainsThreshold))
            return "No " + MatterInfo.DisplayName(Wanted) + " in this body (needs at least " + ContainsThreshold.ToString("0", culture) + " Mass of it)";
        return null;
    }

    public string Describe() => "a body of at least " + MinMass.ToString("N0", CultureInfo.InvariantCulture) + " Mass containing " + MatterInfo.DisplayName(Wanted);

    public override string ToString() => "Deliver " + Describe();

    public bool SameAs(BodyRequest other) => other != null && other.MinMass == MinMass && other.Wanted == Wanted;
}

/// <summary>Makes Body delivery requests that the bodies in the world can actually satisfy.</summary>
public static class QuestGenerator
{
    /// <summary>Whether any of the bodies meets the request.</summary>
    public static bool Satisfiable(BodyRequest request, IReadOnlyList<BodyContents> bodies)
    {
        if (request == null || bodies == null) return false;
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i] != null && request.Matches(bodies[i])) return true;
        return false;
    }

    /// <summary>The heaviest body a request is made from: the heaviest asteroid the galaxy makes. A moon or planet nearby is never
    /// asked for (a request for millions of Mass can't be delivered).</summary>
    public const double MaxBodyMass = GalaxyRules.MaxMass;

    /// <summary>
    /// A request one of the bodies meets: a body (an asteroid, at most MaxBodyMass) is picked, then a matter it holds, then a Mass
    /// between about 55% and 90% of its own (rounded down to a tidy number), so grinding a little off it doesn't break the request.
    /// Returns null when no body has anything to ask for (an empty list, or only moons and planets). Avoid is a request to not
    /// repeat exactly, if there's a choice.
    /// </summary>
    public static BodyRequest Generate(IReadOnlyList<BodyContents> bodies, Random random, BodyRequest avoid = null)
    {
        if (bodies == null || random == null) return null;
        var candidates = new List<int>();
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i] != null && bodies[i].TotalMass >= 1f && bodies[i].TotalMass <= MaxBodyMass && HasAnyMatter(bodies[i])) candidates.Add(i);
        if (candidates.Count == 0) return null;

        BodyRequest result = null;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            BodyContents body = bodies[candidates[random.Next(candidates.Count)]];
            var matters = new List<Matter>();
            for (int m = 0; m < ShipStorage.MatterCount; m++)
                if (body.Contains((Matter)m, BodyRequest.ContainsThreshold)) matters.Add((Matter)m);
            Matter wanted = matters[random.Next(matters.Count)];

            double raw = body.TotalMass * (0.55 + 0.35 * random.NextDouble());
            int step = raw >= 100.0 ? 10 : raw >= 20.0 ? 5 : 1;
            int mass = (int)(Math.Floor(raw / step) * step);
            mass = Math.Max(mass, step);
            mass = Math.Min(mass, (int)Math.Floor(body.TotalMass)); // never more than the body has (TotalMass >= 1, so at least 1)

            result = new BodyRequest(mass, wanted);
            if (!result.SameAs(avoid)) break;
        }
        return result;
    }

    /// <summary>Mass of the design's first Body delivery quest ("a ~200 Mass asteroid"), and the least body it is posted for.</summary>
    public const int StarterMass = 200;
    public const int StarterMinBody = 150;

    /// <summary>
    /// The first request of a session, as the design has it: a body of about 200 Mass (150 to 250) holding a common matter, the
    /// most plentiful in the body it's made from, which is the smallest body of 150 Mass or more (so it's the easy one). Null when
    /// no body has 150 Mass or more (the caller then falls back to Generate). Always satisfied by the body it was made from.
    /// </summary>
    public static BodyRequest GenerateStarter(IReadOnlyList<BodyContents> bodies)
    {
        if (bodies == null) return null;
        BodyContents pick = null;
        for (int i = 0; i < bodies.Count; i++)
        {
            BodyContents b = bodies[i];
            if (b == null || b.TotalMass < StarterMinBody) continue;
            if (pick == null || b.TotalMass < pick.TotalMass) pick = b;
        }
        if (pick == null) return null;

        Matter common = Matter.Regolith;
        float most = -1f;
        for (int m = 0; m < ShipStorage.MatterCount; m++)
            if (pick.Mass((Matter)m) > most) { most = pick.Mass((Matter)m); common = (Matter)m; }
        int mass = (int)Math.Floor(Math.Min(StarterMass, pick.TotalMass) / 10.0) * 10; // a tidy number no bigger than the body
        return new BodyRequest(Math.Max(StarterMinBody, mass), common);
    }

    static bool HasAnyMatter(BodyContents body)
    {
        for (int m = 0; m < ShipStorage.MatterCount; m++)
            if (body.Contains((Matter)m, BodyRequest.ContainsThreshold)) return true;
        return false;
    }
}
