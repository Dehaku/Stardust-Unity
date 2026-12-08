using UnityEngine;

/// <summary>
/// Optional per-body shape, overriding Asteroid Poly's default asteroid shape. Fractions are of the
/// body's voxel volume. Shape only: every body moves and is handled the same way, whatever its size.
/// </summary>
[RequireComponent(typeof(AsteroidBody))]
public class BodyShape : MonoBehaviour
{
    [SerializeField, Range(0.05f, 0.48f)] float radius = 0.42f;
    [Tooltip("How far the noise pushes the surface in and out.")]
    [SerializeField, Range(0f, 0.2f)] float lumpiness = 0.02f;
    [Tooltip("How many lumps fit around the body.")]
    [SerializeField, Range(0.1f, 20f)] float lumpFrequency = 4f;
    [Tooltip("Noise layers. Each adds smaller detail.")]
    [SerializeField, Range(1, 8)] int detailLayers = 5;
    [Tooltip("Use this body's own hull cell size instead of Asteroid Poly's. Each edit rebuilds every cell it touches, so on a big body smaller cells keep grinding and cutting smooth, at the cost of more meshes and colliders.")]
    [SerializeField] bool overrideCellSize = true;
    [Tooltip("Voxels per hull cell along each axis when overriding.")]
    [SerializeField] AsteroidPoly.PowerOfTwo voxelsPerCell = AsteroidPoly.PowerOfTwo._32;
    [Tooltip("This body's distance between voxels, in metres. 0 uses Asteroid Poly's Voxel Spacing. Wider spacing means fewer voxels, chunks and triangles (less memory and meshing), at the cost of coarser shapes and holes.")]
    [SerializeField, Min(0f)] float voxelSpacing = 0f;

    public float Radius => radius;
    public float Lumpiness => lumpiness;
    public float LumpFrequency => lumpFrequency;
    public int DetailLayers => detailLayers;
    /// <summary>Hull cell width in voxels, or 0 to use Asteroid Poly's.</summary>
    public int CellVoxels => overrideCellSize ? (int)voxelsPerCell : 0;
    /// <summary>Voxel spacing in metres, or 0 to use Asteroid Poly's.</summary>
    public float VoxelSpacing => voxelSpacing;

    /// <summary>Sets this body's voxel spacing and hull cell size (for bodies made at runtime; call AsteroidPoly.ApplyTo after).</summary>
    public void SetResolution(float spacing, AsteroidPoly.PowerOfTwo cellVoxels)
    {
        voxelSpacing = Mathf.Max(0f, spacing);
        voxelsPerCell = cellVoxels;
        overrideCellSize = true;
    }

    /// <summary>
    /// Sets the whole shape and the spacing of a body made at runtime (the asteroid generator): fractions of the body's size, as in the
    /// fields above. It uses Asteroid Poly's own hull cell size.
    /// </summary>
    public void Configure(float shapeRadius, float shapeLumpiness, float shapeLumpFrequency, int layers, float spacing)
    {
        radius = shapeRadius;
        lumpiness = shapeLumpiness;
        lumpFrequency = shapeLumpFrequency;
        detailLayers = layers;
        voxelSpacing = Mathf.Max(0f, spacing);
        overrideCellSize = false;
    }

    void OnValidate()
    {
        AsteroidPoly poly = FindAnyObjectByType<AsteroidPoly>();
        if (poly != null && isActiveAndEnabled) poly.ApplyNow();
    }
}
