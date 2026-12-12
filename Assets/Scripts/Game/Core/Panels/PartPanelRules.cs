using System;
using System.Collections.Generic;

/// <summary>
/// Tells a quick press-and-release of a mouse button (a tap) from a hold: released within MaxSeconds of the press, and the pointer never moved
/// farther than MaxPixels from where it went down while the button was held. A tap on a part opens its panel; a hold still steers. Plain C#.
/// </summary>
public struct TapDetector
{
    public const float MaxSeconds = 0.25f;
    public const float MaxPixels = 6f;

    bool down;
    float startTime, startX, startY;
    bool strayed;

    /// <summary>A press is being watched.</summary>
    public bool Watching => down;

    /// <summary>The button went down at this time and pointer position.</summary>
    public void Press(float time, float x, float y) { down = true; startTime = time; startX = x; startY = y; strayed = false; }

    /// <summary>The pointer is here while the button is held (a path that left the circle is not a tap even if it came back).</summary>
    public void Move(float x, float y)
    {
        if (!down) return;
        float dx = x - startX, dy = y - startY;
        if (dx * dx + dy * dy > MaxPixels * MaxPixels) strayed = true;
    }

    /// <summary>Forgets the press (it began over something that must not take a tap, or another action took the button).</summary>
    public void Cancel() => down = false;

    /// <summary>The button came up: true when the press was a tap.</summary>
    public bool Release(float time, float x, float y)
    {
        if (!down) return false;
        down = false;
        Move(x, y);
        return !strayed && time - startTime <= MaxSeconds;
    }
}

/// <summary>A clock that says when a panel's read-outs are due again (about 5 times a second), whatever the frame rate. Plain C#.</summary>
public struct RefreshClock
{
    public const float DefaultInterval = 0.2f;

    float next;
    bool started;

    /// <summary>True when the interval has passed since the last time this said true (and the first time it is asked). A clock that jumped back counts as due.</summary>
    public bool Due(float now, float interval = DefaultInterval)
    {
        if (started && now < next && next - now <= interval) return false;
        started = true;
        next = now + interval;
        return true;
    }

    /// <summary>The next Due answers true.</summary>
    public void Reset() => started = false;
}

/// <summary>Where a part panel stands on the screen. All numbers are screen pixels with y up from the bottom edge. Plain C#.</summary>
public static class PanelPlacement
{
    /// <summary>
    /// The top left corner of a panel of this size that sits beside a part drawn at (anchorX, anchorY): to its right, a little above centre, or on its left when
    /// the right would run off the screen. The player's drag (userX, userY) is added, then the panel is kept wholly on the screen.
    /// </summary>
    public static void Place(float anchorX, float anchorY, float userX, float userY, float width, float height, float screenWidth, float screenHeight, float gap, out float left, out float top)
    {
        float x = anchorX + gap;
        if (x + width + userX > screenWidth && anchorX - gap - width >= 0f) x = anchorX - gap - width;
        float y = anchorY + height * 0.5f;
        left = Clamp(x + userX, 0f, Math.Max(0f, screenWidth - width));
        top = Clamp(y + userY, Math.Min(height, screenHeight), screenHeight);
    }

    /// <summary>A rectangle on the screen: left edge, top edge (y up from the bottom), width and height, in pixels.</summary>
    public readonly struct Box
    {
        public readonly float Left, Top, Width, Height;
        public Box(float left, float top, float width, float height) { Left = left; Top = top; Width = width; Height = height; }
        public float Right => Left + Width;
        public float Bottom => Top - Height;

        /// <summary>The area this shares with another box (0 when they only touch or are apart).</summary>
        public float OverlapArea(Box o)
        {
            float w = Math.Min(Right, o.Right) - Math.Max(Left, o.Left);
            float h = Math.Min(Top, o.Top) - Math.Max(Bottom, o.Bottom);
            return w > 0f && h > 0f ? w * h : 0f;
        }
    }

    public const int SideRight = 0, SideLeft = 1, SideAbove = 2, SideBelow = 3, SideCascade = 4;
    /// <summary>How far each step of the cascade (the fallback when no side is free) moves the panel, in pixels.</summary>
    public const float CascadeStep = 30f;
    const int CascadeSteps = 8;

    /// <summary>
    /// Where a panel that the player has not dragged stands so it overlaps neither the part it belongs to (a box of half sizes partHalfW/partHalfH around
    /// the anchor) nor the panels already placed (taken). It tries its preferred side first (the one it had last frame, so it does not hop about), then
    /// right, left, above and below the part, each kept on the screen, and takes the first that touches nothing. When every side is blocked it cascades:
    /// the right (or left) spot moved down and right in steps, and when even that is blocked, whichever tried spot overlaps least. Returns the side used
    /// (SideCascade for a cascaded spot) so the caller can prefer it next frame.
    /// </summary>
    public static int Layout(float anchorX, float anchorY, float partHalfW, float partHalfH, float width, float height, float screenWidth, float screenHeight,
                             float gap, int preferredSide, IReadOnlyList<Box> taken, out float left, out float top)
    {
        var part = new Box(anchorX - partHalfW, anchorY + partHalfH, partHalfW * 2f, partHalfH * 2f);
        float bestScore = float.MaxValue, bestLeft = 0f, bestTop = 0f;
        int bestSide = SideRight;

        // The preferred side first, then the others in the fixed order.
        for (int n = 0; n < 5; n++)
        {
            int side = n == 0 ? preferredSide : n - 1;
            if (n == 0 && (preferredSide < 0 || preferredSide > 3)) continue;
            if (n > 0 && side == preferredSide) continue;
            SideSpot(side, anchorX, anchorY, partHalfW, partHalfH, width, height, screenWidth, screenHeight, gap, out float l, out float t);
            float score = Score(new Box(l, t, width, height), part, taken);
            if (score < bestScore) { bestScore = score; bestLeft = l; bestTop = t; bestSide = side; }
            if (score <= 0f) { left = l; top = t; return side; }
        }
        // Every side is blocked: cascade from the right spot (or the left one when the screen has no room on the right).
        SideSpot(SideRight, anchorX, anchorY, partHalfW, partHalfH, width, height, screenWidth, screenHeight, gap, out float baseL, out float baseT);
        for (int k = 1; k <= CascadeSteps; k++)
        {
            float l = Clamp(baseL + k * CascadeStep, 0f, Math.Max(0f, screenWidth - width));
            float t = Clamp(baseT - k * CascadeStep, Math.Min(height, screenHeight), screenHeight);
            float score = Score(new Box(l, t, width, height), part, taken);
            if (score < bestScore) { bestScore = score; bestLeft = l; bestTop = t; bestSide = SideCascade; }
            if (score <= 0f) { left = l; top = t; return SideCascade; }
        }
        left = bestLeft; top = bestTop;
        return bestSide;
    }

    static float Score(Box box, Box part, IReadOnlyList<Box> taken)
    {
        float s = box.OverlapArea(part) * 4f; // covering the part is worse than covering a neighbour panel
        if (taken != null) for (int i = 0; i < taken.Count; i++) s += box.OverlapArea(taken[i]);
        return s;
    }

    /// <summary>The spot on one side of the part (SideRight .. SideBelow), kept wholly on the screen.</summary>
    public static void SideSpot(int side, float anchorX, float anchorY, float partHalfW, float partHalfH, float width, float height,
                                float screenWidth, float screenHeight, float gap, out float left, out float top)
    {
        float x, y;
        switch (side)
        {
            case SideLeft: x = anchorX - partHalfW - gap - width; y = anchorY + height * 0.5f; break;
            case SideAbove: x = anchorX - width * 0.5f; y = anchorY + partHalfH + gap + height; break;
            case SideBelow: x = anchorX - width * 0.5f; y = anchorY - partHalfH - gap; break;
            default: x = anchorX + partHalfW + gap; y = anchorY + height * 0.5f; break;
        }
        left = Clamp(x, 0f, Math.Max(0f, screenWidth - width));
        top = Clamp(y, Math.Min(height, screenHeight), screenHeight);
    }

    static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

    /// <summary>The drag offset that puts the panel where the player dropped it: its wanted left/top minus where it would stand with no offset.</summary>
    public static void Offset(float wantedLeft, float wantedTop, float baseLeft, float baseTop, out float userX, out float userY) { userX = wantedLeft - baseLeft; userY = wantedTop - baseTop; }
}

/// <summary>The panels that are open, most recently opened or focused last: Esc closes the last. Plain C#, so the order rules are tested.</summary>
public sealed class PanelStack<T> where T : class
{
    readonly List<T> items = new List<T>();

    public int Count => items.Count;
    public T this[int i] => items[i];
    public T Top => items.Count > 0 ? items[items.Count - 1] : null;

    /// <summary>Puts an item on top (adding it when it was not there).</summary>
    public void Raise(T item) { items.Remove(item); items.Add(item); }

    public bool Remove(T item) => items.Remove(item);

    /// <summary>Takes the top item off and returns it (null when there is none).</summary>
    public T Pop()
    {
        if (items.Count == 0) return null;
        T top = items[items.Count - 1];
        items.RemoveAt(items.Count - 1);
        return top;
    }

    public void Clear() => items.Clear();
}

/// <summary>Words and numbers for the part panels' read-outs. Plain C#.</summary>
public static class PanelText
{
    /// <summary>How hot a part is, as a word: "shut down", "hot" from 60% of the way to its shutdown temperature, else "normal".</summary>
    public static string HeatState(float fractionToShutdown, bool shutdown) => shutdown ? "shut down" : fractionToShutdown >= HotFraction ? "hot" : "normal";

    /// <summary>The share of the way to shutdown from which a part is called hot (the heat tooltip's orange).</summary>
    public const float HotFraction = 0.6f;

    /// <summary>What one bay holds, biggest amount first (amounts under 0.005 are left out). Every list given is cleared first.</summary>
    public static void SortedMatter(PartState state, List<KeyValuePair<Matter, float>> into)
    {
        into.Clear();
        if (state == null || state.Matter == null) return;
        for (int i = 0; i < state.Matter.Length; i++)
            if (state.Matter[i] >= 0.005f) into.Add(new KeyValuePair<Matter, float>((Matter)i, state.Matter[i]));
        into.Sort((a, b) => { int c = b.Value.CompareTo(a.Value); return c != 0 ? c : ((int)a.Key).CompareTo((int)b.Key); });
    }

    /// <summary>A number that changes when the list of kinds (or their order) changes, not when only the amounts do: the panel's rows are rebuilt on it.</summary>
    public static int Signature(List<KeyValuePair<Matter, float>> lines)
    {
        unchecked
        {
            int h = lines.Count + 1;
            for (int i = 0; i < lines.Count; i++) h = h * 31 + (int)lines[i].Key + 1;
            return h;
        }
    }

    /// <summary>"123 / 500 kJ (25%)".</summary>
    public static string Charge(float stored, float capacity)
    {
        float pct = capacity > 0f ? 100f * stored / capacity : 0f;
        return stored.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " / " + capacity.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
               + " kJ (" + pct.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%)";
    }

    /// <summary>"120 / 500 Mass (24%)".</summary>
    public static string Fill(float used, float capacity)
    {
        float pct = capacity > 0f ? 100f * used / capacity : 0f;
        return used.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " / " + capacity.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
               + " Mass (" + pct.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%)";
    }
}
