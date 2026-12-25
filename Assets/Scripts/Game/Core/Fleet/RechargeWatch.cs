using System;

/// <summary>Whether a ship waiting to recharge gets anywhere, and why not.</summary>
public enum SunCharge
{
    /// <summary>It is charging (or there is no reason yet to think it won't).</summary>
    Gaining,
    /// <summary>It has no solar generator that works.</summary>
    NoPanels,
    /// <summary>A planet, moon or gas giant is between it and the star.</summary>
    Shadow,
    /// <summary>The star is too far or too dim to charge it in a reasonable time, however it turns.</summary>
    TooDim,
    /// <summary>It faces the star, but uses as much as it makes.</summary>
    NotGaining,
}

/// <summary>
/// Watches a ship that recharges from the star, so an order never waits for ever for charge that isn't coming. What the panels could make at best says at
/// once when it is hopeless; otherwise the charge itself is watched, a minute at a time, once the ship is where it recharges.
/// </summary>
public sealed class RechargeWatch
{
    /// <summary>The charge is compared over this long, and must have gone up by this share of the batteries.</summary>
    public const float WindowSeconds = 60f, LeastGain = 0.01f;
    /// <summary>A recharge that would take longer than this at the best facing is too slow to wait for.</summary>
    public const float LongestSeconds = 1200f;
    /// <summary>A ship that hasn't got to its place in this long is watched where it is.</summary>
    public const float TravelSeconds = 120f;
    /// <summary>More of the star hidden than this counts as being in shadow.</summary>
    public const float ShadowShare = 0.5f;

    float window, start, travelling;
    bool stalled;

    public void Reset() { window = travelling = 0f; stalled = false; }

    /// <summary>One step. bestKW: what it could make here at the best facing. shaded: the share of the starlight kept off it. inPlace: it is where it recharges, not on its way.</summary>
    public SunCharge Step(float dt, float fraction, float target, float capacityKJ, bool hasPanels, float bestKW, float shaded, bool inPlace)
    {
        if (!inPlace && travelling < TravelSeconds) travelling += dt;
        else
        {
            if (window <= 0f) start = fraction;
            window += dt;
            if (window >= WindowSeconds) { stalled = fraction - start < LeastGain; window = 0f; }
        }
        if (!hasPanels) return SunCharge.NoPanels;
        float need = Math.Max(0f, target - fraction) * capacityKJ;
        if (need > 0f && !(bestKW * LongestSeconds >= need)) return shaded > ShadowShare ? SunCharge.Shadow : SunCharge.TooDim;
        return stalled ? SunCharge.NotGaining : SunCharge.Gaining;
    }

    /// <summary>The reason, as the end of "Can't recharge: ...".</summary>
    public static string Why(SunCharge charge)
    {
        switch (charge)
        {
            case SunCharge.NoPanels: return "no working solar generator";
            case SunCharge.Shadow: return "in the shadow of a planet or moon";
            case SunCharge.TooDim: return "too little sunlight here";
            case SunCharge.NotGaining: return "it uses as much power as it makes";
            default: return "";
        }
    }
}
