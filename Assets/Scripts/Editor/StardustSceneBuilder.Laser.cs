using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// The Laser cutter tool on the ship (the beams, the planes, the sparks and the sounds are all made by the component at run time):
    /// the additive material the tractor beam uses, and the project's own industrial sounds. The beam hums on the electrical loop (pitched up
    /// as it strengthens), whines on the motor loop pitched high, and crackles on the blowtorch loop; a split clunks and hisses.
    /// </summary>
    static partial void ShipLaser(GameObject ship, InputActionAsset controls)
    {
        LaserCutter laser = ship.AddComponent<LaserCutter>();
        Set(laser, "glowMaterial", p => p.objectReferenceValue = MakeBeamMaterial());
        Set(laser, "humLoop", p => p.objectReferenceValue = LoadClip("Ambience/Electrical_Hum_Loop_v1.wav"));
        Set(laser, "whineLoop", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Electric_Motor_Run_Loop_v1.wav"));
        Set(laser, "crackleLoop", p => p.objectReferenceValue = LoadClip("Tools&Crafting/Blowtorch_Flame_Loop_v1.wav"));
        Set(laser, "splitClip", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Gear_Click_Heavy_v1.wav"));
        Set(laser, "splitHiss", p => p.objectReferenceValue = LoadClip("Mechanisms&Machinery/Hydraulic_Hiss_v1.wav"));
        Set(laser, "stopClip", p => p.objectReferenceValue = LoadClip("UI/UI_Error_v1.wav"));
        Set(laser, "lineUpClip", p => p.objectReferenceValue = LoadClip("UI/UI_Open.wav"));
    }

    /// <summary>
    /// The Laser cutter's look: a dark housing, a long barrel along +Z that ends in a hot lens at the front face (where the beam starts), and
    /// two cooling fins on its sides.
    /// </summary>
    static partial void PartLookLaser(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        if (def.Kind != PartKind.LaserCutter) return;
        drawn = true;
        Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder primitive stands along Y: this lays it along Z
        Material lens = LitMaterial("PartLaserLens", new Color(1f, 0.55f, 0.6f), null, null, 0.1f, 0.95f, new Color(1f, 0.15f, 0.25f) * 2.2f);

        Prim(PrimitiveType.Cube, root, "Body", Vector3.zero, Quaternion.identity, new Vector3(def.Size.X, def.Size.Y, def.Size.Z), m.ByKind[(int)def.Kind]);
        // The barrel, with a ring where it comes out of the housing, and the lens flush with the front face.
        Prim(PrimitiveType.Cylinder, root, "Barrel", new Vector3(0f, 0f, 0.3f), alongZ, new Vector3(0.46f, 0.18f, 0.46f), m.Dark);
        Prim(PrimitiveType.Cylinder, root, "Barrel ring", new Vector3(0f, 0f, 0.18f), alongZ, new Vector3(0.62f, 0.03f, 0.62f), m.Ring);
        Prim(PrimitiveType.Sphere, root, "Lens", new Vector3(0f, 0f, 0.49f), Quaternion.identity, new Vector3(0.3f, 0.3f, 0.1f), lens);
        // Cooling fins down both sides.
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 3; i++)
                Prim(PrimitiveType.Cube, root, "Fin", new Vector3(side * 0.5f, 0f, -0.3f + i * 0.2f), Quaternion.identity, new Vector3(0.06f, 0.7f, 0.07f), m.Dark);
    }
}
