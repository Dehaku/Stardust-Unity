using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// The fuel panel: bottom right, above the Builders panel; the Propellant bar and number, the time left at the current burn and what is
    /// wrong (no propellant, no power for the photon thrusters, thrusters too hot). The HUD hides it in build mode.
    /// </summary>
    static partial void HudFuel(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Fuel", canvas, new Vector2(1f, 0f), new Vector2(-32f, 168f), new Vector2(360f, 112f));
        TMP_Text title = Text("Fuel title", panel, "", 26, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(330f, 34f));
        RectTransform fill = Bar("Fuel bar", panel, new Vector2(16f, -48f), new Vector2(328f, 10f), out Image fillImage);
        TMP_Text detail = Text("Fuel detail", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -64f), new Vector2(330f, 46f));
        detail.lineSpacing = -5f;
        hud.FindProperty("fuelPanel").objectReferenceValue = panel;
        hud.FindProperty("fuelTitle").objectReferenceValue = title;
        hud.FindProperty("fuelFill").objectReferenceValue = fill;
        hud.FindProperty("fuelFillImage").objectReferenceValue = fillImage;
        hud.FindProperty("fuelDetail").objectReferenceValue = detail;
        avoidPanels.Add(panel);
    }

    /// <summary>
    /// The Photon and Moovium thrusters' look (the Moovium one is milky pink). It pushes along +Z like a Thruster: a pale lens in a ring on the +Z face, and on the -Z side an aperture
    /// with a soft glow that PartView scales with the throttle (its flame field), so the glow is the beam leaving behind. The aperture
    /// turns red when the beam is blocked, like a Thruster's nozzle.
    /// </summary>
    static partial void PartLookFuel(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.PhotonThruster && def.Kind != PartKind.MooviumThruster) return;
        bool moovium = def.Kind == PartKind.MooviumThruster;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z
        Material lens = moovium ? LitMaterial("PartMooviumCore", new Color(1f, 0.9f, 1f), null, null, 0.1f, 0.95f, new Color(1f, 0.45f, 0.85f) * 1.2f)
            : LitMaterial("PartPhotonLens", new Color(0.88f, 0.96f, 1f), null, null, 0.2f, 0.95f, new Color(0.55f, 0.75f, 1f) * 1.2f);
        Material glow = moovium ? GlassMaterial("PartMooviumGlow", new Color(1f, 0.6f, 0.92f, 0.4f), new Color(1f, 0.35f, 0.85f) * 1.1f)
            : GlassMaterial("PartPhotonGlow", new Color(0.75f, 0.9f, 1f, 0.45f), new Color(0.45f, 0.7f, 1f) * 2f);

        Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(def.Size.X, def.Size.Y, def.Size.Z), m.ByKind[(int)def.Kind]);
        // The push side: a ring with a shallow lens bulging out of it.
        Prim(PrimitiveType.Cylinder, root, "Emitter ring", new Vector3(0f, 0f, 0.5f), alongZ, new Vector3(0.78f, 0.03f, 0.78f), m.Ring);
        Prim(PrimitiveType.Sphere, root, "Emitter lens", new Vector3(0f, 0f, 0.5f), Quaternion.identity, new Vector3(0.62f, 0.62f, 0.2f), lens);

        // The other side: a dark aperture, and the glow scaled along Z by the throttle.
        GameObject aperture = Prim(PrimitiveType.Cylinder, root, "Aperture", new Vector3(0f, 0f, -0.51f), alongZ, new Vector3(0.52f, 0.02f, 0.52f), m.Dark);
        var flame = new GameObject("Glow").transform;
        flame.SetParent(root, false);
        flame.localPosition = new Vector3(0f, 0f, -0.52f);
        GameObject halo = Prim(PrimitiveType.Sphere, flame, "Glow halo", new Vector3(0f, 0f, -0.3f), Quaternion.identity, new Vector3(0.7f, 0.7f, 0.9f), glow);
        halo.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Set(view, "nozzle", p => p.objectReferenceValue = aperture.GetComponent<MeshRenderer>());
        Set(view, "blockedMaterial", p => p.objectReferenceValue = m.NozzleBlocked);
        Set(view, "flame", p => p.objectReferenceValue = flame);
    }
}
