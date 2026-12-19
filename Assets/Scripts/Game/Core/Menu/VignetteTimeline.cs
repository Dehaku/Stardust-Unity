using System;

/// <summary>
/// The clock of the main menu's vignettes (the short scripted scenes behind the menu): how long a scene lasts, how the screen fades to black between
/// scenes, which scene follows which, and how a camera shot is read off its keyframes. Plain C#, tested in EditMode; MenuVignettes plays it.
/// </summary>
public static class VignetteTimeline
{
    /// <summary>How long one vignette plays, in seconds.</summary>
    public const float Length = 15f;
    /// <summary>The fade from black at the start of a vignette and into black at its end, in seconds each.</summary>
    public const float Fade = 0.8f;

    /// <summary>How black the fade layer is at a time into the vignette: 1 at the start, clear after Fade, clear until Fade before the end, 1 at the end.</summary>
    public static float BlackAlpha(float t)
    {
        if (t <= 0f || t >= Length) return 1f;
        if (t < Fade) return 1f - Ease(t / Fade);
        if (t > Length - Fade) return Ease((t - (Length - Fade)) / Fade);
        return 0f;
    }

    /// <summary>The vignette that follows this one (they loop). Zero when there are none.</summary>
    public static int Next(int index, int count) => count <= 0 ? 0 : (index + 1) % count;

    /// <summary>Smoothstep: 0 to 1 with no jerk at either end (the input is clamped).</summary>
    public static float Ease(float u)
    {
        u = Math.Max(0f, Math.Min(1f, u));
        return u * u * (3f - 2f * u);
    }

    /// <summary>How far through a span from A to B the time is, from 0 to 1 (0 before A, 1 after B).</summary>
    public static float Between(float t, float a, float b) => b <= a ? (t >= b ? 1f : 0f) : Math.Max(0f, Math.Min(1f, (t - a) / (b - a)));

    /// <summary>
    /// Which two camera keyframes a time falls between: Index is the earlier key and Fraction (eased) how far to the next one. Before the first key
    /// it is key 0 at 0; after the last it is the last key at 0. Times must be in ascending order.
    /// </summary>
    public static void Locate(float[] times, float t, out int index, out float fraction)
    {
        index = 0; fraction = 0f;
        if (times == null || times.Length < 2 || t <= times[0]) return;
        int last = times.Length - 1;
        if (t >= times[last]) { index = last; return; }
        while (index < last - 1 && t >= times[index + 1]) index++;
        fraction = Ease((t - times[index]) / Math.Max(1e-4f, times[index + 1] - times[index]));
    }

    /// <summary>The origin of vignette number Index's stage on a ring of Radius metres round Unity's origin, so each vignette has its own place (all inside the floating origin's bubble).</summary>
    public static Vec3 StageOf(int index, int count, float radius)
    {
        if (count <= 1) return Vec3.Zero;
        double a = 2.0 * Math.PI * index / count;
        return new Vec3((float)(Math.Cos(a) * radius), 0f, (float)(Math.Sin(a) * radius));
    }
}
