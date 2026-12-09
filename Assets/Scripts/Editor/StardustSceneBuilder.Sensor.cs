using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>The Sensor Array's reading on the player's ship (any ship the player flies: the part makes it work, see ShipAssembly).</summary>
    static void AddSensorArray(GameObject ship)
    {
        if (ship.GetComponent<SensorArray>() == null) ship.AddComponent<SensorArray>();
    }

    /// <summary>The Sensor Array's look: a small box with a mast, a flat dish facing +Z and a lens in its middle.</summary>
    static void PartLookSensorBody(PartDef def, Transform root, PartMaterials m, ref bool drawn)
    {
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0f, -0.2f), Quaternion.identity, new Vector3(0.8f, 0.8f, 0.5f), m.ByKind[(int)def.Kind]);
        Prim(PrimitiveType.Cylinder, root, "Mast", new Vector3(0f, 0f, 0.15f), alongZ, new Vector3(0.1f, 0.1f, 0.1f), m.Dark);
        Prim(PrimitiveType.Sphere, root, "Dish", new Vector3(0f, 0f, 0.36f), Quaternion.identity, new Vector3(0.7f, 0.7f, 0.12f), m.Ring);
        Prim(PrimitiveType.Sphere, root, "Lens", new Vector3(0f, 0f, 0.44f), Quaternion.identity, new Vector3(0.14f, 0.14f, 0.1f), m.Lens);
    }
}
