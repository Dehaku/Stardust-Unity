using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The build palette's mouse: click a line to pick that part, scroll over it to turn pages.</summary>
public partial class GameHud
{
    /// <summary>The pointer is over the build palette, so the wheel turns its pages and the orbit camera must not zoom.</summary>
    public static bool PointerOverPalette { get; private set; }

    partial void UpdatePalettePages(PlayerState state)
    {
        PointerOverPalette = false;
        if (build == null || !build.Active || HudArranger.Arranging || Mouse.current == null || paletteText == null) return;
        Vector2 pointer = Mouse.current.position.ReadValue();
        if (!PointerIn(buildPalette, pointer)) return;
        PointerOverPalette = true;

        float wheel = ShipBuildMode.WheelIsTier ? 0f : Mouse.current.scroll.ReadValue().y; // Shift + wheel changes the tier instead
        if (Mathf.Abs(wheel) > 0.01f)
        {
            build.TurnPage(wheel > 0f ? -1 : 1);
            buildStamp = -1f; // redraw the palette now
        }

        if (!Mouse.current.leftButton.wasPressedThisFrame) return;
        // Line 0 is the page header; the parts follow in key order.
        int slot = TMP_TextUtilities.FindIntersectingLine(paletteText, pointer, null) - 1;
        if (PalettePages.TryKindAt(build.Page, slot, out PartKind kind))
        {
            build.Select(kind);
            buildStamp = -1f;
        }
    }
}
