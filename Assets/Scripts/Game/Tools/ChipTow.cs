using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Towing chips with the tractor beam. The tractor itself latches only onto voxel bodies, so this is the same tether for a chip: aim at a chip
/// and press the Tractor key (F) with nothing else latched and the tether catches it; the Reel keys (R in, G out) wind it, and the key again lets
/// go. The aim is the tractor's (the camera's centre when orbiting, the tractor part's facing otherwise), and the chip is found with a sphere cast
/// over a small radius, so a chip does not need to be hit dead centre. If a body is closer to the aim than the chip, the tractor has the body.
///
/// It runs right after TowingTether. When a chip is nearer than the body the tractor has just latched this very press, the tractor is let go
/// and the chip taken instead; a press while a chip is held lets the chip go, and lets go of what the tractor latched in that press too.
///
/// The tether is a rope like the tractor's: slack until the chip is further than the rest length, then a spring and damper that pull the two
/// ends together with equal and opposite force. It uses the tractor's electricity and makes the tractor part's heat while it holds, and lets
/// go if the tractor overheats or has no power for a second. Chips are light, so the pull is gentle and capped by Max Acceleration.
/// </summary>
[DefaultExecutionOrder(100)]
public class ChipTow : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): Tractor catches and lets go, Reel winds the tether in and out.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Aim")]
    [Tooltip("How wide a net the aim casts for a chip, in metres of radius.")]
    [SerializeField, Range(0.1f, 3f)] float aimRadius = 0.9f;

    [Header("Tether")]
    [Tooltip("Spring stiffness per kilogram of chip, in 1/s squared: how hard it pulls for each metre of stretch.")]
    [SerializeField, Min(1f)] float stiffness = 30f;
    [Tooltip("Damping as a fraction of critical: 1 stops the swing at once, lower rings for longer.")]
    [SerializeField, Range(0.1f, 2f)] float dampingRatio = 0.9f;
    [Tooltip("The strongest the tether accelerates the chip, in m/s squared.")]
    [SerializeField, Min(1f)] float maxAcceleration = 40f;
    [Tooltip("How fast the tether reels in and out, in m/s.")]
    [SerializeField, Min(0f)] float reelSpeed = 10f;
    [Tooltip("The tether snaps when the ends are this far apart, in metres.")]
    [SerializeField, Min(10f)] float breakDistance = 100f;
    [Tooltip("Seconds without power before the tether lets go.")]
    [SerializeField, Min(0.1f)] float unpoweredReleaseSeconds = 1f;

    [Header("Beam")]
    [Tooltip("Unlit additive material for the beam (made by Stardust/Build Game Scene).")]
    [SerializeField] Material beamMaterial;
    [SerializeField] Color calmColor = new Color(0.45f, 1f, 0.7f, 0.9f);
    [SerializeField] Color strainedColor = new Color(1f, 0.75f, 0.2f, 0.95f);
    [SerializeField, Range(0.02f, 0.5f)] float beamWidth = 0.08f;

    const float MaxOmega = 25f; // rad/s: the stiffest the spring may be for the chip's mass
    const int BeamPoints = 8;

    TowingTether tractor;
    ShipPower power;
    ShipAssembly assembly;
    Rigidbody shipBody;
    OrbitCamera orbit;
    ShipControls actions;
    InputAction aTractor, aReel;
    LineRenderer line;
    ChipBody held;
    float rest, reelInput, unpoweredFor, strain;
    bool wasLatched;
    readonly RaycastHit[] hits = new RaycastHit[32];

    /// <summary>True while a chip is on the tether.</summary>
    public bool Holding => held != null && !held.Collected;

    void Awake()
    {
        tractor = GetComponent<TowingTether>();
        power = GetComponent<ShipPower>();
        assembly = GetComponent<ShipAssembly>();
        shipBody = GetComponent<Rigidbody>();
        orbit = GetComponent<OrbitCamera>();
        var go = new GameObject("Chip tether");
        go.transform.SetParent(transform, false);
        line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true; // rebuilt from transforms every frame, so a shift needs nothing (CLAUDE.md, rule 5)
        line.positionCount = BeamPoints;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (beamMaterial != null) line.sharedMaterial = beamMaterial;
        line.enabled = false;
    }

    void OnEnable()
    {
        if (controls == null) return;
        actions = ShipControls.Shared(controls, actionMap);
        aTractor = actions.FindAction("Tractor");
        aReel = actions.FindAction("Reel");
        actions.Enable();
    }

    void OnDisable()
    {
        Release();
        actions?.Dispose();
        actions = null;
        aTractor = aReel = null;
    }

    /// <summary>Lets go of the chip.</summary>
    public void Release()
    {
        held = null;
        unpoweredFor = strain = 0f;
        if (line != null) line.enabled = false;
    }

    void Update()
    {
        if (tractor == null || !tractor.Installed) { if (held != null) Release(); return; }
        if (held != null && (held.Collected || held.Body == null)) Release();

        bool inputOn = tractor.InputEnabled && aTractor != null;
        bool pressed = inputOn && aTractor.WasPressedThisFrame();
        reelInput = inputOn && aReel != null ? aReel.ReadValue<float>() : 0f;

        if (pressed)
        {
            if (held != null)
            {
                Release();
                if (tractor.Latched && !wasLatched) tractor.Release(); // that press latched the tractor onto a body behind it: not wanted
            }
            else if (!tractor.BeamHasKey) TryGrab();
        }
    }

    void TryGrab()
    {
        if (tractor.Overheated) return;
        Vector3 emitter = tractor.EmitterPosition;
        Camera cam = Camera.main;
        Ray ray;
        float lead = 0f;
        if (orbit != null && orbit.Active && cam != null)
        {
            ray = new Ray(cam.transform.position, cam.transform.forward); // orbiting: what the camera looks at
            lead = Vector3.Distance(ray.origin, emitter);
        }
        else ray = new Ray(emitter, tractor.AimForward);

        int count = Physics.SphereCastNonAlloc(ray, aimRadius, hits, tractor.Range + lead, 1 << ChipBody.Layer, QueryTriggerInteraction.Ignore);
        ChipBody best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hits[i];
            ChipBody chip = h.collider != null ? h.collider.GetComponentInParent<ChipBody>() : null;
            if (chip == null || chip.Collected || h.distance >= bestDistance) continue;
            if ((chip.transform.position - emitter).sqrMagnitude > tractor.Range * tractor.Range) continue;
            best = chip;
            bestDistance = h.distance;
        }
        if (best == null) return;

        // A body nearer to the aim than the chip is the tractor's.
        if (BodyRaycast.Raycast(ray, tractor.Range + lead, shipBody, out BodyHit body) && body.distance < bestDistance - 0.5f) return;

        if (tractor.Latched && !wasLatched) tractor.Release("chip"); // the tractor latched a body behind the chip in this same press
        held = best;
        rest = Mathf.Clamp(Vector3.Distance(best.transform.position, emitter), 0f, tractor.Range);
        unpoweredFor = strain = 0f;
        held.Body.WakeUp();
    }

    void FixedUpdate()
    {
        if (held == null) return;
        if (held.Collected || held.Body == null || tractor == null || tractor.Overheated) { Release(); return; }
        float dt = Time.fixedDeltaTime;

        // Electricity: the tractor's. Without it the tether is slack, and after a second it lets go.
        if (power != null && !power.Draw(PowerUser.TowingTether, ShipPower.ChipTowId, tractor.PowerKW)) // its own requester, apart from the tether
        {
            unpoweredFor += dt;
            strain = 0f;
            if (unpoweredFor >= unpoweredReleaseSeconds) Release();
            return;
        }
        unpoweredFor = 0f;
        ShipPart tractorPart = assembly != null && assembly.Design != null ? assembly.Design.Find(PartKind.TowingTether) : null;
        if (tractorPart != null) assembly.Heat?.Produce(tractorPart, PartHeat.WorkKW(tractorPart));

        Rigidbody chip = held.Body;
        Vector3 nose = shipBody.position + shipBody.rotation * transform.InverseTransformPoint(tractor.EmitterPosition);
        Vector3 delta = chip.position - nose;
        float distance = delta.magnitude;
        if (distance > breakDistance) { Release(); return; }

        if (reelInput > 0.01f) rest = Mathf.Max(0f, Mathf.Min(rest, distance) - reelInput * reelSpeed * dt);
        else if (reelInput < -0.01f) rest = Mathf.Min(tractor.Range, rest - reelInput * reelSpeed * dt);

        float stretch = distance - rest;
        strain = 0f;
        if (stretch <= 0f || distance < 1e-3f) return;
        Vector3 dir = delta / distance;
        float chipMass = Mathf.Max(0.01f, chip.mass), shipMass = Mathf.Max(0.01f, shipBody.mass);
        float reduced = chipMass * shipMass / (chipMass + shipMass);
        float k = Mathf.Min(stiffness * reduced, reduced * MaxOmega * MaxOmega);
        float c = 2f * dampingRatio * Mathf.Sqrt(k * reduced);
        float closing = Vector3.Dot(chip.linearVelocity - shipBody.GetPointVelocity(nose), dir); // > 0: moving apart
        float cap = maxAcceleration * chipMass * tractor.Strength;
        float force = Mathf.Clamp(k * stretch + c * closing, 0f, cap);
        if (!float.IsFinite(force) || force <= 0f) return;
        chip.AddForce(-dir * force, ForceMode.Force);
        shipBody.AddForceAtPosition(dir * force, nose, ForceMode.Force);
        strain = Mathf.Clamp01(force / cap);
    }

    void LateUpdate()
    {
        wasLatched = tractor != null && tractor.Latched;
        if (line == null) return;
        if (held == null || held.Collected) { if (line.enabled) line.enabled = false; return; }

        Vector3 a = tractor.EmitterPosition;
        Vector3 b = held.transform.position;
        line.enabled = true;
        float sag = Mathf.Clamp(rest - Vector3.Distance(a, b), 0f, 4f) * 0.35f;
        for (int i = 0; i < BeamPoints; i++)
        {
            float f = i / (float)(BeamPoints - 1);
            line.SetPosition(i, Vector3.Lerp(a, b, f) + Vector3.down * (sag * 4f * f * (1f - f)));
        }
        Color color = Color.Lerp(calmColor, strainedColor, strain);
        float pulse = 1f + 0.12f * Mathf.Sin(Time.time * (6f + strain * 14f));
        line.startColor = color;
        line.endColor = color;
        line.startWidth = beamWidth * pulse;
        line.endWidth = beamWidth * 0.6f * pulse;
    }
}
