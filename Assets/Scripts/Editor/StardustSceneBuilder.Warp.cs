using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// The Warp Drive: a near-black housing with four glowing green coil rings round it, a green core in its front face, and red spark nodes on
    /// its corners (where WarpFx's lightning seems to jump from). The warp itself (WarpDrive, WarpFx) is added to ships at run time.
    /// </summary>
    static partial void PartLookWarp(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.WarpDrive) return;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z
        Vector3 size = new Vector3(def.Size.X, def.Size.Y, def.Size.Z);
        float s = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
        Color green = new Color(0.3f, 1f, 0.45f);
        Material coil = LitMaterial("PartWarpCoil", green, null, null, 0.3f, 0.85f, green * 2.4f);
        Material spark = LitMaterial("PartWarpSpark", new Color(0.85f, 0.08f, 0.06f), null, null, 0.2f, 0.8f, new Color(1f, 0.055f, 0.03f) * 2.2f);

        Prim(PrimitiveType.Cube, root, "Housing", Vector3.zero, Quaternion.identity, size * 0.9f, m.ByKind[(int)def.Kind]);
        for (int i = 0; i < 4; i++)
        {
            float z = (-0.33f + 0.22f * i) * size.z;
            Prim(PrimitiveType.Cylinder, root, "Coil", new Vector3(0f, 0f, z), alongZ, new Vector3(size.x * 1.04f, 0.035f * s, size.y * 1.04f), coil);
        }
        Prim(PrimitiveType.Cylinder, root, "Collar", new Vector3(0f, 0f, 0.45f * size.z), alongZ, new Vector3(size.x * 0.66f, 0.03f * s, size.y * 0.66f), m.Dark);
        GameObject core = Prim(PrimitiveType.Sphere, root, "Core", new Vector3(0f, 0f, 0.47f * size.z), Quaternion.identity, new Vector3(size.x * 0.42f, size.y * 0.42f, size.z * 0.16f), coil);
        core.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    Prim(PrimitiveType.Sphere, root, "Spark node", new Vector3(x * 0.45f * size.x, y * 0.45f * size.y, z * 0.45f * size.z), Quaternion.identity, Vector3.one * 0.12f * s, spark);
    }
}
