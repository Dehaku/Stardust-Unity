using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public static partial class StardustSceneBuilder
{
    /// <summary>
    /// The builders' ship parts: the drone model and the drones' manager, the collision damage with its burst effect, and the selection
    /// highlight build mode draws over copied parts. All of it is primitives and materials made here: nothing is imported.
    /// </summary>
    static partial void ShipBuilders(GameObject ship, InputActionAsset controls)
    {
        EnsureFolder(PrefabFolder + "/Parts");

        // The drone: a dark body with a spinning rotor ring, an emissive core and light, a beam and spark for working, a crate for carrying.
        Material droneBody = LitMaterial("DroneBody", new Color(0.2f, 0.22f, 0.27f), null, null, 0.8f, 0.55f);
        Material droneRing = LitMaterial("DroneRing", new Color(0.85f, 0.88f, 0.95f), null, null, 0.95f, 0.8f);
        Material droneGlow = LitMaterial("DroneGlow", new Color(0.3f, 0.95f, 1f), null, null, 0.2f, 0.9f, new Color(0.2f, 0.9f, 1f) * 3f);
        Material droneCrate = LitMaterial("DroneCrate", new Color(0.85f, 0.65f, 0.3f), null, null, 0.4f, 0.4f);
        Material beamMaterial = MakeBeamMaterial();

        var drone = new GameObject("BuilderDrone");
        var view = drone.AddComponent<BuilderDrone>();
        Prim(PrimitiveType.Sphere, drone.transform, "Body", Vector3.zero, Quaternion.identity, new Vector3(0.26f, 0.2f, 0.32f), droneBody);
        Prim(PrimitiveType.Sphere, drone.transform, "Core", new Vector3(0f, 0f, 0.14f), Quaternion.identity, Vector3.one * 0.1f, droneGlow);
        var rotor = new GameObject("Rotor").transform;
        rotor.SetParent(drone.transform, false);
        rotor.localPosition = new Vector3(0f, 0.1f, 0f);
        Prim(PrimitiveType.Cylinder, rotor, "Ring", Vector3.zero, Quaternion.identity, new Vector3(0.5f, 0.012f, 0.5f), droneRing);
        Prim(PrimitiveType.Cube, rotor, "Blade", Vector3.zero, Quaternion.identity, new Vector3(0.56f, 0.01f, 0.05f), droneRing);
        Prim(PrimitiveType.Cube, rotor, "Blade 2", Vector3.zero, Quaternion.Euler(0f, 90f, 0f), new Vector3(0.56f, 0.01f, 0.05f), droneRing);
        var lightObject = new GameObject("Glow");
        lightObject.transform.SetParent(drone.transform, false);
        lightObject.transform.localPosition = new Vector3(0f, -0.1f, 0.15f);
        var glow = lightObject.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(0.45f, 0.95f, 1f);
        glow.range = 5f;
        glow.intensity = 1.6f;
        glow.shadows = LightShadows.None;

        GameObject beamObject = new GameObject("Beam");
        beamObject.transform.SetParent(drone.transform, false);
        var beam = beamObject.AddComponent<LineRenderer>();
        beam.sharedMaterial = beamMaterial;
        beam.useWorldSpace = true;
        beam.positionCount = 2;
        beam.widthMultiplier = 0.06f;
        beam.startColor = new Color(0.4f, 0.95f, 1f, 0.9f);
        beam.endColor = new Color(0.8f, 1f, 1f, 0.9f);
        beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.enabled = false;
        GameObject spark = Prim(PrimitiveType.Sphere, drone.transform, "Spark", Vector3.zero, Quaternion.identity, Vector3.one * 0.2f, droneGlow);
        spark.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        spark.SetActive(false);
        GameObject cargo = Prim(PrimitiveType.Cube, drone.transform, "Cargo", new Vector3(0f, -0.3f, 0f), Quaternion.identity, Vector3.one * 0.4f, droneCrate);
        cargo.SetActive(false);
        Set(view, "rotor", p => p.objectReferenceValue = rotor);
        Set(view, "beam", p => p.objectReferenceValue = beam);
        Set(view, "spark", p => p.objectReferenceValue = spark.transform);
        Set(view, "cargo", p => p.objectReferenceValue = cargo.transform);
        Set(view, "glow", p => p.objectReferenceValue = glow);
        GameObject dronePrefab = SavePrefab(drone, "Parts/BuilderDrone");

        BuilderDrones drones = ship.AddComponent<BuilderDrones>();
        Set(drones, "dronePrefab", p => p.objectReferenceValue = dronePrefab.GetComponent<BuilderDrone>());

        // Collision damage: where a part is destroyed a dozen small emissive cubes fly off.
        Material debris = LitMaterial("DamageDebris", new Color(1f, 0.55f, 0.2f), null, null, 0.3f, 0.4f, new Color(1f, 0.45f, 0.1f) * 2.5f);
        Material debrisDark = LitMaterial("DamageDebrisDark", new Color(0.25f, 0.22f, 0.2f), null, null, 0.6f, 0.4f);
        var burst = new GameObject("PartBurst");
        burst.AddComponent<BurstEffect>();
        var random = new System.Random(7);
        for (int i = 0; i < 14; i++)
        {
            float size = 0.12f + (float)random.NextDouble() * 0.2f;
            Prim(PrimitiveType.Cube, burst.transform, "Bit " + i, Vector3.zero, Quaternion.identity, new Vector3(size, size * 0.6f, size * 0.8f), i % 3 == 0 ? debrisDark : debris);
        }
        GameObject burstPrefab = SavePrefab(burst, "Parts/PartBurst");

        ShipDamage damage = ship.AddComponent<ShipDamage>();
        Set(damage, "burstPrefab", p => p.objectReferenceValue = burstPrefab.GetComponent<BurstEffect>());

        // The selection highlight: a see-through yellow over each part picked with Ctrl+click.
        Material selection = GlassMaterial("SelectionGlass", new Color(1f, 0.9f, 0.3f, 0.4f), new Color(0.5f, 0.4f, 0.05f));
        Set(ship.GetComponent<ShipBuildMode>(), "selectionMaterial", p => p.objectReferenceValue = selection);
    }

    /// <summary>The Builders panel: drones out, jobs queued and what is wrong. Bottom right, between the ship stats and the speed readout.</summary>
    static partial void HudBuilders(Transform canvas, SerializedObject hud, List<Object> avoidPanels)
    {
        RectTransform panel = Panel("Builders", canvas, new Vector2(1f, 0f), new Vector2(-32f, 96f), new Vector2(360f, 64f));
        TMP_Text text = Text("Builders text", panel, "", 21, Color.white, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), new Vector2(16f, -8f), new Vector2(330f, 52f));
        text.lineSpacing = -5f;
        hud.FindProperty("buildersPanel").objectReferenceValue = panel;
        hud.FindProperty("buildersText").objectReferenceValue = text;
        avoidPanels.Add(panel);
        panel.gameObject.SetActive(false); // the HUD shows it in build mode and while there is work queued

        // The removal spinner: a ring in the middle of the screen that fills while X is held, with what it will do under it. Not a panel
        // (it is only there for a second), so the markers and the layout leave it alone. The ring sprite is made by the HUD in code.
        RectTransform spinner = Rect("Remove spinner", canvas, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0.5f, 0.5f));
        spinner.sizeDelta = new Vector2(96f, 96f);
        Image Ring(string name, Color color)
        {
            RectTransform ring = Rect(name, spinner, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f));
            ring.offsetMin = Vector2.zero;
            ring.offsetMax = Vector2.zero;
            var image = ring.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
        Image track = Ring("Track", new Color(1f, 1f, 1f, 0.16f));
        Image fill = Ring("Fill", new Color(1f, 0.55f, 0.3f));
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Radial360;
        fill.fillOrigin = (int)Image.Origin360.Top;
        fill.fillClockwise = true;
        fill.fillAmount = 0f;
        TMP_Text label = Text("Label", spinner, "Remove", 26, Color.white, TextAlignmentOptions.Top, new Vector2(0.5f, 0f), new Vector2(0f, -10f), new Vector2(520f, 36f), FontStyles.Bold, new Vector2(0.5f, 1f));
        hud.FindProperty("removeSpinner").objectReferenceValue = spinner;
        hud.FindProperty("removeTrack").objectReferenceValue = track;
        hud.FindProperty("removeFill").objectReferenceValue = fill;
        hud.FindProperty("removeLabel").objectReferenceValue = label;
        spinner.gameObject.SetActive(false); // the HUD shows it while X is held
    }
}
