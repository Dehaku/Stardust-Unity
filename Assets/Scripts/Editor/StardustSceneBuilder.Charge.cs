using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    const string ChargeSoundFolder = "Assets/ThirdParty/Archanor/Sci-Fi Arsenal/Sci-Fi Effects/Sound/Impact/";

    static AudioClip LoadChargeClip(string file)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ChargeSoundFolder + file);
        if (clip == null) Debug.LogWarning($"[Stardust] No audio clip found at {ChargeSoundFolder}{file}: that sound slot stays empty.");
        return clip;
    }

    /// <summary>
    /// The Charge launcher tool on the ship: ChargeLauncher (fire, cost, aim preview) and ChargeBlast's tuning and sounds. Makes the charge prefab
    /// (a canister with a blinking lamp and light, and a short trail: Prefabs/Stardust/Charge), the see-through preview material and the dust
    /// material. The blast's boom is the Sci-Fi Arsenal pack's rocket explosion pitched down; the beeps are synthesised by the component.
    /// </summary>
    static partial void ShipCharge(GameObject ship, InputActionAsset controls)
    {
        EnsureFolder(PrefabFolder + "/Charge");
        Material beam = MakeBeamMaterial(); // unlit and additive: the flash, sparks, shockwave and the charge's trail

        // The charge: a canister standing on its Y axis (it flies point first and sticks upright), a dark band, a cap and a lamp on top.
        Material shell = LitMaterial("ChargeShell", new Color(0.95f, 0.55f, 0.15f), null, null, 0.5f, 0.45f);
        Material dark = LitMaterial("ChargeBand", new Color(0.12f, 0.12f, 0.13f), null, null, 0.6f, 0.4f);
        Material lampMaterial = LitMaterial("ChargeLamp", new Color(0.35f, 0.05f, 0.04f), null, null, 0f, 0.8f, new Color(0.02f, 0f, 0f)); // emission is set per blink
        var charge = new GameObject("Charge");
        var script = charge.AddComponent<Charge>();
        Prim(PrimitiveType.Cylinder, charge.transform, "Canister", Vector3.zero, Quaternion.identity, new Vector3(0.24f, 0.17f, 0.24f), shell);
        Prim(PrimitiveType.Cylinder, charge.transform, "Band", new Vector3(0f, -0.06f, 0f), Quaternion.identity, new Vector3(0.26f, 0.025f, 0.26f), dark);
        Prim(PrimitiveType.Cylinder, charge.transform, "Band", new Vector3(0f, 0.08f, 0f), Quaternion.identity, new Vector3(0.26f, 0.015f, 0.26f), dark);
        Prim(PrimitiveType.Cylinder, charge.transform, "Cap", new Vector3(0f, 0.175f, 0f), Quaternion.identity, new Vector3(0.14f, 0.012f, 0.14f), dark);
        GameObject lamp = Prim(PrimitiveType.Sphere, charge.transform, "Lamp", new Vector3(0f, 0.2f, 0f), Quaternion.identity, new Vector3(0.1f, 0.1f, 0.1f), lampMaterial);
        lamp.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var lightObject = new GameObject("Blink");
        lightObject.transform.SetParent(charge.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, 0.3f, 0f);
        var blink = lightObject.AddComponent<Light>();
        blink.type = LightType.Point;
        blink.color = new Color(1f, 0.3f, 0.12f);
        blink.range = 7f;
        blink.intensity = 4f;
        blink.shadows = LightShadows.None;
        blink.enabled = false;

        var trailObject = new GameObject("Trail");
        trailObject.transform.SetParent(charge.transform, false);
        trailObject.transform.localPosition = new Vector3(0f, -0.1f, 0f);
        var trail = trailObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = beam;
        trail.time = 0.35f;
        trail.widthMultiplier = 0.14f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        var trailColour = new Gradient();
        trailColour.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.8f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.1f), 0.5f), new GradientColorKey(new Color(0.6f, 0.15f, 0.05f), 1f) },
                            new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0.4f, 0.5f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = trailColour;
        trail.minVertexDistance = 0.4f;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;

        Set(script, "lamp", p => p.objectReferenceValue = lamp.GetComponent<MeshRenderer>());
        Set(script, "blinkLight", p => p.objectReferenceValue = blink);
        Set(script, "trail", p => p.objectReferenceValue = trail);
        GameObject chargePrefab = SavePrefab(charge, "Charge/Charge");

        ChargeLauncher launcher = ship.AddComponent<ChargeLauncher>();
        Set(launcher, "chargePrefab", p => p.objectReferenceValue = chargePrefab.GetComponent<Charge>());
        Set(launcher, "previewMaterial", p => p.objectReferenceValue = MakeChargePreviewMaterial());
        // Faint lobes (they overlap; at 0.28 they stacked into a glow that hid the rock) and a ring on the surface for where and how wide.
        Set(launcher, "previewColour", p => p.colorValue = new Color(1f, 0.55f, 0.15f, 0.05f));
        Set(launcher, "previewTooCoarse", p => p.colorValue = new Color(1f, 0.55f, 0.15f, 0.02f));
        Set(launcher, "sphereMesh", p => p.objectReferenceValue = Resources.GetBuiltinResource<Mesh>("Sphere.fbx"));
        Set(launcher, "softMaterial", p => p.objectReferenceValue = MakeChargeSoftMaterial());
        Set(launcher, "additiveMaterial", p => p.objectReferenceValue = beam);
        Set(launcher, "tuning.boom", p => p.objectReferenceValue = LoadChargeClip("explosion_rocket3.wav"));
        Set(launcher, "tuning.launch", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Hydraulic_Hiss_v1.wav"));
        Set(launcher, "tuning.stick", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));
        Set(launcher, "tuning.dryClick", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));
    }

    /// <summary>
    /// The aim preview's lobes: unlit and alpha-blended (URP Unlit, blend set by hand as its inspector would), front faces only. It was a lit
    /// glass material, whose specular highlight and emission made a bright spot in the middle of the preview however faint its tint.
    /// ChargeLauncher sets the tint per lobe.
    /// </summary>
    static Material MakeChargePreviewMaterial()
    {
        string path = $"{PrefabFolder}/Materials/ChargePreview.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        bool urp = shader != null;
        if (!urp) shader = Shader.Find("Sprites/Default");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else material.shader = shader;
        if (urp)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            SetFloat(material, "_Surface", 1f);                                  // transparent
            SetFloat(material, "_Blend", 0f);                                    // alpha
            SetFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            SetFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            SetFloat(material, "_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            SetFloat(material, "_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            SetFloat(material, "_ZWrite", 0f);
            SetFloat(material, "_Cull", 2f);                                     // back faces off
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f, 0.05f));
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>An alpha-blended unlit particle material (URP's particle shader, blend set by hand as its inspector would): the blast's dust.</summary>
    static Material MakeChargeSoftMaterial()
    {
        string path = $"{PrefabFolder}/Materials/ChargeSoft.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        bool urp = shader != null;
        if (!urp) shader = Shader.Find("Sprites/Default");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else material.shader = shader;
        if (urp)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            SetFloat(material, "_Surface", 1f);                                  // transparent
            SetFloat(material, "_Blend", 0f);                                    // alpha
            SetFloat(material, "_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            SetFloat(material, "_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            SetFloat(material, "_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            SetFloat(material, "_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            SetFloat(material, "_ZWrite", 0f);
            SetFloat(material, "_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.SetShaderPassEnabled("ShadowCaster", false);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>
    /// The Charge launcher's look. A squat orange housing with warning bands on its top, a short thick barrel out of its +Z face with a ring at
    /// the muzzle, the next charge sitting in the muzzle with its lamp, and a handle on each side. The part's box is 1 x 1 x 1; the muzzle
    /// (where a charge starts) is half a block past its front face.
    /// </summary>
    static partial void PartLookCharge(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.ChargeLauncher) return;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z
        Material housing = m.ByKind[(int)def.Kind];
        Material round = LitMaterial("ChargeShell", new Color(0.95f, 0.55f, 0.15f), null, null, 0.5f, 0.45f);
        Material lamp = LitMaterial("ChargeLauncherLamp", new Color(1f, 0.3f, 0.15f), null, null, 0f, 0.8f, new Color(1f, 0.2f, 0.08f) * 2.5f);

        // The housing, with a dark back plate and two warning bands over the top.
        Prim(PrimitiveType.Cube, root, "Housing", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(0.94f, 0.94f, 0.6f), housing);
        Prim(PrimitiveType.Cube, root, "Back plate", new Vector3(0f, 0f, -0.5f), Quaternion.identity, new Vector3(0.78f, 0.78f, 0.04f), m.Dark);
        Prim(PrimitiveType.Cube, root, "Band", new Vector3(0f, 0.475f, -0.35f), Quaternion.identity, new Vector3(0.96f, 0.02f, 0.1f), m.Dark);
        Prim(PrimitiveType.Cube, root, "Band", new Vector3(0f, 0.475f, -0.05f), Quaternion.identity, new Vector3(0.96f, 0.02f, 0.1f), m.Dark);

        // The barrel: a thick dark tube with a ring at its mouth, and the next charge in it.
        Prim(PrimitiveType.Cylinder, root, "Barrel", new Vector3(0f, 0f, 0.33f), alongZ, new Vector3(0.58f, 0.16f, 0.58f), m.Ring);
        Prim(PrimitiveType.Cylinder, root, "Muzzle ring", new Vector3(0f, 0f, 0.5f), alongZ, new Vector3(0.66f, 0.04f, 0.66f), m.Dark);
        Prim(PrimitiveType.Cylinder, root, "Loaded charge", new Vector3(0f, 0f, 0.56f), alongZ, new Vector3(0.38f, 0.1f, 0.38f), round);
        GameObject light = Prim(PrimitiveType.Sphere, root, "Loaded lamp", new Vector3(0f, 0f, 0.68f), Quaternion.identity, new Vector3(0.12f, 0.12f, 0.08f), lamp);
        light.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // A grab handle on each side.
        for (int side = -1; side <= 1; side += 2)
        {
            Prim(PrimitiveType.Cube, root, "Handle", new Vector3(side * 0.52f, 0.1f, -0.2f), Quaternion.identity, new Vector3(0.06f, 0.06f, 0.4f), m.Dark);
            Prim(PrimitiveType.Cube, root, "Handle post", new Vector3(side * 0.49f, 0.1f, -0.38f), Quaternion.identity, new Vector3(0.04f, 0.04f, 0.04f), m.Dark);
        }

        var emitter = new GameObject("Emitter").transform; // the charge starts here and flies along +Z
        emitter.SetParent(root, false);
        emitter.localPosition = new Vector3(0f, 0f, 0.8f);
        Set(view, "emitter", p => p.objectReferenceValue = emitter);
    }
}
