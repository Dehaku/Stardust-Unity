using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The grinder's shredder: counter-rotating shafts of hooked cutter discs across the harvest zone, like a twin-shaft metal shredder.
/// Visual only: no colliders, nothing physical, so it never touches the grinding, the docking stand-ins or part damage.
/// Lives on the Grinder Rig (the player's ship and every fleet vessel's copy of it) and builds its shafts at run time from a 1 m rotor
/// module, as many shafts as fit the grinder's width; it rebuilds when the tier changes the width, or the player changes the part looks (PartLooks).
/// Two sets: the original (Blender/shredder_rotor.py) and the open-works industrial one (Blender/parts_shredder.py: bolted teeth, bearing mounts).
/// The shafts spin with the grinder's harvest rate (spin up, coast down) and the hook tips glow hot while they bite.
/// Everything is local to the rig, so an origin shift changes nothing.
/// </summary>
[DisallowMultipleComponent]
public class GrinderShredder : MonoBehaviour
{
    [SerializeField] Mesh rotorModule;   // 1 m of shaft along X; submesh 0 steel, submesh 1 the hook tips. Hooks lead with + spin about X.
    [SerializeField] Mesh bearing;       // the block each shaft end sits in
    [SerializeField] Mesh cheek;         // a 1 m block: the side plate holding a column of bearings, tied back to the grinder's face
    [SerializeField] Material steel, edge;
    [Header("The new look (made by Stardust/Build New Part Looks)")]
    [SerializeField] LookPart[] newRotor;                       // the same module and turn, a mesh a material
    [SerializeField] LookPart[] newMount;                       // holds the +X end of a shaft; turned half round for the other end
    [SerializeField] LookPart[] newLink;                        // ties a mount to the next, 2 m away; its origin is halfway
    [SerializeField, Min(0)] int newEdge = 1;                   // which piece of newRotor is the teeth's hard tips
    [Header("Layout")]
    [SerializeField, Min(1f)] float shaftSpacing = 2f;          // between shaft centres (the discs are 2.24 m across, so they interleave)
    [SerializeField] float faceGap = 1.05f;                     // shaft centres in front of the grinder's face
    [SerializeField] float fullSpeed = 160f;                    // degrees a second at the full harvest rate
    [SerializeField, Range(0f, 1f)] float biteShare = 0.35f;    // the least share of full speed while grinding at all
    [SerializeField, Min(0.05f)] float spinUp = 1.2f, coastDown = 2.5f; // seconds from rest to full, and from full to rest
    [SerializeField, Min(0.1f)] float fullRate = 8f;            // the grinder's Rate (Mass a second) that counts as full speed; a tier 1 grinder bites at about 5
    [SerializeField] Color hotEdge = new Color(1.4f, 0.5f, 0.08f); // the hook tips' glow at full speed (HDR)

    /// <summary>One material's mesh of a new look model.</summary>
    [System.Serializable]
    public struct LookPart { public Mesh mesh; public Material material; }

    Grinder grinder;
    Transform holder;
    readonly List<Transform> shafts = new List<Transform>();
    readonly List<Quaternion> shaftBase = new List<Quaternion>();
    readonly List<Renderer> edgeRenderers = new List<Renderer>();
    MaterialPropertyBlock block;
    int builtWidth = -1, edgeSlot = 1;
    bool builtNew;
    float share, angle, shownGlow = -1f;

    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly Dictionary<int, Mesh> shaftMeshes = new Dictionary<int, Mesh>(); // one combined mesh per shaft length, shared by every ship
    static readonly Dictionary<int, Mesh> newShaftMeshes = new Dictionary<int, Mesh>(), mountMeshes = new Dictionary<int, Mesh>(); // the new look's, by width
    const int LightFrom = 15; // grinders this wide and up (tier 6) use their teeth's first level of detail: hundreds of them, seen from further off

    /// <summary>0..1: how fast the shafts turn now, as a share of full speed.</summary>
    public float Share => share;

    void Awake() { grinder = GetComponentInParent<Grinder>(); }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.GrinderShredder.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (grinder == null || rotorModule == null) return;
        int width = grinder.Width;
        bool wantNew = !PartLooks.Original && newRotor != null && newRotor.Length > 0;
        if (width != builtWidth || wantNew != builtNew) Build(width, wantNew);

        float target = grinder.isActiveAndEnabled && grinder.Working ? Mathf.Lerp(biteShare, 1f, Mathf.Clamp01(grinder.Rate / fullRate)) : 0f;
        float rate = target > share ? 1f / spinUp : 1f / coastDown;
        share = Mathf.MoveTowards(share, target, rate * Time.deltaTime);
        if (share > 0f)
        {
            angle = Mathf.Repeat(angle + share * fullSpeed * Time.deltaTime, 360f);
            Quaternion spin = Quaternion.AngleAxis(angle, Vector3.right);
            for (int i = 0; i < shafts.Count; i++) shafts[i].localRotation = shaftBase[i] * spin;
        }
        float glow = share * share;
        if (Mathf.Abs(glow - shownGlow) > 0.01f) SetGlow(glow);
    }

    void SetGlow(float glow)
    {
        shownGlow = glow;
        block ??= new MaterialPropertyBlock();
        block.SetColor(EmissionId, hotEdge * glow);
        foreach (Renderer r in edgeRenderers) if (r != null) r.SetPropertyBlock(block, edgeSlot);
    }

    /// <summary>Lays out the shafts for a grinder this many metres wide: across the face, centred, as many as fit at shaftSpacing.</summary>
    void Build(int width, bool newLook)
    {
        builtWidth = width;
        builtNew = newLook;
        edgeSlot = newLook ? newEdge : 1;
        if (holder != null) Destroy(holder.gameObject);
        shafts.Clear(); shaftBase.Clear(); edgeRenderers.Clear();
        shownGlow = -1f;

        Transform zone = grinder.HarvestZone;
        float face = zone != null && zone.parent == transform ? zone.localPosition.z - zone.localScale.z * 0.5f : width * 0.5f;
        holder = new GameObject("Shredder").transform;
        holder.SetParent(transform, false);
        holder.localPosition = new Vector3(0f, 0f, face + faceGap);

        int modules = Mathf.Max(1, width - 1);                          // half a metre at each end for the bearings
        int count = Mathf.Max(2, Mathf.RoundToInt((width - 1f) / shaftSpacing));
        Mesh shaftMesh = newLook ? NewShaftMesh(width, modules) : ShaftMesh(rotorModule, modules);
        Material[] shaftMaterials = newLook ? System.Array.ConvertAll(newRotor, p => p.material) : new[] { steel, edge };
        float bearingX = modules * 0.5f + 0.2f;
        if (newLook)
        {
            var mounts = new GameObject("Mounts");
            mounts.transform.SetParent(holder, false);
            mounts.AddComponent<MeshFilter>().sharedMesh = MountMesh(width, count);
            mounts.AddComponent<MeshRenderer>().sharedMaterials = System.Array.ConvertAll(newMount, p => p.material);
        }
        else if (cheek != null)
        {
            // A side plate at each end, in line with the face's side trim: from just inside the face out past the bearings, and over
            // every shaft, so the bearings sit in it and the shafts are held by the grinder rather than floating in front of it.
            float back = -faceGap - 0.05f, front = 0.55f;
            var size = new Vector3(0.3f, (count - 1) * shaftSpacing + 1.3f, front - back);
            for (int side = -1; side <= 1; side += 2)
            {
                var c = new GameObject("Cheek").transform;
                c.SetParent(holder, false);
                c.localPosition = new Vector3(side * (width * 0.5f - 0.15f), 0f, (front + back) * 0.5f);
                c.localScale = size;
                c.gameObject.AddComponent<MeshFilter>().sharedMesh = cheek;
                c.gameObject.AddComponent<MeshRenderer>().sharedMaterial = steel;
            }
        }
        for (int i = 0; i < count; i++)
        {
            float y = ((count - 1) * 0.5f - i) * shaftSpacing;
            // Neighbours turn opposite ways (the odd ones are turned end for end), and sit a quarter metre apart along the shaft so
            // their discs interleave. The top shaft's inner side moves into the face, pulling the rock in between it and the next.
            bool flipped = i % 2 == 1;
            var shaft = new GameObject("Shaft " + i).transform;
            shaft.SetParent(holder, false);
            shaft.localPosition = new Vector3(flipped ? -0.125f : 0.125f, y, 0f);
            Quaternion baseRotation = flipped ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            shaft.localRotation = baseRotation * Quaternion.AngleAxis(angle, Vector3.right);
            shafts.Add(shaft); shaftBase.Add(baseRotation);
            shaft.gameObject.AddComponent<MeshFilter>().sharedMesh = shaftMesh;
            var r = shaft.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = shaftMaterials;
            edgeRenderers.Add(r);

            if (newLook || bearing == null) continue;
            for (int side = -1; side <= 1; side += 2)
            {
                var b = new GameObject("Bearing").transform;
                b.SetParent(holder, false);
                b.localPosition = new Vector3(side * bearingX, y, 0f);
                b.gameObject.AddComponent<MeshFilter>().sharedMesh = bearing;
                b.gameObject.AddComponent<MeshRenderer>().sharedMaterial = steel;
            }
        }
    }

    /// <summary>The new look's shaft: this many modules end to end, a submesh a material.</summary>
    Mesh NewShaftMesh(int width, int modules)
    {
        if (newShaftMeshes.TryGetValue(width, out Mesh cached) && cached != null) return cached;
        var merge = new Merge(newRotor.Length, width >= LightFrom);
        for (int k = 0; k < modules; k++)
            for (int p = 0; p < newRotor.Length; p++) merge.Add(newRotor[p].mesh, p, Matrix4x4.Translate(new Vector3(k - (modules - 1) * 0.5f, 0f, 0f)));
        return newShaftMeshes[width] = merge.Make("Shredder shaft new x" + modules);
    }

    /// <summary>
    /// Everything that holds the new look's shafts, as one mesh: a mount at both ends of each, and the links between them. The models are made for a 5 m
    /// grinder; a wider one's stand further out.
    /// </summary>
    Mesh MountMesh(int width, int count)
    {
        if (mountMeshes.TryGetValue(width, out Mesh cached) && cached != null) return cached;
        var merge = new Merge(newMount.Length, false);
        Matrix4x4 outward = Matrix4x4.Translate(new Vector3(width * 0.5f - 2.5f, 0f, 0f));
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < count; i++)
            {
                float y = ((count - 1) * 0.5f - i) * shaftSpacing;
                Matrix4x4 turn = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, side * 180f)) * outward;
                for (int p = 0; p < newMount.Length; p++) merge.Add(newMount[p].mesh, p, Matrix4x4.Translate(new Vector3(0f, y, 0f)) * turn);
                if (i + 1 == count || newLink == null) continue;
                foreach (LookPart link in newLink)
                    merge.Add(link.mesh, System.Array.FindIndex(newMount, m => m.material == link.material), Matrix4x4.Translate(new Vector3(0f, y - shaftSpacing * 0.5f, 0f)) * turn);
            }
        return mountMeshes[width] = merge.Make("Shredder mounts " + width + " m");
    }

    /// <summary>Joins copies of meshes into one, a submesh a slot. Mesh.CombineMeshes would take every level of detail of these at once.</summary>
    class Merge
    {
        readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>(), from = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>(), fromUvs = new List<Vector2>();
        readonly List<int> indices = new List<int>();
        readonly List<int>[] slots;
        readonly bool light;

        public Merge(int slotCount, bool light)
        {
            this.light = light;
            slots = new List<int>[slotCount];
            for (int i = 0; i < slotCount; i++) slots[i] = new List<int>();
        }

        /// <summary>Adds a mesh, turned and moved but never mirrored.</summary>
        public void Add(Mesh mesh, int slot, Matrix4x4 at)
        {
            if (mesh == null || slot < 0) return;
            int start = vertices.Count;
            mesh.GetVertices(from);
            foreach (Vector3 v in from) vertices.Add(at.MultiplyPoint3x4(v));
            mesh.GetNormals(from);
            foreach (Vector3 n in from) normals.Add(at.MultiplyVector(n));
            mesh.GetUVs(0, fromUvs);
            uvs.AddRange(fromUvs);
            mesh.GetTriangles(indices, 0, light && mesh.lodCount > 1 ? 1 : 0, true);
            foreach (int i in indices) slots[slot].Add(start + i);
        }

        public Mesh Make(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            if (uvs.Count == vertices.Count) mesh.SetUVs(0, uvs);
            mesh.subMeshCount = slots.Length;
            for (int i = 0; i < slots.Length; i++) mesh.SetTriangles(slots[i], i, false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }

    /// <summary>A shaft of this many rotor modules end to end, centred, keeping the two submeshes (steel, hook tips).</summary>
    static Mesh ShaftMesh(Mesh module, int modules)
    {
        if (shaftMeshes.TryGetValue(modules, out Mesh cached) && cached != null) return cached;
        var steelParts = new CombineInstance[modules];
        var edgeParts = new CombineInstance[modules];
        for (int k = 0; k < modules; k++)
        {
            Matrix4x4 at = Matrix4x4.Translate(new Vector3(k - (modules - 1) * 0.5f, 0f, 0f));
            steelParts[k] = new CombineInstance { mesh = module, subMeshIndex = 0, transform = at };
            edgeParts[k] = new CombineInstance { mesh = module, subMeshIndex = 1, transform = at };
        }
        var format = module.vertexCount * modules > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        var steelMesh = new Mesh { indexFormat = format };
        steelMesh.CombineMeshes(steelParts, true, true);
        var edgeMesh = new Mesh { indexFormat = format };
        edgeMesh.CombineMeshes(edgeParts, true, true);
        var shaft = new Mesh { name = "Shredder shaft x" + modules, indexFormat = format };
        shaft.CombineMeshes(new[]
        {
            new CombineInstance { mesh = steelMesh, transform = Matrix4x4.identity },
            new CombineInstance { mesh = edgeMesh, transform = Matrix4x4.identity },
        }, false, true);
        shaft.RecalculateBounds();
        Destroy(steelMesh); Destroy(edgeMesh);
        shaftMeshes[modules] = shaft;
        return shaft;
    }
}
