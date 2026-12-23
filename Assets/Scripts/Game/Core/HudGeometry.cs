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

    /// <summary>How much smaller a window has to be drawn to fit the screen (1 when it fits), so its title bar and its buttons are both in reach.</summary>
    public static float FitScale(float width, float height, float screenWidth, float screenHeight)
    {
        if (!(width > 0f) || !(height > 0f) || !(screenWidth > 0f) || !(screenHeight > 0f)) return 1f;
        return Math.Min(1f, Math.Min(screenWidth / width, screenHeight / height));
    }

    /// <summary>
    /// How far a window's pivot moves along one axis when dragging an edge (Side: 1 the right or top one, -1 the left or bottom one, 0 neither) makes it
    /// Grow longer, so the opposite edge stays where it is. Pivot is 0 to 1; Scale is the window's own scale.
    /// </summary>
    public static float ResizeShift(float side, float grow, float pivot, float scale) =>
        side > 0f ? grow * pivot * scale : side < 0f ? -grow * (1f - pivot) * scale : 0f;

    /// <summary>The scale after some scroll notches (positive grows it), kept on the 0.05 grid and within the limits.</summary>
    public static float StepScale(float scale, int notches)
    {
        float stepped = (float)Math.Round((ClampScale(scale) + notches * ScaleStep) / ScaleStep) * ScaleStep;
        return ClampScale(stepped);
    }
}
