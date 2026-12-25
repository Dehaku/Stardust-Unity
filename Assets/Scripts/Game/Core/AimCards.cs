using System;

/// <summary>Where a readout's card sits from its aim mark (OverCard, UnderCard: stacked on the other card, for a mark in a corner of the screen).</summary>
public enum CardSide { None, Right, Left, BelowLeft, BelowRight, Above, OverCard, UnderCard }

/// <summary>
/// Places the cards of the aim marks on the screen (the Sensor Array's scan and the Towing tether's readout): beside their own mark, on the screen, and off
/// the other mark and card, however close the two marks are. Canvas units, y up. Plain C#, tested in EditMode; GameHud draws them.
/// </summary>
public static class AimCards
{
    /// <summary>From a mark's middle to a card beside it, and how far that card's top is above the mark's middle.</summary>
    public const float Gap = 46f, Rise = 36f;
    /// <summary>From a mark's middle to a card under or over it, and how far that card reaches past the mark's middle sideways.</summary>
    public const float Drop = 30f, Reach = 36f;
    /// <summary>Between two stacked cards.</summary>
    public const float Space = 10f;
    /// <summary>Half the room a mark takes.</summary>
    public const float MarkHalf = 24f;
    /// <summary>A card stays on its side while another side is better by no more than this much covered area, so it doesn't flicker between two.</summary>
    const float Stay = 400f;

    /// <summary>The sides in the order they are tried: a big card hangs beside its mark; a tool's, with a scan card up, goes under its mark first.</summary>
    public static readonly CardSide[] BigOrder = { CardSide.Right, CardSide.Left, CardSide.BelowRight, CardSide.BelowLeft, CardSide.Above };
    public static readonly CardSide[] ToolOrder = { CardSide.BelowLeft, CardSide.BelowRight, CardSide.Left, CardSide.Right, CardSide.Above, CardSide.OverCard, CardSide.UnderCard };

    /// <summary>The room a mark at x, y takes, for cards to keep off.</summary>
    public static HudRect Mark(float x, float y) => new HudRect(x - MarkHalf, y - MarkHalf, x + MarkHalf, y + MarkHalf);

    /// <summary>The area two rectangles share (an empty one shares nothing).</summary>
    public static float Overlap(HudRect a, HudRect b)
    {
        float w = Math.Min(a.XMax, b.XMax) - Math.Max(a.XMin, b.XMin), h = Math.Min(a.YMax, b.YMax) - Math.Max(a.YMin, b.YMin);
        return w > 0f && h > 0f ? w * h : 0f;
    }

    /// <summary>
    /// The card (width by height) of the mark at x, y: on the side it was on if that still does, else the first in Order that keeps off the three things in
    /// the way (default: nothing there), else the one covering least of them. Always moved inside Bounds.
    /// </summary>
    public static HudRect Place(CardSide[] order, ref CardSide side, float x, float y, float width, float height, HudRect bounds, HudRect ownMark, HudRect otherMark, HudRect otherCard)
    {
        CardSide best = CardSide.None;
        float bestCost = float.MaxValue, stayCost = float.MaxValue;
        for (int i = 0; i < order.Length; i++)
        {
            HudRect r = At(order[i], x, y, width, height, otherCard).ClampInside(bounds);
            float cost = Overlap(r, ownMark) + Overlap(r, otherMark) + Overlap(r, otherCard);
            if (order[i] == side) stayCost = cost;
            if (cost < bestCost) { best = order[i]; bestCost = cost; }
        }
        if (stayCost > bestCost + Stay) side = best;
        return At(side, x, y, width, height, otherCard).ClampInside(bounds);
    }

    static HudRect At(CardSide side, float x, float y, float width, float height, HudRect otherCard)
    {
        float left, top;
        switch (side)
        {
            case CardSide.Left: left = x - Gap - width; top = y + Rise; break;
            case CardSide.BelowLeft: left = x + Reach - width; top = y - Drop; break;
            case CardSide.BelowRight: left = x - Reach; top = y - Drop; break;
            case CardSide.Above: left = x - width * 0.5f; top = y + Drop + height; break;
            case CardSide.OverCard: left = otherCard.XMin; top = otherCard.YMax + Space + height; break;
            case CardSide.UnderCard: left = otherCard.XMin; top = otherCard.YMin - Space; break;
            default: left = x + Gap; top = y + Rise; break;
        }
        return new HudRect(left, top - height, left + width, top);
    }
}
