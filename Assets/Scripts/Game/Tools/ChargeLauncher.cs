using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The Charge launcher tool (key 3; keys 5 and 6 throw Vein and Seam charges, see VeinBlast). Every built Charge launcher on the ship works at once, each firing along its own +Z facing, so the ship
/// aims. Click and each launcher throws a charge (Charge): a canister that flies straight until it meets a body, sticks to it, beeps and blinks
/// for ten seconds (faster and faster), then blasts a rough crater out of the body and throws the blasted rock out as a chunk of its own
/// (BodyRefill, ChargeBlast). While the tool is in hand a translucent cluster shows where each launcher's charge would blast: the shape is the
/// charge's own (its seed is chosen when the launcher is made ready, so what you see is what you get), widened to what the body's voxels can
/// show, and red when the body is too coarse for the charge to do anything.
///
/// A charge costs ChargeRules.CostFor(blocks) of Explosive charge from the cargo (5 at one block, 45 at 27, 125 at 125; creative mode uses
/// none); with none, or a launcher too hot (it makes the Low heat of a Machinery part for a moment after each launch), it clicks and does not
/// fire. The ship is kicked back by the charge's momentum. The pure numbers are ChargeRules.
///
/// Floating origin: the aim is cast in FixedUpdate from the ship's physics pose and drawn in LateUpdate; the one world position it keeps between
/// the two is shifted by WorldOrigin.Shifted. Nothing else keeps a world position.
/// </summary>
[DefaultExecutionOrder(10)] // after ShipTools, which reads the fire button
public class ChargeLauncher : MonoBehaviour, IPartPanelSource
{
    [Header("Launch")]
    [Tooltip("Seconds before a launcher can throw again.")]
    [SerializeField, Range(0.2f, 10f)] float cooldownSeconds = 1.5f;
    [Tooltip("How fast a charge leaves the launcher, relative to the ship, in m/s. Keep it well under 1 km/s (CLAUDE.md, rule 8).")]
    [SerializeField, Range(5f, 200f)] float launchSpeed = ChargeRules.LaunchSpeed;
    [Tooltip("A multiplier on the kick the ship takes. 1 is a charge of a fifth of its cost in Mass thrown at the launch speed.")]
    [SerializeField, Min(0f)] float recoilScale = 1f;
    [Tooltip("The charge: a canister with a blinking lamp (made by Stardust/Build Game Scene). Empty: a plain ball.")]
    [SerializeField] Charge chargePrefab;
    [Tooltip("Hold the fire button to keep launching (one charge each cooldown). Off: one charge per click.")]
    [SerializeField] bool holdToRepeat;

    [Header("Preview")]
    [Tooltip("The see-through material the aim preview is drawn with (made by Stardust/Build Game Scene).")]
    [SerializeField] Material previewMaterial;
    [Tooltip("The sphere the preview's lobes are drawn as.")]
    [SerializeField] Mesh sphereMesh;
    [Tooltip("The lobes' tint. Keep the alpha low: the lobes overlap, and at 0.28 eight of them (two launchers aimed together: sixteen) stacked into a near-solid glow that hid the rock.")]
    [SerializeField] Color previewColour = new Color(1f, 0.55f, 0.15f, 0.05f);
    [Tooltip("The lobes' tint on a coarse body, where the crater is far bigger than the charge: fainter still, so it doesn't fill the view.")]
    [SerializeField] Color previewTooCoarse = new Color(1f, 0.55f, 0.15f, 0.02f);
    [Tooltip("The ring drawn on the surface around the blast's reach: it shows where and how wide without covering the rock.")]
    [SerializeField] Color ringColour = new Color(1f, 0.62f, 0.2f, 0.9f);
    [Tooltip("The ring's line width, as a fraction of the blast's radius (never under 8 cm).")]
    [SerializeField, Range(0.005f, 0.1f)] float ringWidth = 0.045f;

    [Header("Effects")]
    [Tooltip("Alpha-blended unlit particle material for the blast's dust (made by Stardust/Build Game Scene).")]
    [SerializeField] Material softMaterial;
    [Tooltip("Additive unlit particle material for the flash, sparks and shockwave (made by Stardust/Build Game Scene).")]
    [SerializeField] Material additiveMaterial;
    [Tooltip("The feel numbers of a blast, and its sounds.")]
    [SerializeField] ChargeTuning tuning = new ChargeTuning();

    /// <summary>One built launcher.</summary>
    sealed class Unit
    {
        public ShipPart Part;
        public PartView View;
        public int Blocks;
        public float Cooldown;
        public float Hot;
        public ulong NextSeed;
        // The aim, from the last physics step.
        public bool HasHit;
        public Vector3 HitPoint, HitNormal;
        public AsteroidBody HitBody;
        public float HitRadius;
        public bool Coarse;
        /// <summary>On a coarse body: the Mass of the chunk that breaks off (the charge's own blast), worked out for the seed MassSeed.</summary>
        public float ChunkMass;
        public ulong MassSeed;
        // The preview.
        public Transform Preview;
        public readonly List<Transform> Lobes = new List<Transform>();
        public readonly List<MeshRenderer> LobeRenderers = new List<MeshRenderer>();
        public LineRenderer Ring;
        public float RingRadius = -1f;
        public BlastShape Shape;
        public float ShapeRadius;
        public ulong ShapeSeed;
        /// <summary>What the aim is on (the Vein and Seam charges' readout), read a few times a second.</summary>
        public Matter AimMatter;
        public float AimReadAt;
    }

    ShipTools tools;
    ShipAssembly assembly;
    ShipBuildMode build;
    Ship ship;
    Rigidbody body;
    AudioSource sound;
    readonly Dictionary<int, Unit> units = new Dictionary<int, Unit>();
    readonly List<Unit> list = new List<Unit>();
    readonly List<int> gone = new List<int>();
    bool dirty = true;
    int launched;
    MaterialPropertyBlock block;
    readonly StringBuilder text = new StringBuilder(160);
    string notice;
    float noticeUntil;

    /// <summary>How many launchers are built.</summary>
    public int LauncherCount => list.Count;
    /// <summary>Charges launched since play started (for tests and readouts).</summary>
    public int ChargesLaunched => launched;

    void Awake()
    {
        tools = GetComponent<ShipTools>();
        assembly = GetComponent<ShipAssembly>();
        build = GetComponent<ShipBuildMode>();
        ship = GetComponent<Ship>();
        body = GetComponent<Rigidbody>();
        block = new MaterialPropertyBlock();
        var go = new GameObject("Charge launcher sound");
        go.transform.SetParent(transform, false);
        sound = go.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        ShipSound.Make3D(sound); // every ship sound is 3D and fades with distance
    }

    void OnEnable()
    {
        ChargeBlast.Tuning = tuning;
        if (softMaterial != null) ChargeFx.SoftMaterial = softMaterial;
        if (additiveMaterial != null) ChargeFx.AdditiveMaterial = additiveMaterial;
        if (sphereMesh != null) ChargeFx.SphereMesh = sphereMesh;
        WorldOrigin.Shifted += OnShifted;
        if (assembly != null)
        {
            assembly.Changed += MarkDirty;
            assembly.WasReset += MarkDirty;
        }
        dirty = true;
    }

    void OnDisable()
    {
        WorldOrigin.Shifted -= OnShifted;
        if (assembly != null)
        {
            assembly.Changed -= MarkDirty;
            assembly.WasReset -= MarkDirty;
        }
        foreach (Unit u in list) HidePreview(u);
    }

    void OnDestroy()
    {
        foreach (Unit u in units.Values) if (u.Preview != null) Destroy(u.Preview.gameObject);
    }

    void OnValidate() { if (Application.isPlaying) ChargeBlast.Tuning = tuning; }

    void MarkDirty() => dirty = true;

    /// <summary>The aim's one kept world position follows a floating-origin shift.</summary>
    void OnShifted(Vector3 delta)
    {
        foreach (Unit u in list) if (u.HasHit) u.HitPoint += delta;
    }

    void Refresh()
    {
        dirty = false;
        gone.Clear();
        foreach (int id in units.Keys) gone.Add(id);
        list.Clear();
        if (assembly != null && assembly.Design != null)
        {
            foreach (ShipPart part in assembly.Design.Parts)
            {
                if (!part.Built || part.Kind != PartKind.ChargeLauncher) continue;
                gone.Remove(part.Id);
                if (!units.TryGetValue(part.Id, out Unit unit))
                {
                    unit = new Unit { Part = part, NextSeed = NewSeed(part.Id) };
                    units[part.Id] = unit;
                }
                unit.Part = part;
                unit.Blocks = Mathf.Max(1, part.Footprint.Volume);
                unit.View = assembly.ViewOf(part);
                list.Add(unit);
            }
        }
        foreach (int id in gone)
        {
            if (units[id].Preview != null) Destroy(units[id].Preview.gameObject);
            units.Remove(id);
        }
    }

    /// <summary>A seed for the next charge's shape: from the clock and a counter, never from a position (CLAUDE.md, rule 4).</summary>
    ulong NewSeed(int partId) => SeedHash.Mix(unchecked((ulong)System.DateTime.UtcNow.Ticks) ^ ((ulong)partId * 0x9E3779B97F4A7C15UL) ^ ((ulong)(++seedCounter) << 17));
    int seedCounter;

    void Update()
    {
        if (dirty) Refresh();
        float dt = Time.deltaTime;
        bool selected = tools != null && ShipTools.IsCharge(tools.Selected);
        ChargeKind kind = tools != null ? ShipTools.ChargeOf(tools.Selected) : ChargeKind.Blast;
        IMatterStore storage = ship != null ? ship.Storage : null;
        bool creative = ship != null && ship.Creative;

        int hot = 0;
        foreach (Unit u in list)
        {
            u.Cooldown = Mathf.Max(0f, u.Cooldown - dt);
            u.Hot = Mathf.Max(0f, u.Hot - dt);
            if (IsHot(u)) hot++;
        }

        bool want = selected && tools != null && (holdToRepeat ? tools.FireHeld : tools.FirePressed);
        if (want) Fire(storage, creative, kind);

        if (selected && tools != null) tools.Status = Describe(storage, creative, hot, kind);
    }

    bool IsHot(Unit u) => assembly != null && assembly.Heat != null && assembly.Heat.IsShutdown(u.Part);

    void FixedUpdate()
    {
        // A launcher makes heat for a moment after each launch (PartHeat: Low for a Machinery part), more for a bigger one.
        if (assembly != null && assembly.Heat != null)
        {
            float kw = PartHeat.WorkKW(PartKind.ChargeLauncher);
            foreach (Unit u in list)
                if (u.Hot > 0f && !assembly.Heat.IsShutdown(u.Part)) assembly.Heat.Produce(u.Part, kw * u.Blocks);
        }
        Aim();
    }

    // ------------------------------------------------------------------ firing

    void Fire(IMatterStore storage, bool creative, ChargeKind kind, Unit only = null)
    {
        if (assembly == null || body == null) return;
        bool any = false, dry = false;
        foreach (Unit u in list)
        {
            if ((only != null && u != only) || u.Cooldown > 0f || u.View == null) continue;
            float cost = ChargeRules.CostFor(u.Blocks, kind);
            if (IsHot(u)) { dry = true; Say("<color=#FF6B5B>Too hot</color>"); continue; }
            if (!creative && (storage == null || storage.Amount(Matter.ExplosiveCharge) < cost - 1e-4f))
            {
                dry = true;
                Say("<color=#FF6B5B>Not enough Explosive charge</color>");
                continue;
            }
            if (!creative) storage.Take(Matter.ExplosiveCharge, cost, u.Part.Center); // from the bays nearest this launcher
            Launch(u, cost, kind);
            any = true;
        }
        if (any) Play(tuning.launch, tuning.launchVolume, Random.Range(0.85f, 1f));
        else if (dry) Play(tuning.dryClick, 0.6f, 0.8f);
    }

    // ------------------------------------------------------------------ the part panel

    Unit UnitOf(ShipPart part)
    {
        if (dirty) Refresh();
        return part != null && units.TryGetValue(part.Id, out Unit u) ? u : null;
    }

    /// <summary>Why this launcher can't throw a charge now (a panel button's text), or null when it can.</summary>
    public string FireRefusal(ShipPart part, ChargeKind kind = ChargeKind.Blast)
    {
        Unit u = UnitOf(part);
        if (u == null || !part.Built || u.View == null) return "Not built yet";
        if (IsHot(u)) return "Too hot";
        if (u.Cooldown > 0f) return "Reloading";
        bool creative = ship != null && ship.Creative;
        IMatterStore storage = ship != null ? ship.Storage : null;
        if (!creative && (storage == null || storage.Amount(Matter.ExplosiveCharge) < ChargeRules.CostFor(u.Blocks, kind) - 1e-4f)) return "Not enough Explosive charge";
        return null;
    }

    /// <summary>What is left of the wait until a launcher can throw again (the readiest one), 1 to 0, for the tools bar.</summary>
    public float ReloadLeft
    {
        get
        {
            float least = list.Count > 0 ? float.MaxValue : 0f;
            for (int i = 0; i < list.Count; i++) least = Mathf.Min(least, list[i].Cooldown);
            return ToolsBarRules.Sweep(least, cooldownSeconds);
        }
    }

    /// <summary>Launches one charge from this launcher along its own facing (any ship, flown or not), taking its Explosive charge from the ship's bays.</summary>
    public bool FireFromPanel(ShipPart part, ChargeKind kind = ChargeKind.Blast)
    {
        if (FireRefusal(part, kind) != null) return false;
        Fire(ship != null ? ship.Storage : null, ship != null && ship.Creative, kind, UnitOf(part));
        return true;
    }

    /// <summary>A Charge launcher's panel: its charge stock and a Launch button.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.ChargeLauncher) return;
        panel.Section("Charge launcher");
        panel.Readout("Explosive charge", () =>
        {
            if (ship != null && ship.Creative) return "Creative: none used";
            Unit u = UnitOf(part);
            float have = ship != null && ship.Storage != null ? ship.Storage.Amount(Matter.ExplosiveCharge) : 0f;
            float cost = ChargeRules.CostFor(u != null ? u.Blocks : 1);
            return have.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " (" + Mathf.FloorToInt(have / Mathf.Max(1f, cost)) + " charges)";
        });
        panel.Readout("Armed charges", () => Charge.Armed.Count.ToString());
        panel.Button(() => FireRefusal(part) ?? "Launch a charge", () => FireFromPanel(part), () => FireRefusal(part) == null);
        panel.Button(() => FireRefusal(part, ChargeKind.Vein) ?? "Launch a Vein charge", () => FireFromPanel(part, ChargeKind.Vein), () => FireRefusal(part, ChargeKind.Vein) == null);
        panel.Button(() => FireRefusal(part, ChargeKind.Seam) ?? "Launch a Seam charge", () => FireFromPanel(part, ChargeKind.Seam), () => FireRefusal(part, ChargeKind.Seam) == null);
    }

    void Launch(Unit u, float cost, ChargeKind kind)
    {
        Transform part = u.View.transform;
        Transform emitter = u.View.Emitter;
        Vector3 muzzle = emitter != null ? emitter.position : part.TransformPoint(0f, 0f, 0.7f);
        Vector3 forward = part.forward;
        Vector3 velocity = body.GetPointVelocity(muzzle) + forward * launchSpeed;
        Charge.Launch(chargePrefab, muzzle, velocity, body, u.Blocks, u.NextSeed, kind);
        u.NextSeed = NewSeed(u.Part.Id);
        u.Cooldown = cooldownSeconds;
        u.Hot = 0.6f;
        launched++;

        // The kick: a charge's worth of momentum against the launcher's facing, at the launcher (off the centre of mass it also spins the ship).
        Vector3 localDirection = part.localRotation * Vector3.forward;
        Vector3 pushPoint = body.position + body.rotation * part.localPosition;
        body.AddForceAtPosition(-(body.rotation * localDirection) * (cost * 0.2f * launchSpeed * recoilScale), pushPoint, ForceMode.Impulse);
        CameraShake.Kick(0.04f * Mathf.Pow(u.Blocks, 1f / 3f), 0.2f);
        Juice.Recoil(ship, 0.6f);
    }

    void Play(AudioClip clip, float volume, float pitch)
    {
        if (sound == null || clip == null) return;
        sound.pitch = pitch;
        sound.PlayOneShot(clip, volume);
    }

    void Say(string line)
    {
        notice = line;
        noticeUntil = Time.time + 1.5f;
    }

    // ------------------------------------------------------------------ aim and preview

    /// <summary>Casts each launcher's line from the ship's physics pose (not its interpolated transform, which is a step behind).</summary>
    void Aim()
    {
        bool selected = tools != null && ShipTools.IsCharge(tools.Selected) && (build == null || !build.Active);
        bool readMatter = selected && ShipTools.ChargeOf(tools.Selected) != ChargeKind.Blast;
        foreach (Unit u in list)
        {
            u.HasHit = false;
            if (!selected || u.View == null || body == null) continue;
            Transform part = u.View.transform;
            Transform emitter = u.View.Emitter;
            Vector3 emitterLocal = emitter != null && emitter != part ? Vector3.Scale(emitter.localPosition, part.localScale) : Vector3.zero; // the part is scaled to its tier
            Vector3 origin = body.position + body.rotation * (part.localPosition + part.localRotation * emitterLocal);
            Vector3 direction = body.rotation * (part.localRotation * Vector3.forward);
            if (!BodyRaycast.Raycast(new Ray(origin, direction), ChargeRules.FlightRange, body, out BodyHit hit)) continue;
            u.HasHit = true;
            u.HitPoint = hit.point;
            u.HitNormal = hit.normal.sqrMagnitude > 1e-6f ? hit.normal.normalized : -direction;
            if (Vector3.Dot(u.HitNormal, direction) > 0f) u.HitNormal = -u.HitNormal;
            u.HitBody = hit.body;
            if (readMatter && hit.body != null && Time.time >= u.AimReadAt)
            {
                u.AimReadAt = Time.time + 0.25f;
                CannonMakeup under = CannonSampling.Makeup(hit.body, hit.point - u.HitNormal * 0.3f, 0.35f);
                u.AimMatter = under != null ? under.Dominant : Matter.Regolith;
            }
            float nominal = ChargeRules.RadiusFor(u.Blocks);
            u.Coarse = false;
            u.HitRadius = nominal;
            if (hit.body != null)
            {
                float spacing = LocalDetail.DigSpacing(hit.body);
                if (spacing > 0f)
                {
                    u.HitRadius = ChargeRules.EffectiveRadius(nominal, spacing);
                    u.Coarse = ChargeRules.IsCoarse(nominal, spacing);
                }
            }
            if (u.Coarse && (u.MassSeed != u.NextSeed || u.ChunkMass <= 0f))
            {
                u.MassSeed = u.NextSeed;
                u.ChunkMass = ChargeRules.NominalMass(new BlastShape(u.NextSeed, nominal)) * (1f - ChargeRules.ChipShare);
            }
        }
    }

    void LateUpdate()
    {
        for (int k = 0; k < list.Count; k++)
        {
            Unit u = list[k];
            bool show = u.HasHit && tools != null && ShipTools.IsCharge(tools.Selected) && previewMaterial != null && sphereMesh != null;
            // Launchers side by side aim at nearly the same spot: one preview for them (stacked, their see-through lobes add up to a glow).
            for (int j = 0; j < k && show; j++)
                if (list[j].HasHit && (list[j].HitPoint - u.HitPoint).sqrMagnitude < 0.0625f * u.HitRadius * u.HitRadius) show = false;
            if (!show) { HidePreview(u); continue; }
            ShowPreview(u);
        }
    }

    void ShowPreview(Unit u)
    {
        if (u.Shape == null || u.ShapeSeed != u.NextSeed || !Mathf.Approximately(u.ShapeRadius, u.HitRadius))
        {
            u.Shape = new BlastShape(u.NextSeed, u.HitRadius);
            u.ShapeRadius = u.HitRadius;
            u.ShapeSeed = u.NextSeed;
        }
        if (u.Preview == null)
        {
            u.Preview = new GameObject("Charge preview").transform;
            u.Ring = MakeRing(u.Preview);
        }
        while (u.Lobes.Count < u.Shape.Lobes.Count)
        {
            var go = new GameObject("Lobe");
            go.transform.SetParent(u.Preview, false);
            go.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = previewMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            u.Lobes.Add(go.transform);
            u.LobeRenderers.Add(renderer);
        }
        u.Preview.gameObject.SetActive(true);
        // The preview sits on the surface facing out of it (placed from the aim every frame, so a floating-origin shift needs nothing). Set
        // before the lobes, which are its children but placed in world space.
        u.Preview.SetPositionAndRotation(u.HitPoint + u.HitNormal * 0.05f, Quaternion.LookRotation(u.HitNormal));

        Pose3 pose = Pose3.Facing(u.HitPoint.ToVec3(), u.HitNormal.ToVec3());
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 6f);
        ChargeKind kind = tools != null ? ShipTools.ChargeOf(tools.Selected) : ChargeKind.Blast;
        bool lobes = kind == ChargeKind.Blast; // a Vein or Seam charge's blast is shaped by the rock: only the ring shows
        Color colour = u.Coarse ? previewTooCoarse : previewColour;
        colour.a *= pulse;
        for (int i = 0; i < u.Lobes.Count; i++)
        {
            bool used = lobes && i < u.Shape.Lobes.Count;
            u.Lobes[i].gameObject.SetActive(used);
            if (!used) continue;
            BlastLobe lobe = u.Shape.Lobes[i];
            u.Lobes[i].position = pose.ToOuter(lobe.Centre).ToVector3();
            u.Lobes[i].localScale = Vector3.one * (2f * lobe.Radius);
            block.SetColor("_BaseColor", colour);
            block.SetColor("_Color", colour);
            u.LobeRenderers[i].SetPropertyBlock(block);
        }

        if (u.Ring != null)
        {
            Color ring = kind == ChargeKind.Vein ? new Color(0.4f, 1f, 0.5f, ringColour.a) : kind == ChargeKind.Seam ? new Color(0.7f, 0.55f, 1f, ringColour.a) : ringColour;
            ring.a *= pulse;
            // A Vein charge's ring is how far its vein is followed; a Seam charge's is the blast's own.
            float ringRadius = kind == ChargeKind.Vein ? ChargeRules.VeinReach(u.Blocks) : u.HitRadius;
            u.Ring.startColor = ring;
            u.Ring.endColor = ring;
            u.Ring.widthMultiplier = Mathf.Max(0.08f, ringRadius * ringWidth);
            if (!Mathf.Approximately(u.RingRadius, ringRadius))
            {
                u.RingRadius = ringRadius;
                for (int i = 0; i < RingPoints; i++)
                {
                    float a = i * Mathf.PI * 2f / RingPoints;
                    u.Ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * ringRadius);
                }
            }
        }
    }

    const int RingPoints = 64;
    static Material ringMaterial;

    /// <summary>A circle in the preview's XY plane (the surface), drawn as an unlit loop; ShowPreview sets its radius.</summary>
    static LineRenderer MakeRing(Transform preview)
    {
        var go = new GameObject("Reach ring");
        go.transform.SetParent(preview, false);
        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = RingPoints; // ShowPreview places them at the blast's radius
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (ringMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null) ringMaterial = new Material(shader) { name = "Charge reach ring" };
        }
        line.sharedMaterial = ringMaterial;
        return line;
    }

    static void HidePreview(Unit u)
    {
        if (u.Preview != null && u.Preview.gameObject.activeSelf) u.Preview.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ the tool panel

    /// <summary>The tool panel's lines: the charges left, then what the launchers are doing or what is wrong.</summary>
    string Describe(IMatterStore storage, bool creative, int hot, ChargeKind kind)
    {
        text.Clear();
        if (list.Count == 0)
        {
            text.Append("<color=#FF6B5B>No Charge launcher built</color>");
            return text.ToString();
        }
        float cost = 0f;
        foreach (Unit u in list) cost += ChargeRules.CostFor(u.Blocks, kind);
        float have = storage != null ? storage.Amount(Matter.ExplosiveCharge) : 0f;

        if (creative) text.Append("<color=#80E3FF>Creative:</color> no explosive used");
        else if (have >= cost - 1e-4f)
            text.Append("<color=#80E3FF>Explosive charge</color>  ").Append(Mathf.FloorToInt(have / Mathf.Max(1f, cost))).Append(" volleys")
                .Append("  <size=75%><color=#7B8794>").Append(cost.ToString("0")).Append(" each</color></size>");
        else text.Append("<color=#FF6B5B>Not enough Explosive charge</color>  <size=75%><color=#7B8794>need ").Append(cost.ToString("0")).Append(", craft more</color></size>");

        text.Append('\n');
        if (Time.time < noticeUntil && !string.IsNullOrEmpty(notice)) text.Append(notice);
        else if (hot > 0 && hot == list.Count) text.Append("<color=#FF6B5B>Too hot: the launcher has shut down</color>");
        else if (Charge.Armed.Count > 0)
        {
            float next = float.MaxValue;
            foreach (Charge c in Charge.Armed) next = Mathf.Min(next, c.FuseLeft);
            text.Append("<color=#FFB340>").Append(Charge.Armed.Count).Append(" armed</color>  <size=75%><color=#7B8794>next in ")
                .Append(next.ToString("0.0")).Append(" s</color></size>");
        }
        else
        {
            bool cooling = false, aimed = false;
            Unit coarse = null;
            foreach (Unit u in list) { if (u.Cooldown > 0f) cooling = true; if (u.HasHit) aimed = true; if (u.HasHit && u.Coarse && coarse == null) coarse = u; }
            Unit aim = null;
            foreach (Unit u in list) if (u.HasHit && u.HitBody != null) { aim = u; break; }
            if (kind != ChargeKind.Blast && aim != null)
            {
                string matter = "<color=#" + ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(aim.AimMatter)) + ">" + MatterInfo.DisplayName(aim.AimMatter) + "</color>";
                if (kind == ChargeKind.Vein) text.Append("<color=#C9D1D9>Cuts free the ").Append(matter).Append(" vein it lands on</color>");
                else if (!ChargeRules.SeamWorksOn(aim.HitBody.VisibleMass)) text.Append("<color=#FF6B5B>Too big: a Seam charge can't split a planet</color>");
                else text.Append("<color=#C9D1D9>Splits the body into its elements, the cover rock blown away</color>");
            }
            else if (kind != ChargeKind.Blast)
                text.Append("<size=80%><color=#7B8794>").Append(kind == ChargeKind.Vein ? "Aim at an element's vein and click" : "Aim at a body and click").Append("</color></size>");
            else if (coarse != null)
                text.Append("<color=#C9D1D9>Coarse body: ").Append(coarse.HitRadius.ToString("0")).Append(" m crater, a ~").Append(Mathf.RoundToInt(coarse.ChunkMass / 10f) * 10)
                    .Append(" Mass chunk breaks off</color>");
            else if (cooling) text.Append("<size=80%><color=#7B8794>Reloading</color></size>");
            else if (aimed) text.Append("<size=80%><color=#7B8794>Click to launch</color></size>");
            else text.Append("<size=80%><color=#7B8794>Aim at a body and click to launch</color></size>");
        }
        return text.ToString();
    }
}
