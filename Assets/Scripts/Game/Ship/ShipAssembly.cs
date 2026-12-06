using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// The ship as built from parts. It owns the design (Stardust.Core's ShipDesign: which parts sit where on the 1 m grid), makes a
/// look for each part (a prefab per kind, made by Stardust/Build Game Scene) as children of the ship, and keeps the physics and the
/// ship's abilities in step with what is built: the Rigidbody's Mass, centre of mass and inertia come from the parts' cells; the
/// grinder, the tractor and the cargo capacity exist only if their parts do. A part placed shows as a scaffold and becomes a working
/// part after Build Seconds. The design is saved as JSON in the persistent data path whenever a part completes or is removed, and
/// loaded at Play (the starter ship if there is no save). Put it on the ship root, which holds the Rigidbody.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ShipAssembly : MonoBehaviour
{
    [Header("Part looks (made by Stardust/Build Game Scene)")]
    [Tooltip("A look for each kind of part, in PartKind order. Each is a prefab with a PartView, centred on the part's box and facing +Z.")]
    [SerializeField] PartView[] partPrefabs;
    [Tooltip("Drawn on a part while it builds.")]
    [SerializeField] Material scaffoldMaterial;
    [SerializeField] Material ghostValidMaterial;
    [SerializeField] Material ghostInvalidMaterial;
    [Tooltip("A part that can be placed but won't work (a thruster with its exhaust blocked).")]
    [SerializeField] Material ghostWarnMaterial;
    [SerializeField] Color scaffoldFrom = new Color(0.35f, 0.9f, 1f, 0.18f);
    [SerializeField] Color scaffoldTo = new Color(0.35f, 0.9f, 1f, 0.6f);

    [Header("Grinder rig")]
    [Tooltip("The existing grinder rig (body, trim, harvest zone) as one object. It is moved onto the grinder part, and hidden when there is none.")]
    [SerializeField] Transform grinderRig;
    [Tooltip("The rig's body mesh: drawn see-through while flying so you can see past it, solid while building.")]
    [SerializeField] Renderer grinderBody;
    [SerializeField] Material seeThroughMaterial;

    [Header("Building")]
    [Tooltip("Seconds a placed part stays a scaffold before it works.")]
    [SerializeField, Min(0f)] float buildSeconds = 1f;

    [Header("Saving")]
    [Tooltip("Save the design when a part completes or is removed, and load it at Play. Off: always start from the starter ship.")]
    [SerializeField] bool persist = true;
    [SerializeField] string saveFile = "ship_design.json";

    Rigidbody body;
    Grinder grinder;
    TractorBeam tractor;
    ShipDesign design;
    ShipStats stats;
    float[] throttles = new float[0];
    float[] shownFlame = new float[0];
    readonly Dictionary<int, PartView> views = new Dictionary<int, PartView>();
    readonly List<ShipPart> pending = new List<ShipPart>();
    readonly List<float> pendingTime = new List<float>();
    Material grinderBodyNormal;
    bool building, reapplyBody;

    public ShipDesign Design => design;
    /// <summary>What the built parts add up to (Mass, thrust, torque, capacity...).</summary>
    public ShipStats Stats => stats;
    /// <summary>How hard each thruster fires (0 to 1), in the order of Stats.Thrusters. The flight code fills it in; the flames follow it.</summary>
    public float[] Throttles => throttles;
    public Material GhostValid => ghostValidMaterial;
    public Material GhostInvalid => ghostInvalidMaterial;
    public Material GhostWarn => ghostWarnMaterial;
    public float BuildSeconds => buildSeconds;
    public string SavePath => Path.Combine(Application.persistentDataPath, saveFile);
    /// <summary>The centre of mass in the ship's frame.</summary>
    public Vector3 ComLocal => stats.Com.ToVector3();
    /// <summary>The biggest dimension of the built ship, in metres (for framing the camera).</summary>
    public float Extent { get { Int3 s = stats.BoundsSize; return Mathf.Max(1, Mathf.Max(s.X, Mathf.Max(s.Y, s.Z))); } }
    public int ScaffoldCount => pending.Count;
    /// <summary>True while the ship is in build mode (the grinder is drawn solid).</summary>
    public bool Building => building;

    /// <summary>The ship's stats were recomputed: a part was placed, completed or removed (or the design was reset).</summary>
    public event Action Changed;
    /// <summary>A part finished building.</summary>
    public event Action<ShipPart> PartCompleted;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        grinder = GetComponent<Grinder>();
        tractor = GetComponent<TractorBeam>();
        if (grinderBody != null)
        {
            grinderBodyNormal = grinderBody.sharedMaterial;
            Collider c = grinderBody.GetComponent<Collider>();
            if (c != null) c.enabled = false; // the grinder part's own box is the collider
        }
        design = LoadDesign();
        foreach (ShipPart p in design.Parts) CreateView(p, true);
        Recompute();
        SetBuilding(false);
    }

    // ------------------------------------------------------------------ the design

    /// <summary>The saved design, or the starter ship when there is none or it is no good.</summary>
    ShipDesign LoadDesign()
    {
        if (persist)
        {
            try
            {
                if (File.Exists(SavePath))
                {
                    ShipDesign loaded = ShipDesign.FromData(JsonUtility.FromJson<ShipDesignData>(File.ReadAllText(SavePath)), out string error);
                    if (loaded != null) return loaded;
                    Debug.LogWarning($"[Stardust] The saved ship design ({SavePath}) isn't usable ({error}): starting from the starter ship.");
                }
            }
            catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't read the saved ship design: {e.Message}"); }
        }
        return StarterShip.Create();
    }

    void Save()
    {
        if (!persist) return;
        try { File.WriteAllText(SavePath, JsonUtility.ToJson(design.ToData(), true)); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't save the ship design: {e.Message}"); }
    }

    /// <summary>Throws the design away and goes back to the starter ship (saved at once).</summary>
    public void ResetToStarter()
    {
        foreach (PartView v in views.Values) if (v != null) Destroy(v.gameObject);
        views.Clear();
        pending.Clear();
        pendingTime.Clear();
        design = StarterShip.Create();
        foreach (ShipPart p in design.Parts) CreateView(p, true);
        Recompute();
        Save();
    }

    /// <summary>
    /// Places a part as a scaffold (it works after Build Seconds). Null, with the reason, if the grid rules refuse it.
    /// </summary>
    public ShipPart Place(PartKind kind, Rot24 rotation, Int3 origin, out string reason)
    {
        ShipPart part = design.Place(kind, rotation, origin, out reason);
        if (part == null) return null;
        if (buildSeconds > 0f)
        {
            part.Built = false;
            CreateView(part, false);
            pending.Add(part);
            pendingTime.Add(0f);
            Recompute(); // the new cells may block a thruster's exhaust
        }
        else
        {
            CreateView(part, true);
            Recompute();
            Save();
            PartCompleted?.Invoke(part);
        }
        return part;
    }

    /// <summary>Removes a part (scaffold or built) if the grid rules allow it: not the last part, and the ship must stay in one piece.</summary>
    public bool Remove(ShipPart part, out string reason)
    {
        if (!design.Remove(part, out reason)) return false;
        int at = pending.IndexOf(part);
        if (at >= 0) { pending.RemoveAt(at); pendingTime.RemoveAt(at); }
        if (views.TryGetValue(part.Id, out PartView view))
        {
            views.Remove(part.Id);
            if (view != null) { view.gameObject.SetActive(false); Destroy(view.gameObject); }
        }
        Recompute();
        Save();
        return true;
    }

    public PartView ViewOf(ShipPart part) => part != null && views.TryGetValue(part.Id, out PartView v) ? v : null;
    public PartView Prefab(PartKind kind) => partPrefabs != null && (int)kind < partPrefabs.Length ? partPrefabs[(int)kind] : null;

    /// <summary>Where a part of this kind, turned, with its box's lowest corner at Origin, sits on the ship (local position and rotation of its look).</summary>
    public static void PoseOf(PartKind kind, Rot24 rotation, Int3 origin, out Vector3 position, out Quaternion orientation)
    {
        Int3 footprint = rotation.Footprint(PartDef.Of(kind).Size);
        position = origin.ToVector3() + footprint.ToVector3() * 0.5f;
        orientation = rotation.ToQuaternion();
    }

    // ------------------------------------------------------------------ looks

    void CreateView(ShipPart part, bool built)
    {
        PartView prefab = Prefab(part.Kind);
        if (prefab == null) { Debug.LogError($"[Stardust] No look for the {part.Def.Name} (rebuild with Stardust/Build Game Scene)."); return; }
        PoseOf(part.Kind, part.Rotation, part.Origin, out Vector3 position, out Quaternion orientation);
        PartView view = Instantiate(prefab, transform);
        view.name = part.Def.Name;
        view.transform.SetLocalPositionAndRotation(position, orientation);
        view.Part = part;
        views[part.Id] = view;
        if (built) view.ShowBuilt();
        else { view.ShowMaterial(scaffoldMaterial); view.SetTint(scaffoldFrom); }
        reapplyBody = true;
    }

    void Update()
    {
        // Scaffolds fill in, then work.
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            pendingTime[i] += Time.deltaTime;
            float progress = buildSeconds > 0f ? Mathf.Clamp01(pendingTime[i] / buildSeconds) : 1f;
            ShipPart part = pending[i];
            if (progress < 1f)
            {
                if (views.TryGetValue(part.Id, out PartView v) && v != null) v.SetTint(Color.Lerp(scaffoldFrom, scaffoldTo, progress));
                continue;
            }
            pending.RemoveAt(i);
            pendingTime.RemoveAt(i);
            part.Built = true;
            if (views.TryGetValue(part.Id, out PartView done) && done != null) done.ShowBuilt();
            Recompute();
            Save();
            PartCompleted?.Invoke(part);
        }

        // Flames follow the throttles.
        IReadOnlyList<ThrusterSpec> list = stats.Thrusters;
        for (int i = 0; i < list.Count && i < throttles.Length; i++)
        {
            shownFlame[i] = Mathf.MoveTowards(shownFlame[i], throttles[i], 8f * Time.deltaTime);
            if (views.TryGetValue(list[i].PartId, out PartView view) && view != null) view.SetFlame(shownFlame[i]);
        }
    }

    void FixedUpdate()
    {
        if (reapplyBody) { reapplyBody = false; ApplyToBody(); } // colliders added this frame may have reset Unity's own centre of mass
    }

    /// <summary>The grinder is drawn see-through while flying so you can see past it, and solid while building.</summary>
    public void SetBuilding(bool on)
    {
        building = on;
        if (grinderBody != null && seeThroughMaterial != null && grinderBodyNormal != null)
            grinderBody.sharedMaterial = on ? grinderBodyNormal : seeThroughMaterial;
    }

    // ------------------------------------------------------------------ physics and abilities

    /// <summary>Works out what the built parts add up to and sets the ship up for it: Rigidbody, grinder, tractor, cargo capacity.</summary>
    void Recompute()
    {
        stats = ShipStats.Compute(design);
        if (throttles.Length != stats.Thrusters.Count)
        {
            throttles = new float[stats.Thrusters.Count];
            shownFlame = new float[stats.Thrusters.Count];
        }
        ApplyToBody();
        reapplyBody = true;

        for (int i = 0; i < stats.Thrusters.Count; i++)
            if (views.TryGetValue(stats.Thrusters[i].PartId, out PartView v) && v != null) v.SetBlocked(!stats.Thrusters[i].Active);

        // The grinder: its rig sits on the grinder part; with none (or while it is a scaffold) the grinder is off.
        ShipPart grinderPart = design.Find(PartKind.Grinder);
        bool hasGrinder = grinderPart != null && grinderPart.Built;
        if (grinderRig != null)
        {
            grinderRig.gameObject.SetActive(hasGrinder);
            if (hasGrinder)
            {
                PoseOf(PartKind.Grinder, grinderPart.Rotation, grinderPart.Origin, out Vector3 position, out Quaternion orientation);
                grinderRig.SetLocalPositionAndRotation(position, orientation);
            }
        }
        if (grinder != null) grinder.enabled = hasGrinder;
        if (grinderPart != null && views.TryGetValue(grinderPart.Id, out PartView gv) && gv != null) gv.SetVisible(!hasGrinder); // the rig is its look once built

        // The tractor beam starts at its part.
        ShipPart tractorPart = design.Find(PartKind.TractorBeam);
        if (tractor != null)
        {
            PartView tv = tractorPart != null && tractorPart.Built ? ViewOf(tractorPart) : null;
            tractor.SetEmitter(tv != null ? tv.Emitter : null);
        }
        Changed?.Invoke();
    }

    void ApplyToBody()
    {
        if (body == null || stats == null || stats.PartCount == 0) return;
        body.mass = Mathf.Max(1f, stats.Mass);
        body.centerOfMass = stats.Com.ToVector3();
        Vec3 m = stats.PrincipalMoments;
        body.inertiaTensor = new Vector3(Mathf.Max(0.01f, m.X), Mathf.Max(0.01f, m.Y), Mathf.Max(0.01f, m.Z));
        body.inertiaTensorRotation = Quaternion.LookRotation(stats.PrincipalAxisZ.ToVector3(), stats.PrincipalAxisY.ToVector3());
    }
}
