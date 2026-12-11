using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>The Mining Drill's work on the player's ship (every ship with drills gets one: see AddDrillWork).</summary>
    static partial void ShipDrill(GameObject ship, InputActionAsset controls) { AddDrillWork(ship); AddSensorArray(ship); AddHeatGenerators(ship); }

    /// <summary>DrillWork on a ship (the player's or a fleet vessel's): the grinder's motor and bite sounds, quieter.</summary>
    static void AddDrillWork(GameObject ship)
    {
        if (ship.GetComponent<DrillWork>() != null) return;
        DrillWork drill = ship.AddComponent<DrillWork>();
        if (ship.GetComponent<DrillDampener>() == null) ship.AddComponent<DrillDampener>();
        Set(drill, "loop", p => p.objectReferenceValue = LoadClip("Tools&Crafting/Jackhammer_Concrete_Loop_v1.wav"));
        Set(drill, "bite", p => p.objectReferenceValue = LoadClip("Tools&Crafting/Angle_Grinder_Cut_Metal_v1.wav"));
    }

    /// <summary>
    /// The Drill: a housing with a bit along +Z (a cone on a short shaft that DrillView spins) and a glow ring round its tip. The Transport bay:
    /// a boxy bay with a dark launch hatch on its front face and two small guide rails.
    /// </summary>
    static partial void PartLookDrill(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
        Vector3 size = new Vector3(def.Size.X, def.Size.Y, def.Size.Z);
        if (def.Kind == PartKind.Drill)
        {
            drawn = true;
            Material glowMat = LitMaterial("PartDrillGlow", new Color(1f, 0.6f, 0.2f), null, null, 0.1f, 0.4f, new Color(1f, 0.45f, 0.1f) * 0.1f);
            Prim(PrimitiveType.Cube, root, "Body", new Vector3(0f, 0f, -0.15f), Quaternion.identity, new Vector3(size.x * 0.9f, size.y * 0.9f, size.z * 0.7f), m.ByKind[(int)def.Kind]);
            Prim(PrimitiveType.Cylinder, root, "Collar", new Vector3(0f, 0f, 0.22f), alongZ, new Vector3(0.62f, 0.04f, 0.62f), m.Ring);
            var bit = new GameObject("Bit").transform;
            bit.SetParent(root, false);
            bit.localPosition = new Vector3(0f, 0f, 0.26f);
            Prim(PrimitiveType.Cylinder, bit, "Shaft", new Vector3(0f, 0f, 0.07f), alongZ, new Vector3(0.22f, 0.07f, 0.22f), m.Dark);
            GameObject tip = Prim(PrimitiveType.Cylinder, bit, "Tip", new Vector3(0.05f, 0f, 0.2f), alongZ, new Vector3(0.14f, 0.1f, 0.14f), m.Ring); // off the axis so the spin shows
            tip.transform.localScale = new Vector3(0.14f, 0.1f, 0.14f);
            Prim(PrimitiveType.Cube, bit, "Blade", new Vector3(0f, 0f, 0.14f), Quaternion.identity, new Vector3(0.5f, 0.07f, 0.1f), m.Ring);
            GameObject glow = Prim(PrimitiveType.Cylinder, root, "Glow", new Vector3(0f, 0f, 0.5f), alongZ, new Vector3(0.7f, 0.03f, 0.7f), glowMat);
            glow.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glow.GetComponent<MeshRenderer>().enabled = false;
            // The dampener's field: a faint dome ahead of the face (3 m at tier 1), shown while it acts on a body.
            GameObject dome = Prim(PrimitiveType.Sphere, root, "Field", new Vector3(0f, 0f, 0.5f), Quaternion.identity, new Vector3(3f, 3f, 6f), MakeBeamMaterial());
            dome.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dome.GetComponent<MeshRenderer>().enabled = false;
            DrillView dv = root.gameObject.AddComponent<DrillView>();
            Set(dv, "field", p => p.objectReferenceValue = dome.GetComponent<MeshRenderer>());
            Set(dv, "bit", p => p.objectReferenceValue = bit);
            Set(dv, "glow", p => p.objectReferenceValue = glow.GetComponent<MeshRenderer>());
        }
        else if (def.Kind == PartKind.SensorArray) PartLookSensorBody(def, root, m, ref drawn);
        else if (def.Kind == PartKind.ThermalGenerator || def.Kind == PartKind.CombustionHeater || def.Kind == PartKind.RadioisotopeHeater) PartLookThermalBody(def, root, m, ref drawn);
        else if (def.Kind == PartKind.TransportBay)
        {
            drawn = true;
            Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, size * 0.96f, m.ByKind[(int)def.Kind]);
            Prim(PrimitiveType.Cube, root, "Hatch", new Vector3(0f, 0f, 0.48f), Quaternion.identity, new Vector3(0.6f, 0.6f, 0.06f), m.Dark);
            Prim(PrimitiveType.Cube, root, "Rail", new Vector3(0.32f, 0f, 0.4f), Quaternion.identity, new Vector3(0.06f, 0.5f, 0.2f), m.Ring);
            Prim(PrimitiveType.Cube, root, "Rail", new Vector3(-0.32f, 0f, 0.4f), Quaternion.identity, new Vector3(0.06f, 0.5f, 0.2f), m.Ring);
            Prim(PrimitiveType.Sphere, root, "Light", new Vector3(0f, 0.36f, 0.5f), Quaternion.identity, new Vector3(0.1f, 0.1f, 0.06f), m.Lens);
        }
    }
}
