using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class MapScoopTests
{
    static BodyEnvelope Env(double scoopMax = 2.0, double falloff = 8000.0, double surfaceC = 5500.0, double hardAlt = 10000.0)
    {
        var mix = new List<KeyValuePair<Matter, float>>
        {
            new KeyValuePair<Matter, float>(Matter.Hydrogen, 0.7f),
            new KeyValuePair<Matter, float>(Matter.Helium, 0.25f),
            new KeyValuePair<Matter, float>(Matter.Helium3, 0.04f),
            new KeyValuePair<Matter, float>(Matter.Carbon, 0.01f),
        };
        return new BodyEnvelope(surfaceC, hardAlt, 9.0, scoopMax, falloff, mix);
    }

    [Test]
    public void RowsAreBiggestShareFirstAndRatesSplitTheTotal()
    {
        BodyEnvelope e = Env();
        List<ScoopTable.Row> rows = ScoopTable.Rows(e);
        Assert.AreEqual(Matter.Hydrogen, rows[0].Matter);
        Assert.AreEqual(Matter.Carbon, rows[rows.Count - 1].Matter);
        for (int k = 0; k < ScoopTable.AltitudesMetres.Length; k++)
            Assert.AreEqual(e.ScoopRate(ScoopTable.AltitudesMetres[k]), rows.Sum(r => r.PerSecond[k]), 1e-6); // the mix shares are floats
    }

    [Test]
    public void RatesFallWithAltitude()
    {
        ScoopTable.Row row = ScoopTable.Rows(Env())[0];
        for (int k = 1; k < row.PerSecond.Length; k++) Assert.Less(row.PerSecond[k], row.PerSecond[k - 1]);
    }

    [Test]
    public void SameMatterTwiceInTheMixAddsUp()
    {
        var mix = new List<KeyValuePair<Matter, float>>
        {
            new KeyValuePair<Matter, float>(Matter.Helium, 0.3f), new KeyValuePair<Matter, float>(Matter.Hydrogen, 0.4f), new KeyValuePair<Matter, float>(Matter.Helium, 0.3f),
        };
        List<ScoopTable.Row> rows = ScoopTable.Rows(new BodyEnvelope(5500, 10000, 9, 2, 8000, mix));
        Assert.AreEqual(2, rows.Count);
        Assert.AreEqual(Matter.Helium, rows[0].Matter);
        Assert.AreEqual(0.6f, rows[0].Share, 1e-6f);
    }

    [Test]
    public void TheRateAtTheFadeAltitudeIsTheOpenSpaceTrace()
    {
        BodyEnvelope e = Env();
        double fade = ScoopTable.FadeAltitude(e);
        Assert.Greater(fade, 0.0);
        Assert.AreEqual(EnvelopeRules.TraceScoopRate, e.ScoopRate(fade), 1e-9);
    }

    [Test]
    public void ABodyThatScoopsLessThanTheTraceNeverBeatsIt()
    {
        Assert.AreEqual(0.0, ScoopTable.FadeAltitude(Env(scoopMax: 0.0005)));
        Assert.AreEqual(0.0, ScoopTable.FadeAltitude(Env(scoopMax: 0.0)));
    }

    [Test]
    public void PercentNeverShowsARealShareAsZero()
    {
        Assert.AreEqual("72%", ScoopTable.Percent(0.72f));
        Assert.AreEqual("<0.1%", ScoopTable.Percent(0.0004f));
        Assert.AreEqual("0%", ScoopTable.Percent(0f));
    }

    [Test]
    public void RateKeepsAFewSignificantDigits()
    {
        Assert.AreEqual("12", ScoopTable.Rate(12.3));
        Assert.AreEqual("4.2", ScoopTable.Rate(4.2));
        Assert.AreEqual("0.31", ScoopTable.Rate(0.31));
        Assert.AreEqual("0.052", ScoopTable.Rate(0.052));
        Assert.AreEqual("0.0020", ScoopTable.Rate(0.002));
    }

    [Test]
    public void TheDescriptionNamesEachMatterAndWarnsAboutHeat()
    {
        string text = ScoopTable.Describe(Env());
        StringAssert.Contains(MatterInfo.DisplayName(Matter.Hydrogen), text);
        StringAssert.Contains(MatterInfo.DisplayName(Matter.Helium3), text);
        StringAssert.Contains("shut down", text);
        StringAssert.Contains("Total", text);
        StringAssert.DoesNotContain("shut down", ScoopTable.Describe(Env(surfaceC: 200.0)));
    }
}
