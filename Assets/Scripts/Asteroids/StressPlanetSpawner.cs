using System.Collections;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Visualisation;
using UnityEngine;

/// <summary>
/// Stress test: when Play starts, makes a big planet from a copy of Template (the scene's planet), for testing how
/// grinding, colliders, raycasts and splits hold up at size. It's only made in Play, so the editor doesn't carry it:
/// a body this size in the scene would generate in edit mode every time the scene opens.
///
/// Size is the body's volume along each axis; it's snapped to Voxel Spacing x a power of two (1280 m at 5 m =
/// 256 voxels, 4x4x4 chunks of 320 m), and the rock fills Template's Body Shape radius of it (0.42: ~1075 m across,
/// ten times the scene's planet). Measured on a 16 GB machine (2026-12-05): ready ~55 s after Play, +0.9 GB.
/// At 2.5 m voxels (512 chunks) it ran out of memory before its hulls were built; see "Voxelica Stardust Edits.md".
/// </summary>
public class StressPlanetSpawner : MonoBehaviour
{
    [Tooltip("The body to copy (shape, palette, ores). The scene's planet.")]
    [SerializeField] AsteroidBody template;
    [SerializeField] string planetName = "Planet XL";
    [Tooltip("Edge of the body's volume in metres (snapped to Voxel Spacing x a power of two).")]
    [SerializeField, Min(16f)] float size = 1280f;
    [Tooltip("Metres between voxels. 2.5 m at 1280 m needs 512 chunks, more memory than a 16 GB machine has.")]
    [SerializeField, Min(0.5f)] float voxelSpacing = 5f;
    [Tooltip("Voxels per hull cell along each axis. Each edit rebuilds every cell it touches; more cells means more objects.")]
    [SerializeField] AsteroidPoly.PowerOfTwo voxelsPerCell = AsteroidPoly.PowerOfTwo._8;
    [Tooltip("Where the body's centre goes, in world space.")]
    [SerializeField] Vector3 position = new Vector3(0f, 0f, 940f);

    /// <summary>The planet made this session, once it exists.</summary>
    public AsteroidBody Spawned { get; private set; }

    IEnumerator Start()
    {
        yield return null; // after AsteroidPoly and the scene's bodies have started
        Spawn();
    }

    [ContextMenu("Spawn Now")]
    public void Spawn()
    {
        if (!Application.isPlaying || Spawned != null || template == null) return;
        // Made inactive and set up before it wakes, so nothing generates (or simulates) at the template's size or place.
        var holder = new GameObject("Stress planet (setting up)");
        holder.SetActive(false);
        GameObject planet = Instantiate(template.gameObject, holder.transform);
        planet.name = planetName;
        // The template's hull pieces hold its meshes; the copy's hull builds its own (Voxelica Stardust Edits 2.7).
        foreach (VoxelPiece piece in planet.GetComponentsInChildren<VoxelPiece>(true))
        {
            if (piece.meshfilter != null) piece.meshfilter.sharedMesh = null;
            if (piece.meshcollider != null) piece.meshcollider.sharedMesh = null;
            piece.voxelMesh = null;
            DestroyImmediate(piece.gameObject);
        }
        AsteroidBody body = planet.GetComponent<AsteroidBody>();
        BodyShape shape = planet.GetComponent<BodyShape>();
        if (shape == null) shape = planet.AddComponent<BodyShape>();
        shape.SetResolution(voxelSpacing, voxelsPerCell);
        // One chunk the size of the whole body; AsteroidPoly splits it into a grid.
        foreach (VoxelGenerator extra in planet.GetComponentsInChildren<VoxelGenerator>(true))
            if (extra.ChunkHash != Vector3Int.zero) DestroyImmediate(extra.gameObject);
        VoxelGenerator generator = planet.GetComponentInChildren<VoxelGenerator>(true);
        generator.ChunkHash = Vector3Int.zero;
        generator.RootSize = size;
        body.ChunksPerAxis = 1;
#if UNITY_EDITOR
        generator.instanceID = generator.gameObject.GetEntityId(); // otherwise Voxelica treats it as an editor duplicate of the template
#endif
        planet.transform.SetPositionAndRotation(position, Quaternion.identity);
        planet.transform.SetParent(null, true); // wakes it up
        Destroy(holder);
        if (planet.TryGetComponent(out Rigidbody rb))
        {
            // The Rigidbody was made where the template was: put it here too, or interpolation pulls the body back there.
            rb.position = position;
            rb.rotation = Quaternion.identity;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        body.RefreshChunks();
        AsteroidPoly poly = FindAnyObjectByType<AsteroidPoly>();
        if (poly != null) poly.ApplyTo(body);
        Spawned = body;
        Debug.Log($"[StressPlanetSpawner] Spawned {planetName}: {size} m volume, {voxelSpacing} m voxels, {(int)voxelsPerCell}-voxel cells, at {position}.", planet);
    }
}
