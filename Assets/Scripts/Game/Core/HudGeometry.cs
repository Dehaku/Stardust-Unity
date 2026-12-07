using System;

/// <summary>A rectangle in screen pixels (y up), as the corners of a HUD panel or of the screen.</summary>
public readonly struct HudRect
{
    public readonly float XMin, YMin, XMax, YMax;

    public HudRect(float xMin, float yMin, float xMax, float yMax)
    {
        XMin = xMin; YMin = yMin; XMax = xMax; YMax = yMax;
    }

    public float Width => XMax - XMin;
    public float Height => YMax - YMin;

    /// <summary>
    /// This rectangle moved (never resized) to lie inside the bounds. One bigger than the bounds in an axis keeps its left
    /// (or top) edge on the bounds' left (or top) edge, so its corner stays reachable.
    /// </summary>
    public HudRect ClampInside(HudRect bounds)
    {
        float x = Width > bounds.Width ? bounds.XMin : Math.Max(bounds.XMin, Math.Min(XMin, bounds.XMax - Width));
        float y = Height > bounds.Height ? bounds.YMax - Height : Math.Max(bounds.YMin, Math.Min(YMin, bounds.YMax - Height));
        return new HudRect(x, y, x + Width, y + Height);
    }
}

/// <summary>The limits and steps of a HUD panel's scale.</summary>
public static class HudGeometry
{
    public const float MinScale = 0.5f;
    public const float MaxScale = 2f;
    /// <summary>The scale change of one scroll notch.</summary>
    public const float ScaleStep = 0.05f;

    /// <summary>The scale limited to MinScale..MaxScale (a scale that isn't a number gives 1).</summary>
    public static float ClampScale(float scale)
    {
        if (float.IsNaN(scale)) return 1f;
        return Math.Max(MinScale, Math.Min(MaxScale, scale));
    }

    /// <summary>The scale after some scroll notches (positive grows it), kept on the 0.05 grid and within the limits.</summary>
    public static float StepScale(float scale, int notches)
    {
        float stepped = (float)Math.Round((ClampScale(scale) + notches * ScaleStep) / ScaleStep) * ScaleStep;
        return ClampScale(stepped);
    }
}
