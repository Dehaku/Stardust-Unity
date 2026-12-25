using NUnit.Framework;

/// <summary>The Towing tether's forces: whatever the ship does with a rock in tow, it is never thrown about by it.</summary>
public class TetherRulesTests
{
    const float Dt = 0.02f, Pull = 10000f, Ship = 700f;

    [Test]
    public void ThePullNeverThrowsTheShipOrAChip()
    {
        Assert.AreEqual(Ship * TetherRules.ShipAcceleration, TetherRules.ForceCap(Pull, Ship, 50000f, false), 1f);
        Assert.AreEqual(10f * TetherRules.RockAcceleration, TetherRules.ForceCap(Pull, Ship, 10f, false), 1f);
        Assert.AreEqual(Pull, TetherRules.ForceCap(Pull, 1e6f, 1e6f, false), 1f);
        Assert.Greater(TetherRules.ForceCap(Pull, Ship, 50000f, true), TetherRules.ForceCap(Pull, Ship, 50000f, false));
    }

    [Test]
    public void ATautCableStopsPullingOnceTheTwoCloseIn()
    {
        Assert.AreEqual(1f, TetherRules.Ease(0f, 0f));
        Assert.AreEqual(1f, TetherRules.Ease(-5f, 0f));
        Assert.AreEqual(0f, TetherRules.Ease(3f, 0f));
        Assert.AreEqual(1f, TetherRules.Ease(8f, 8f), "the winch still winds a rock in at its full speed");
    }

    /// <summary>A ship turning at a steady rate, with no thrust, and a rock held 6 m ahead of it. Returns the ship's top speed and how far out the rock got.</summary>
    static (float speed, float far, float end) Turn(float rock, float rate, float seconds, float reverseEvery = 0f)
    {
        Vec3 shipAt = Vec3.Zero, shipV = Vec3.Zero, rockAt = new Vec3(0f, 0f, 6f), rockV = Vec3.Zero;
        float angle = 0f, top = 0f, far = 0f, end = 0f;
        for (float t = 0f; t < seconds; t += Dt)
        {
            float w = reverseEvery > 0f && (int)(t / reverseEvery) % 2 == 1 ? -rate : rate;
            angle += w * Dt;
            var ahead = new Vec3((float)System.Math.Sin(angle), 0f, (float)System.Math.Cos(angle));
            Vec3 f = TetherRules.Carry(ahead * 6f, rockAt - shipAt, new Vec3(0f, w, 0f), rockV - shipV, 5f, Ship, rock, Pull, false);
            rockV += f * (Dt / rock); shipV -= f * (Dt / Ship);
            rockAt += rockV * Dt; shipAt += shipV * Dt;
            top = System.Math.Max(top, shipV.Magnitude);
            end = (rockAt - shipAt).Magnitude;
            far = System.Math.Max(far, end);
        }
        return (top, far, end);
    }

    [Test]
    public void TurningWithAHeldRockNeverSlingsItAwayOrThrowsTheShip([Values(5f, 66f, 470f, 1700f, 5200f, 60000f)] float rock, [Values(0.5f, 1.2f, 3f)] float rate)
    {
        foreach (float reverse in new[] { 0f, 0.8f })
        {
            (float speed, float far, _) = Turn(rock, rate, 30f, reverse);
            Assert.Less(speed, 5f, "the ship was dragged off");
            Assert.Less(far, 14f, "the rock was slung away");
        }
    }

    [Test]
    public void AHeldRockSettlesInItsPlaceWhateverItsMass([Values(5f, 470f, 5200f, 60000f)] float rock)
    {
        Vec3 want = new Vec3(0f, 0f, 6f), at = new Vec3(3f, 0f, 9f), speed = new Vec3(1f, -1f, 0f);
        float reduced = Ship * rock / (Ship + rock);
        for (float t = 0f; t < 20f; t += Dt)
        {
            Vec3 f = TetherRules.Carry(want, at, Vec3.Zero, speed, 5f, Ship, rock, Pull, false);
            speed += f * (Dt / reduced);
            at += speed * Dt;
        }
        Assert.Less((at - want).Magnitude, 0.05f);
        Assert.Less(speed.Magnitude, 0.05f, "it shakes");
    }
}
