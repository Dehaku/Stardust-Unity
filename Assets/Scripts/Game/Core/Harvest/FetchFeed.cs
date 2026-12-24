using System;

/// <summary>
/// How a fetching tug feeds the asteroid on its nose into a grinder: which way to push it, over plain values (the host, FetchRunner, measures the
/// rock and flies the tug). The rock's front is measured as a grid of samples: how far it sticks out ahead of the tug's nose at each spot. The
/// mouth is always brought over the bit that sticks out most, so a rock wider than the mouth is milled down evenly instead of leaving a rim, and
/// nothing is pushed in further than KeepOff from the face, which leaves most of the zone's depth to the grinder and never presses rock on the hull
/// round the mouth. A rock that fits is simply centred and pushed in as it melts.
///
/// Everything is in the grinder's own frame: X to its right, Y up, and Z out of the face (so the tug's nose is at a positive Z and the rock between).
/// </summary>
public sealed class FetchFeed
{
    /// <summary>Samples along each side of the grid.</summary>
    public const int Side = 9;
    public const int Samples = Side * Side;
    /// <summary>The nearest rock is kept this far off the grinder's face, in metres.</summary>
    public const float KeepOff = 0.5f;
    /// <summary>While the grinder can't take any, the rock is kept this far off.</summary>
    public const float BlockedOff = 2.5f;
    /// <summary>The tug's nose never comes nearer to the face than this.</summary>
    public const float NoseOff = 0.7f;
    /// <summary>The fastest it goes in, back out, sideways and in all, m/s (a body moving faster than 0.5 m/s grinds at a fifth of the rate).</summary>
    public const float InSpeed = 0.4f, OutSpeed = 0.3f, SideSpeed = 0.35f, TopSpeed = 0.42f;
    /// <summary>Rock is counted as under the mouth this far inside its edge.</summary>
    public const float EdgeMargin = 0.4f;
    /// <summary>A new spot is brought this much further in than that, so the next samples still find it there (else it swings between two spots for ever).</summary>
    public const float BringIn = 0.8f;
    /// <summary>It moves on to another spot only when that sticks out this much more than what is under the mouth.</summary>
    public const float Worth = 0.4f;

    readonly float[] sx = new float[Samples], sy = new float[Samples], sticks = new float[Samples];
    readonly bool[] hit = new bool[Samples];
    float sideX, sideY;
    bool haveSpot;

    // The grid's middle and half size, sideways from the nose: the whole reach at first, then drawn in lap by lap to what is left of the rock, so
    // thin remains aren't missed between two samples.
    float reach = 5f, midX, midY, halfX = 5f, halfY = 5f;
    int next;

    /// <summary>How many samples have been taken since Reset (a full grid is Samples).</summary>
    public int Known { get; private set; }
    public bool Measured => Known >= Samples;
    /// <summary>Metres from the face to the nearest rock as last worked out (infinite when no sample hit the rock).</summary>
    public float Gap { get; private set; } = float.PositiveInfinity;

    /// <summary>Starts on a rock that reaches this far from the nose, sideways, at most.</summary>
    public void Reset(float rockReach)
    {
        reach = rockReach;
        midX = midY = 0f; halfX = halfY = reach;
        Known = next = 0;
        haveSpot = false;
        Gap = float.PositiveInfinity;
        for (int i = 0; i < Samples; i++) hit[i] = false;
    }

    /// <summary>Where to take the next sample, sideways from the tug's nose. Follow it with Set.</summary>
    public void Next(out float x, out float y)
    {
        x = sx[next] = midX + (next % Side - (Side - 1) * 0.5f) * (2f * halfX / Side);
        y = sy[next] = midY + (next / Side - (Side - 1) * 0.5f) * (2f * halfY / Side);
    }

    /// <summary>What the sample found: the rock sticks out this many metres ahead of the nose there (NaN: no rock there).</summary>
    public void Set(float sticksOut)
    {
        hit[next] = !float.IsNaN(sticksOut);
        sticks[next] = hit[next] ? sticksOut : 0f;
        if (Known < Samples) Known++;
        if (++next < Samples) return;
        next = 0;
        // The next lap covers what this one hit, and a step more all round.
        if (!Bounds(out float left, out float right, out float low, out float high)) { midX = midY = 0f; halfX = halfY = reach; return; }
        float stepX = 2f * halfX / Side, stepY = 2f * halfY / Side;
        left = Math.Max(-reach, left - stepX); right = Math.Min(reach, right + stepX);
        low = Math.Max(-reach, low - stepY); high = Math.Min(reach, high + stepY);
        midX = (left + right) * 0.5f; midY = (low + high) * 0.5f;
        halfX = Math.Max(0.5f, (right - left) * 0.5f); halfY = Math.Max(0.5f, (high - low) * 0.5f);
    }

    /// <summary>How far sideways the samples that hit rock spread; false when none did.</summary>
    bool Bounds(out float left, out float right, out float low, out float high)
    {
        left = low = float.PositiveInfinity; right = high = float.NegativeInfinity;
        for (int i = 0; i < Samples; i++)
        {
            if (!hit[i]) continue;
            left = Math.Min(left, sx[i]); right = Math.Max(right, sx[i]);
            low = Math.Min(low, sy[i]); high = Math.Max(high, sy[i]);
        }
        return right >= left;
    }

    /// <summary>
    /// The velocity the tug should have relative to the grinder. (noseX, noseY): the tug's nose sideways from the middle of the mouth; noseOut: how far
    /// it is out of the face; mouthHalf: half the mouth's width; blocked: the grinder can't take any now.
    /// </summary>
    public Vec3 Step(float noseX, float noseY, float noseOut, float mouthHalf, bool blocked)
    {
        float most = float.NegativeInfinity, under = float.NegativeInfinity;
        int first = -1;
        Bounds(out float left, out float right, out float low, out float high);
        float inside = Math.Max(0.2f, mouthHalf - EdgeMargin);
        for (int i = 0; i < Samples; i++)
        {
            if (!hit[i]) continue;
            if (sticks[i] > most) { most = sticks[i]; first = i; }
            if (Math.Abs(sx[i] + sideX) <= inside && Math.Abs(sy[i] + sideY) <= inside && sticks[i] > under) under = sticks[i];
        }
        Gap = first < 0 ? float.PositiveInfinity : noseOut - most;

        // Where the nose should be sideways: the rock's middle on the mouth's, moved just enough to bring the bit that sticks out most under it.
        if (first < 0) { sideX = sideY = 0f; haveSpot = false; }
        else if (!haveSpot || (most > under + Worth && Math.Abs(sideX - noseX) + Math.Abs(sideY - noseY) < 0.3f)) // one spot at a time: get there first
        {
            float to = Math.Max(0.1f, inside - BringIn);
            sideX = Clamp(-(left + right) * 0.5f, -sx[first] - to, -sx[first] + to);
            sideY = Clamp(-(low + high) * 0.5f, -sy[first] - to, -sy[first] + to);
            haveSpot = true;
        }
        float dx = sideX - noseX, dy = sideY - noseY;
        float off = (float)Math.Sqrt(dx * dx + dy * dy);
        float side = off > 1e-4f ? Math.Min(SideSpeed, off * 0.6f) / off : 0f;

        // In: up to KeepOff from the nearest rock, and the nose never into the mouth.
        float room = Math.Min(Gap - (blocked ? BlockedOff : KeepOff), noseOut - NoseOff);
        float inward = Clamp(room * 0.6f, -OutSpeed, InSpeed);
        var v = new Vec3(dx * side, dy * side, -inward);
        float speed = v.Magnitude;
        return speed > TopSpeed ? v * (TopSpeed / speed) : v;
    }

    static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
}
