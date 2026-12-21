using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a derelict's look in code from primitives: a dark, battered ship (long freighter with loose containers, a mining barge with a broken drill
/// arm, a survey ship with a ring, a dome and a bent dish), every piece a few degrees off true and dull, with one failing lamp (a point light,
/// flickered by Derelict). The materials copy RuntimeMaterials.Lit (the engine's default primitive material doesn't draw in a URP build), once per colour.
/// The wreck faces +Z, about 25 to 35 m long. Colliders are the primitives' own, on a kinematic root.
/// </summary>
public static class DerelictVisuals
{
    static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    static Material baseMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { materials.Clear(); baseMaterial = null; }

    static readonly Color Hull = new Color(0.17f, 0.18f, 0.2f), HullDark = new Color(0.09f, 0.095f, 0.11f), Rust = new Color(0.27f, 0.15f, 0.09f),
                          Orange = new Color(0.36f, 0.2f, 0.07f), Teal = new Color(0.1f, 0.24f, 0.26f), Crate = new Color(0.2f, 0.22f, 0.16f);

    /// <summary>Builds the wreck's pieces under Root and returns its flickering light.</summary>
    public static Light Build(DerelictKind kind, ulong seed, Transform root)
    {
        var rng = new System.Random((int)(seed & 0x7FFFFFFF));
        switch (kind)
        {
            case DerelictKind.Freighter: Freighter(root, rng); break;
            case DerelictKind.MiningBarge: Barge(root, rng); break;
            default: Survey(root, rng); break;
        }
        var lamp = new GameObject("Failing lamp");
        lamp.transform.SetParent(root, false);
        lamp.transform.localPosition = kind == DerelictKind.SurveyShip ? new Vector3(0f, 6f, 4f) : new Vector3(0f, 5.5f, 12f);
        var light = lamp.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.28f);
        light.range = 42f;
        light.intensity = 3.5f;
        light.shadows = LightShadows.None;
        return light;
    }


    // ------------------------------------------------------------------ the three wrecks

    static void Freighter(Transform root, System.Random rng)
    {
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(8f, 7f, 28f), Vector3.zero, Hull);
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0.8f, 17f), new Vector3(5.5f, 4.5f, 7f), Jitter(rng, 4f), HullDark);      // the bridge
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 1.9f, 17.2f), new Vector3(4.4f, 0.6f, 4.2f), Vector3.zero, new Color(0.04f, 0.07f, 0.09f)); // dead windows
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0f, -17f), new Vector3(9.5f, 8.5f, 7f), Jitter(rng, 3f), Rust);          // the engine block
        for (int i = 0; i < 3; i++)
            Piece(root, PrimitiveType.Cylinder, new Vector3((i - 1) * 3f, (i == 1 ? 1.2f : -1f), -21.5f), new Vector3(2.3f, 1.4f, 2.3f), new Vector3(90f, 0f, 0f), HullDark);
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 3; i++)
            {
                bool loose = rng.NextDouble() < 0.35; // a container that has come adrift
                Vector3 at = new Vector3(side * 6.3f, -0.5f, -7f + i * 7f);
                if (loose) at += new Vector3(side * (1f + (float)rng.NextDouble() * 2f), (float)rng.NextDouble() * 2f - 1f, 0f);
                Piece(root, PrimitiveType.Cube, at, new Vector3(4.4f, 5f, 6f), loose ? Jitter(rng, 12f) : Vector3.zero, i % 2 == 0 ? Crate : Orange);
            }
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 4.2f, -2f), new Vector3(2.5f, 1.2f, 9f), Jitter(rng, 8f), HullDark);     // a torn spine
        Piece(root, PrimitiveType.Cylinder, new Vector3(2f, 7.5f, 5f), new Vector3(0.25f, 3.5f, 0.25f), Jitter(rng, 25f), HullDark); // a bent antenna
    }

    static void Barge(Transform root, System.Random rng)
    {
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0f, -2f), new Vector3(13f, 4.5f, 18f), Vector3.zero, Hull);
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 3.4f, -7f), new Vector3(6f, 3.5f, 5f), Jitter(rng, 3f), Orange);        // the cab
        Piece(root, PrimitiveType.Cube, new Vector3(-5.5f, 2.8f, 2f), new Vector3(3f, 2f, 9f), Jitter(rng, 5f), Rust);         // ore hoppers
        Piece(root, PrimitiveType.Cube, new Vector3(5.5f, 2.8f, 2f), new Vector3(3f, 2f, 9f), Jitter(rng, 5f), Rust);
        Piece(root, PrimitiveType.Cylinder, new Vector3(0f, -0.5f, 14f), new Vector3(2.2f, 7f, 2.2f), new Vector3(90f + (float)rng.NextDouble() * 12f, 0f, 0f), HullDark); // the drill arm
        Piece(root, PrimitiveType.Sphere, new Vector3(0.6f, -0.8f, 21.5f), new Vector3(3.2f, 3.2f, 3.2f), Vector3.zero, new Color(0.12f, 0.12f, 0.13f)); // its broken head
        for (int side = -1; side <= 1; side += 2)
            Piece(root, PrimitiveType.Cube, new Vector3(side * 6.8f, -2.2f, 8f), new Vector3(0.7f, 0.7f, 10f), Jitter(rng, 10f), HullDark);          // gantry rails
        Piece(root, PrimitiveType.Cube, new Vector3(0f, -1.5f, -12.5f), new Vector3(7f, 3f, 3f), Vector3.zero, Rust);                                // the thruster pack
    }

    static void Survey(Transform root, System.Random rng)
    {
        Piece(root, PrimitiveType.Sphere, Vector3.zero, new Vector3(10f, 8f, 10f), Vector3.zero, Hull);                              // the dome
        Piece(root, PrimitiveType.Cylinder, Vector3.zero, new Vector3(22f, 0.35f, 22f), Jitter(rng, 4f), Teal);                       // the ring
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0f, -9f), new Vector3(4f, 3.5f, 8f), Vector3.zero, HullDark);                 // the engine boom
        Piece(root, PrimitiveType.Cylinder, new Vector3(0f, 6f, 1f), new Vector3(0.4f, 3f, 0.4f), Jitter(rng, 8f), HullDark);         // the dish's mast
        Piece(root, PrimitiveType.Sphere, new Vector3(0.8f, 9.4f, 1.6f), new Vector3(6f, 1.2f, 6f), new Vector3(24f, 0f, 38f), Teal); // the dish, bent
        Piece(root, PrimitiveType.Cube, new Vector3(0f, 0f, 8.5f), new Vector3(2.2f, 2.2f, 7f), Vector3.zero, Orange);                // the sensor nose
    }

    // ------------------------------------------------------------------ helpers

    static Vector3 Jitter(System.Random rng, float degrees) =>
        new Vector3(((float)rng.NextDouble() - 0.5f) * 2f * degrees, ((float)rng.NextDouble() - 0.5f) * 2f * degrees, ((float)rng.NextDouble() - 0.5f) * 2f * degrees);

    static void Piece(Transform root, PrimitiveType type, Vector3 position, Vector3 scale, Vector3 euler, Color colour)
    {
        GameObject piece = RuntimeMaterials.Primitive(type);
        if (baseMaterial == null) baseMaterial = piece.GetComponent<Renderer>().sharedMaterial;
        piece.name = type.ToString();
        piece.transform.SetParent(root, false);
        piece.transform.localPosition = position;
        piece.transform.localRotation = Quaternion.Euler(euler);
        piece.transform.localScale = scale;
        piece.GetComponent<Renderer>().sharedMaterial = MaterialOf(colour);
    }

    static Material MaterialOf(Color colour)
    {
        if (materials.TryGetValue(colour, out Material known) && known != null) return known;
        var m = new Material(baseMaterial) { name = "Derelict " + colour };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
        if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.4f);
        materials[colour] = m;
        return m;
    }
}
