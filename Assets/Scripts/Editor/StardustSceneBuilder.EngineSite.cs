using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The engine site's buildings in the open-works industrial style: puts the models Blender/site_*.py export, and their materials, in the asset the game
/// loads them from (EngineSiteModels). The original looks are made in code (EngineSite.Model.cs) and aren't touched.
/// </summary>
public static partial class StardustSceneBuilder
{
    static readonly string[] SiteFamilies = { "survey", "works", "power" };

    /// <summary>Each building's own colours: tint and paint as in the Blender scripts, the light deeper than there (its big lamps would wash out to white). The rest are the ship parts' shared materials.</summary>
    static readonly (EngineSection section, LookColours colours)[] siteColours =
    {
        (EngineSection.SurveyCamp, new LookColours(0.44f, 0.42f, 0.38f, 0.9f, 0.45f, 0.12f, 1f, 0.5f, 0.14f)),
        (EngineSection.Observatory, new LookColours(0.38f, 0.42f, 0.48f, 0.55f, 0.72f, 0.9f, 0.2f, 0.6f, 1f)),
        (EngineSection.Vault, new LookColours(0.42f, 0.4f, 0.36f, 0.95f, 0.72f, 0.25f, 1f, 0.55f, 0.12f)),
        (EngineSection.Refinery, new LookColours(0.46f, 0.4f, 0.37f, 0.85f, 0.36f, 0.1f, 1f, 0.28f, 0.04f)),
        (EngineSection.VaultFactories, new LookColours(0.48f, 0.43f, 0.38f, 1f, 0.36f, 0.04f, 1f, 0.35f, 0.06f)),
        (EngineSection.HomeShipyard, new LookColours(0.45f, 0.4f, 0.34f, 0.9f, 0.45f, 0.12f, 0.25f, 0.65f, 1f)),
        (EngineSection.TractorArray, new LookColours(0.36f, 0.42f, 0.47f, 0.05f, 0.6f, 0.72f, 0.1f, 0.7f, 1f)),
        (EngineSection.MooviumThruster, new LookColours(0.47f, 0.38f, 0.42f, 0.97f, 0.84f, 0.9f, 1f, 0.22f, 0.6f)),
        (EngineSection.MooviumOmniThruster, new LookColours(0.47f, 0.38f, 0.42f, 0.97f, 0.84f, 0.9f, 1f, 0.22f, 0.6f)),
        (EngineSection.PlanetLaser, new LookColours(0.33f, 0.33f, 0.38f, 0.95f, 0.72f, 0.25f, 1f, 0.05f, 0.03f)),
        (EngineSection.Dicing, new LookColours(0.38f, 0.36f, 0.42f, 0.95f, 0.72f, 0.25f, 1f, 0.05f, 0.03f)),
    };

    [MenuItem("Stardust/Build Engine Site Models")]
    public static void BuildEngineSiteModels()
    {
        EnsureFolder(PrefabFolder + "/Materials/Site");
        var meshes = new Dictionary<string, Mesh>();
        var pivots = new Dictionary<string, Vector3>();
        foreach (string family in SiteFamilies) LoadLookMeshes($"{PrefabFolder}/Models/Site_{family}.fbx", false, meshes, pivots);

        Material Shared(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{PrefabFolder}/Materials/{name}.mat");
        var buildings = new List<EngineSiteModels.Building>();
        int used = 0;
        foreach ((EngineSection section, LookColours c) in siteColours)
        {
            var parts = new List<(Mesh mesh, Material material, bool casts)>();
            void Take(string piece, bool casts, System.Func<Material> material)
            {
                if (!meshes.TryGetValue(section + piece, out Mesh mesh)) return;
                if (pivots[section + piece].sqrMagnitude > 1e-6f) Debug.LogError($"[Stardust] {section}{piece} isn't at its building's middle");
                parts.Add((mesh, material(), casts));
            }
            Take("Frame", true, () => LitMaterial($"Site/{section}Frame", c.Tint, null, null, 0.7f, 0.5f));
            Take("Dark", true, () => Shared("PartDark"));
            Take("Steel", true, () => Shared("PartRing"));
            Take("Copper", false, () => Shared("PartFusionCoil"));
            Take("Paint", false, () => LitMaterial($"Site/{section}Paint", c.Paint, null, null, 0.45f, 0.55f));
            Take("Yellow", false, () => Shared("PartTerminal"));
            Take("Lit", false, () => LitMaterial($"Site/{section}Light", c.Light * 0.4f, null, null, 0f, 0.8f, c.Light * 1.2f));
            if (parts.Count == 0) { Debug.LogError("[Stardust] no model for " + section); continue; }
            used += parts.Count;
            buildings.Add(new EngineSiteModels.Building
            {
                Section = section.ToString(),
                Meshes = parts.ConvertAll(p => p.mesh).ToArray(),
                Materials = parts.ConvertAll(p => p.material).ToArray(),
                Casts = parts.ConvertAll(p => p.casts).ToArray(),
            });
        }

        const string path = "Assets/Resources/" + EngineSiteModels.ResourcePath + ".asset";
        var asset = AssetDatabase.LoadAssetAtPath<EngineSiteModels>(path);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<EngineSiteModels>();
            AssetDatabase.CreateAsset(asset, path);
        }
        asset.Buildings = buildings.ToArray();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        Debug.Log($"Build Engine Site Models: {buildings.Count} buildings, {used} of {meshes.Count} meshes used");
    }
}
