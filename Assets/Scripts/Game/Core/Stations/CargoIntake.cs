using System;

/// <summary>
/// The Cargo station's intake rules: it takes one whole body, then spends ProcessSeconds (10 minutes) processing it and refuses the next
/// until that is over. Pure numbers and text, so the station (CargoStation) and the tests share them.
/// </summary>
public static class CargoIntake
{
    /// <summary>How long the station works on a body before it takes another, in seconds (10 minutes).</summary>
    public const double ProcessSeconds = 600.0;

    /// <summary>The intake box's inside width and depth, in metres: wide enough for the largest asteroid (GalaxyRules.MaxBoundingRadius across) with room to spare.</summary>
    public const float BoxInside = 90f;

    /// <summary>The intake box's inside height, in metres (it is open on top).</summary>
    public const float BoxHeight = 60f;

    /// <summary>How long the delivered body takes to sink out of the box, in seconds.</summary>
    public const float DissolveSeconds = 8f;

    /// <summary>How long the processing sound takes to fade in or out, in seconds.</summary>
    public const float SoundFadeSeconds = 2.5f;

    /// <summary>The time left of a busy period that ends at busyUntilTicks (UTC ticks), zero when it is over or never began. A clock set back can't make it longer than a full period.</summary>
    public static TimeSpan Remaining(long busyUntilTicks, DateTime now)
    {
        if (busyUntilTicks <= 0) return TimeSpan.Zero;
        long left = busyUntilTicks - now.Ticks;
        if (left <= 0) return TimeSpan.Zero;
        long max = TimeSpan.FromSeconds(ProcessSeconds).Ticks;
        return TimeSpan.FromTicks(left > max ? max : left);
    }

    /// <summary>A countdown as minutes and seconds, "7:12" (rounded up, so it never reads 0:00 while still busy).</summary>
    public static string Countdown(TimeSpan remaining)
    {
        int seconds = (int)Math.Ceiling(Math.Max(0.0, remaining.TotalSeconds));
        return (seconds / 60) + ":" + (seconds % 60).ToString("00");
    }

    /// <summary>What the delivery quote says while the station is busy: "Processing a body: 7:12 left".</summary>
    public static string BusyMessage(TimeSpan remaining) => "Processing a body: " + Countdown(remaining) + " left";

    /// <summary>The sign's text: the invitation when the box is free, the countdown while it works.</summary>
    public static string SignText(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero) return "CARGO INTAKE\nDeliver whole bodies here";
        return "PROCESSING " + Countdown(remaining) + "\nIntake closed";
    }

    /// <summary>Whether a point, in the box's own space (x, y, z from the box's centre), is inside a box of these half extents.</summary>
    public static bool Inside(float x, float y, float z, float halfX, float halfY, float halfZ)
        => Math.Abs(x) <= halfX && Math.Abs(y) <= halfY && Math.Abs(z) <= halfZ;

    /// <summary>How far through its dissolve a delivered body is, 0 to 1, after this many seconds (eased: slow at the start, as it settles, then it drops away).</summary>
    public static float DissolveProgress(float seconds)
    {
        float t = Math.Min(1f, Math.Max(0f, seconds / DissolveSeconds));
        return t * t * (3f - 2f * t);
    }

    /// <summary>The processing sound's volume 0 to 1 after it has been wanted (on) or unwanted (off) this long, moving from where it was.</summary>
    public static float SoundLevel(float current, bool wanted, float deltaSeconds)
    {
        float step = deltaSeconds / SoundFadeSeconds;
        float next = wanted ? current + step : current - step;
        return Math.Min(1f, Math.Max(0f, next));
    }
}
