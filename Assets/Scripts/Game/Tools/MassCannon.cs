using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// The Mass cannon tool (key 1). Every built Mass cannon on the ship works at once, each firing along its own +Z facing, so the ship aims. Hold the
/// left mouse button and each cannon charges up (rings along its barrel light up back to front, a whine rises, the barrel glows, vents hiss) and
/// fires once a second: a slug leaves the muzzle with a flash, a shockwave ring, a boom and a smoke puff, the barrel slides back and eases forward,
/// the camera shakes, and the ship is kicked back for real: an impulse equal to the slug's momentum, applied at the cannon's position against its
/// facing, so a cannon off the ship's centre also spins it (and the gyroscopes have to work).
///
/// A shot uses ammo from the cargo (1 Mass of Kinetic ammo per block of cannon, or else Regolith slugs, which chip a quarter as much); creative
/// mode uses none. With no ammo, or a cannon too hot (it makes the Low heat of a Machinery part while it charges and fires), it won't start a shot,
/// and the tool panel says why. Let go before half the charge and the shot is called off; past it the shot goes anyway.
///
/// What the slug does where it lands is CannonImpact (a crater, chips, dust, the push); the chips are ChipBody, collected at the grinder by
/// ChipCollector and towed with ChipTow. The pure numbers are CannonRules and CannonCycle. Floating origin: nothing here keeps a world position
/// between frames; the effects are children of the cannon or world-space particles WorldOrigin shifts itself.
/// </summary>
[DefaultExecutionOrder(10)] // after ShipTools, which reads the fire button
public class MassCannon : MonoBehaviour, IPartPanelSource
{
    [Header("Cycle")]
    [Tooltip("Seconds from the start of one shot's charge-up to the next. PARTS.md: 1 shot a second.")]
    [SerializeField, Range(0.2f, 5f)] float shotSeconds = CannonRules.ShotSeconds;
    [Tooltip("The share of the cycle spent charging; the rest the barrel spends easing forward.")]
    [SerializeField, Range(0.3f, 0.9f)] float chargeShare = CannonRules.ChargeShare;
    [Tooltip("Letting go of fire before this much of the charge calls the shot off; past it the shot goes anyway.")]
    [SerializeField, Range(0f, 1f)] float commit = 0.5f;
    [Tooltip("How far into the charge the vents hiss (the shot follows right after).")]
    [SerializeField, Range(0.3f, 0.98f)] float ventAt = 0.82f;

    [Header("Slug and effect")]
    [Tooltip("How fast the slug leaves the muzzle, relative to the ship, in m/s. Keep it under 1 km/s (CLAUDE.md, rule 8).")]
    [SerializeField, Range(50f, 900f)] float muzzleSpeed = CannonRules.MuzzleSpeed;
    [Tooltip("The slug: a glowing tracer with a trail (made by Stardust/Build Game Scene). Empty: an invisible slug.")]
    [SerializeField] CannonSlug slugPrefab;
    [Tooltip("The chip: a Rigidbody rock (made by Stardust/Build Game Scene). Empty: plain cubes.")]
    [SerializeField] ChipBody chipPrefab;
    [Tooltip("A multiplier on the ship's recoil. 1 is the slug's whole momentum (Mass times speed), applied at the cannon.")]
    [SerializeField, Min(0f)] float recoilScale = 1f;
    [Tooltip("A multiplier on the push the target takes. 1 is the slug's whole momentum.")]
    [SerializeField, Min(0f)] float pushScale = 1f;
    [Tooltip("A multiplier on the Mass a crater removes. 1 is 5 Mass per block of cannon (a quarter for a Regolith slug).")]
    [SerializeField, Min(0f)] float craterMassScale = 1f;
    [Tooltip("A multiplier on the crater's radius. A sphere edit about a voxel wide removes less rock than its volume, so this is tuned until a shot " +
             "really takes about its Mass (the chips carry only what the body's recount says came off, whatever this is).")]
    [SerializeField, Range(0.5f, 3f)] float craterRadiusScale = 1.3f; // measured at 0.5 m voxels: 1 takes ~0.2 Mass a shot, 1.15 ~3, 1.35 ~6, 1.5 ~13
    [Tooltip("How fast chips leave the surface, in m/s (a chip drifts at 0.5 to 1.4 times this, in a cone round the surface's normal).")]
    [SerializeField, Min(0f)] float chipSpeed = 5f;

    [Header("Camera shake")]
    [Tooltip("The shake of the camera when the cannon fires, in metres, for a one block cannon (0.05 is a light thump, 0.3 a big blast).")]
    [SerializeField, Min(0f)] float shotShake = 0.12f;
    [Tooltip("How long the shot's shake lasts, in seconds.")]
    [SerializeField, Min(0.05f)] float shotShakeSeconds = 0.35f;
    [Tooltip("The shake of the camera when a slug lands at point blank, in metres; it falls off with distance.")]
    [SerializeField, Min(0f)] float impactShake = 0.1f;

    [Header("Effects")]
    [Tooltip("Alpha-blended unlit particle material for smoke and dust (made by Stardust/Build Game Scene).")]
    [SerializeField] Material softMaterial;
    [Tooltip("Additive unlit particle material for flashes, sparks and the shockwave (made by Stardust/Build Game Scene).")]
    [SerializeField] Material additiveMaterial;
    [Tooltip("The sphere the puffs and flashes are drawn as.")]
    [SerializeField] Mesh sphereMesh;

    [Header("Sound")]
    [Tooltip("A looping whine that rises in pitch and volume as the shot charges.")]
    [SerializeField] AudioClip chargeWhine;
    [Tooltip("The steam hiss just before the shot.")]
    [SerializeField] AudioClip ventHiss;
    [Tooltip("The heavy boom of the shot.")]
    [SerializeField] AudioClip boom;
    [Tooltip("The mechanical clack of the shot (the breech slamming).")]
    [SerializeField] AudioClip clack;
    [Tooltip("A click when the cannon goes off with no ammo left (or is too hot).")]
    [SerializeField] AudioClip dryClick;
    [Tooltip("The thud of a slug landing (heard in the world, fading with distance).")]
    [SerializeField] AudioClip impact;
    [SerializeField, Range(0f, 1f)] float whineVolume = 0.35f;
    [SerializeField] Vector2 whinePitch = new Vector2(0.6f, 1.9f);
    [SerializeField, Range(0f, 1f)] float boomVolume = 0.9f;
    [SerializeField, Range(0.3f, 1.5f)] float boomPitch = 0.75f;
    [SerializeField, Range(0f, 1f)] float clackVolume = 0.7f;
    [SerializeField, Range(0f, 1f)] float ventVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] float impactVolume = 0.8f;

    /// <summary>One built cannon.</summary>
    sealed class Unit
    {
        public ShipPart Part;
        public CannonCycle Cycle;
        public CannonView View;
        public int Blocks;
        public bool Vented;
        /// <summary>The panel's Fire was pressed: the cannon charges and fires one shot even with the fire button up.</summary>
        public bool PanelShot;
    }

    ShipTools tools;
    ShipAssembly assembly;
    Ship ship;
    Rigidbody body;
    readonly Dictionary<int, Unit> units = new Dictionary<int, Unit>();
    readonly List<Unit> list = new List<Unit>();
    readonly List<int> gone = new List<int>();
    bool dirty = true;
    AudioSource whineSource, boomSource, clackSource, ventSource;
    float whineLevel;
    readonly StringBuilder text = new StringBuilder(160);

    /// <summary>How many cannons are built.</summary>
    public int CannonCount => list.Count;
    /// <summary>The most charged any cannon is right now (0 to 1).</summary>
    public float Charge { get; private set; }
    /// <summary>Shots fired since play started (for tests and readouts).</summary>
    public int ShotsFired { get; private set; }

    void Awake()
    {
        tools = GetComponent<ShipTools>();
        assembly = GetComponent<ShipAssembly>();
        ship = GetComponent<Ship>();
        body = GetComponent<Rigidbody>();
        whineSource = MakeSource("Cannon whine", true);
        boomSource = MakeSource("Cannon boom", false);
        clackSource = MakeSource("Cannon clack", false);
        ventSource = MakeSource("Cannon vent", false);
    }

    AudioSource MakeSource(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        ShipSound.Make3D(source); // every ship sound is 3D and fades with distance
        source.volume = 0f;
        return source;
    }

    void OnEnable()
    {
        ChipSpray.Template = chipPrefab;
        CannonEffects.SoftMaterial = softMaterial;
        CannonEffects.AdditiveMaterial = additiveMaterial;
        CannonEffects.SphereMesh = sphereMesh;
        if (assembly != null)
        {
            assembly.Changed += MarkDirty;
            assembly.WasReset += MarkDirty;
        }
        dirty = true;
    }

    void OnDisable()
    {
        if (assembly != null)
        {
            assembly.Changed -= MarkDirty;
            assembly.WasReset -= MarkDirty;
        }
        if (whineSource != null) { whineSource.Stop(); whineSource.volume = 0f; }
        whineLevel = 0f;
        foreach (Unit u in list) u.Cycle.Reset();
    }

    void MarkDirty() => dirty = true;

    /// <summary>Makes a unit for each built cannon (keeping the ones already there, and their shot in progress) and drops the ones that are gone.</summary>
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
                if (!part.Built || part.Kind != PartKind.MassCannon) continue;
                gone.Remove(part.Id);
                if (!units.TryGetValue(part.Id, out Unit unit))
                {
                    unit = new Unit { Part = part, Cycle = new CannonCycle(shotSeconds, chargeShare, commit) };
                    units[part.Id] = unit;
                }
                unit.Part = part;
                unit.Blocks = Mathf.Max(1, part.Footprint.Volume);
                PartView view = assembly.ViewOf(part);
                unit.View = view != null ? view.GetComponent<CannonView>() : null;
                if (unit.View != null) unit.View.SetScale(Mathf.Pow(unit.Blocks, 1f / 3f));
                list.Add(unit);
            }
        }
        foreach (int id in gone) units.Remove(id);
    }

    void Update()
    {
        CannonChipLedger.Tick();
        if (dirty) Refresh();
        float dt = Time.deltaTime;
        bool selected = tools != null && tools.Selected == ToolKind.MassCannon;
        bool wantFire = selected && tools.FireHeld;
        IMatterStore storage = ship != null ? ship.Storage : null;
        bool creative = ship != null && ship.Creative;

        float charge = 0f;
        bool anyCharging = false;
        int hot = 0;
        foreach (Unit u in list)
        {
            bool isHot = IsHot(u);
            if (isHot) hot++;
            bool canFire = !isHot && Ammo(u, storage, creative) != CannonAmmo.None;
            if (u.Cycle.Step(dt, wantFire || u.PanelShot, canFire)) Fire(u, storage, creative, isHot);
            if (u.PanelShot && (u.Cycle.Phase == CannonPhase.Recovering || (u.Cycle.Phase == CannonPhase.Charging && u.Cycle.Charge >= commit) || (u.Cycle.Phase == CannonPhase.Idle && !canFire))) u.PanelShot = false; // past the commit point the shot goes anyway

            bool charging = u.Cycle.Phase == CannonPhase.Charging;
            if (u.View != null) u.View.Pose(u.Cycle.Charge, charging);
            if (charging)
            {
                charge = Mathf.Max(charge, u.Cycle.Charge);
                if (!u.Cycle.Unwinding) anyCharging = true;
                if (!u.Vented && !u.Cycle.Unwinding && u.Cycle.Charge >= ventAt)
                {
                    u.Vented = true;
                    if (u.View != null) u.View.Vent();
                    Play(ventSource, ventHiss, ventVolume, Random.Range(0.95f, 1.1f));
                }
            }
            else if (u.Cycle.Phase == CannonPhase.Idle) u.Vented = false;
        }
        Charge = charge;
        UpdateWhine(dt, charge, anyCharging);

        if (selected && tools != null) tools.Status = Describe(storage, creative, hot);
    }

    // ------------------------------------------------------------------ the part panel

    Unit UnitOf(ShipPart part)
    {
        if (dirty) Refresh();
        return part != null && units.TryGetValue(part.Id, out Unit u) ? u : null;
    }

    /// <summary>Why this cannon can't fire a shot now (a panel button's text), or null when it can.</summary>
    public string FireRefusal(ShipPart part)
    {
        Unit u = UnitOf(part);
        if (u == null || !part.Built) return "Not built yet";
        if (IsHot(u)) return "Too hot";
        if (u.Cycle.Busy || u.PanelShot) return "Firing";
        if (Ammo(u, ship != null ? ship.Storage : null, ship != null && ship.Creative) == CannonAmmo.None) return "No ammo";
        return null;
    }

    /// <summary>Fires this cannon once, along its own facing, from the panel (any ship, flown or not): it charges and the shot goes, drawing the ship's ammo.</summary>
    public bool FireFromPanel(ShipPart part)
    {
        if (FireRefusal(part) != null) return false;
        UnitOf(part).PanelShot = true;
        return true;
    }

    /// <summary>A Mass cannon's panel: ammo, its state and a Fire button (one shot along the part's facing).</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.MassCannon) return;
        panel.Section("Mass cannon");
        panel.Readout("Ammo", () =>
        {
            Unit u = UnitOf(part);
            if (ship != null && ship.Creative) return "Creative: none used";
            IMatterStore storage = ship != null ? ship.Storage : null;
            int blocks = u != null ? u.Blocks : 1;
            float kinetic = storage != null ? storage.Amount(Matter.KineticAmmo) : 0f, slugs = storage != null ? storage.Amount(Matter.RegolithSlug) : 0f;
            return CannonRules.ShotsLeft(kinetic, blocks) + " kinetic, " + CannonRules.ShotsLeft(slugs, blocks) + " slug shots";
        });
        panel.Readout("State", () => { Unit u = UnitOf(part); return u == null || !part.Built ? "-" : u.Cycle.Phase == CannonPhase.Charging ? "Charging " + Mathf.RoundToInt(u.Cycle.Charge * 100f) + "%" : u.Cycle.Phase == CannonPhase.Recovering ? "Recovering" : "Ready"; });
        panel.Button(() => FireRefusal(part) ?? "Fire (one shot)", () => FireFromPanel(part), () => FireRefusal(part) == null);
    }

    bool IsHot(Unit u) => assembly != null && assembly.Heat != null && assembly.Heat.IsShutdown(u.Part);

    /// <summary>The ammo this cannon would use for a shot now.</summary>
    static CannonAmmo Ammo(Unit u, IMatterStore storage, bool creative)
    {
        if (creative) return CannonAmmo.Kinetic;
        if (storage == null) return CannonAmmo.None;
        return CannonRules.Pick(storage.Amount(Matter.KineticAmmo), storage.Amount(Matter.RegolithSlug), CannonRules.AmmoPerShot(u.Blocks));
    }

    void FixedUpdate()
    {
        // The cannon makes heat while it charges and fires (PartHeat: Low for a Machinery part), more for a bigger cannon: its parts are heavier, too.
        if (assembly == null || assembly.Heat == null) return;
        float kw = PartHeat.WorkKW(PartKind.MassCannon);
        foreach (Unit u in list)
            if (u.Cycle.Busy && !assembly.Heat.IsShutdown(u.Part)) assembly.Heat.Produce(u.Part, kw * u.Blocks);
    }

    void Fire(Unit u, IMatterStore storage, bool creative, bool hot)
    {
        CannonAmmo ammo = hot ? CannonAmmo.None : Ammo(u, storage, creative);
        PartView partView = assembly.ViewOf(u.Part);
        if (ammo == CannonAmmo.None || partView == null)
        {
            Play(clackSource, dryClick, clackVolume, 0.8f); // a dry shot: the breech slams on nothing
            if (u.View != null) u.View.Fired(u.Cycle.RecoverSeconds * 0.4f);
            return;
        }
        if (!creative)
            storage.Take(ammo == CannonAmmo.Kinetic ? Matter.KineticAmmo : Matter.RegolithSlug, CannonRules.AmmoPerShot(u.Blocks), u.Part.Center); // from the bays nearest this cannon
        ShotsFired++;

        Transform part = partView.transform;
        Vector3 muzzle = u.View != null ? u.View.Muzzle.position : part.TransformPoint(0f, 0f, 1f);
        Vector3 forward = part.forward;
        float slugMass = CannonRules.SlugMass(u.Blocks);

        var shot = new CannonImpact.Shot
        {
            Blocks = u.Blocks,
            Ammo = ammo,
            SlugMass = slugMass,
            CraterMass = CannonRules.CraterMass(u.Blocks, ammo) * craterMassScale,
            ChipSpeed = chipSpeed,
            PushScale = pushScale,
            ShakeStrength = impactShake * Mathf.Pow(u.Blocks, 1f / 3f),
            ImpactClip = impact,
            ImpactVolume = impactVolume,
            CraterRadiusScale = craterRadiusScale,
        };
        Vector3 velocity = body.GetPointVelocity(muzzle) + forward * muzzleSpeed;
        CannonSlug.Launch(slugPrefab, muzzle, velocity, body, shot);

        // The kick: the slug's momentum against the cannon's facing, at the cannon, in the ship's physics pose. Off the centre of mass it spins the ship.
        Vector3 localDirection = part.localRotation * Vector3.forward;
        Vector3 pushPoint = body.position + body.rotation * part.localPosition;
        body.AddForceAtPosition(-(body.rotation * localDirection) * (slugMass * muzzleSpeed * recoilScale), pushPoint, ForceMode.Impulse);

        if (u.View != null) u.View.Fired(u.Cycle.RecoverSeconds);
        CameraShake.Kick(shotShake * Mathf.Pow(u.Blocks, 1f / 3f), shotShakeSeconds);
        Juice.Recoil(ship, Mathf.Min(2f, Mathf.Pow(u.Blocks, 1f / 3f)));
        Play(boomSource, boom, boomVolume, boomPitch * Random.Range(0.95f, 1.05f));
        Play(clackSource, clack, clackVolume, Random.Range(0.9f, 1.05f));
        u.Vented = false;
    }

    static void Play(AudioSource source, AudioClip clip, float volume, float pitch)
    {
        if (source == null || clip == null) return;
        source.pitch = pitch;
        source.PlayOneShot(clip, volume);
    }

    void UpdateWhine(float dt, float charge, bool charging)
    {
        if (whineSource == null || chargeWhine == null) return;
        float target = charging ? Mathf.Lerp(0.2f, 1f, charge) : 0f;
        whineLevel = Mathf.MoveTowards(whineLevel, target, dt * (target > whineLevel ? 6f : 4f));
        if (whineLevel > 0.01f)
        {
            if (whineSource.clip != chargeWhine) whineSource.clip = chargeWhine;
            if (!whineSource.isPlaying) whineSource.Play();
            whineSource.volume = whineVolume * whineLevel;
            whineSource.pitch = Mathf.Lerp(whinePitch.x, whinePitch.y, charging ? charge : whineLevel);
        }
        else if (whineSource.isPlaying) whineSource.Stop();
    }

    /// <summary>The tool panel's lines: the ammo and shots left, then the charge or what is wrong.</summary>
    string Describe(IMatterStore storage, bool creative, int hot)
    {
        text.Clear();
        int blocks = 0;
        foreach (Unit u in list) blocks += u.Blocks;
        float kinetic = storage != null ? storage.Amount(Matter.KineticAmmo) : 0f;
        float slugs = storage != null ? storage.Amount(Matter.RegolithSlug) : 0f;
        bool hasAmmo = creative || kinetic >= CannonRules.AmmoPerShot(blocks) - 1e-4f || slugs >= CannonRules.AmmoPerShot(blocks) - 1e-4f;

        if (creative) text.Append("<color=#80E3FF>Creative:</color> no ammo used");
        else if (CannonRules.ShotsLeft(kinetic, blocks) > 0)
            text.Append("<color=#80E3FF>Kinetic ammo</color>  ").Append(CannonRules.ShotsLeft(kinetic, blocks)).Append(" shots");
        else if (CannonRules.ShotsLeft(slugs, blocks) > 0)
            text.Append("<color=#80E3FF>Regolith slugs</color>  ").Append(CannonRules.ShotsLeft(slugs, blocks)).Append(" shots  <size=75%><color=#7B8794>a quarter as strong</color></size>");
        else text.Append("<color=#FF6B5B>No ammo</color>  <size=75%><color=#7B8794>craft Kinetic ammo or Regolith slugs</color></size>");

        text.Append('\n');
        if (hot > 0 && hot == list.Count) text.Append("<color=#FF6B5B>Too hot: ").Append(hot == 1 ? "the cannon has" : "the cannons have").Append(" shut down</color>");
        else if (hot > 0) text.Append("<color=#FF6B5B>").Append(hot).Append(" cannon").Append(hot == 1 ? "" : "s").Append(" too hot</color>  <size=75%><color=#7B8794>the rest fire</color></size>");
        else if (Charge > 0.001f) AppendBar(Charge);
        else if (!hasAmmo) text.Append("<size=80%><color=#7B8794>Hold left mouse to fire once you have ammo</color></size>");
        else text.Append("<size=80%><color=#7B8794>Hold left mouse to fire</color></size>");
        return text.ToString();
    }

    void AppendBar(float charge)
    {
        const int cells = 24;
        int lit = Mathf.Clamp(Mathf.RoundToInt(charge * cells), 0, cells);
        text.Append("<color=#80E3FF>");
        for (int i = 0; i < lit; i++) text.Append('|');
        text.Append("</color><color=#3A4650>");
        for (int i = lit; i < cells; i++) text.Append('|');
        text.Append("</color>");
    }
}
