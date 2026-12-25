using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Gives every ship part model its pieces when Unity imports it, for the Builder drones to put together one by one (PartAssembler). Sub-mesh 0 stays the whole
/// mesh, which is all a renderer with one material draws; each sub-mesh after it is one piece (PieceSplit) of the same vertices, so it costs only its indices.
/// Its version is left at 0 on purpose: a version would make Unity import every model of every store pack again. After changing how pieces are cut, run
/// Stardust/Cut Part Models Into Pieces.
/// </summary>
public class PartPieces : AssetPostprocessor
{
    const string Folder = "Assets/Prefabs/Stardust/Models/";

    /// <summary>The camp's buildings are never built by drones, and the grinder's teeth are joined at run time (GrinderShredder): both stay whole.</summary>
    static bool Cuts(string path) => path.StartsWith(Folder) && !path.StartsWith(Folder + "Site_") && !path.StartsWith(Folder + "Parts_shredder") && !path.StartsWith(Folder + "ShredderRotor");

    void OnPostprocessModel(GameObject model)
    {
        if (!Cuts(assetPath)) return;
        foreach (MeshFilter f in model.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh != null) Cut(f.sharedMesh);
    }

    static void Cut(Mesh mesh)
    {
        if (mesh.subMeshCount != 1) return;
        int[] triangles = mesh.GetTriangles(0);
        Vector3[] v = mesh.vertices;
        var points = new Vec3[v.Length];
        for (int i = 0; i < v.Length; i++) points[i] = new Vec3(v[i].x, v[i].y, v[i].z);
        int[] pieceOf = PieceSplit.Split(points, triangles, out int count);
        if (count < 2) return;
        var pieces = new List<int>[count];
        for (int i = 0; i < count; i++) pieces[i] = new List<int>();
        for (int f = 0; f < pieceOf.Length; f++)
            for (int c = 0; c < 3; c++) pieces[pieceOf[f]].Add(triangles[f * 3 + c]);
        mesh.subMeshCount = count + 1;
        for (int i = 0; i < count; i++) mesh.SetTriangles(pieces[i], i + 1);
    }

    [MenuItem("Stardust/Cut Part Models Into Pieces")]
    static void CutAll()
    {
        int done = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Folder.TrimEnd('/') }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!Cuts(path)) continue;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            done++;
        }
        Debug.Log($"Cut Part Models Into Pieces: {done} models");
    }
}
