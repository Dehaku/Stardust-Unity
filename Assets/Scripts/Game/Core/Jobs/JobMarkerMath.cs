using System;

/// <summary>Screen sums for the markers drawn round a Clearing job's bodies. Plain logic, no scene.</summary>
public static class JobMarkerMath
{
    public const float MinSide = 24f;
    public const float MaxSide = 640f;

    /// <summary>How many pixels a sphere of Radius metres, Distance metres away, spans from its centre to its rim for a camera of this vertical field of view.</summary>
    public static float ApparentRadius(float radius, double distance, float fovDegrees, float screenHeight)
    {
        if (!(radius > 0f)) return 0f;
        double d = Math.Max(distance, 1e-3);
        double pixelsPerRadian = screenHeight * 0.5 / Math.Tan(Math.Max(1.0, Math.Min(170.0, fovDegrees)) * 0.5 * Math.PI / 180.0);
        return (float)(radius / d * pixelsPerRadian);
    }

    /// <summary>The side of the hollow square round a body whose rim is RadiusPixels from its centre: a little clear of the rim, never under MinSide.</summary>
    public static float SquareSide(float radiusPixels) => Math.Max(MinSide, Math.Min(MaxSide, radiusPixels * 2f + 8f));

    /// <summary>
    /// Where a marker for something off screen (or behind) sits: on the line from the screen's centre to the point, pulled in to Margin pixels from
    /// the edge. Returns whether it is off screen (outside the Margin box); X, Y are the clamped position and Angle the direction from the centre in
    /// degrees (0 = right, 90 = up).
    /// </summary>
    public static bool EdgePin(float px, float py, float width, float height, float margin, out float x, out float y, out float angle)
    {
        float cx = width * 0.5f, cy = height * 0.5f;
        float dx = px - cx, dy = py - cy;
        if (dx * dx + dy * dy < 1f) { dx = 0f; dy = -1f; }
        angle = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
        bool off = px < margin || px > width - margin || py < margin || py > height - margin;
        if (!off) { x = px; y = py; return false; }
        float k = Math.Min((cx - margin) / Math.Max(0.01f, Math.Abs(dx)), (cy - margin) / Math.Max(0.01f, Math.Abs(dy)));
        x = cx + dx * k; y = cy + dy * k;
        return true;
    }
}
