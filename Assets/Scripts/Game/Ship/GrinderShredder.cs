using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The grinder's shredder: counter-rotating shafts of hooked cutter discs across the harvest zone, like a twin-shaft metal shredder.
/// Visual only: no colliders, nothing physical, so it never touches the grinding, the docking stand-ins or part damage.
/// Lives on the Grinder Rig (the player's ship and every fleet vessel's copy of it) and builds its shafts at run time from a 1 m rotor
/// module (Blender/shredder_rotor.py), as many shafts as fit the grinder's width; it rebuilds when the tier changes the width.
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
    [SerializeField, Min(1f)] float shaftSpacing = 2f;          // between shaft centres (the discs are 2.24 m across, so they interleave)
    [SerializeField] float faceGap = 1.05f;                     // shaft centres in front of the grinder's face
    [SerializeField] float fullSpeed = 160f;                    // degrees a second at the full harvest rate
    [SerializeField, Range(0f, 1f)] float biteShare = 0.35f;    // the least share of full speed while grinding at all
    [SerializeField, Min(0.05f)] float spinUp = 1.2f, coastDown = 2.5f; // seconds from rest to full, and from full to rest
    [SerializeField, Min(0.1f)] float fullRate = 8f;            // the grinder's Rate (Mass a second) that counts as full speed; a tier 1 grinder bites at about 5
    [SerializeField] Color hotEdge = new Color(1.4f, 0.5f, 0.08f); // the hook tips' glow at full speed (HDR)

    Grinder grinder;
    Transform holder;
    readonly List<Transform> shafts = new List<Transform>();
    readonly List<Quaternion> shaftBase = new List<Quaternion>();
    readonly List<Renderer> edgeRenderers = new List<Renderer>();
    MaterialPropertyBlock block;
    int builtWidth = -1;
    float share, angle, shownGlow = -1f;

    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly Dictionary<int, Mesh> shaftMeshes = new Dictionary<int, Mesh>(); // one combined mesh per shaft length, shared by every ship

    /// <summary>0..1: how fast the shafts turn now, as a share of full speed.</summary>
    public float Share => share;

    void Awake() { grinder = GetComponentInParent<Grinder>(); }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.GrinderShredder.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (grinder == null || rotorModule == null) return;
        int width = grinder.Width;
        if (width != builtWidth) Build(width);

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
        foreach (Renderer r in edgeRenderers) if (r != null) r.SetPropertyBlock(block, 1);
    }

    /// <summary>Lays out the shafts for a grinder this many metres wide: across the face, centred, as many as fit at shaftSpacing.</summary>
    void Build(int width)
    {
        builtWidth = width;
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
        Mesh shaftMesh = ShaftMesh(rotorModule, modules);
        float bearingX = modules * 0.5f + 0.2f;
        if (cheek != null)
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
            r.sharedMaterials = new[] { steel, edge };
            edgeRenderers.Add(r);

            if (bearing == null) continue;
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
