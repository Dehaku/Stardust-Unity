/// <summary>
/// The HUD layout a player starts with before they arrange their own (no hud_layout.json yet, such as a first visit to the web build), and the
/// placement a right-click puts a panel back to: the layout the designer arranged on 2026-12-09.
/// </summary>
public static class HudDefaults
{
    static readonly HudPanelData[] Panels =
    {
        new HudPanelData { name = "Build palette", x = 3.29f, y = 114.18f, scale = 0.9f },
        new HudPanelData { name = "Credits and rank", x = -9.88f, y = 13.17f, scale = 0.6f },
        new HudPanelData { name = "Flight", x = 0f, y = 0f, scale = 0.8f },
        new HudPanelData { name = "Fuel", x = -1.1f, y = -53.8f, scale = 0.8f },
        new HudPanelData { name = "Heat", x = -1.1f, y = -169.07f, scale = 0.8f },
        new HudPanelData { name = "Power", x = -816.83f, y = -474.29f, scale = 0.8f },
        new HudPanelData { name = "Quest", x = 24.15f, y = 15.37f, scale = 0.8f },
        new HudPanelData { name = "Storage", x = 0f, y = 0f, scale = 0.8f },
    };

    /// <summary>The default layout as save data (a fresh copy).</summary>
    public static HudLayoutData Layout()
    {
        var panels = new HudPanelData[Panels.Length];
        for (int i = 0; i < Panels.Length; i++)
        {
            HudPanelData p = Panels[i];
            panels[i] = new HudPanelData { name = p.name, x = p.x, y = p.y, scale = p.scale };
        }
        return new HudLayoutData { version = HudArrangement.SaveVersion, panels = panels };
    }

    /// <summary>Where a panel goes by default: its entry above, or where the scene puts it.</summary>
    public static HudPlacement For(string name)
    {
        foreach (HudPanelData p in Panels) if (p.name == name) return new HudPlacement(p.x, p.y, p.scale);
        return HudPlacement.Default;
    }
}
