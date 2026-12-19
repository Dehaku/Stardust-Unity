using System;

/// <summary>Edge pins: where a marker that is off screen (or behind the camera) is shown on the screen's border instead.</summary>
public static class MapPins
{
    /// <summary>
    /// Pixels, y down. A marker at screen point (x, y) is pinned on the rectangle left..right, top..bottom (the screen inset) when it is
    /// outside it. The pin sits where the line from the screen centre (cx, cy) toward the marker meets the rectangle's border, and angle is
    /// that direction in radians (0 = right, +pi/2 = down). Behind the camera (behind = true) the point is first mirrored through the
    /// centre, since the projection of something behind is flipped, and it is always pinned. Returns false, and no pin, when the marker is
    /// on screen.
    /// </summary>
    public static bool EdgePin(float x, float y, bool behind, float cx, float cy, float left, float top, float right, float bottom,
                               out float px, out float py, out float angle)
    {
        if (behind) { x = 2f * cx - x; y = 2f * cy - y; }
        px = x; py = y; angle = 0f;
        bool inside = x >= left && x <= right && y >= top && y <= bottom;
        if (inside && !behind) return false;

        float dx = x - cx, dy = y - cy;
        if (Math.Abs(dx) < 1e-4f && Math.Abs(dy) < 1e-4f) { dx = 0f; dy = 1f; }   // dead centre and behind: say "down"
        angle = (float)Math.Atan2(dy, dx);

        // Scale the direction until it reaches the border on the nearer axis.
        float t = float.MaxValue;
        if (dx > 1e-6f) t = Math.Min(t, (right - cx) / dx);
        else if (dx < -1e-6f) t = Math.Min(t, (left - cx) / dx);
        if (dy > 1e-6f) t = Math.Min(t, (bottom - cy) / dy);
        else if (dy < -1e-6f) t = Math.Min(t, (top - cy) / dy);
        px = cx + dx * t;
        py = cy + dy * t;
        return true;
    }
}
