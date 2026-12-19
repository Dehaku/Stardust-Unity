using UnityEditor;
using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// The Specialized producers: a body in the producer's own colour (the part's material) with a dark band round its middle, a ring on
    /// each of two faces and a glowing core in the colour of the material it makes, which the part view shows while it works (the view's
    /// flame, grown evenly, driven by ShipProducers). Built from primitives, so no model file is needed.
    /// </summary>
    static void PartLookProducers(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (!SpecializedProducers.Is(def.Kind)) return;
        drawn = true;
        Color glow = ProducerGlow(def.Kind);
        Material core = LitMaterial("PartProducerCore" + def.Kind, glow, null, null, 0.1f, 0.9f, glow * 1.6f);
        Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(0.9f, 0.9f, 0.9f), m.ByKind[(int)def.Kind]);
        Prim(PrimitiveType.Cube, root, "Band", Vector3.zero, Quaternion.identity, new Vector3(1f, 0.3f, 1f), m.Dark);
        Prim(PrimitiveType.Cylinder, root, "Ring front", new Vector3(0f, 0f, 0.46f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.6f, 0.02f, 0.6f), m.Ring);
        Prim(PrimitiveType.Cylinder, root, "Ring back", new Vector3(0f, 0f, -0.46f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.6f, 0.02f, 0.6f), m.Ring);
        var flame = new GameObject("Glow").transform; // grown evenly while it works
        flame.SetParent(root, false);
        Prim(PrimitiveType.Sphere, flame, "Core", new Vector3(0f, 0f, 0.5f), Quaternion.identity, new Vector3(0.34f, 0.34f, 0.12f), core);
        Prim(PrimitiveType.Sphere, flame, "Core back", new Vector3(0f, 0f, -0.5f), Quaternion.identity, new Vector3(0.34f, 0.34f, 0.12f), core);
        Set(view, "flame", p => p.objectReferenceValue = flame);
        Set(view, "flameEvenly", p => p.boolValue = true);
    }

    static Color ProducerGlow(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.GravititeProducer: return new Color(0.5f, 0.4f, 1f);
            case PartKind.Helium3Producer: return new Color(1f, 0.8f, 0.3f);
            case PartKind.CryoniteProducer: return new Color(0.5f, 0.9f, 1f);
            default: return new Color(1f, 0.55f, 0.9f);
        }
    }
}
