using UnityEngine;

/// <summary>
/// Optional per-body shape, overriding Asteroid Poly's default asteroid shape. Fractions are of the
/// body's voxel volume (its Root Size). A static body (a planet) doesn't move: its Rigidbody is
/// kinematic and its colliders follow the exact mesh instead of convex pieces.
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
    [Tooltip("Doesn't move: kinematic Rigidbody, exact (non-convex) colliders.")]
    [SerializeField] bool isStatic = true;
    [Tooltip("Use this body's own hull cell size instead of Asteroid Poly's. Each edit rebuilds every cell it touches, so on a big body smaller cells keep grinding and cutting smooth, at the cost of more meshes and colliders.")]
    [SerializeField] bool overrideCellSize = true;
    [Tooltip("Voxels per hull cell along each axis when overriding.")]
    [SerializeField] AsteroidPoly.PowerOfTwo voxelsPerCell = AsteroidPoly.PowerOfTwo._32;

    public float Radius => radius;
    public float Lumpiness => lumpiness;
    public float LumpFrequency => lumpFrequency;
    public int DetailLayers => detailLayers;
    public bool IsStatic => isStatic;
    /// <summary>Hull cell width in voxels, or 0 to use Asteroid Poly's.</summary>
    public int CellVoxels => overrideCellSize ? (int)voxelsPerCell : 0;

    void OnValidate()
    {
        AsteroidPoly poly = FindAnyObjectByType<AsteroidPoly>();
        if (poly != null && isActiveAndEnabled) poly.ApplyNow();
    }
}
