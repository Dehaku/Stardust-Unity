using NUnit.Framework;

public class StandInLookTests
{
    static void Close(float a, float b) => Assert.AreEqual(a, b, 1e-4f);

    [Test]
    public void PlainNaturalRockIsItsOwnColour()
    {
        StandInLook.Colour(new[] { Matter.Regolith }, null, out float r, out float g, out float b);
        StandInLook.AlbedoOf(Matter.Regolith, out float er, out float eg, out float eb);
        Close(er, r); Close(eg, g); Close(eb, b);
    }

    [Test]
    public void ARichVeinPullsTheColourTowardTheMatter()
    {
        var palette = new[] { Matter.Regolith, Matter.Gold };
        StandInLook.Colour(palette, new[] { 1f, 1f }, out float r1, out _, out float b1);
        StandInLook.Colour(palette, new[] { 1f, 3f }, out float r3, out _, out float b3);
        StandInLook.AlbedoOf(Matter.Gold, out float gr, out _, out float gb);
        StandInLook.AlbedoOf(Matter.Regolith, out float rr, out _, out float rb);
        Assert.Greater(r1, rr);          // gold is redder than regolith
        Assert.Less(b1, rb);             // and has less blue
        Assert.Greater(r3, r1);          // richer: further along
        Assert.Less(b3, b1);
        Assert.Less(r3, gr);             // never all gold: the rest is still rock
        Assert.Greater(b3, gb);
    }

    [Test]
    public void ColourIsAWeightedAverage()
    {
        // Whatever the palette, every channel stays between the darkest and brightest matter in it.
        var palette = new[] { Matter.Basalt, Matter.Iron, Matter.Platinum, Matter.Copper };
        StandInLook.Colour(palette, new[] { 1f, 2f, 0.5f, 1f }, out float r, out float g, out float b);
        foreach (float v in new[] { r, g, b }) { Assert.Greater(v, 0.03f); Assert.Less(v, 0.4f); }
    }

    [Test]
    public void EverySliceHasAColourAndNothingGoesWrongWithoutAPalette()
    {
        for (int i = 0; i < MatterInfo.BodySliceCount; i++)
        {
            StandInLook.AlbedoOf(MatterInfo.OfBodySlice(i), out float r, out float g, out float b);
            Assert.That(r + g + b, Is.GreaterThan(0f), "slice " + i);
        }
        StandInLook.Colour((Matter[])null, null, out float nr, out float ng, out float nb);
        Assert.That(nr + ng + nb, Is.GreaterThan(0f));
        StandInLook.Colour(new int[0], null, out nr, out ng, out nb);
        Assert.That(nr + ng + nb, Is.GreaterThan(0f));
    }

    [Test]
    public void SpecAndPaletteAgree()
    {
        var palette = new[] { Matter.Basalt, Matter.Gold, Matter.Nickel };
        var rich = new[] { 1f, 1.5f, 0.4f };
        StandInLook.Colour(palette, rich, out float r, out float g, out float b);
        StandInLook.Colour(new[] { (int)Matter.Basalt, (int)Matter.Gold, (int)Matter.Nickel }, rich, out float sr, out float sg, out float sb);
        Close(r, sr); Close(g, sg); Close(b, sb);
    }
}
