using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>Sounds for the hyperdrive from the project's Sci-Fi Game Sound Effects pack (the industrial pack has no engine or whoosh).</summary>
    const string SciFiSoundFolder = "Assets/ThirdParty/Sci-Fi Game Sound Effects/";

    static AudioClip LoadSciFiClip(string file)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SciFiSoundFolder + file);
        if (clip == null) Debug.LogWarning($"[Stardust] No audio clip found at {SciFiSoundFolder}{file}: that sound slot stays empty.");
        return clip;
    }

    /// <summary>
    /// The hyperdrive on the ship: Hyperdrive (the state, the steering, the carrying, the mass lock; H) and HyperdriveFx (the part's glow, the
    /// speed streaks, the field of view, the rumble and the sounds). The streaks use the tractor beam's unlit additive material. The field loop
    /// is the sci-fi engine hum pitched up as the field builds, over the electrical hum; a rising whoosh engages it and a power barrier drops it.
    /// </summary>
    static partial void ShipHyper(GameObject ship, InputActionAsset controls)
    {
        Hyperdrive drive = ship.AddComponent<Hyperdrive>();
        Set(drive, "controls", p => p.objectReferenceValue = controls);

        HyperdriveFx fx = ship.AddComponent<HyperdriveFx>();
        Set(fx, "streakMaterial", p => p.objectReferenceValue = MakeBeamMaterial());
        Set(fx, "fieldLoop", p => p.objectReferenceValue = LoadSciFiClip("Engines/scifi_engine_clean_mono_loop_02.wav"));
        Set(fx, "humLoop", p => p.objectReferenceValue = LoadClip("Ambience/Electrical_Hum_Loop_v1.wav"));
        Set(fx, "spoolClip", p => p.objectReferenceValue = LoadSciFiClip("Energy/scifi_energy_appear_01.wav"));
        Set(fx, "engageClip", p => p.objectReferenceValue = LoadSciFiClip("Energy/scifi_energy_whoosh_01.wav"));
        Set(fx, "dropClip", p => p.objectReferenceValue = LoadSciFiClip("Mechanisms/scifi_mechanism_power_barrier_01.wav"));
        Set(fx, "refuseClip", p => p.objectReferenceValue = LoadSciFiClip("Energy/scifi_energy_activation_failure_01.wav"));
    }

    /// <summary>
    /// The hyperdrive's look: a dark housing with three glowing coil rings round it, a glowing core in its front face, and a field projector
    /// (PartView's "flame": a translucent cone out of the front face that grows and brightens as the field builds).
    /// </summary>
    static partial void PartLookHyper(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.Hyperdrive) return;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        Color glow = new Color(0.35f, 0.8f, 1f);
        Material coil = LitMaterial("PartHyperCoil", glow, null, null, 0.3f, 0.8f, glow * 2.2f);
        Material field = GlassMaterial("PartHyperField", new Color(0.4f, 0.85f, 1f, 0.3f), glow * 2.5f);

        Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(def.Size.X, def.Size.Y, def.Size.Z) * 0.92f, m.ByKind[(int)def.Kind]);
        for (int i = -1; i <= 1; i++)
            Prim(PrimitiveType.Cylinder, root, "Coil", new Vector3(0f, 0f, i * 0.3f), alongZ, new Vector3(1.04f, 0.04f, 1.04f), coil);
        Prim(PrimitiveType.Cylinder, root, "Emitter plate", new Vector3(0f, 0f, 0.47f), alongZ, new Vector3(0.62f, 0.03f, 0.62f), m.Dark);
        Prim(PrimitiveType.Sphere, root, "Core", new Vector3(0f, 0f, 0.5f), Quaternion.identity, new Vector3(0.34f, 0.34f, 0.2f), coil);

        // The field projector: scaled along Z by the strength of the field (PartView.SetFlame), off while there is none.
        var projector = new GameObject("Field").transform;
        projector.SetParent(root, false);
        projector.localPosition = new Vector3(0f, 0f, 0.5f);
        GameObject cone = Prim(PrimitiveType.Cylinder, projector, "Field cone", new Vector3(0f, 0f, 0.7f), alongZ, new Vector3(0.5f, 0.7f, 0.5f), field);
        cone.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Set(view, "flame", p => p.objectReferenceValue = projector);
    }

    /// <summary>
    /// The hyperdrive's status: a line or two under the middle of the screen (the HUD fills it in): what it is doing, how fast, and why it
    /// won't start or dropped out.
    /// </summary>
    static partial void HudHyper(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        TMP_Text status = Text("Hyper status", canvas, "", 34, Color.white, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f), new Vector2(0f, 190f), new Vector2(900f, 110f), FontStyles.Bold, new Vector2(0.5f, 0f));
        status.lineSpacing = -8f;
        hud.FindProperty("hyperText").objectReferenceValue = status;
        status.gameObject.SetActive(false);
    }
}
