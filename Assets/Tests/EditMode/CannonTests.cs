using System;
using NUnit.Framework;

/// <summary>The Mass cannon: its numbers, the charge-up and shot cycle, chips (how many, how big, how they are shared out) and what they are made of.</summary>
public class CannonTests
{
    // ------------------------------------------------------------------ rules

    [Test]
    public void FullAmmoChipsFiveMassPerBlockAndASlugAQuarterOfThat()
    {
        Assert.AreEqual(5f, CannonRules.CraterMass(1, CannonAmmo.Kinetic), 1e-4f);
        Assert.AreEqual(1.25f, CannonRules.CraterMass(1, CannonAmmo.Slug), 1e-4f);
        Assert.AreEqual(135f, CannonRules.CraterMass(27, CannonAmmo.Kinetic), 1e-3f); // BODIES.md: tier 2 chips 135
        Assert.AreEqual(625f, CannonRules.CraterMass(125, CannonAmmo.Kinetic), 1e-3f); // tier 3 chips 625
        Assert.AreEqual(0f, CannonRules.CraterMass(1, CannonAmmo.None));
    }

    [Test]
    public void TheSlugWeighsTheAmmoAShotUsesAndItsMomentumIsTheKick()
    {
        Assert.AreEqual(1f, CannonRules.AmmoPerShot(1), 1e-4f);
        Assert.AreEqual(27f, CannonRules.AmmoPerShot(27), 1e-4f);
        Assert.AreEqual(CannonRules.AmmoPerShot(5), CannonRules.SlugMass(5), 1e-4f);
        Assert.AreEqual(CannonRules.SlugMass(1) * CannonRules.MuzzleSpeed, CannonRules.Momentum(1), 1e-3f);
        Assert.AreEqual(2f * CannonRules.Momentum(1), CannonRules.Momentum(2), 1e-3f);
        Assert.Less(CannonRules.MuzzleSpeed, 1000f, "faster than 1 km/s moves the origin, not the body (CLAUDE.md rule 8)");
    }

    [Test]
    public void KineticAmmoIsUsedFirstAndSlugsWhenThereIsNone()
    {
        Assert.AreEqual(CannonAmmo.Kinetic, CannonRules.Pick(10f, 10f, 2f));
        Assert.AreEqual(CannonAmmo.Kinetic, CannonRules.Pick(2f, 0f, 2f));
        Assert.AreEqual(CannonAmmo.Slug, CannonRules.Pick(1f, 5f, 2f), "not enough Kinetic ammo for the shot: slugs");
        Assert.AreEqual(CannonAmmo.Slug, CannonRules.Pick(0f, 2f, 2f));
        Assert.AreEqual(CannonAmmo.None, CannonRules.Pick(1f, 1f, 2f));
        Assert.AreEqual(CannonAmmo.None, CannonRules.Pick(0f, 0f, 1f));
    }

    [Test]
    public void ShotsLeftCountsWholeShots()
    {
        Assert.AreEqual(0, CannonRules.ShotsLeft(0.9f, 1));
        Assert.AreEqual(1, CannonRules.ShotsLeft(1f, 1));
        Assert.AreEqual(12, CannonRules.ShotsLeft(12.5f, 1));
        Assert.AreEqual(2, CannonRules.ShotsLeft(60f, 27)); // a tier 2 cannon uses 27 a shot
        Assert.AreEqual(0, CannonRules.ShotsLeft(10f, 0));
    }

    [Test]
    public void InsideFractionIsHalfAtTheSurfaceAndAllOfItWhenFarDown()
    {
        Assert.AreEqual(0.5f, CannonRules.InsideFraction(0f), 1e-4f);
        Assert.AreEqual(1f, CannonRules.InsideFraction(1f), 1e-4f);
        Assert.AreEqual(0.8437f, CannonRules.InsideFraction(0.5f), 1e-3f);
        Assert.Greater(CannonRules.InsideFraction(0.6f), CannonRules.InsideFraction(0.4f));
    }

    [Test]
    public void TheCraterRemovesTheMassOnAFlatSurface()
    {
        foreach (float mass in new[] { 1.25f, 5f, 135f, 625f })
        {
            float r = CannonRules.CraterRadius(mass, 0.1f); // a fine body, so the Mass sets the radius
            float sphere = (float)BodyResolution.MassOfRadius(r);
            float removed = sphere * CannonRules.InsideFraction(CannonRules.CraterDepth);
            Assert.AreEqual(mass, removed, mass * 0.02f, $"crater for {mass} Mass");
        }
    }

    [Test]
    public void TheCraterIsNeverSmallerThanTheVoxelsCanShow()
    {
        Assert.AreEqual(CannonRules.MinCraterSpacings * 5f, CannonRules.CraterRadius(5f, 5f), 1e-4f, "a coarse body: the minimum radius");
        Assert.Greater(CannonRules.CraterRadius(5f, 0.5f), CannonRules.MinCraterSpacings * 0.5f, "a fine body: the Mass sets it");
        Assert.AreEqual(0f, CannonRules.CraterRadius(0f, 0f), 1e-6f);
    }

    // ------------------------------------------------------------------ the cycle

    [Test]
    public void ACannonFiresOnceASecondWhileFireIsHeld()
    {
        var cycle = new CannonCycle();
        int shots = 0;
        float firstShot = -1f;
        for (int i = 0; i < 500; i++) // 10 seconds at 50 steps a second
        {
            if (cycle.Step(0.02f, true, true))
            {
                shots++;
                if (firstShot < 0f) firstShot = i * 0.02f;
            }
        }
        Assert.AreEqual(10, shots, 1, "about one a second");
        Assert.AreEqual(CannonRules.ShotSeconds * CannonRules.ChargeShare, firstShot, 0.05f, "the first shot goes off after the charge-up");
    }

    [Test]
    public void TheChargeRisesToOneThenTheCannonRecovers()
    {
        var cycle = new CannonCycle(1f, 0.75f, 0.5f);
        Assert.AreEqual(CannonPhase.Idle, cycle.Phase);
        cycle.Step(0.02f, true, true);
        Assert.AreEqual(CannonPhase.Charging, cycle.Phase);
        float last = 0f;
        bool fired = false;
        for (int i = 0; i < 100 && !fired; i++)
        {
            fired = cycle.Step(0.02f, true, true);
            if (!fired) { Assert.GreaterOrEqual(cycle.Charge, last); last = cycle.Charge; }
        }
        Assert.IsTrue(fired);
        Assert.AreEqual(CannonPhase.Recovering, cycle.Phase);
        Assert.AreEqual(1f, cycle.Charge, 1e-4f);
        Assert.AreEqual(0f, cycle.Recovery, 1e-4f);
        for (int i = 0; i < 20; i++) cycle.Step(0.02f, false, true); // 0.4 s: past the 0.25 s recovery
        Assert.AreEqual(CannonPhase.Idle, cycle.Phase);
        Assert.AreEqual(0f, cycle.Charge, 1e-4f);
    }

    [Test]
    public void LettingGoEarlyCallsTheShotOffAndTheChargeWindsDown()
    {
        var cycle = new CannonCycle(1f, 0.75f, 0.5f);
        int shots = 0;
        for (int i = 0; i < 10; i++) if (cycle.Step(0.02f, true, true)) shots++; // 0.2 s: about a quarter charged
        Assert.Greater(cycle.Charge, 0.1f);
        Assert.Less(cycle.Charge, 0.5f);
        float charged = cycle.Charge;
        cycle.Step(0.02f, false, true);
        Assert.IsTrue(cycle.Unwinding);
        for (int i = 0; i < 100; i++) if (cycle.Step(0.02f, false, true)) shots++;
        Assert.AreEqual(0, shots);
        Assert.AreEqual(CannonPhase.Idle, cycle.Phase);
        Assert.AreEqual(0f, cycle.Charge, 1e-4f);
        Assert.Greater(charged, 0f);
    }

    [Test]
    public void PastTheCommitPointTheShotGoesOffEvenIfFireIsLetGo()
    {
        var cycle = new CannonCycle(1f, 0.75f, 0.5f);
        int shots = 0;
        for (int i = 0; i < 25; i++) if (cycle.Step(0.02f, true, true)) shots++; // 0.5 s: two thirds charged
        Assert.Greater(cycle.Charge, 0.5f);
        for (int i = 0; i < 50; i++) if (cycle.Step(0.02f, false, true)) shots++;
        Assert.AreEqual(1, shots);
        Assert.AreEqual(CannonPhase.Idle, cycle.Phase, "and it does not go on to a second shot");
    }

    [Test]
    public void AWindingDownChargeCanBePickedUpAgain()
    {
        var cycle = new CannonCycle(1f, 0.75f, 0.5f);
        for (int i = 0; i < 10; i++) cycle.Step(0.02f, true, true);
        cycle.Step(0.02f, false, true);
        cycle.Step(0.02f, false, true);
        Assert.IsTrue(cycle.Unwinding);
        cycle.Step(0.02f, true, true);
        Assert.IsFalse(cycle.Unwinding);
        bool fired = false;
        for (int i = 0; i < 100 && !fired; i++) fired = cycle.Step(0.02f, true, true);
        Assert.IsTrue(fired);
    }

    [Test]
    public void ACannonThatCannotFireNeverStartsCharging()
    {
        var cycle = new CannonCycle();
        for (int i = 0; i < 100; i++) Assert.IsFalse(cycle.Step(0.02f, true, false));
        Assert.AreEqual(CannonPhase.Idle, cycle.Phase);
        Assert.IsFalse(cycle.Busy);
    }

    [Test]
    public void LosingTheAmmoEarlyCallsTheChargeOff()
    {
        var cycle = new CannonCycle(1f, 0.75f, 0.5f);
        for (int i = 0; i < 10; i++) cycle.Step(0.02f, true, true);
        int shots = 0;
        for (int i = 0; i < 100; i++) if (cycle.Step(0.02f, true, false)) shots++;
        Assert.AreEqual(0, shots);
        Assert.AreEqual(CannonPhase.Idle, cycle.Phase);
    }

    [Test]
    public void TheShotsPerSecondFollowTheShotSeconds()
    {
        var cycle = new CannonCycle(0.5f);
        int shots = 0;
        for (int i = 0; i < 500; i++) if (cycle.Step(0.02f, true, true)) shots++;
        Assert.AreEqual(20, shots, 1);
    }

    // ------------------------------------------------------------------ chips

    [Test]
    public void ChipCountGrowsWithTheMassAndIsCapped()
    {
        Assert.AreEqual(0, CannonChips.CountFor(0f));
        Assert.AreEqual(3, CannonChips.CountFor(1.25f));
        Assert.AreEqual(6, CannonChips.CountFor(5f));
        Assert.AreEqual(29, CannonChips.CountFor(135f));
        Assert.AreEqual(CannonChips.MaxPerBurst, CannonChips.CountFor(100000f));
        Assert.AreEqual(1, CannonChips.CountFor(0.01f), "a speck is still one chip");
    }

    [Test]
    public void ASplitAddsUpToTheMassAndNoChipIsATiny()
    {
        var random = new Random(3);
        var chips = new float[12];
        CannonChips.Split(7.5f, chips, () => (float)random.NextDouble());
        float sum = 0f;
        foreach (float c in chips)
        {
            sum += c;
            Assert.GreaterOrEqual(c, 7.5f / 12f * 0.5f / 1.5f - 1e-4f, "no chip under a third of the average");
            Assert.LessOrEqual(c, 7.5f / 12f * 1.5f / 0.5f + 1e-4f);
        }
        Assert.AreEqual(7.5f, sum, 1e-3f);
    }

    [Test]
    public void AChipIsACubeOfRockOfItsMass()
    {
        Assert.AreEqual(1f, CannonChips.SizeOf(10f), 1e-4f);
        Assert.AreEqual(0.5f, CannonChips.SizeOf(1.25f), 1e-3f);
        Assert.AreEqual(0f, CannonChips.SizeOf(0f));
    }

    [Test]
    public void OnlyTheChipsOverTheCapAreCleared()
    {
        Assert.AreEqual(0, CannonChips.Excess(CannonChips.MaxAlive));
        Assert.AreEqual(3, CannonChips.Excess(CannonChips.MaxAlive + 3));
        Assert.AreEqual(0, CannonChips.Excess(0));
    }

    [Test]
    public void AChipShrinksAwayAtTheEndOfItsLife()
    {
        Assert.AreEqual(1f, CannonChips.Scale(0f));
        Assert.AreEqual(1f, CannonChips.Scale(CannonChips.LifetimeSeconds - CannonChips.FadeSeconds - 0.1f));
        Assert.AreEqual(0.5f, CannonChips.Scale(CannonChips.LifetimeSeconds - CannonChips.FadeSeconds * 0.5f), 1e-4f);
        Assert.AreEqual(0f, CannonChips.Scale(CannonChips.LifetimeSeconds));
        Assert.AreEqual(0f, CannonChips.Scale(CannonChips.LifetimeSeconds + 10f));
    }

    // ------------------------------------------------------------------ makeup

    [Test]
    public void MakeupSharesAddUpToOneLargestFirst()
    {
        CannonMakeup m = CannonMakeup.FromAmounts(new[] { Matter.Iron, Matter.Regolith, Matter.Gold }, new[] { 2f, 6f, 2f });
        Assert.AreEqual(3, m.Count);
        Assert.AreEqual(Matter.Regolith, m.Dominant);
        Assert.AreEqual(0.6f, m.Share(0), 1e-4f);
        float sum = 0f;
        for (int i = 0; i < m.Count; i++) sum += m.Share(i);
        Assert.AreEqual(1f, sum, 1e-4f);
    }

    [Test]
    public void MakeupAddsRepeatedKindsAndDropsEmptyOnes()
    {
        CannonMakeup m = CannonMakeup.FromAmounts(new[] { Matter.Iron, Matter.Iron, Matter.Gold, Matter.Nickel }, new[] { 1f, 2f, 0f, -3f });
        Assert.AreEqual(1, m.Count);
        Assert.AreEqual(Matter.Iron, m.Kind(0));
        Assert.AreEqual(1f, m.Share(0), 1e-4f);
    }

    [Test]
    public void MakeupWithNothingInItIsRegolith()
    {
        CannonMakeup m = CannonMakeup.FromAmounts(new Matter[0], new float[0]);
        Assert.AreEqual(Matter.Regolith, m.Dominant);
        Assert.AreEqual(1, m.Count);
        Assert.AreEqual(Matter.Regolith, CannonMakeup.FromAmounts(new[] { Matter.Iron }, new[] { 0f }).Dominant);
    }

    [Test]
    public void TheLedgerMakeupLeansOnTheNaturalMaterial()
    {
        var kinds = new[] { Matter.Regolith, Matter.Gold, Matter.Iron };
        var mass = new[] { 100f, 100f, 100f };
        CannonMakeup flat = CannonMakeup.FromLedger(kinds, mass, 1f);
        CannonMakeup leaning = CannonMakeup.FromLedger(kinds, mass, 4f);
        Assert.AreEqual(1f / 3f, flat.Share(0), 1e-3f);
        Assert.AreEqual(4f / 6f, leaning.Share(0), 1e-3f);
        Assert.AreEqual(Matter.Regolith, leaning.Dominant);
    }

    [Test]
    public void PickingAKindFollowsTheShares()
    {
        CannonMakeup m = CannonMakeup.FromAmounts(new[] { Matter.Regolith, Matter.Gold }, new[] { 3f, 1f });
        Assert.AreEqual(Matter.Regolith, m.Pick(0f));
        Assert.AreEqual(Matter.Regolith, m.Pick(0.74f));
        Assert.AreEqual(Matter.Gold, m.Pick(0.76f));
        Assert.AreEqual(Matter.Gold, m.Pick(0.999f));
        Assert.AreEqual(Matter.Gold, m.Pick(1.5f), "out of range falls on the last kind");
    }
}
