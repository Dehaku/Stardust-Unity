using System.Collections.Generic;
using NUnit.Framework;

/// <summary>Names of stars, gas giants and planets: deterministic, in range, four parts, and mostly different from one body to the next.</summary>
public class BodyNamesTests
{
    [Test] public void TheSameBodyAlwaysGetsTheSameName()
    {
        Assert.AreEqual(BodyNames.CodeFor(7, BodyNames.Kind.Star, 123), BodyNames.CodeFor(7, BodyNames.Kind.Star, 123));
        var id = new BodyId(new Long3(3, -1, 0), 217);
        Assert.AreEqual(BodyNames.Name(BodyNames.CodeFor(7, id)), BodyNames.Name(BodyNames.CodeFor(7, id)));
    }
    [Test] public void EveryPositionIsInRangeAndTheNameHasFourParts()
    {
        for (long i = 0; i < 5000; i++)
        {
            uint code = BodyNames.CodeFor(42, BodyNames.Kind.GasGiant, i * 7919);
            Assert.Less(BodyNames.PrefixOf(code), BodyNames.PrefixCount);
            Assert.Less(BodyNames.CoreOf(code), BodyNames.CoreCount);
            Assert.Less(BodyNames.SuffixOf(code), BodyNames.SuffixCount);
            Assert.Less(BodyNames.ModifierOf(code), BodyNames.ModifierCount);
            string[] parts = BodyNames.Name(code).Split(' ');
            Assert.AreEqual(4, parts.Length);
            foreach (string p in parts) Assert.IsNotEmpty(p);
        }
    }
    [Test] public void PackingRoundTripsAndNamesFollowTheOrder()
    {
        uint code = BodyNames.Pack(2, 1, 3, 4);
        Assert.AreEqual(2, BodyNames.PrefixOf(code));
        Assert.AreEqual(1, BodyNames.CoreOf(code));
        Assert.AreEqual(3, BodyNames.SuffixOf(code));
        Assert.AreEqual(4, BodyNames.ModifierOf(code));
        Assert.AreEqual(BodyNames.Prefixes[2] + " " + BodyNames.Cores[1] + " " + BodyNames.Suffixes[3] + " " + BodyNames.Modifiers[4], BodyNames.Name(code));
    }
    [Test] public void DifferentBodiesMostlyGetDifferentNames()
    {
        var names = new HashSet<string>();
        const int count = 3000;
        for (long i = 0; i < count; i++) names.Add(BodyNames.Name(BodyNames.CodeFor(1, BodyNames.Kind.Star, i)));
        Assert.Greater(names.Count, count * 0.99);
    }
    [Test] public void TheGalaxySeedAndTheKindChangeTheName()
    {
        Assert.AreNotEqual(BodyNames.CodeFor(1, BodyNames.Kind.Star, 5), BodyNames.CodeFor(2, BodyNames.Kind.Star, 5));
        Assert.AreNotEqual(BodyNames.CodeFor(1, BodyNames.Kind.Star, 5), BodyNames.CodeFor(1, BodyNames.Kind.GasGiant, 5));
    }
    [Test] public void StarsAndGiantsCarryTheirNameAndKeepTheirKind()
    {
        var layout = new StarLayout(99);
        Star star = layout.Nearest(GalacticPosition.Zero);
        Assert.IsNotNull(star);
        Assert.AreEqual(4, star.Name.Split(' ').Length);
        Assert.AreEqual(star.Name, new StarLayout(99).Nearest(GalacticPosition.Zero).Name, "the same on a fresh layout");
        Assert.AreEqual(star.Def.Name, star.KindName);
    }
}
