using System;

/// <summary>
/// The rules for chips, the loose pieces the Mass cannon (and the Charge launcher's blasts) knock off a body: how many a burst makes, how
/// big each is, how long they last and how many may exist at once. Plain C# so it can be tested.
/// </summary>
public static class CannonChips
{
    /// <summary>Most chips one burst makes, however much Mass it throws.</summary>
    public const int MaxPerBurst = 40;
    /// <summary>Most chips alive at once; past it the oldest are cleared away.</summary>
    public const int MaxAlive = 160;
    /// <summary>Seconds a chip lasts if nothing collects it.</summary>
    public const float LifetimeSeconds = 240f;
    /// <summary>The last seconds of its life, over which a chip shrinks away.</summary>
    public const float FadeSeconds = 4f;
    /// <summary>A chip further than this from the player's ship is cleared away, in metres (the physics bubble, CLAUDE.md rule 7).</summary>
    public const float MaxDistance = 1500f;
    /// <summary>The least a chip weighs, so none is a speck.</summary>
    public const float MinMass = 0.02f;

    /// <summary>
    /// How many chips a burst of this much Mass makes: about 2.5 times its square root, so a 5 Mass shot makes 6 chips of about 0.8 and a
    /// 135 Mass one makes 29 of about 4.6.
    /// </summary>
    public static int CountFor(float totalMass)
    {
        if (!(totalMass > 0f)) return 0;
        int count = (int)Math.Round(2.5 * Math.Sqrt(totalMass));
        return Math.Max(1, Math.Min(MaxPerBurst, count));
    }

    /// <summary>
    /// Shares out TotalMass over Into.Length chips: each gets between half and one and a half times the average, then all are scaled so
    /// they add up to TotalMass exactly. Next01 returns a number from 0 up to (not including) 1.
    /// </summary>
    public static void Split(float totalMass, float[] into, Func<float> next01)
    {
        if (into == null || into.Length == 0) return;
        float sum = 0f;
        for (int i = 0; i < into.Length; i++)
        {
            into[i] = 0.5f + next01();
            sum += into[i];
        }
        float scale = Math.Max(0f, totalMass) / sum;
        for (int i = 0; i < into.Length; i++) into[i] *= scale;
    }

    /// <summary>The side of a cube of rock of this Mass, in metres (10 Mass per cubic metre).</summary>
    public static float SizeOf(float mass) => (float)Math.Pow(Math.Max(0f, mass) / BodyResolution.MassPerCubicMetre, 1.0 / 3.0);

    /// <summary>How many of Alive chips are over the cap and have to go.</summary>
    public static int Excess(int alive) => Math.Max(0, alive - MaxAlive);

    /// <summary>
    /// How much of its full size a chip of this age is: 1 until its last FadeSeconds, then shrinking to 0 at the end of its life.
    /// </summary>
    public static float Scale(float age)
    {
        float left = LifetimeSeconds - age;
        if (left <= 0f) return 0f;
        return left >= FadeSeconds ? 1f : left / FadeSeconds;
    }
}
