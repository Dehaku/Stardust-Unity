using System;

/// <summary>
/// The scroll position of a list in a clipped viewport (the crafting panel's recipe list and shop list): how far the content is moved up, the
/// scrollbar handle's size and place, and which rows are on show. All lengths are in the same units (the HUD's canvas units); Offset is the
/// distance from the content's top to the viewport's top, 0 at the top and Max at the bottom. Plain C#.
/// </summary>
public sealed class ListScroll
{
    /// <summary>The shortest a scrollbar handle gets, so it stays easy to grab on a long list.</summary>
    public const float MinHandle = 28f;

    /// <summary>Height of the whole content.</summary>
    public float Content { get; private set; }
    /// <summary>Height of the viewport.</summary>
    public float View { get; private set; }
    /// <summary>How far down the content is scrolled, from 0 to Max.</summary>
    public float Offset { get; private set; }

    /// <summary>The farthest the content can scroll: 0 when it fits in the viewport.</summary>
    public float Max => Math.Max(0f, Content - View);
    public bool CanScroll => Content > View + 0.01f;

    /// <summary>Sets the content and viewport heights, keeping the offset in range.</summary>
    public void Resize(float content, float view)
    {
        Content = Math.Max(0f, content);
        View = Math.Max(0f, view);
        Offset = Math.Max(0f, Math.Min(Offset, Max));
    }

    /// <summary>Scrolls by a distance (positive goes down the list). True if the offset changed.</summary>
    public bool By(float delta) => To(Offset + delta);

    /// <summary>Scrolls to an offset, kept between 0 and Max. True if the offset changed.</summary>
    public bool To(float offset)
    {
        offset = Math.Max(0f, Math.Min(offset, Max));
        if (offset == Offset) return false;
        Offset = offset;
        return true;
    }

    /// <summary>The scrollbar handle's length on a track of this length: the share of the content on show, never shorter than MinHandle.</summary>
    public float HandleLength(float track)
    {
        if (!CanScroll || Content <= 0f) return track;
        return Math.Min(track, Math.Max(MinHandle, track * View / Content));
    }

    /// <summary>How far below the track's top the handle starts.</summary>
    public float HandleStart(float track)
    {
        float travel = track - HandleLength(track);
        return Max > 0f && travel > 0f ? Offset / Max * travel : 0f;
    }

    /// <summary>Scrolls so the handle starts this far below the track's top (a drag of the handle). True if the offset changed.</summary>
    public bool SetHandleStart(float start, float track)
    {
        float travel = track - HandleLength(track);
        if (travel <= 0f) return false;
        return To(Math.Max(0f, Math.Min(start, travel)) / travel * Max);
    }

    /// <summary>Whether a row (its top measured down from the content's top, and its height) is at least partly in the viewport, give or take Margin.</summary>
    public bool IsVisible(float rowTop, float rowHeight, float margin = 0f) => rowTop + rowHeight > Offset - margin && rowTop < Offset + View + margin;
}
