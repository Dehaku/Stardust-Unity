using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static partial class StardustSceneBuilder
{
    /// <summary>The cargo bays' doors (K) and the mooring clamps (L, with their guide beams), one component each for every bay and clamp on the ship.</summary>
    static partial void ShipCargo(GameObject ship, InputActionAsset controls)
    {
        CargoBays bays = ship.AddComponent<CargoBays>();
        Set(bays, "controls", p => p.objectReferenceValue = controls);
        // The doors take as long as these sounds to open and close.
        Set(bays, "openSound", p => p.objectReferenceValue = LoadClip("Doors/Heavy_Steel_Door_Open_v1.wav"));
        Set(bays, "closeSound", p => p.objectReferenceValue = LoadClip("Doors/Heavy_Steel_Door_Close_v2.wav"));
        MooringClamps clamps = ship.AddComponent<MooringClamps>();
        Set(clamps, "controls", p => p.objectReferenceValue = controls);
        Set(clamps, "beamMaterial", p => p.objectReferenceValue = MakeBeamMaterial()); // the guide beams: the tractor beam's unlit additive look, tinted by the line
    }

    /// <summary>The cargo panel: bay doors and what is welded inside, clamps and what they hold. Bottom right, above the Builders panel; shown only with a bay or clamp.</summary>
    static partial void HudCargo(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Cargo bays", canvas, new Vector2(1f, 0f), new Vector2(-32f, 288f), new Vector2(400f, 104f));
        TMP_Text text = Text("Cargo bays text", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(370f, 88f));
        text.lineSpacing = -5f;
        hud.FindProperty("bayPanel").objectReferenceValue = panel;
        hud.FindProperty("bayText").objectReferenceValue = text;
        avoidPanels.Add(panel);
        panel.gameObject.SetActive(false); // the HUD shows it when the ship has a cargo bay or a mooring clamp
    }

    /// <summary>
    /// Draws the cargo bay, the mooring clamp and the reinforced hull. The bay is six slabs, never a solid cube, each with its own
    /// collider so the inside is empty; the door wall is two halves under a CargoDoorView that CargoBays opens and closes. The clamp and
    /// the hull keep the default cube and add detail to it.
    /// </summary>
    static partial void PartLookCargo(PartDef def, Transform root, PartView view, PartMaterials m, ref bool drawn)
    {
        switch (def.Kind)
        {
            case PartKind.CargoBay:
                DrawCargoBay(def, root, m);
                drawn = true;
                break;
            case PartKind.MooringClamp:
            {
                // Two jaws with hooked tips on the +Z face, on a dark base plate with a ram between them.
                Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
                Prim(PrimitiveType.Cube, root, "Base plate", new Vector3(0f, 0f, 0.52f), Quaternion.identity, new Vector3(0.86f, 0.86f, 0.06f), m.Dark);
                Prim(PrimitiveType.Cylinder, root, "Ram", new Vector3(0f, 0f, 0.62f), alongZ, new Vector3(0.2f, 0.1f, 0.2f), m.Ring);
                foreach (float side in new[] { -1f, 1f })
                {
                    Prim(PrimitiveType.Cube, root, "Jaw", new Vector3(side * 0.32f, 0f, 0.7f), Quaternion.identity, new Vector3(0.14f, 0.7f, 0.3f), m.Terminal);
                    Prim(PrimitiveType.Cube, root, "Jaw tip", new Vector3(side * 0.22f, 0f, 0.86f), Quaternion.identity, new Vector3(0.2f, 0.7f, 0.08f), m.Terminal);
                }
                break;
            }
            case PartKind.DockingArm:
            {
                // A square collar on the +Z face with a short guide post and a ring round it: two arms meet collar to collar.
                Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);
                Prim(PrimitiveType.Cube, root, "Collar", new Vector3(0f, 0f, 0.44f), Quaternion.identity, new Vector3(0.92f, 0.92f, 0.12f), m.Dark);
                Prim(PrimitiveType.Cylinder, root, "Ring", new Vector3(0f, 0f, 0.52f), alongZ, new Vector3(0.7f, 0.03f, 0.7f), m.Ring);
                Prim(PrimitiveType.Cylinder, root, "Post", new Vector3(0f, 0f, 0.6f), alongZ, new Vector3(0.18f, 0.08f, 0.18f), m.Terminal);
                break;
            }
            case PartKind.ReinforcedHull:
            {
                // Darker plates on all six faces and a bolt in each corner.
                Int3[] faces = { Int3.Right, -Int3.Right, Int3.Up, -Int3.Up, Int3.Forward, -Int3.Forward };
                foreach (Int3 f in faces)
                {
                    Vector3 n = new Vector3(f.X, f.Y, f.Z);
                    Vector3 plate = new Vector3(f.X != 0 ? 0.03f : 0.76f, f.Y != 0 ? 0.03f : 0.76f, f.Z != 0 ? 0.03f : 0.76f);
                    Prim(PrimitiveType.Cube, root, "Plate", n * 0.505f, Quaternion.identity, plate, m.Dark);
                }
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    Prim(PrimitiveType.Cube, root, "Bolt", corner * 0.45f, Quaternion.identity, Vector3.one * 0.14f, m.Ring);
                }
                break;
            }
        }
    }

    /// <summary>One wall of the cargo bay: a slab with its own box collider (the prefab's solid root collider is removed).</summary>
    static void Wall(Transform root, string name, Vector3 position, Vector3 size, Material material)
    {
        GameObject wall = Prim(PrimitiveType.Cube, root, name, position, Quaternion.identity, size, material);
        wall.AddComponent<BoxCollider>(); // a unit box, scaled with the slab
    }

    static void DrawCargoBay(PartDef def, Transform root, PartMaterials m)
    {
        Object.DestroyImmediate(root.GetComponent<BoxCollider>());
        Material shell = m.ByKind[(int)PartKind.CargoBay];
        float w = def.Size.X, h = def.Size.Y, d = def.Size.Z;
        float iw = w - 2f, ih = h - 2f;

        // Five fixed walls, a cell thick, touching but not overlapping: the back, then the sides and the top and bottom (which stop at the
        // back wall and run out to the door's face).
        Wall(root, "Wall back", new Vector3(0f, 0f, -(d - 1f) / 2f), new Vector3(w, h, 1f), shell);
        Wall(root, "Wall left", new Vector3(-(w - 1f) / 2f, 0f, 0.5f), new Vector3(1f, h, d - 1f), shell);
        Wall(root, "Wall right", new Vector3((w - 1f) / 2f, 0f, 0.5f), new Vector3(1f, h, d - 1f), shell);
        Wall(root, "Wall top", new Vector3(0f, (h - 1f) / 2f, 0.5f), new Vector3(iw, 1f, d - 1f), shell);
        Wall(root, "Wall bottom", new Vector3(0f, -(h - 1f) / 2f, 0.5f), new Vector3(iw, 1f, d - 1f), shell);
        Prim(PrimitiveType.Cube, root, "Back lining", new Vector3(0f, 0f, -(d - 1f) / 2f + 0.51f), Quaternion.identity, new Vector3(iw, ih, 0.02f), m.Dark);

        // A yellow frame round the doorway, on the face of the walls.
        float face = d / 2f + 0.02f;
        Prim(PrimitiveType.Cube, root, "Frame top", new Vector3(0f, ih / 2f + 0.1f, face), Quaternion.identity, new Vector3(iw + 0.4f, 0.2f, 0.04f), m.Terminal);
        Prim(PrimitiveType.Cube, root, "Frame bottom", new Vector3(0f, -ih / 2f - 0.1f, face), Quaternion.identity, new Vector3(iw + 0.4f, 0.2f, 0.04f), m.Terminal);
        Prim(PrimitiveType.Cube, root, "Frame left", new Vector3(-iw / 2f - 0.1f, 0f, face), Quaternion.identity, new Vector3(0.2f, ih, 0.04f), m.Terminal);
        Prim(PrimitiveType.Cube, root, "Frame right", new Vector3(iw / 2f + 0.1f, 0f, face), Quaternion.identity, new Vector3(0.2f, ih, 0.04f), m.Terminal);

        // The door: two halves, each a pivot at its outer edge that shrinks toward the wall when the door opens, and the collider that
        // blocks bodies while it is shut.
        float doorZ = (d - 1f) / 2f;
        Transform Half(string name, float side)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(side * iw / 2f, 0f, doorZ);
            Prim(PrimitiveType.Cube, pivot, "Panel", new Vector3(-side * iw / 4f, 0f, 0f), Quaternion.identity, new Vector3(iw / 2f, ih, 1f), shell);
            Prim(PrimitiveType.Cube, pivot, "Inset", new Vector3(-side * iw / 4f, 0f, 0.505f), Quaternion.identity, new Vector3(iw / 2f - 0.6f, ih - 0.6f, 0.02f), m.Dark);
            Prim(PrimitiveType.Cube, pivot, "Seam", new Vector3(-side * (iw / 2f - 0.1f), 0f, 0.51f), Quaternion.identity, new Vector3(0.2f, ih, 0.02f), m.Terminal);
            return pivot;
        }
        Transform left = Half("Door left", -1f), right = Half("Door right", 1f);

        var collision = new GameObject("Door collision").transform;
        collision.SetParent(root, false);
        collision.localPosition = new Vector3(0f, 0f, doorZ);
        var doorBox = collision.gameObject.AddComponent<BoxCollider>();
        doorBox.size = new Vector3(iw, ih, 1f);

        CargoDoorView doorView = root.gameObject.AddComponent<CargoDoorView>();
        Set(doorView, "leftHalf", p => p.objectReferenceValue = left);
        Set(doorView, "rightHalf", p => p.objectReferenceValue = right);
        Set(doorView, "doorCollider", p => p.objectReferenceValue = doorBox);
    }
}
