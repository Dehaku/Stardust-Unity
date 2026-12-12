using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>The Ooze beam's work on every ship (it draws its own beam at run time).</summary>
    static partial void ShipOoze(GameObject ship, InputActionAsset controls)
    {
        if (ship.GetComponent<OozeBeam>() == null) ship.AddComponent<OozeBeam>();
    }

    /// <summary>
    /// The Ooze beam: a squat green housing with a glass bulb of glowing goo on its +Z face inside a dark collar, and coils round the neck. The
    /// beam leaves from the Emitter at the bulb's tip.
    /// </summary>
    static partial void PartLookOoze(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.OozeBeam) return;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z
        Material housing = m.ByKind[(int)def.Kind];
        Material goo = LitMaterial("OozeBulb", new Color(0.4f, 1f, 0.5f), null, null, 0.1f, 0.95f, new Color(0.25f, 1f, 0.35f) * 1.8f);

        Prim(PrimitiveType.Cube, root, "Housing", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(0.94f, 0.94f, 0.6f), housing);
        Prim(PrimitiveType.Cube, root, "Back plate", new Vector3(0f, 0f, -0.5f), Quaternion.identity, new Vector3(0.78f, 0.78f, 0.04f), m.Dark);
        Prim(PrimitiveType.Cylinder, root, "Neck", new Vector3(0f, 0f, 0.18f), alongZ, new Vector3(0.5f, 0.1f, 0.5f), m.Dark);
        for (int k = 0; k < 3; k++)
            Prim(PrimitiveType.Cylinder, root, "Coil", new Vector3(0f, 0f, 0.12f + 0.07f * k), alongZ, new Vector3(0.6f, 0.015f, 0.6f), m.Ring);
        Prim(PrimitiveType.Cylinder, root, "Collar", new Vector3(0f, 0f, 0.32f), alongZ, new Vector3(0.72f, 0.04f, 0.72f), m.Dark);
        GameObject bulb = Prim(PrimitiveType.Sphere, root, "Bulb", new Vector3(0f, 0f, 0.38f), Quaternion.identity, new Vector3(0.5f, 0.5f, 0.42f), goo);
        bulb.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var emitter = new GameObject("Emitter").transform; // the beam leaves here along +Z
        emitter.SetParent(root, false);
        emitter.localPosition = new Vector3(0f, 0f, 0.6f);
        Set(view, "emitter", p => p.objectReferenceValue = emitter);
    }
}
