using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Runs every mooring clamp on the ship (PARTS.md Mooring clamp). The Ship map's Clamp key (L) engages all the clamps, or lets go if they
/// are engaged. While engaged, a clamp with a body in its reach (a short box out of its facing face, found by overlap and by the
/// body's voxels) locks the body to the ship with the same weld a cargo bay uses (BodyWeld): the body is frozen where it is, moves with
/// the ship exactly, and its Mass joins the ship's. A weld rather than a FixedJoint, because a joint between two bodies stretches,
/// gives and jitters, and the weld holds a body perfectly still against the ship. Each clamp that is holding draws 10 kW
/// (PowerUser.Clamps). The body is let go on L again, when power runs out (the clamps stay off until L is pressed again), when a clamp
/// is shut down by heat, and for any clamp that is destroyed or removed (the body stays held while another clamp still has it).
/// While engaged, every clamp that isn't holding shows a guide beam (ClampBeam) out of its face to help line up: it stops at what it
/// hits (never the ship's own parts) and is coloured by whether it touches a body the clamp could grab. Put it on the ship root.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class MooringClamps : MonoBehaviour, IPartPanelSource
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls). Its Ship map's Clamp action engages and lets go of the clamps.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Reach")]
    [Tooltip("Seconds between looks for a body in a clamp's reach while the clamps are engaged.")]
    [SerializeField, Range(0.05f, 1f)] float probeInterval = 0.2f;
    [Tooltip("Seconds the HUD keeps saying the clamps let go because the power ran out.")]
    [SerializeField, Min(0f)] float lostPowerShownSeconds = 4f;

    [Header("Guide beam")]
    [Tooltip("Unlit additive material for the guide beams and their hit markers (the tether beam's). Empty: a plain unlit one is made at run time.")]
    [SerializeField] Material beamMaterial;
    [Tooltip("Width of a guide beam, in metres.")]
    [SerializeField, Min(0.005f)] float beamWidth = 0.05f;
    [Tooltip("Radius of the ring drawn where a beam lands, in metres.")]
    [SerializeField, Min(0.02f)] float markerRadius = 0.2f;
    [Tooltip("How many clamps' beams are raycast each frame; with more clamps than this they take turns, so many clamps stay cheap.")]
    [SerializeField, Range(1, 8)] int castsPerFrame = 2;

    ShipAssembly assembly;
    Rigidbody body;
    ShipControls actions;
    Ship ship;
    InputAction aClamp;
    readonly List<ShipPart> clamps = new List<ShipPart>();
    readonly Dictionary<ShipPart, AsteroidBody> grips = new Dictionary<ShipPart, AsteroidBody>();
    readonly Dictionary<AsteroidBody, BodyWeld> welds = new Dictionary<AsteroidBody, BodyWeld>();
    readonly List<ShipPart> scratch = new List<ShipPart>();
    readonly Collider[] overlaps = new Collider[32];
    /// <summary>The clamps that are engaged (each one on its own: the panel engages one, the L key all of them).</summary>
    readonly HashSet<ShipPart> armed = new HashSet<ShipPart>();
    bool engaged => armed.Count > 0;
    bool powered = true, syncing;
    float probeTimer, lostPowerAt = -100f;
    readonly Dictionary<ShipPart, ClampGuide> beams = new Dictionary<ShipPart, ClampGuide>();
    int castCursor;
    bool beamsVisible;

    /// <summary>Built mooring clamps on the ship.</summary>
    public int Count => clamps.Count;
    /// <summary>The clamps are engaged (L): they grip any body that touches them.</summary>
    public bool Engaged => engaged;
    /// <summary>How many clamps are holding a body.</summary>
    public int Holding => grips.Count;
    /// <summary>How many bodies are held.</summary>
    public int HeldBodies => welds.Count;
    /// <summary>The clamps let go lately because the ship ran out of power.</summary>
    public bool LostPowerRecently => Time.time - lostPowerAt < lostPowerShownSeconds;

    /// <summary>The Mass of the bodies the clamps hold.</summary>
    public float HeldMass
    {
        get
        {
            float mass = 0f;
            foreach (BodyWeld weld in welds.Values) if (weld.Alive) mass += weld.Mass;
            return mass;
        }
    }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        body = GetComponent<Rigidbody>();
        ship = GetComponent<Ship>();
    }

    void OnEnable()
    {
        if (controls != null)
        {
            actions = ShipControls.Shared(controls, actionMap);
            aClamp = actions["Clamp"];
            actions.Enable();
        }
        assembly.Changed += Sync;
        Sync();
    }

    void OnDisable()
    {
        assembly.Changed -= Sync;
        // The welds stay: a ship that is switched off (frozen, carried) keeps what it holds, which is hidden with it.
        foreach (ClampGuide guide in beams.Values) guide.Destroy();
        beams.Clear();
        beamsVisible = false;
        clamps.Clear();
    }

    bool IsShutDown(ShipPart part) => assembly.Heat != null && assembly.Heat.IsShutdown(part);

    /// <summary>Lists the built clamps, and lets go for any clamp that is gone (a destroyed or removed clamp holds nothing). Changes nothing when the clamps are the same.</summary>
    void Sync()
    {
        if (syncing || assembly.Design == null) return;
        syncing = true;
        for (int i = clamps.Count - 1; i >= 0; i--)
        {
            if (clamps[i].Built && InDesign(clamps[i])) continue;
            ReleaseGrip(clamps[i]);
            armed.Remove(clamps[i]);
            DropBeam(clamps[i]);
            clamps.RemoveAt(i);
        }
        foreach (ShipPart part in assembly.Design.Parts)
            if (part.Kind == PartKind.MooringClamp && part.Built && !clamps.Contains(part)) clamps.Add(part);
        syncing = false;
    }

    bool InDesign(ShipPart part)
    {
        foreach (ShipPart p in assembly.Design.Parts) if (p == part) return true;
        return false;
    }

    void Update()
    {
        if (aClamp != null && (ship == null || ship.IsPiloted) && aClamp.WasPressedThisFrame()) Toggle();
    }

    /// <summary>Draws the guide beams of the clamps that are free while the clamps are engaged, and hides them otherwise (clamps off, build mode, a clamp that is holding or too hot).</summary>
    void LateUpdate()
    {
        if (!engaged || clamps.Count == 0 || assembly.Building)
        {
            if (beamsVisible) HideBeams();
            return;
        }
        beamsVisible = true;
        CastBeams();
        foreach (ShipPart clamp in clamps)
        {
            if (!beams.TryGetValue(clamp, out ClampGuide guide)) continue;
            if (!armed.Contains(clamp) || grips.ContainsKey(clamp) || IsShutDown(clamp)) guide.Hide();
            else if (guide.Valid) guide.Draw(transform);
        }
    }

    void HideBeams()
    {
        beamsVisible = false;
        foreach (ClampGuide guide in beams.Values) guide.Hide();
    }

    /// <summary>Raycasts the beams of the next few free clamps, taking turns so a ship with many clamps pays for only castsPerFrame casts a frame.</summary>
    void CastBeams()
    {
        int count = clamps.Count, casts = 0;
        for (int i = 0; i < count && casts < castsPerFrame; i++)
        {
            castCursor = (castCursor + 1) % count;
            ShipPart clamp = clamps[castCursor];
            if (!armed.Contains(clamp) || grips.ContainsKey(clamp) || IsShutDown(clamp)) continue;
            ClampGuide guide = GuideFor(clamp);
            if (guide == null) return;
            Cast(guide);
            casts++;
        }
    }

    /// <summary>Casts one beam: stops at the first thing it hits that isn't the ship, and says whether that is a body this clamp could grab.</summary>
    void Cast(ClampGuide guide)
    {
        var ray = new Ray(transform.TransformPoint(guide.LocalOrigin), transform.TransformDirection(guide.LocalDirection));
        bool hit = BodyRaycast.Raycast(ray, ClampBeam.MaxLength, body, out BodyHit found); // the ship's own colliders are skipped
        bool grabbable = hit && found.body != null && Free(found.body);
        guide.Set(hit, found.distance, ClampBeam.Tint(hit, grabbable, found.distance), hit ? transform.InverseTransformDirection(found.normal) : Vector3.zero);
    }

    ClampGuide GuideFor(ShipPart clamp)
    {
        if (beams.TryGetValue(clamp, out ClampGuide guide)) return guide;
        if (beamMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default"); // unlit, takes the line's colours
            if (shader == null) return null;
            beamMaterial = new Material(shader);
        }
        guide = new ClampGuide(transform, clamp, beamMaterial, beamWidth, markerRadius);
        beams[clamp] = guide;
        return guide;
    }

    void DropBeam(ShipPart clamp)
    {
        if (!beams.TryGetValue(clamp, out ClampGuide guide)) return;
        guide.Destroy();
        beams.Remove(clamp);
    }

    /// <summary>Whether the clamps hold this body now.</summary>
    public bool Holds(AsteroidBody held) => held != null && welds.ContainsKey(held);

    /// <summary>Lets go of a held body (every clamp that has it), cleanly: its Mass leaves the ship and it keeps the ship's speed. False when the clamps weren't holding it.</summary>
    public bool LetGo(AsteroidBody held)
    {
        if (held == null || !welds.TryGetValue(held, out BodyWeld weld)) return false;
        scratch.Clear();
        foreach (KeyValuePair<ShipPart, AsteroidBody> grip in grips) if (grip.Value == held) scratch.Add(grip.Key);
        foreach (ShipPart clamp in scratch) grips.Remove(clamp);
        scratch.Clear();
        Release(weld, held);
        return true;
    }

    /// <summary>The L key: engages every clamp, or lets go of everything if any is engaged.</summary>
    public void Toggle()
    {
        if (engaged) ReleaseEveryClamp();
        else EngageAll();
    }

    /// <summary>Engages every clamp of the ship (they grip any body that touches them).</summary>
    public void EngageAll()
    {
        foreach (ShipPart clamp in clamps) armed.Add(clamp);
        if (engaged) probeTimer = 0f;
    }

    /// <summary>Disengages every clamp and lets go of every body they hold.</summary>
    public void ReleaseEveryClamp()
    {
        armed.Clear();
        ReleaseAll();
    }

    /// <summary>One clamp is engaged.</summary>
    public bool IsEngaged(ShipPart clamp) => clamp != null && armed.Contains(clamp);

    /// <summary>The clamp is holding a body.</summary>
    public bool IsHolding(ShipPart clamp) => clamp != null && grips.ContainsKey(clamp);

    /// <summary>Engages or disengages one clamp. Disengaging lets go of what it held (the body is released when no other clamp still has it).</summary>
    public bool SetEngaged(ShipPart clamp, bool on)
    {
        if (clamp == null || !clamps.Contains(clamp)) return false;
        if (on) { armed.Add(clamp); probeTimer = 0f; }
        else { armed.Remove(clamp); ReleaseGrip(clamp); }
        return true;
    }

    /// <summary>A mooring clamp's panel: engaged, what it holds, and Engage / Release for this clamp and for all of the ship's.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.MooringClamp) return;
        panel.Section("Mooring clamp");
        panel.Readout("State", () => !part.Built ? "Not built yet" : IsHolding(part) ? "Holding " + HeldName(part) : IsEngaged(part) ? "Engaged, nothing in reach" : "Released");
        panel.Readout("Ship's clamps", () => Holding + " holding, " + armed.Count + " of " + clamps.Count + " engaged");
        panel.Button("Engage this clamp", () => SetEngaged(part, true), () => part.Built && clamps.Contains(part) && !IsEngaged(part));
        panel.Button("Release this clamp", () => SetEngaged(part, false), () => IsEngaged(part));
        panel.Button("All clamps: Engage", EngageAll, () => clamps.Count > 0);
        panel.Button("All clamps: Release", ReleaseEveryClamp, () => armed.Count > 0 || welds.Count > 0);
    }

    string HeldName(ShipPart clamp)
    {
        if (!grips.TryGetValue(clamp, out AsteroidBody held) || held == null) return "a body";
        return held.name + (welds.TryGetValue(held, out BodyWeld weld) && weld.Alive ? " (" + weld.Mass.ToString("0") + " Mass)" : "");
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.MooringClamps.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (!engaged) return;
        if (clamps.Count == 0) { armed.Clear(); return; }

        DropDeadBodies();
        scratch.Clear();
        foreach (ShipPart part in grips.Keys) if (IsShutDown(part)) scratch.Add(part);
        foreach (ShipPart part in scratch) ReleaseGrip(part);
        scratch.Clear();

        float draw = 0f;
        foreach (ShipPart gripping in grips.Keys) draw += gripping.PowerUse;
        powered = draw <= 0f || assembly.Power == null || assembly.Power.Draw(PowerUser.Clamps, draw);
        if (!powered)
        {
            armed.Clear();
            lostPowerAt = Time.time;
            ReleaseAll();
            return;
        }

        probeTimer -= Time.fixedDeltaTime;
        if (probeTimer > 0f) return;
        probeTimer = probeInterval;
        foreach (ShipPart clamp in clamps)
        {
            if (!armed.Contains(clamp) || grips.ContainsKey(clamp) || IsShutDown(clamp)) continue;
            AsteroidBody found = FindBody(clamp);
            if (found != null) Grip(clamp, found);
        }
    }

    /// <summary>The first free body in the clamp's reach: by the colliders in its box, else by the voxels along its facing.</summary>
    AsteroidBody FindBody(ShipPart clamp)
    {
        CargoGeometry.ClampProbe(clamp, out Vec3 centre, out Vec3 half);
        int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(new Vector3(centre.X, centre.Y, centre.Z)), new Vector3(half.X, half.Y, half.Z),
            overlaps, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            AsteroidBody found = overlaps[i].GetComponentInParent<AsteroidBody>();
            if (Free(found)) return found;
        }

        Vec3 middle = clamp.Center;
        Vector3 origin = transform.TransformPoint(new Vector3(middle.X, middle.Y, middle.Z));
        Int3 facing = clamp.Facing;
        Vector3 direction = transform.TransformDirection(new Vector3(facing.X, facing.Y, facing.Z));
        if (BodyRaycast.Raycast(new Ray(origin, direction), CargoGeometry.FaceDistance(clamp) + CargoGeometry.ClampReach, body, out BodyHit hit) && Free(hit.body)) return hit.body;
        return null;
    }

    /// <summary>The body can be gripped: it is one of ours already (another clamp holds it) or nothing holds it.</summary>
    bool Free(AsteroidBody found) => found != null && found.isActiveAndEnabled && (welds.ContainsKey(found) || !BodyWeld.IsHeld(found));

    void Grip(ShipPart clamp, AsteroidBody found)
    {
        if (!welds.TryGetValue(found, out BodyWeld weld))
        {
            if (!found.HasComposition) return; // its Mass isn't counted yet: the next look will do
            weld = BodyWeld.Create(body, found);
            if (weld == null) return;
            welds[found] = weld;
            weld.Clamped = true;
            assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
            Clunk(false, 1f); // the first clamp to take hold
        }
        grips[clamp] = found;
        CountGrips(found);
    }

    /// <summary>A clamp lets go; the body is released when no other clamp still holds it.</summary>
    void ReleaseGrip(ShipPart clamp)
    {
        if (!grips.TryGetValue(clamp, out AsteroidBody held)) return;
        grips.Remove(clamp);
        foreach (AsteroidBody other in grips.Values) if (other == held) return;
        if (welds.TryGetValue(held, out BodyWeld weld)) Release(weld, held);
    }

    void ReleaseAll()
    {
        grips.Clear();
        var all = new List<KeyValuePair<AsteroidBody, BodyWeld>>(welds);
        foreach (KeyValuePair<AsteroidBody, BodyWeld> pair in all) Release(pair.Value, pair.Key);
    }


    /// <summary>Lets go of every body the clamps hold (the player flies another ship).</summary>
    public void LetGoOfEverything() => ReleaseAll();

    void CountGrips(AsteroidBody held)
    {
        if (!welds.TryGetValue(held, out BodyWeld weld)) return;
        int n = 0;
        foreach (AsteroidBody b in grips.Values) if (b == held) n++;
        weld.Grips = Mathf.Max(1, n);
    }


    /// <summary>Holds a body with the clamps again (a load: it was held when the game was saved). Null when the ship has no clamp or the body can't be held.</summary>
    public BodyWeld WeldBody(AsteroidBody found)
    {
        Sync();
        if (found == null || clamps.Count == 0) return null;
        BodyWeld weld = BodyWeld.Create(body, found);
        if (weld == null) return null;
        weld.Clamped = true;
        welds[found] = weld;
        assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
        AssignGrips(weld);
        foreach (ShipPart clamp in clamps) armed.Add(clamp); // a load: the clamps are engaged as they were
        return weld;
    }

    /// <summary>The clamps nearest a body (as many as held it, at least one) hold it.</summary>
    void AssignGrips(BodyWeld weld)
    {
        var free = new List<ShipPart>();
        foreach (ShipPart clamp in clamps) if (!grips.ContainsKey(clamp)) free.Add(clamp);
        Vec3 c = new Vec3(weld.LocalCentre.x, weld.LocalCentre.y, weld.LocalCentre.z);
        free.Sort((a, b) => (a.Center - c).Magnitude.CompareTo((b.Center - c).Magnitude));
        for (int i = 0; i < Mathf.Max(1, weld.Grips) && i < free.Count; i++) grips[free[i]] = weld.Body;
        CountGrips(weld.Body);
    }

    /// <summary>The bodies the clamps hold, for a save.</summary>
    public void CollectWelds(List<BodyWeld> into)
    {
        foreach (BodyWeld weld in welds.Values) if (weld.Alive) into.Add(weld);
    }

    AudioSource clunkSource;

    /// <summary>The chunk of a clamp taking hold, or a lighter clack and hiss of air when it lets go. 3D, on the ship.</summary>
    void Clunk(bool release, float volume)
    {
        if (!isActiveAndEnabled) return;
        if (clunkSource == null)
        {
            var go = new GameObject("Clamp clunk");
            go.transform.SetParent(transform, false);
            clunkSource = ShipSound.Make3D(go.AddComponent<AudioSource>());
            clunkSource.playOnAwake = false;
            clunkSource.loop = false;
        }
        clunkSource.pitch = 1f;
        // A heavy steel latch with a little hydraulic air (grabbing), or mostly the air and a softer latch (letting go). Imported clips if the pack is there.
        AudioClip latch = SoundBank.ClampLatch, hiss = SoundBank.ClampHiss;
        if (release) { clunkSource.PlayOneShot(hiss, volume * 0.9f); clunkSource.PlayOneShot(latch, volume * 0.45f); }
        else { clunkSource.PlayOneShot(latch, volume); clunkSource.PlayOneShot(hiss, volume * 0.5f); }
    }

    void Release(BodyWeld weld, AsteroidBody held)
    {
        Clunk(true, 0.8f);
        welds.Remove(held);
        assembly.ClearCarried(weld);
        weld.Release();
    }

    /// <summary>A held body that was destroyed (the grinder took it, say) frees its clamps.</summary>
    void DropDeadBodies()
    {
        List<KeyValuePair<AsteroidBody, BodyWeld>> dead = null;
        foreach (KeyValuePair<AsteroidBody, BodyWeld> pair in welds)
            if (!pair.Value.Alive) (dead ??= new List<KeyValuePair<AsteroidBody, BodyWeld>>()).Add(pair);
        if (dead == null) return;
        foreach (KeyValuePair<AsteroidBody, BodyWeld> pair in dead)
        {
            scratch.Clear();
            foreach (KeyValuePair<ShipPart, AsteroidBody> grip in grips) if (grip.Value == pair.Key) scratch.Add(grip.Key);
            foreach (ShipPart clamp in scratch) grips.Remove(clamp);
            scratch.Clear();
            Release(pair.Value, pair.Key);
        }
    }
}
