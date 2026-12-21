using NUnit.Framework;

public class GrinderRulesTests
{
    [Test]
    public void DrumSpinsUpOverFifteenSecondsAndStopsInThree()
    {
        float d = 0f;
        for (int i = 0; i < 150; i++) d = GrinderRules.DrumStep(d, true, 0.1f);
        Assert.AreEqual(1f, d, 1e-3f);
        for (int i = 0; i < 30; i++) d = GrinderRules.DrumStep(d, false, 0.1f);
        Assert.AreEqual(0f, d, 1e-3f);
        Assert.AreEqual(0.5f, GrinderRules.DrumStep(0f, true, 7.5f), 1e-4f);
    }

    [Test]
    public void FullDrumHeldStillGivesTheFullMultiplier()
    {
        GrindState s = GrinderRules.StateOf(true, 0.1f);
        Assert.AreEqual(GrindState.Held, s);
        Assert.AreEqual(GrinderRules.FullDrumMultiplier, GrinderRules.RateFactor(1f, s), 1e-5f);
        Assert.AreEqual(0f, GrinderRules.RateFactor(0f, s), 1e-5f);
    }

    [Test]
    public void LooseBodyGetsTwentyPercentAndFastBodyJams()
    {
        Assert.AreEqual(GrindState.Loose, GrinderRules.StateOf(false, 0.1f));
        Assert.AreEqual(GrinderRules.FullDrumMultiplier * 0.2f, GrinderRules.RateFactor(1f, GrindState.Loose), 1e-5f);
        Assert.AreEqual(GrindState.Moving, GrinderRules.StateOf(true, 1.0f)); // held but still moving: not still
        Assert.AreEqual(GrinderRules.RateFactor(1f, GrindState.Loose), GrinderRules.RateFactor(1f, GrindState.Moving), 1e-5f);
        Assert.AreEqual(GrindState.Jammed, GrinderRules.StateOf(true, 2f));
        Assert.AreEqual(GrindState.Jammed, GrinderRules.StateOf(false, 2f));
        Assert.AreEqual(0f, GrinderRules.RateFactor(1f, GrindState.Jammed));
    }

    [Test]
    public void BiteIntervalShortensWithDrumSpeed()
    {
        Assert.AreEqual(0.5f, GrinderRules.BiteInterval(1f), 1e-5f);
        Assert.AreEqual(1f, GrinderRules.BiteInterval(0f), 1e-5f);
        Assert.Less(GrinderRules.BiteInterval(0.8f), GrinderRules.BiteInterval(0.2f));
    }

    [Test]
    public void BitesCarryTheSameTotalAsTheRate()
    {
        // 30 s at full drum: the rate gives 30 x 3 seconds of old-rate grinding, however it is cut into bites.
        float drum = 1f, acc = 0f, total = 0f, bite = 0f;
        for (int i = 0; i < 300; i++)
        {
            acc += 0.1f * drum;
            bite += 0.1f;
            if (bite >= GrinderRules.BiteInterval(drum)) { total += acc * GrinderRules.ShareOf(GrindState.Held) * GrinderRules.FullDrumMultiplier; acc = 0f; bite = 0f; }
        }
        total += acc * GrinderRules.FullDrumMultiplier;
        Assert.AreEqual(30f * GrinderRules.FullDrumMultiplier, total, 1e-2f);
    }
}
