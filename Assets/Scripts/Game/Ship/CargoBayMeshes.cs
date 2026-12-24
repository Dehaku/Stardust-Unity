using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The new cargo bay look's meshes, resized without thickening its walls: everything within Edge of a side keeps its size and moves with that side, and only
/// the middle stretches. CargoBayShape.Fit calls it. A stretched mesh is made once per size and shared by every bay of that size.
/// </summary>
public class CargoBayMeshes : MonoBehaviour
{
    [System.Serializable]
    public struct Piece
    {
        public MeshFilter filter;
        [Tooltip("The mesh as modelled, for the tier 1 bay (it must be readable).")]
        public Mesh mesh;
        [Tooltip("Where the mesh's origin is in the tier 1 bay.")]
        public Vector3 pivot;
    }

    /// <summary>How far in from each side nothing is stretched, in metres.</summary>
    const float Edge = 1.5f;

    [SerializeField] Piece[] pieces;

    static readonly Dictionary<(Mesh, Int3), Mesh> made = new Dictionary<(Mesh, Int3), Mesh>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => made.Clear();

    public void Fit(Int3 size)
    {
        if (pieces == null) return;
        Int3 one = PartDef.Of(PartKind.CargoBay).Size;
        Vector3 from = new Vector3(one.X, one.Y, one.Z) * 0.5f, to = new Vector3(size.X, size.Y, size.Z) * 0.5f;
        foreach (Piece p in pieces)
        {
            if (p.filter == null || p.mesh == null) continue;
            p.filter.sharedMesh = size == one ? p.mesh : Stretched(p, one, size);
            Transform t = p.filter.transform;
            t.localPosition = Move(p.pivot, from, to) - (t.parent == transform ? Vector3.zero : t.parent.localPosition); // a door half hangs on its pivot
        }
    }

    static Mesh Stretched(Piece p, Int3 one, Int3 size)
    {
        if (made.TryGetValue((p.mesh, size), out Mesh done) && done != null) return done;
        Mesh mesh = Instantiate(p.mesh);
        mesh.name = p.mesh.name + " " + size.X;
        mesh.hideFlags = HideFlags.DontSave;
        Vector3[] v = mesh.vertices;
        Vector3 from = new Vector3(one.X, one.Y, one.Z) * 0.5f, to = new Vector3(size.X, size.Y, size.Z) * 0.5f;
        Vector3 pivot = Move(p.pivot, from, to);
        for (int i = 0; i < v.Length; i++) v[i] = Move(v[i] + p.pivot, from, to) - pivot;
        mesh.vertices = v;
        mesh.RecalculateBounds();
        mesh.UploadMeshData(true);
        made[(p.mesh, size)] = mesh;
        return mesh;
    }

    static Vector3 Move(Vector3 p, Vector3 from, Vector3 to) => new Vector3(Move(p.x, from.x, to.x), Move(p.y, from.y, to.y), Move(p.z, from.z, to.z));

    /// <summary>One coordinate of a box half as wide as From, in a box half as wide as To.</summary>
    static float Move(float c, float from, float to)
    {
        float core = from - Edge;
        return Mathf.Abs(c) <= core ? c * (to - Edge) / core : c + Mathf.Sign(c) * (to - from);
    }
}
