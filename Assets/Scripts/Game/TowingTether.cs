using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The tractor: a physical tether between the ship's nose and a point on a body (it replaces the grinder's old "feed").
///
/// Aim at a body (ship forward in the chase camera, the screen centre in the orbit camera, up to Range) and press the
/// Tractor key to latch onto the point you're aiming at; press it again to let go. The point is kept in the body's own space,
/// so it rides along as the body tumbles. The tether is a rope: nothing while it's slack, and once it's longer than its
/// rest length a spring-damper pulls the two ends together, with the same force on the ship and on the body at their
/// attach points (so the body's Mass is felt, and the ship swings and lags in turns). The force is capped, also to what the ship can take (TetherRules), and the damping
/// follows the pair's reduced mass so it stays well behaved for a light rock and a heavy one alike.
///
/// Reel in or out with the Reel action (hold R to reel in, G to reel out). Fully reeled in, the tether stops being a spring and
/// steers the body's velocity (relative to the ship) toward drifting into the harvest zone at 0.1 m/s per tier, lined up on its
/// centre line, which is what the old feed did: the body is held against the face and followed as it melts away, never driven in
/// faster than the grinder melts it. Cargo being full doesn't matter here: towing never looks at the storage.
///
/// The beam starts at the ship's tractor part (SetEmitter, called by ShipAssembly; a ship with no tractor part has no tractor), and
/// aims along that part's facing. Held mode lines the body up on the grinder part's harvest zone wherever that sits on the ship.
///
/// The beam uses electricity while it is latched (100 kW, from the ship's ShipPower). Unpowered it pulls nothing and doesn't reel; after
/// Unpowered Release Seconds (3) without power it lets go of the body. It makes heat while it is latched (the ship's IShipHeat); if its
/// part overheats it lets go at once and won't latch again until it has cooled.
///
/// The tether lets go by itself when the body is removed, when it is too far away, and it moves to the other half when the
/// body is split under the attach point. Everything is called by the player's key, or from code (TryLatch, LatchTo, Release).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class TowingTether : MonoBehaviour, IPartPanelSource
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): Tractor latches and releases, Reel winds the tether in and out. Empty: the settings' copy of the asset.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Targeting")]
    [Tooltip("How far from the nose a body can be latched, in metres. It's also the longest the tether reels out to.")]
    [SerializeField, Range(10f, 200f)] float range = 60f;

    [Header("Tether")]
    [Tooltip("Spring stiffness, in N per metre of stretch beyond the rest length. Lowered automatically for very light bodies, so the spring can't go unstable.")]
    [SerializeField, Min(0f)] float stiffness = 2000f;
    [Tooltip("Damping as a fraction of critical damping for the ship and body together: 1 stops the swing at once, lower rings for longer.")]
    [SerializeField, Range(0.1f, 2f)] float dampingRatio = 0.8f;
    [Tooltip("Strongest pull of the tether, in newtons. The ship's thrusters give 5,000 N at tier 1 (4 m/s² on 1,250 Mass), so a body of ~800 Mass can just be hauled at full thrust.")]
    [SerializeField, Min(1f)] float maxForce = 10000f;
    [Tooltip("Speed the tether reels in and out at, in m/s.")]
    [SerializeField, Min(0f)] float reelSpeed = 8f;
    [Tooltip("The tether snaps when the ends are this far apart, in metres.")]
    [SerializeField, Min(10f)] float breakDistance = 100f;
    [Tooltip("Reeled in to less than half this rest length, in metres, the tether holds the body in place at the ship instead of pulling on a cable.")]
    [SerializeField, Min(0.5f)] float holdBlendLength = 8f;
    [Tooltip("While held against the grinder, the body's acceleration is capped at this, in m/s².")]
    [SerializeField, Min(0f)] float holdAcceleration = 1.5f;
    [Tooltip("Held: how fast the body drifts into the grinder, in m/s per grinder tier. 0.1 matches the melt rate (a 1 m layer melts in 10 s at tier 1), so rock is never pushed in faster than it melts.")]
    [SerializeField, Min(0f)] float approachSpeedPerTier = 0.1f;
    [Tooltip("Held: once the rock is within this gap of the grinder's zone, in metres, the body is lined up and fed in at the approach speed; further out it is brought in quickly.")]
    [SerializeField, Min(0.25f)] float holdFeedGap = 1.5f;
    [Tooltip("Held: the fastest the body is brought in while the gap is wide, in m/s.")]
    [SerializeField, Min(0.5f)] float holdCloseSpeed = 5f;

    float heldGap = float.PositiveInfinity, heldGapTimer;

    [Header("Power")]
    [Tooltip("Seconds the tether may go without power before it lets go of the body.")]
    [SerializeField, Min(0.5f)] float unpoweredReleaseSeconds = 3f;

    [Header("Beam")]
    [SerializeField] LineRenderer line;
    [Tooltip("Unlit additive material for the beam (made by Stardust/Build Game Scene).")]
    [SerializeField] Material beamMaterial;
    [SerializeField] Color calmColor = new Color(0.35f, 0.95f, 1f, 0.9f);
    [SerializeField] Color strainedColor = new Color(1f, 0.75f, 0.2f, 0.95f);
    [SerializeField] Color overloadColor = new Color(1f, 0.25f, 0.15f, 1f);
    [SerializeField, Range(0.02f, 1f)] float beamWidth = 0.18f;

    const float MaxOmega = 20f;        // rad/s: the stiffest the spring may be for the bodies' reduced mass (see FixedUpdate)
    const float ProbeInterval = 0.4f;  // seconds between checks that the attach point is still on the body it was made on
    const int BeamPoints = 12;

    // ---- state
    Rigidbody shipBody;
    Grinder grinder;
    ShipPower power;
    ShipAssembly assembly;
    ShipPart tractorPart;
    OrbitCamera orbit;
    Transform emitter;
    bool hasEmitterSetting, inputEnabled = true;
    ShipControls actions;
    Ship ship;
    InputAction aTractor, aReel;
    AsteroidBody latchedBody;
    Rigidbody latchedRb;
    RigidbodyInterpolation latchedInterpolation;
    float latchedDepenetration;
    /// <summary>While latched, a rock that overlaps the ship is eased out of it at this speed (m/s), not shot out.</summary>
    const float EaseOutSpeed = 1.5f;
    bool goingRound;
    Vector3 localPoint, localNormal = Vector3.up;
    float restLength, tension, lastForce, reelInput, nextProbe, unpoweredFor, panelReelDirection, panelReelUntil;
    bool reelMoving;

    // ---- public state
    /// <summary>True while the tether is attached to a body.</summary>
    public bool Latched => latchedBody != null;
    /// <summary>False while latched with no electricity: the tether is slack and won't reel. It lets go after Unpowered Release Seconds.</summary>
    public bool Powered => unpoweredFor <= 0f;
    public AsteroidBody LatchedBody => latchedBody;
    /// <summary>How hard the tether is pulling, 0 (slack) to 1 (at its maximum force), smoothed a little.</summary>
    public float Tension => tension;
    /// <summary>The tether's rest length in metres: what the reel sets (it pulls when the ends are further apart than this).</summary>
    public float TetherLength => restLength;
    /// <summary>The distance between the two ends now, in metres (0 when not latched).</summary>
    public float Distance { get; private set; }
    /// <summary>The force the tether applied in the last physics step, in newtons.</summary>
    public float Force => lastForce;
    public float Range => range;
    /// <summary>The ship has a Tractor beam as well: the tractor key is the beam's, and the tether latches from its panel or the tools bar (the key still lets it go).</summary>
    public bool BeamHasKey => ship != null && ship.Beam != null && ship.Beam.Installed;
    /// <summary>The unlit, additive material beams are drawn with.</summary>
    public Material BeamMaterial => beamMaterial;
    /// <summary>What the tractor part's tier multiplies the pull by (its blocks times the size bonus; 1 at tier 1): a bigger beam pulls harder and so tows more Mass. Its range stays.</summary>
    public float Strength => tractorPart != null ? tractorPart.OutputScale : 1f;
    /// <summary>The strongest pull the beam gives, in newtons (its force cap times its tier's strength): what a tug works out the Mass it can tow from.</summary>
    public float MaxPull => maxForce * Strength;
    /// <summary>What the beam draws while latched, in kW (100 kW a block of its part).</summary>
    public float PowerKW => tractorPart != null ? tractorPart.PowerUse : PartDef.Of(PartKind.TowingTether).PowerUse;
    /// <summary>0 on a long cable, 1 fully reeled in; from 0.5 on the body is held in place at the ship.</summary>
    public float Held => Latched ? HoldBlend() : 0f;
    /// <summary>True while the reel is actually winding (a reel key is down and the tether can still move that way).</summary>
    public bool Reeling => Latched && reelMoving;
    /// <summary>The body under the aim within range (null when there isn't one, or while latched).</summary>
    public AsteroidBody Target { get; private set; }
    public Vector3 TargetPoint { get; private set; }
    Vector3 targetNormal = Vector3.up;

    /// <summary>The tether has attached to a body.</summary>
    public event Action<AsteroidBody> Attached;
    /// <summary>The tether has let go; the argument says why ("released", "delivered", "body removed", "tether snapped"...).</summary>
    public event Action<string> Detached;
    /// <summary>A short message for the player (nothing to latch, still scanning...).</summary>
    public event Action<string> Notice;

    /// <summary>Where the beam starts: the tractor part's emitter, or (with none set) the middle of the grinder's front face.</summary>
    public Vector3 EmitterPosition => emitter != null ? emitter.position : transform.TransformPoint(EmitterLocal);
    Vector3 EmitterLocal => emitter != null ? transform.InverseTransformPoint(emitter.position) : new Vector3(0f, 0f, (grinder != null ? grinder.Width : 5f) * 0.5f);
    /// <summary>The way the beam points: the tractor part's facing (the ship's forward when none is set).</summary>
    public Vector3 AimForward => emitter != null ? emitter.forward : transform.forward;
    /// <summary>False when the ship has no tractor part: nothing latches, and the player's keys do nothing.</summary>
    public bool Installed => !hasEmitterSetting || emitter != null;
    /// <summary>True while the tractor part is shut down for being too hot: it won't latch and lets go of a body.</summary>
    public bool Overheated => tractorPart != null && assembly != null && assembly.Heat != null && assembly.Heat.IsShutdown(tractorPart);
    /// <summary>Whether the tractor keys (latch, reel) are read. Off in build mode, where the same keys mean other things.</summary>
    public bool InputEnabled { get => inputEnabled && (ship == null || ship.IsPiloted); set => inputEnabled = value; }

    /// <summary>
    /// Sets the tractor part's emitter (its +Z is the beam's direction). Null: the ship has no tractor, and a latched body is let go.
    /// A ship nobody calls this on (no parts) keeps the old beam, from the grinder's front face.
    /// </summary>
    public void SetEmitter(Transform part)
    {
        hasEmitterSetting = true;
        emitter = part;
        if (assembly == null) assembly = GetComponent<ShipAssembly>();
        tractorPart = part != null && assembly != null && assembly.Design != null ? assembly.Design.Find(PartKind.TowingTether) : null;
        if (part == null) { Release("no towing tether"); Target = null; }
    }

    void Awake()
    {
        shipBody = GetComponent<Rigidbody>();
        grinder = GetComponent<Grinder>();
        power = GetComponent<ShipPower>();
        assembly = GetComponent<ShipAssembly>();
        orbit = GetComponent<OrbitCamera>();
        ship = GetComponent<Ship>();
        EnsureLine();
    }

    void EnsureLine()
    {
        if (line == null)
        {
            var go = new GameObject("Tractor beam");
            go.transform.SetParent(transform, false);
            line = go.AddComponent<LineRenderer>();
        }
        line.useWorldSpace = true;
        line.positionCount = BeamPoints;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (beamMaterial != null) line.sharedMaterial = beamMaterial;
        line.enabled = false;
    }

    void Start()
    {
        ColliderBaker.Track(shipBody); // so a body near the ship has its collider pieces on at once, whatever the half-second scan says
    }

    void OnEnable()
    {
        WorldOrigin.Shifted += OnOriginShifted;
        actions = ShipControls.Shared(controls != null ? controls : GameSettings.Controls, actionMap);
        if (actions == null) return;
        aTractor = actions["Tractor"];
        aReel = actions["Reel"];
        actions.Enable();
    }

    /// <summary>TargetPoint is a world position kept between scans (CLAUDE.md, Floating origin).</summary>
    void OnOriginShifted(Vector3 delta) => TargetPoint += delta;

    void OnDisable()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        Release("disabled");
        actions?.Dispose();
        actions = null;
        aTractor = aReel = null;
    }

    // ------------------------------------------------------------------ public controls

    /// <summary>Latches onto whatever is under the aim, if it's a counted body within range. Returns whether it did.</summary>
    public bool TryLatch()
    {
        if (!Installed) { Notice?.Invoke("No Towing Tether fitted"); return false; }
        if (Latched) return false;
        if (Overheated) { Notice?.Invoke("Towing Tether too hot: it can't latch until it cools"); return false; }
        ScanNow();
        if (Target == null) { Notice?.Invoke("Nothing in tether range"); return false; }
        return LatchTo(Target, TargetPoint, targetNormal);
    }

    // ---- the part panel (any ship, flown or not)

    /// <summary>How long a panel Reel in / Reel out press reels, in seconds (at the tether's reel speed).</summary>
    public const float PanelReelSeconds = 1f;

    /// <summary>Why the panel's Latch can't be used now (the button's text), or null when it can.</summary>
    public string LatchRefusal()
    {
        if (!Installed) return "No Towing Tether fitted";
        if (Latched) return "Already latched";
        if (Overheated) return "Too hot to latch";
        return null;
    }

    /// <summary>The panel's Latch: latches onto the counted body along the tether part's own facing within its range (not the camera's aim). Returns whether it did.</summary>
    public bool LatchAlongFacing()
    {
        if (LatchRefusal() != null) return false;
        ScanNow(true);
        if (Target == null) { Notice?.Invoke("Nothing in tether range"); return false; }
        return LatchTo(Target, TargetPoint, targetNormal);
    }

    /// <summary>The panel's Reel in (direction 1) or Reel out (-1): reels for PanelReelSeconds at the tether's reel speed. A press while reeling extends it.</summary>
    public void ReelStep(float direction)
    {
        panelReelDirection = Mathf.Sign(direction);
        panelReelUntil = Time.time + PanelReelSeconds;
    }

    /// <summary>A Towing Tether's panel: its state and Latch, Release, Reel in and Reel out.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.TowingTether) return;
        panel.Section("Towing tether");
        panel.Readout("State", () => !Installed ? "Not built yet" : Overheated ? "<color=#FF6B6B>Too hot</color>" : Latched ? "Latched to " + (LatchedBody != null ? LatchedBody.name : "a body") : "Free");
        panel.Readout("Length", () => Latched ? TetherLength.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m of " + Range.ToString("0") + " (distance " + Distance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ")" : "Range " + Range.ToString("0") + " m");
        panel.Button(() => LatchRefusal() ?? "Latch (along this part's facing)", () => LatchAlongFacing(), () => LatchRefusal() == null);
        panel.Button("Release", () => Release(), () => Latched);
        panel.Button("Reel in (1 s)", () => ReelStep(1f), () => Latched);
        panel.Button("Reel out (1 s)", () => ReelStep(-1f), () => Latched);
    }

    /// <summary>Latches onto a body at a world point (on or near its rock). Lets go of what it held before. Returns whether it latched.</summary>
    public bool LatchTo(AsteroidBody body, Vector3 worldPoint) => LatchTo(body, worldPoint, default);

    public bool LatchTo(AsteroidBody body, Vector3 worldPoint, Vector3 worldNormal)
    {
        if (body == null || !body.isActiveAndEnabled) return false;
        if (Overheated) { Notice?.Invoke("Towing Tether too hot: it can't latch until it cools"); return false; }
        Rigidbody rb = body.GetComponent<Rigidbody>();
        if (rb == null || rb.isKinematic) return false;
        if (!IsFinite(worldPoint)) return false;
        if (!body.HasComposition)
        {
            Notice?.Invoke("Still scanning this body: try again in a moment");
            return false;
        }
        if (Latched) Release("relatched");

        if (worldNormal.sqrMagnitude < 0.01f) worldNormal = worldPoint - rb.worldCenterOfMass;
        if (worldNormal.sqrMagnitude < 0.01f) worldNormal = Vector3.up;
        Bind(body, rb, worldPoint, worldNormal.normalized);
        restLength = Mathf.Clamp(Vector3.Distance(worldPoint, EmitterPosition), 0f, range);
        tension = lastForce = unpoweredFor = 0f;
        heldGap = float.PositiveInfinity; heldGapTimer = 0f; goingRound = false;
        nextProbe = Time.time + ProbeInterval;
        shipBody.WakeUp();
        Attached?.Invoke(body);
        return true;
    }

    void Bind(AsteroidBody body, Rigidbody rb, Vector3 worldPoint, Vector3 worldNormal)
    {
        RestoreInterpolation();
        latchedBody = body;
        latchedRb = rb;
        localPoint = Quaternion.Inverse(rb.rotation) * (worldPoint - rb.position);
        localNormal = Quaternion.Inverse(rb.rotation) * worldNormal;
        // The body is drawn where it is, not where it was a step ago (nothing else smooths bodies).
        latchedInterpolation = rb.interpolation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        latchedDepenetration = rb.maxDepenetrationVelocity;
        rb.maxDepenetrationVelocity = EaseOutSpeed;
        rb.WakeUp();
        ColliderBaker.Track(shipBody);
    }

    /// <summary>Lets go.</summary>
    public void Release() => Release("released");

    /// <summary>Lets go, saying why (shown to listeners; "delivered" when the body is handed in).</summary>
    public void Release(string reason)
    {
        if (latchedBody == null && latchedRb == null) return;
        RestoreInterpolation();
        latchedBody = null;
        latchedRb = null;
        tension = lastForce = Distance = unpoweredFor = 0f;
        reelMoving = false;
        if (line != null) line.enabled = false;
        Detached?.Invoke(reason);
    }

    void RestoreInterpolation()
    {
        if (latchedRb == null) return;
        latchedRb.interpolation = latchedInterpolation;
        latchedRb.maxDepenetrationVelocity = latchedDepenetration;
    }

    /// <summary>Sets the tether's rest length, in metres (0 = fully reeled in, Range = fully out).</summary>
    public void SetTetherLength(float length)
    {
        if (!float.IsFinite(length)) return;
        restLength = Mathf.Clamp(length, 0f, range);
    }

    // ------------------------------------------------------------------ per frame

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TowingTether.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();

        bool pressed;
        bool piloted = ship == null || ship.IsPiloted; // only the ship the player flies reads the keys and looks for targets
        if (!inputEnabled || !piloted || aTractor == null) { pressed = false; reelInput = 0f; }
        else { pressed = aTractor.WasPressedThisFrame(); reelInput = aReel.ReadValue<float>(); }
        if (Time.time < panelReelUntil) reelInput = panelReelDirection; // the panel's Reel in / out button, a step of PanelReelSeconds
        if (pressed) { if (Latched) Release(); else if (!BeamHasKey) TryLatch(); }

        if (latchedRb != null && latchedBody == null) { Release("body removed"); }
        if (!Installed) { Target = null; return; }
        if (Latched)
        {
            Target = null;
            if (Time.time >= nextProbe) { nextProbe = Time.time + ProbeInterval; ProbeAttachment(); }
        }
        else if (piloted) ScanNow();
        else Target = null;
    }

    /// <summary>Looks along the aim for a counted body within range.</summary>
    void ScanNow(bool alongFacing = false)
    {
        Target = null;
        Vector3 emitterPoint = EmitterPosition;
        Ray ray;
        float lead = 0f;
        Camera cam = Camera.main;
        if (!alongFacing && orbit != null && orbit.Active && cam != null)
        {
            ray = new Ray(cam.transform.position, cam.transform.forward); // orbiting: what the camera looks at
            lead = Vector3.Distance(ray.origin, emitterPoint);
        }
        else ray = new Ray(emitterPoint, AimForward); // the chase camera looks along the tractor's facing
        if (!BodyRaycast.Raycast(ray, range + lead, shipBody, out BodyHit hit) || hit.body == null) return;
        if ((hit.point - emitterPoint).sqrMagnitude > range * range) return;
        Target = hit.body;
        TargetPoint = hit.point;
        targetNormal = hit.normal;
    }

    /// <summary>
    /// Checks the attach point is still on the body it was made on. A split moves part of a body to a new one, and the
    /// point may be in the part that moved: it then goes with it, to the new body, instead of pulling at empty space.
    /// </summary>
    void ProbeAttachment()
    {
        Transform t = latchedBody.transform;
        Vector3 point = t.TransformPoint(localPoint);
        Vector3 normal = t.TransformDirection(localNormal);
        if (!IsFinite(point) || !IsFinite(normal) || normal.sqrMagnitude < 0.01f) return;
        normal.Normalize();
        var ray = new Ray(point + normal * 1.5f, -normal);
        if (!BodyRaycast.Raycast(ray, 3f, shipBody, out BodyHit hit)) return;
        if (hit.body == null || hit.body == latchedBody || !hit.body.HasComposition) return;
        if ((hit.point - point).sqrMagnitude > 2.25f) return; // another body that's merely close
        Rigidbody rb = hit.body.GetComponent<Rigidbody>();
        if (rb == null || rb.isKinematic) return;
        Bind(hit.body, rb, hit.point, hit.normal);
        Notice?.Invoke("Tether moved to the other half");
    }

    // ------------------------------------------------------------------ physics

    /// <summary>The strongest pull for the ship and the rock as they are now, in newtons (TetherRules).</summary>
    float ForceCap => TetherRules.ForceCap(maxForce * Strength, shipBody.mass, latchedRb.mass, Boosting);
    bool Boosting => ship != null && ship.Flight != null && ship.Flight.Boosting;

    /// <summary>A pull at a point, with the turn it gives kept to maxTorque: a taut cable swings the ship, it doesn't spin it.</summary>
    static void PullAt(Rigidbody rb, Vector3 point, Vector3 force, float maxTorque)
    {
        rb.AddForce(force, ForceMode.Force);
        rb.AddTorque(Vector3.ClampMagnitude(Vector3.Cross(point - rb.worldCenterOfMass, force), maxTorque), ForceMode.Force);
    }

    static float LeastInertia(Rigidbody rb) => Mathf.Min(rb.inertiaTensor.x, Mathf.Min(rb.inertiaTensor.y, rb.inertiaTensor.z));

    /// <summary>A held rock is turned along with the ship (a heavy one less), so it neither tumbles into it nor winds round it.</summary>
    void TurnHeld()
    {
        float share = shipBody.mass / Mathf.Max(0.01f, shipBody.mass + latchedRb.mass);
        latchedRb.AddTorque(Vector3.ClampMagnitude((shipBody.angularVelocity * share - latchedRb.angularVelocity) * 2f, 2f), ForceMode.Acceleration);
    }

    float HoldBlend() => 1f - Mathf.Clamp01(restLength / Mathf.Max(0.5f, holdBlendLength));

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TowingTether.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (latchedBody == null)
        {
            if (latchedRb != null) Release("body removed");
            return;
        }
        if (latchedRb == null || shipBody == null) { Release("body removed"); return; }
        float dt = Time.fixedDeltaTime;
        if (Overheated)
        {
            Notice?.Invoke("Tether released: it overheated");
            Release("overheated");
            return;
        }

        Vector3 bodyPoint = latchedRb.position + latchedRb.rotation * localPoint;
        Vector3 nose = shipBody.position + shipBody.rotation * EmitterLocal;
        float hold = HoldBlend();
        Vector3 shipPoint = nose;
        if (!IsFinite(bodyPoint) || !IsFinite(shipPoint)) { Release("tether lost"); return; }

        Vector3 delta = bodyPoint - shipPoint;
        float distance = delta.magnitude;
        Distance = distance;
        if (distance > breakDistance) { Release("tether snapped"); return; }

        // Electricity: without it the tether goes slack (no pull, no reel), and after a few seconds the body is let go.
        if (power != null && !power.Draw(PowerUser.TowingTether, PowerKW))
        {
            unpoweredFor += dt;
            reelMoving = false;
            lastForce = 0f;
            tension = Mathf.Lerp(tension, 0f, 1f - Mathf.Exp(-12f * dt));
            if (unpoweredFor >= unpoweredReleaseSeconds)
            {
                Notice?.Invoke("Tether released: no power");
                Release("no power");
            }
            return;
        }
        unpoweredFor = 0f;
        if (tractorPart != null) assembly.Heat?.Produce(tractorPart, PartHeat.WorkKW(tractorPart)); // latched and powered: it works

        // The reel. Reeling in can't wind the rest length further ahead of the body than the spring can pull
        // (past that the force is at its cap anyway, and the winch would only store up slack to unwind later).
        reelMoving = false;
        if (reelInput > 0.01f && restLength > 0f)
        {
            float floor = Mathf.Max(0f, distance - maxForce / Mathf.Max(1f, stiffness)); // both scale with the beam's strength, so the ratio doesn't
            restLength = Mathf.Max(floor, restLength - reelInput * reelSpeed * dt);
            reelMoving = true;
        }
        else if (reelInput < -0.01f && restLength < range)
        {
            restLength = Mathf.Min(range, restLength - reelInput * reelSpeed * dt);
            reelMoving = true;
        }

        float force = 0f;
        float stretch = distance - restLength;
        if (hold < 0.5f && stretch > 0f && distance > 1e-3f)
        {
            Vector3 dir = delta / distance;
            float shipMass = Mathf.Max(0.01f, shipBody.mass), bodyMass = Mathf.Max(0.01f, latchedRb.mass);
            float reduced = shipMass * bodyMass / (shipMass + bodyMass);
            float strength = Strength;
            float k = Mathf.Min(stiffness * strength, reduced * MaxOmega * MaxOmega);
            float c = 2f * dampingRatio * Mathf.Sqrt(k * reduced);
            float closing = Vector3.Dot(latchedRb.GetPointVelocity(bodyPoint) - shipBody.GetPointVelocity(shipPoint), dir); // > 0: the ends are moving apart
            float cap = ForceCap;

            float together = -Vector3.Dot(latchedRb.linearVelocity - shipBody.linearVelocity, dir);
            force = Mathf.Clamp(k * stretch + c * closing, 0f, cap) * TetherRules.Ease(together, reelMoving ? reelSpeed : 0f);
            if (!float.IsFinite(force)) force = 0f;
            if (force > 0f)
            {
                float gyros = assembly != null && assembly.Stats != null ? assembly.Stats.GyroTorque * TetherRules.TorqueShare : 0f;
                PullAt(latchedRb, bodyPoint, -dir * force, 3f * LeastInertia(latchedRb));
                PullAt(shipBody, shipPoint, dir * force, Mathf.Max(gyros, 0.3f * LeastInertia(shipBody)));
            }
        }
        else if (hold >= 0.5f) { force = SteerHeld(); TurnHeld(); }
        lastForce = force;
        tension = Mathf.Lerp(tension, Mathf.Clamp01(force / (maxForce * Strength)), 1f - Mathf.Exp(-12f * dt));
    }

    /// <summary>
    /// Held mode (fully reeled in): the old feed's behaviour, as a velocity target instead of a constant push. The body's velocity
    /// relative to the grinder is steered toward drifting into the zone at Approach Speed Per Tier x tier (0.1 m/s per tier: a 1 m
    /// layer melts in 10 s at tier 1), lined up on the zone's centre line, so rock is never driven in faster than the grinder
    /// melts it. Far away it closes in at up to 5 m/s, slowing as it nears. The acceleration is capped at Hold Acceleration.
    /// Returns the size of the force used, in newtons.
    /// </summary>
    float SteerHeld()
    {
        Quaternion rotation = shipBody.rotation;
        Transform zone = grinder != null && grinder.enabled ? grinder.HarvestZone : null;
        // The zone's pose in the ship's frame (the grinder part can sit anywhere, turned any way), applied to the physics pose.
        Quaternion zoneRotation = zone != null ? rotation * (Quaternion.Inverse(transform.rotation) * zone.rotation) : rotation;
        Vector3 forward = zoneRotation * Vector3.forward, right = zoneRotation * Vector3.right, up = zoneRotation * Vector3.up;
        Vector3 zonePosition = zone != null ? shipBody.position + rotation * transform.InverseTransformPoint(zone.position) : shipBody.position + rotation * EmitterLocal;
        Vector3 centre = latchedRb.worldCenterOfMass;
        Vector3 toZone = zonePosition - centre;
        float distance = toZone.magnitude;
        if (zone == null) return CarryAhead(zonePosition, rotation * (Quaternion.Inverse(transform.rotation) * AimForward), centre);
        // Beside or behind the grinder: round the ship to its face, not straight through the hull.
        float ahead = Vector3.Dot(centre - zonePosition, forward), aside = (centre - zonePosition - forward * ahead).magnitude;
        bool round = goingRound ? ahead < 1f : ahead < -1f && aside > (grinder != null ? grinder.Width : 5f) * 0.5f;
        if (round != goingRound) { goingRound = round; heldGap = float.PositiveInfinity; heldGapTimer = 0f; }
        if (round) return CarryAhead(zonePosition, forward, centre);
        float feedSpeed = approachSpeedPerTier * (grinder != null ? grinder.Tier : 1);

        // The gap between the zone's front face and the rock, along the line to the body's centre (voxel ray, a few
        // times a second). Bodies are metres across, so the centre's distance says little about how close the rock is.
        heldGapTimer -= Time.fixedDeltaTime;
        if (heldGapTimer <= 0f && distance > 1e-3f)
        {
            heldGapTimer = 0.1f;
            float halfDepth = zone != null ? zone.lossyScale.z * 0.5f : 0f;
            Vector3 face = zonePosition + forward * halfDepth;
            Vector3 toCentre = centre - face;
            float reach = toCentre.magnitude;
            if (Vector3.Dot(toCentre, forward) <= 0f) heldGap = 0f; // the centre is already at or behind the face
            else heldGap = BodyRaycast.Raycast(new Ray(face, toCentre / Mathf.Max(1e-3f, reach)), reach, shipBody, out BodyHit gapHit) ? gapHit.distance
                : Mathf.Max(0f, reach - (float)BodyResolution.RadiusOfMass(latchedBody.VisibleMass)); // a rock drilled through its middle: the ray finds nothing
        }

        // The ship's turn is taken near the face, not out where the rock may be (TetherRules.Carry says why).
        Vector3 target = shipBody.GetPointVelocity(zonePosition + Vector3.ClampMagnitude(centre - zonePosition, (float)BodyResolution.RadiusOfMass(latchedBody.VisibleMass) + holdFeedGap));
        float wide = Mathf.Max(0f, heldGap - holdFeedGap);
        // Closing speed the capped acceleration can still brake from before the feed gap (v² = 2·a·d, with margin),
        // so the body arrives at the feed speed instead of ramming rock into the face.
        float brakeable = Mathf.Sqrt(2f * 0.6f * holdAcceleration * wide);
        if (distance > 1e-3f) target += toZone / distance * Mathf.Min(holdCloseSpeed, brakeable);
        float near = 1f - Mathf.Clamp01(wide / Mathf.Max(0.1f, holdFeedGap));
        if (near > 0f)
        {
            Vector3 offset = centre - zonePosition;
            Vector3 lateral = right * Vector3.Dot(offset, right) + up * Vector3.Dot(offset, up);
            float halfWidth = (grinder != null ? grinder.Width : 5f) * 0.5f;
            float lined = 1f - Mathf.Clamp01((lateral.magnitude - halfWidth * 0.3f) / (halfWidth * 0.5f)); // the push in fades out the further off-centre it is
            target += (-forward * (feedSpeed * lined) - Vector3.ClampMagnitude(lateral * 0.5f, 3f)) * near;
        }

        target = shipBody.linearVelocity + Vector3.ClampMagnitude(target - shipBody.linearVelocity, Mathf.Max(holdCloseSpeed * 0.5f, TetherRules.RelativeSpeed(shipBody.mass, latchedRb.mass)));
        Vector3 accel = Vector3.ClampMagnitude((target - latchedRb.linearVelocity) * 0.8f, holdAcceleration);
        if (!IsFinite(accel)) return 0f;
        Vector3 force = Vector3.ClampMagnitude(accel * latchedRb.mass, ForceCap);
        latchedRb.AddForce(force, ForceMode.Force);
        shipBody.AddForce(-force, ForceMode.Force); // equal and opposite
        return force.magnitude;
    }

    const float CarryGap = 0.75f;

    /// <summary>
    /// Held mode on a ship with no grinder (a Clamp): the rock is carried just in front of the beam, turning with the ship. One that has swung beside or
    /// behind the nose is brought round the ship and back to the front. Returns the size of the force used, in newtons.
    /// </summary>
    float CarryAhead(Vector3 beam, Vector3 forward, Vector3 centre)
    {
        // From the rock's middle to its skin on this side (a voxel ray a few times a second: rocks are uneven).
        Vector3 off = centre - beam;
        float along = Vector3.Dot(off, forward);
        heldGapTimer -= Time.fixedDeltaTime;
        if (heldGapTimer <= 0f || float.IsInfinity(heldGap))
        {
            heldGapTimer = 0.1f;
            float reach = off.magnitude;
            heldGap = along > 0f && reach > 1e-2f && BodyRaycast.Raycast(new Ray(beam, off / reach), reach, shipBody, out BodyHit hit)
                ? reach - hit.distance : (float)BodyResolution.RadiusOfMass(latchedBody.VisibleMass); // here: middle to skin
        }
        float skin = heldGap;
        Vector3 want = beam + forward * (skin + CarryGap);
        if (along < 0f)
        {
            // Round the outside of the ship, not through it: out to its side first, then forward.
            Vector3 side = off - forward * along;
            float wide = side.magnitude, clear = (assembly != null && assembly.Stats != null ? assembly.Extent * 0.5f : 5f) + skin;
            Vector3 outward = wide > 0.1f ? side / wide : rotationUp(forward);
            want = beam + outward * clear + forward * (wide > clear * 0.7f ? skin + CarryGap : along);
        }

        Vector3 com = shipBody.worldCenterOfMass;
        Vector3 force = TetherRules.Carry((want - com).ToVec3(), (centre - com).ToVec3(), shipBody.angularVelocity.ToVec3(), (latchedRb.linearVelocity - shipBody.linearVelocity).ToVec3(),
            holdCloseSpeed, shipBody.mass, latchedRb.mass, maxForce * Strength, Boosting).ToVector3();
        if (!IsFinite(force)) return 0f;
        latchedRb.AddForce(force, ForceMode.Force);
        shipBody.AddForce(-force, ForceMode.Force); // equal and opposite
        return force.magnitude;

        static Vector3 rotationUp(Vector3 f) => Vector3.Cross(f, Mathf.Abs(f.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
    }

    // ------------------------------------------------------------------ beam

    /// <summary>
    /// Where the beam ends, as drawn: the point it latched, going over to the rock's middle as it is reeled in. Held, the rock is moved by its middle and turns
    /// freely, and a grinder eats it away, so the latched point ends up behind it or in empty space.
    /// </summary>
    Vector3 BeamEnd()
    {
        Transform t = latchedBody.transform; // the drawn pose: the physics one is a little ahead of it
        Vector3 point = t.TransformPoint(localPoint);
        if (latchedRb == null) return point;
        return Vector3.Lerp(point, t.position + t.rotation * latchedRb.centerOfMass, HoldBlend() * 2f); // from half way on, the pull is on the middle (FixedUpdate)
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TowingTether.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        if (line == null) return;
        if (latchedBody == null) { if (line.enabled) line.enabled = false; return; }

        Vector3 a = EmitterPosition;
        Vector3 b = BeamEnd();
        if (!IsFinite(a) || !IsFinite(b)) { line.enabled = false; return; }
        line.enabled = true;

        float visual = Vector3.Distance(a, b);
        float sag = Mathf.Clamp(restLength - visual, 0f, 8f) * 0.35f; // a slack tether hangs a little
        Vector3 down = Vector3.down;
        for (int i = 0; i < BeamPoints; i++)
        {
            float f = i / (float)(BeamPoints - 1);
            line.SetPosition(i, Vector3.Lerp(a, b, f) + down * (sag * 4f * f * (1f - f)));
        }

        Color color = tension < 0.5f ? Color.Lerp(calmColor, strainedColor, tension * 2f) : Color.Lerp(strainedColor, overloadColor, (tension - 0.5f) * 2f);
        float pulse = 1f + 0.15f * Mathf.Sin(Time.time * (6f + tension * 20f));
        line.startColor = color;
        line.endColor = color;
        float width = beamWidth * (1f + tension * 0.8f) * pulse;
        line.startWidth = width;
        line.endWidth = width * 0.7f;
    }

    static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
}
