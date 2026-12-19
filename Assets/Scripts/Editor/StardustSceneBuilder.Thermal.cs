using UnityEngine;

public static partial class StardustSceneBuilder
{
    /// <summary>HeatGenerators on a ship (the player's or a fleet vessel's): runs the heaters.</summary>
    static void AddHeatGenerators(GameObject ship)
    {
        if (ship.GetComponent<HeatGenerators>() == null) ship.AddComponent<HeatGenerators>();
        if (ship.GetComponent<ShipScoops>() == null) ship.AddComponent<ShipScoops>();
    }

    /// <summary>
    /// The Thermal generator: a box with cooling fins on both sides and a copper cap. The Combustion heater: a box with a short chimney along +Z and a glowing
    /// ring. The Radioisotope heater: a dark box with two shield bands and a yellow disc on its face.
    /// </summary>
    static void PartLookThermalBody(PartDef def, Transform root, PartMaterials m, ref bool drawn)
    {
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        Material body = m.ByKind[(int)def.Kind];
        if (def.Kind == PartKind.ThermalGenerator)
        {
            Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(0.7f, 0.9f, 0.9f), body);
            for (int i = 0; i < 4; i++)
            {
                float y = -0.33f + i * 0.22f;
                Prim(PrimitiveType.Cube, root, "Fin", new Vector3(0.42f, y, 0f), Quaternion.identity, new Vector3(0.16f, 0.06f, 0.95f), m.Ring);
                Prim(PrimitiveType.Cube, root, "Fin", new Vector3(-0.42f, y, 0f), Quaternion.identity, new Vector3(0.16f, 0.06f, 0.95f), m.Ring);
            }
            Prim(PrimitiveType.Cylinder, root, "Cap", new Vector3(0f, 0f, 0.46f), alongZ, new Vector3(0.5f, 0.03f, 0.5f), m.Lens);
        }
        else if (def.Kind == PartKind.CombustionHeater)
        {
            Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0f, -0.1f), Quaternion.identity, new Vector3(0.92f, 0.92f, 0.7f), body);
            Prim(PrimitiveType.Cylinder, root, "Chimney", new Vector3(0f, 0f, 0.3f), alongZ, new Vector3(0.4f, 0.15f, 0.4f), m.Dark);
            Prim(PrimitiveType.Cylinder, root, "Glow", new Vector3(0f, 0f, 0.46f), alongZ, new Vector3(0.5f, 0.02f, 0.5f), m.Lens);
        }
        else
        {
            Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(0.9f, 0.9f, 0.9f), body);
            Prim(PrimitiveType.Cube, root, "Band", new Vector3(0f, 0f, -0.25f), Quaternion.identity, new Vector3(0.98f, 0.98f, 0.12f), m.Dark);
            Prim(PrimitiveType.Cube, root, "Band", new Vector3(0f, 0f, 0.05f), Quaternion.identity, new Vector3(0.98f, 0.98f, 0.12f), m.Dark);
            Prim(PrimitiveType.Cylinder, root, "Disc", new Vector3(0f, 0f, 0.46f), alongZ, new Vector3(0.45f, 0.02f, 0.45f), m.Lens);
        }
    }
}
