using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public static partial class StardustSceneBuilder
{
    /// <summary>The ship's heat: one component, switching the radiators with the Ship map's Radiators action (N).</summary>
    static partial void ShipHeat(GameObject ship, InputActionAsset controls)
    {
        var heat = ship.AddComponent<ShipHeat>();
        Set(heat, "controls", p => p.objectReferenceValue = controls);
    }

    /// <summary>The heat panel: bottom right, above the Fuel panel; radiators on or off, the hottest part against its limit, and what has shut down.</summary>
    static partial void HudHeat(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Heat", canvas, new Vector2(1f, 0f), new Vector2(-32f, 400f), new Vector2(420f, 140f)); // room for "M view" in the title and three detail lines
        TMP_Text title = Text("Heat title", panel, "", 26, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(390f, 34f));
        RectTransform fill = Bar("Heat bar", panel, new Vector2(16f, -48f), new Vector2(388f, 10f), out Image fillImage);
        TMP_Text detail = Text("Heat detail", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -64f), new Vector2(390f, 72f));
        detail.lineSpacing = -5f;
        hud.FindProperty("heatPanel").objectReferenceValue = panel;
        hud.FindProperty("heatTitle").objectReferenceValue = title;
        hud.FindProperty("heatFill").objectReferenceValue = fill;
        hud.FindProperty("heatFillImage").objectReferenceValue = fillImage;
        hud.FindProperty("heatDetail").objectReferenceValue = detail;
        avoidPanels.Add(panel);

        // The heat overlay's legend (a gradient bar from ambient to shutdown, made of coloured slices so it needs no texture): at the bottom
        // centre, shown while the overlay is on, in flight and in build mode (the heat panel above is hidden while building).
        RectTransform legend = Panel("Heat legend", canvas, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(440f, 76f));
        RectTransform track = Rect("Heat gradient", legend, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(0f, 1f));
        track.sizeDelta = new Vector2(400f, 16f);
        const int slices = 40;
        for (int i = 0; i < slices; i++)
        {
            RectTransform slice = Rect("Slice " + i, track, new Vector2((float)i / slices, 0f), new Vector2((i + 1f) / slices, 1f), Vector2.zero, new Vector2(0.5f, 0.5f));
            slice.offsetMin = Vector2.zero;
            slice.offsetMax = Vector2.zero;
            Vec3 rgb = HeatPalette.Rgb((i + 0.5f) / slices);
            var image = slice.gameObject.AddComponent<Image>();
            image.color = new Color(rgb.X, rgb.Y, rgb.Z);
            image.raycastTarget = false;
        }
        Color label = new Color(0.7f, 0.78f, 0.85f);
        Text("Heat legend cool", legend, "ambient", 21, label, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(20f, -38f), new Vector2(150f, 28f));
        Text("Heat legend hot", legend, "shutdown", 21, label, TextAlignmentOptions.TopRight, new Vector2(1f, 1f), new Vector2(-20f, -38f), new Vector2(150f, 28f));
        TMP_Text legendText = Text("Heat legend text", legend, "", 21, Color.white, TextAlignmentOptions.Top, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(200f, 28f));
        hud.FindProperty("heatLegend").objectReferenceValue = legend;
        hud.FindProperty("heatLegendText").objectReferenceValue = legendText;
        avoidPanels.Add(legend);
        legend.gameObject.SetActive(false);

        // The tooltip beside the cursor over a part: placed and sized by the HUD each frame, not a movable panel.
        RectTransform tip = Panel("Heat tooltip", canvas, Vector2.zero, Vector2.zero, new Vector2(360f, 120f));
        TMP_Text tipText = Text("Heat tooltip text", tip, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(400f, 100f));
        tipText.lineSpacing = -5f;
        hud.FindProperty("heatTip").objectReferenceValue = tip;
        hud.FindProperty("heatTipText").objectReferenceValue = tipText;
        tip.gameObject.SetActive(false);
    }

    /// <summary>
    /// The heat overlay's material: one lit, glowing material shared by every part's look, coloured per part by PartView through a
    /// property block (the emission is what carries the colour, so it reads at a glance, and the dim lit base keeps some shading).
    /// </summary>
    static Material HeatOverlayMaterial() => LitMaterial("PartHeatOverlay", new Color(0.3f, 0.3f, 0.3f), null, null, 0f, 0.15f, Color.white);

    /// <summary>
    /// The heat shell every part gets (a see-through box just outside it that PartView lights by temperature), and the looks of the heat
    /// parts: the Radiator, a slab with fins standing out of its facing face; the Heat sink, a heavy block ringed in metal; and the
    /// Insulation, a pale block wrapped in gold foil.
    /// </summary>
    static partial void PartLookHeat(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        Vector3 size = new Vector3(def.Size.X, def.Size.Y, def.Size.Z);
        switch (def.Kind)
        {
            case PartKind.Radiator:
            {
                drawn = true;
                // A slab behind, and five fins standing out of the +Z face (the face that looks at space).
                Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(1f, 1f, 0.6f), m.ByKind[(int)def.Kind]);
                for (int i = 0; i < 5; i++)
                    Prim(PrimitiveType.Cube, root, "Fin " + i, new Vector3(-0.4f + 0.2f * i, 0f, 0.3f), Quaternion.identity, new Vector3(0.07f, 0.94f, 0.4f), m.Ring);
                break;
            }
            case PartKind.HeatSink:
            {
                drawn = true;
                Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, size, m.ByKind[(int)def.Kind]);
                for (int i = -1; i <= 1; i++)
                    Prim(PrimitiveType.Cube, root, "Ring " + i, new Vector3(0f, 0.33f * i, 0f), Quaternion.identity, new Vector3(1.08f, 0.1f, 1.08f), m.Ring);
                break;
            }
            case PartKind.Insulation:
            {
                drawn = true;
                Material foil = LitMaterial("PartFoil", new Color(0.95f, 0.8f, 0.3f), null, null, 0.95f, 0.85f);
                Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, size, m.ByKind[(int)def.Kind]);
                // Foil wrapped round it in both directions, like a quilted blanket.
                foreach (float z in new[] { -0.28f, 0.28f })
                    Prim(PrimitiveType.Cube, root, "Foil Z " + z, new Vector3(0f, 0f, z), Quaternion.identity, new Vector3(1.04f, 1.04f, 0.07f), foil);
                foreach (float x in new[] { -0.28f, 0.28f })
                    Prim(PrimitiveType.Cube, root, "Foil X " + x, new Vector3(x, 0f, 0f), Quaternion.identity, new Vector3(0.07f, 1.04f, 1.04f), foil);
                break;
            }
        }

        // The heat shell, for every kind: a hair outside the part's box, hidden until the part warms up. PartView sets its colour.
        Material glow = GlassMaterial("PartHeatGlow", new Color(1f, 0.4f, 0.1f, 0.3f), Color.white);
        GameObject shell = Prim(PrimitiveType.Cube, root, "Heat glow", Vector3.zero, Quaternion.identity, size + Vector3.one * 0.04f, glow);
        shell.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shell.GetComponent<MeshRenderer>().enabled = false;
        Set(view, "heatGlow", p => p.objectReferenceValue = shell.GetComponent<MeshRenderer>());
        Material overlay = HeatOverlayMaterial();
        Set(view, "overlayMaterial", p => p.objectReferenceValue = overlay);
    }
}
