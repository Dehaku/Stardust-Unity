using UnityEngine;

/// <summary>What the part panels (PartPanels) need to know of the HUD: whether the pointer is over one of its panels.</summary>
public partial class GameHud
{
    static GameHud current;

    void OnEnable() => current = this;

    /// <summary>The screen point is over a HUD panel (any window (WindowFrame), the strip, the tools bar, builders, shop, crafting, the build palette and stats).</summary>
    public static bool PointerOverHud(Vector2 pointer)
    {
        GameHud hud = current;
        return hud != null && hud.isActiveAndEnabled && hud.AnyPanelContains(pointer);
    }

    bool AnyPanelContains(Vector2 pointer)
    {
        if (avoidRects != null) foreach (RectTransform rect in avoidRects) if (PointerIn(rect, pointer)) return true;
        return WindowFrame.Over(pointer) || (toolsBar != null && toolsBar.PointerOver(pointer)) || WaypointMenu.PointerOver(pointer) || EngineSiteMenu.PointerOver(pointer) || HudStrip.PointerOver(pointer) || PointerIn(heatPanel, pointer) || PointerIn(fuelPanel, pointer) || PointerIn(powerPanel, pointer)
            || PointerIn(bayPanel, pointer) || PointerIn(buildersPanel, pointer) || PointerIn(shopPanel, pointer) || PointerIn(questPanel, pointer)
            || CraftingWindow.PointerOver || HoldDrawer.PointerOver || ExchangePanel.PointerOver(pointer) || QuestPanel.PointerOver(pointer) || EnginePanel.PointerOver(pointer) || FleetMenu.PointerOver(pointer) || PointerIn(buildPalette, pointer) || PointerIn(buildStats, pointer);
    }
}
