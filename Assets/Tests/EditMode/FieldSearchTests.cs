using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The Observatory's field search: it finds the same fields, in the same order, as looking at every cell by hand.</summary>
public class FieldSearchTests
{
    const long Seed = 5756152632716857542;

    static List<FieldHit> ByHand(GalacticPosition from, Matter? matter, int shells)
    {
        var all = new List<FieldHit>();
        Long3 home = GalaxyLayout.CellOf(from.Sector);
        for (int x = -shells; x <= shells; x++)
            for (int y = -shells; y <= shells; y++)
                for (int z = -shells; z <= shells; z++)
                {
                    GalaxyField f = GalaxyLayout.FieldOfCell(Seed, new Long3(home.X + x, home.Y + y, home.Z + z));
                    if (f == null || (matter.HasValue && !FieldFacts.Has(f.Family, matter.Value))) continue;
                    all.Add(new FieldHit { Field = f, Distance = GalacticPosition.Distance(from, f.Centre) });
                }
        all.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        return all;
    }

    static FieldSearch Run(GalacticPosition from, Matter? matter, int want)
    {
        var s = new FieldSearch(Seed, from, matter, want);
        int guard = 0;
        while (!s.Step(50) && guard++ < 10000) { }
        Assert.IsTrue(s.Done);
        return s;
    }

    [Test] public void AnyFieldFindsTheNearestInOrder([Values(0.0, 6500.0)] double off)
    {
        GalacticPosition from = GalacticPosition.Zero + new Double3(off, -off * 0.5, off * 0.9);
        FieldSearch s = Run(from, null, 40);
        List<FieldHit> hand = ByHand(from, null, 5);
        Assert.AreEqual(40, s.Found.Count);
        for (int i = 0; i < 40; i++) Assert.AreEqual(hand[i].Field.Cell, s.Found[i].Field.Cell, "place " + i);
    }

    [Test] public void AMatterFindsOnlyFieldsThatHaveIt()
    {
        FieldSearch s = Run(GalacticPosition.Zero, Matter.Gold, 10);
        List<FieldHit> hand = ByHand(GalacticPosition.Zero, Matter.Gold, 9);
        Assert.AreEqual(10, s.Found.Count);
        for (int i = 0; i < 10; i++)
        {
            Assert.IsTrue(FieldFacts.Has(s.Found[i].Field.Family, Matter.Gold));
            Assert.AreEqual(hand[i].Field.Cell, s.Found[i].Field.Cell, "place " + i);
        }
    }

    [Test] public void NothingFoundEnds()
    {
        FieldSearch s = Run(GalacticPosition.Zero, Matter.Steel, 5);
        Assert.AreEqual(0, s.Found.Count);
        int side = FieldSearch.MaxShells * 2 + 1;
        Assert.AreEqual(side * side * side, s.CellsLooked, "every cell once");
    }

    [Test] public void TopMattersAreTheFieldsThreeLargestFirst()
    {
        var m = new Matter[3]; var share = new float[3];
        foreach (FieldHit h in Run(GalacticPosition.Zero, null, 40).Found)
        {
            FieldFacts.Top(h.Field.Family, m, share);
            for (int i = 0; i < 3; i++) Assert.IsTrue(FieldFacts.Has(h.Field.Family, m[i]));
            Assert.GreaterOrEqual(share[0], share[1]);
            Assert.GreaterOrEqual(share[1], share[2]);
            Assert.Greater(share[2], 0.01f);
            Assert.LessOrEqual(share[0] + share[1] + share[2], 1.001f);
        }
    }

    [Test] public void EveryOreAndRockCanBeSearched()
    {
        Assert.AreEqual(27, FieldFacts.Searchable.Length);
        CollectionAssert.AllItemsAreUnique(FieldFacts.Searchable);
    }
}
