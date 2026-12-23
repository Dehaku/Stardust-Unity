using System.Collections.Generic;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the shaders a player meets soon after a game starts (asteroid ore, the warp bubble, the Organic Goo swirl) once in the game's first frame,
/// far too small to cover a pixel. The web compiles a shader when it is first drawn and stops until it is done, so this keeps the wait behind the
/// loading screen instead of at the first rock, warp or Goo. The gas giants do the same for their own (GasGiantView.WarmUp).
///
/// Only the keywords in use at that moment are compiled, so it must run in a normal frame of the game camera (same lights and shadows), not on a
/// loading scene's. The materials are kept while the game runs: a shader nothing uses can be unloaded and would compile again.
/// Added by the streamer at run time, so no scene needs changing.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(900)]
public sealed class ShaderWarmUp : MonoBehaviour
{
    const string ClipRectKeyword = "UNITY_UI_CLIP_RECT";

    Material ore;
    readonly List<Material> made = new List<Material>();
    Mesh mesh;
    bool done;

    /// <summary>BodyPrefab: the voxel body asteroids are made from; its hull has the ore material.</summary>
    public static void Ensure(GameObject host, GameObject bodyPrefab)
    {
        if (host.TryGetComponent(out ShaderWarmUp _)) return;
        var hull = bodyPrefab != null ? bodyPrefab.GetComponentInChildren<ModularUniformVisualHull>(true) : null;
        host.AddComponent<ShaderWarmUp>().ore = hull != null ? hull.VoxelMaterial : null;
    }

    void LateUpdate()
    {
        if (done) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        done = true;
        mesh = MakeTriangle();
        Transform eye = cam.transform;
        Matrix4x4 at = Matrix4x4.TRS(eye.position + eye.forward * 10f, Quaternion.identity, Vector3.one * 1e-6f);

        if (ore != null) Draw(ore, at, true); // the real rocks cast and take shadows
        Shader bubble = Resources.Load<Shader>("Shaders/WarpBubble");
        if (bubble != null) Draw(Make(new Material(bubble)), at, false);
        // Goo is drawn by the UI both plain and inside scroll lists (which clip it): two variants.
        Material goo = GooLook.Material;
        if (goo != null)
        {
            Draw(goo, at, false);
            Material clipped = Make(new Material(goo));
            clipped.EnableKeyword(ClipRectKeyword);
            Draw(clipped, at, false);
        }
    }

    void Draw(Material material, Matrix4x4 at, bool shadows)
    {
        var parameters = new RenderParams(material)
        {
            shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = shadows, layer = 0,
        };
        Graphics.RenderMesh(parameters, mesh, 0, at);
    }

    Material Make(Material material)
    {
        material.name = "Shader warm-up";
        material.hideFlags = HideFlags.DontSave;
        made.Add(material);
        return material;
    }

    static Mesh MakeTriangle()
    {
        var m = new Mesh { name = "Shader warm-up", hideFlags = HideFlags.DontSave };
        m.SetVertices(new[] { new Vector3(-1f, -1f, 0f), new Vector3(0f, 1f, 0f), new Vector3(1f, -1f, 0f) });
        m.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back });
        m.SetTriangles(new[] { 0, 1, 2 }, 0);
        m.RecalculateBounds();
        return m;
    }

    void OnDestroy()
    {
        foreach (Material material in made) if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}
