using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// The Shield generator's look for Original part models: a textured block with a lens on each face. The lenses' light is the view's flame: it shows while
    /// the shield is up (ShipFlare). Its new look is Blender/parts_shield.py's.
    /// </summary>
    static void PartLookShield(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.ShieldGenerator) return;
        drawn = true;
        Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, Vector3.one * 2.6f, m.ByKind[(int)def.Kind]);
        var flame = new GameObject("Glow").transform;
        flame.SetParent(root, false);
        Material light = LitMaterial("PartShieldGlow", new Color(0.2f, 0.55f, 0.75f), null, null, 0f, 0.8f, new Color(0.25f, 0.75f, 1f) * 2.2f);
        foreach (Vector3 d in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
        {
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, d);
            Prim(PrimitiveType.Cylinder, root, "Collar", d * 1.33f, turn, new Vector3(1.7f, 0.09f, 1.7f), m.Ring);
            Prim(PrimitiveType.Cylinder, root, "Lens", d * 1.36f, turn, new Vector3(1.3f, 0.09f, 1.3f), m.Dark);
            GameObject lens = Prim(PrimitiveType.Cylinder, flame, "Light", d * 1.4f, turn, new Vector3(1.1f, 0.08f, 1.1f), light);
            lens.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Set(view, "flame", p => p.objectReferenceValue = flame);
        Set(view, "flameEvenly", p => p.boolValue = true);
        Set(view, "flameFrom", p => p.floatValue = 0.95f);
    }
}
