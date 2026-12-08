using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>Sound effects from the project's Sci-Fi Arsenal pack (the industrial pack has no boom).</summary>
    const string ArsenalSoundFolder = "Assets/ThirdParty/Archanor/Sci-Fi Arsenal/Sci-Fi Effects/Sound/Impact/";

    static AudioClip LoadArsenalClip(string file)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ArsenalSoundFolder + file);
        if (clip == null) Debug.LogWarning($"[Stardust] No audio clip found at {ArsenalSoundFolder}{file}: that sound slot stays empty.");
        return clip;
    }

    /// <summary>
    /// The Mass cannon and its chips, on the ship: MassCannon (the tool: charge, fire, recoil, effects), ChipCollector (chips are swallowed by the
    /// grinder and funnelled in) and ChipTow (the tractor's tether for a chip). Makes the slug and chip prefabs (Prefabs/Stardust/Cannon) and the two
    /// particle materials the effects draw with.
    /// </summary>
    static partial void ShipCannon(GameObject ship, InputActionAsset controls)
    {
        EnsureFolder(PrefabFolder + "/Cannon");
        Material beam = MakeBeamMaterial(); // unlit and additive: sparks, flashes, trails, the shockwave ring

        // The chip: a cube of rock the size of its Mass (ChipBody sizes it, squashes it and tints it for the matter it is made of).
        Material rock = LitMaterial("CannonChipRock", Color.white, null, null, 0.1f, 0.2f);
        var chip = new GameObject("Chip");
        chip.AddComponent<Rigidbody>();
        chip.AddComponent<SphereCollider>().radius = 0.5f;
        Prim(PrimitiveType.Cube, chip.transform, "Rock", Vector3.zero, Quaternion.identity, Vector3.one, rock);
        chip.AddComponent<ChipBody>();
        GameObject chipPrefab = SavePrefab(chip, "Cannon/Chip");

        // The slug: a hot elongated core (moving along +Z) with a short additive trail on its own child, so the trail can be left behind at the hit.
        Material core = LitMaterial("CannonSlugCore", new Color(1f, 0.85f, 0.6f), null, null, 0.2f, 0.6f, new Color(1f, 0.6f, 0.2f) * 6f);
        var slug = new GameObject("Slug");
        var slugScript = slug.AddComponent<CannonSlug>();
        GameObject slugCore = Prim(PrimitiveType.Sphere, slug.transform, "Core", Vector3.zero, Quaternion.identity, new Vector3(0.14f, 0.14f, 0.8f), core);
        slugCore.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var trailObject = new GameObject("Trail");
        trailObject.transform.SetParent(slug.transform, false);
        var trail = trailObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = beam;
        trail.time = 0.14f;
        trail.widthMultiplier = 0.2f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        var trailColour = new Gradient();
        trailColour.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.15f), 0.4f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
                            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = trailColour;
        trail.minVertexDistance = 0.3f;
        trail.alignment = LineAlignment.View;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        Set(slugScript, "core", p => p.objectReferenceValue = slugCore.transform);
        Set(slugScript, "trail", p => p.objectReferenceValue = trail);
        GameObject slugPrefab = SavePrefab(slug, "Cannon/Slug");

        MassCannon cannon = ship.AddComponent<MassCannon>();
        Set(cannon, "slugPrefab", p => p.objectReferenceValue = slugPrefab.GetComponent<CannonSlug>());
        Set(cannon, "chipPrefab", p => p.objectReferenceValue = chipPrefab.GetComponent<ChipBody>());
        Set(cannon, "softMaterial", p => p.objectReferenceValue = MakeSoftParticleMaterial());
        Set(cannon, "additiveMaterial", p => p.objectReferenceValue = beam);
        Set(cannon, "sphereMesh", p => p.objectReferenceValue = Resources.GetBuiltinResource<Mesh>("Sphere.fbx"));
        Set(cannon, "chargeWhine", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Electric_Motor_Run_Loop_v1.wav"));
        Set(cannon, "ventHiss", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Hydraulic_Hiss_v1.wav"));
        Set(cannon, "boom", p => p.objectReferenceValue = LoadArsenalClip("explosion_rocket2.wav"));
        Set(cannon, "clack", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));
        Set(cannon, "dryClick", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));
        Set(cannon, "impact", p => p.objectReferenceValue = LoadArsenalClip("explosion_rocket.wav"));

        ChipCollector collector = ship.AddComponent<ChipCollector>();
        Set(collector, "pickupClip", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));

        ChipTow tow = ship.AddComponent<ChipTow>();
        Set(tow, "controls", p => p.objectReferenceValue = controls);
        Set(tow, "beamMaterial", p => p.objectReferenceValue = beam);
    }

    /// <summary>An alpha-blended unlit particle material (URP's particle shader, blend set by hand as its inspector would): smoke and dust.</summary>
    static Material MakeSoftParticleMaterial()
    {
        string path = $"{PrefabFolder}/Materials/CannonSoft.mat";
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
    /// The Mass cannon's look. A squat breech block with a vent on each side, and a barrel (the part that slides back at the shot) poking out of
    /// its +Z face: four dark rings along it, each with a lit twin that CannonView switches on one after another as the shot charges, a see-through
    /// glow shell the heat of the charge tints, a muzzle brake, and the muzzle itself at its tip. The part's box is 1 x 1 x 1; the barrel reaches
    /// half a block past it.
    /// </summary>
    static partial void PartLookCannon(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.MassCannon) return;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z
        Material steel = m.ByKind[(int)def.Kind];
        Material lit = LitMaterial("CannonRingLit", new Color(1f, 0.7f, 0.3f), null, null, 0.2f, 0.8f, new Color(1f, 0.55f, 0.15f) * 3.5f);
        Material glow = GlassMaterial("CannonBarrelGlow", new Color(1f, 0.4f, 0.1f, 0.4f), new Color(1f, 0.35f, 0.05f) * 2f);

        // The breech: a block filling the back of the cell, with a dark cap and a collar where the barrel comes out.
        Prim(PrimitiveType.Cube, root, "Breech", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(0.94f, 0.94f, 0.62f), steel);
        Prim(PrimitiveType.Cube, root, "Breech cap", new Vector3(0f, 0f, -0.5f), Quaternion.identity, new Vector3(0.78f, 0.78f, 0.04f), m.Dark);
        Prim(PrimitiveType.Cylinder, root, "Collar", new Vector3(0f, 0f, 0.13f), alongZ, new Vector3(0.64f, 0.05f, 0.64f), m.Ring);

        // A vent on each side of the breech: a dark slot, with a marker that points the way the steam goes.
        Transform ventLeft = Vent(root, "Vent left", new Vector3(-0.47f, 0.18f, -0.28f), Quaternion.Euler(0f, -90f, 0f), m.Dark);
        Transform ventRight = Vent(root, "Vent right", new Vector3(0.47f, 0.18f, -0.28f), Quaternion.Euler(0f, 90f, 0f), m.Dark);

        // The barrel slides as one: tube, rings, glow and muzzle brake are its children.
        var barrel = new GameObject("Barrel").transform;
        barrel.SetParent(root, false);
        Prim(PrimitiveType.Cylinder, barrel, "Tube", new Vector3(0f, 0f, 0.575f), alongZ, new Vector3(0.4f, 0.475f, 0.4f), m.Ring);
        Prim(PrimitiveType.Cylinder, barrel, "Muzzle brake", new Vector3(0f, 0f, 1f), alongZ, new Vector3(0.52f, 0.06f, 0.52f), steel);
        Prim(PrimitiveType.Cylinder, barrel, "Muzzle bore", new Vector3(0f, 0f, 1.062f), alongZ, new Vector3(0.28f, 0.005f, 0.28f), m.Dark);

        float[] ringZ = { 0.25f, 0.45f, 0.65f, 0.85f };
        var litRings = new Transform[ringZ.Length];
        for (int i = 0; i < ringZ.Length; i++)
        {
            Prim(PrimitiveType.Cylinder, barrel, "Ring " + i, new Vector3(0f, 0f, ringZ[i]), alongZ, new Vector3(0.45f, 0.025f, 0.45f), m.Dark);
            // The lit ring is a pivot scaled along Z by CannonView, so it pops thick as it lights.
            var pivot = new GameObject("Lit ring " + i).transform;
            pivot.SetParent(barrel, false);
            pivot.localPosition = new Vector3(0f, 0f, ringZ[i]);
            GameObject disc = Prim(PrimitiveType.Cylinder, pivot, "Light", Vector3.zero, alongZ, new Vector3(0.5f, 0.035f, 0.5f), lit);
            disc.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pivot.gameObject.SetActive(false);
            litRings[i] = pivot;
        }
        // The heat glow shell is made by CannonView when the cannon first works (PartView would switch it on with the rest of the look).

        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(root, false);
        muzzle.localPosition = new Vector3(0f, 0f, 1.07f);

        CannonView cannonView = root.gameObject.AddComponent<CannonView>();
        Set(cannonView, "barrel", p => p.objectReferenceValue = barrel);
        Set(cannonView, "glowMaterial", p => p.objectReferenceValue = glow);
        Set(cannonView, "glowMesh", p => p.objectReferenceValue = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"));
        Set(cannonView, "muzzle", p => p.objectReferenceValue = muzzle);
        Set(cannonView, "litRings", p =>
        {
            p.arraySize = litRings.Length;
            for (int i = 0; i < litRings.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = litRings[i];
        });
        Set(cannonView, "vents", p =>
        {
            p.arraySize = 2;
            p.GetArrayElementAtIndex(0).objectReferenceValue = ventLeft;
            p.GetArrayElementAtIndex(1).objectReferenceValue = ventRight;
        });
    }

    static Transform Vent(Transform root, string name, Vector3 position, Quaternion facing, Material dark)
    {
        var vent = new GameObject(name).transform; // its +Z is the way the steam goes
        vent.SetParent(root, false);
        vent.SetLocalPositionAndRotation(position, facing);
        Prim(PrimitiveType.Cube, vent, "Slot", new Vector3(0f, 0f, -0.01f), Quaternion.identity, new Vector3(0.22f, 0.06f, 0.04f), dark);
        return vent;
    }
}
