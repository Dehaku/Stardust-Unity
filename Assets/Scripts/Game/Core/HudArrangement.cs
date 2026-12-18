using System;
using System.Collections.Generic;

/// <summary>
/// Where the player put one HUD panel: an offset from its default position (canvas units), a scale on its default size, and for a window
/// the player can resize from its edges, its size (canvas units; 0 = its default size).
/// </summary>
public readonly struct HudPlacement
{
    public readonly float X, Y, Scale, Width, Height;

    public HudPlacement(float x, float y, float scale, float width = 0f, float height = 0f)
    {
        X = x; Y = y; Scale = scale; Width = width; Height = height;
    }

    /// <summary>Where a panel sits until the player moves it: no offset, full size.</summary>
    public static HudPlacement Default => new HudPlacement(0f, 0f, 1f);

    public bool IsDefault => X == 0f && Y == 0f && Scale == 1f && Width == 0f && Height == 0f;
    /// <summary>The player resized it (a window).</summary>
    public bool HasSize => Width > 0f && Height > 0f;
    public HudPlacement WithOffset(float x, float y) => new HudPlacement(x, y, Scale, Width, Height);
    public HudPlacement WithScale(float scale) => new HudPlacement(X, Y, scale, Width, Height);
    public HudPlacement WithSize(float width, float height) => new HudPlacement(X, Y, Scale, width, height);
}

/// <summary>The saved HUD layout, as JSON (JsonUtility): a version and one entry for each panel that isn't at its default.</summary>
[Serializable]
public sealed class HudLayoutData
{
    public int version;
    public HudPanelData[] panels;
}

/// <summary>One panel's saved placement, by the name of its GameObject.</summary>
[Serializable]
public sealed class HudPanelData
{
    public string name;
    public float x, y, scale;
    /// <summary>A resized window's size (0 = its default; older saves have none).</summary>
    public float w, h;
}

/// <summary>
/// The player's HUD layout: a placement for each panel by name. A panel with no entry is at its default. Plain C# with no
/// scene references, so it can be saved, loaded and tested without a scene.
/// </summary>
public sealed class HudArrangement
{
    public const int SaveVersion = 1;
    /// <summary>A Tab press shorter than this is a tap (opens or closes the Crafting window); held longer it arranges the HUD.</summary>
    public const float TapSeconds = 0.25f;

    readonly Dictionary<string, HudPlacement> placements = new Dictionary<string, HudPlacement>();

    /// <summary>The number of panels that aren't at their default.</summary>
    public int Count => placements.Count;

    public HudPlacement Get(string name) =>
        name != null && placements.TryGetValue(name, out HudPlacement placement) ? placement : HudPlacement.Default;

    /// <summary>Stores a placement (the scale limited to its range); the default placement removes the entry.</summary>
    public void Set(string name, HudPlacement placement)
    {
        if (string.IsNullOrEmpty(name)) return;
        placement = placement.WithScale(HudGeometry.ClampScale(placement.Scale));
        if (placement.IsDefault) placements.Remove(name);
        else placements[name] = placement;
    }

    public void Reset(string name)
    {
        if (name != null) placements.Remove(name);
    }

    public void Clear() => placements.Clear();

    /// <summary>The layout as save data, the panels in name order.</summary>
    public HudLayoutData ToData()
    {
        var names = new List<string>(placements.Keys);
        names.Sort(StringComparer.Ordinal);
        var panels = new HudPanelData[names.Count];
        for (int i = 0; i < panels.Length; i++)
        {
            HudPlacement p = placements[names[i]];
            panels[i] = new HudPanelData { name = names[i], x = p.X, y = p.Y, scale = p.Scale, w = p.Width, h = p.Height };
        }
        return new HudLayoutData { version = SaveVersion, panels = panels };
    }

    /// <summary>
    /// Replaces the layout with saved data. Null, or a version this build doesn't know, changes nothing and gives false;
    /// entries without a name or with a value that isn't a number are skipped, scales are limited to their range.
    /// </summary>
    public bool Apply(HudLayoutData data)
    {
        if (data == null || data.version < 1 || data.version > SaveVersion) return false;
        placements.Clear();
        if (data.panels == null) return true;
        foreach (HudPanelData panel in data.panels)
        {
            if (panel == null || string.IsNullOrEmpty(panel.name)) continue;
            if (float.IsNaN(panel.x) || float.IsNaN(panel.y) || float.IsInfinity(panel.x) || float.IsInfinity(panel.y)) continue;
            bool sized = panel.w > 0f && panel.h > 0f && !float.IsInfinity(panel.w) && !float.IsInfinity(panel.h); // NaN fails the > tests
            Set(panel.name, new HudPlacement(panel.x, panel.y, panel.scale, sized ? panel.w : 0f, sized ? panel.h : 0f));
        }
        return true;
    }
}
