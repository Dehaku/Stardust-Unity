using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Play-mode controls for the asteroid test scene. Put it on the camera.
///   Left click          fire a projectile toward the cursor
///   Right click         hitscan laser at the cursor
///   Shift + Left hold   dig (remove rock)
///   Shift + Right hold  build (add rock)
///   Middle mouse drag   look around
///   W A S D / Q E       fly / down, up      Scroll: fly speed
///   R hold              split laser: cuts the body under the cursor in two, after Split Seconds on it; it then
///                       stays off until R is pressed again. Also works while piloting the grinder (GrinderPilot).
///   F                   cross-section: cut away the left half of the body under the cursor
///   G hold              debug mining laser (DebugMiningLaser), when the scene has one
///   T                   pilot the grinder (when there is one)
///   H                   show or hide this help
/// </summary>
[RequireComponent(typeof(Camera))]
public class AsteroidPlayerTools : MonoBehaviour
{
    [Header("Projectile")]
    [SerializeField] float projectileSpeed = 160f;
    [SerializeField] float projectileRadius = 2.5f;
    [SerializeField] float projectileMass = 20f;
    [SerializeField] float projectileCutRadius = 30f;
    [SerializeField] Material projectileMaterial;

    [Header("Hitscan")]
    [SerializeField] float hitscanCutRadius = 30f;
    [Tooltip("Shove given to the asteroid at the hit point, as an instant change in momentum.")]
    [SerializeField] float hitscanImpulse = 4000f;
    [SerializeField] float hitscanRange = 5000f;
    [SerializeField] Material beamMaterial;

    [Header("Split Laser")]
    [Tooltip("Seconds the split laser must be on a body before it splits. Each body keeps its progress, so you can let go and come back.")]
    [SerializeField, Range(0.1f, 10f)] float splitSeconds = 1f;
    [Tooltip("Width of the slab the cut removes, in world units. 0.5 is one voxel; the splitter uses at least two (AsteroidSplitter.MinKerfVoxels).")]
    [SerializeField, Range(0f, 4f)] float splitKerf = 0.5f;
    [Tooltip("Half the speed the halves part at, in units per second. Shared by mass: the lighter half moves faster. Halves of a big body stop once well apart.")]
    [SerializeField, Range(0f, 10f)] float splitSeparation = 0.5f;
    [Tooltip("Least seconds the halves ignore each other's colliders near the cut (0: not at all); after that, until they've moved 3 m apart.")]
    [SerializeField, Range(0f, 5f)] float splitIgnoreSeconds = 1.5f;

    [Header("Sculpting")]
    [SerializeField] float brushRadius = 12f;
    [SerializeField] float brushInterval = 0.06f;

    [Header("Camera")]
    [SerializeField] float flySpeed = 60f;
    [SerializeField] float lookSensitivity = 0.15f;

    [SerializeField] bool showHelp = true;

    Camera cam;
    float nextBrushTime;
    float yaw, pitch;
    LineRenderer beam, splitBeam;
    readonly Dictionary<AsteroidBody, float> splitProgress = new Dictionary<AsteroidBody, float>();
    AsteroidBody splitTarget;
    string lastSplit;
    bool splitDone; // the laser split something while R was held: it stays off until R is let go and pressed again

    bool hasGrinderPilot;

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    // Also runs when the grinder's pilot mode hands the camera back: pick up wherever the chase camera left it.
    void OnEnable()
    {
        Vector3 forward = transform.forward;
        yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg, -89f, 89f);
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f); // drop any roll left over from the chase camera
        hasGrinderPilot = FindAnyObjectByType<GrinderPilot>() != null;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Tools.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        if (mouse == null || keyboard == null) return;

        if (keyboard.hKey.wasPressedThisFrame) showHelp = !showHelp;
        MoveCamera(mouse, keyboard);

        bool shift = keyboard.shiftKey.isPressed;
        if (shift) StopSplitLaser();
        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());

        if (shift)
        {
            bool dig = mouse.leftButton.isPressed;
            bool build = mouse.rightButton.isPressed;
            if ((dig || build) && Time.time >= nextBrushTime && Physics.Raycast(ray, out RaycastHit hit, hitscanRange))
            {
                nextBrushTime = Time.time + brushInterval;
                if (dig) AsteroidCutter.Cut(hit.collider, hit.point, brushRadius);
                else AsteroidCutter.Add(hit.collider, hit.point + hit.normal * (brushRadius * 0.5f), brushRadius);
            }
            return;
        }

        if (mouse.leftButton.wasPressedThisFrame) FireProjectile(ray);
        if (mouse.rightButton.wasPressedThisFrame) FireHitscan(ray);
        if (keyboard.fKey.wasPressedThisFrame) CrossSection(ray);
        UpdateSplitLaser(keyboard.rKey.isPressed, ray, transform.position - transform.up * 2f - transform.right * 2f, null);
    }

    /// <summary>
    /// The split laser, for one frame. Called by whoever has the controls: this script in free-fly, GrinderPilot
    /// while piloting (this script is disabled then). Held: aim along Ray; the beam is drawn from Beam Start.
    /// Colliders on Ignore (the grinder, when it's the one firing) are looked through.
    /// </summary>
    public void UpdateSplitLaser(bool held, Ray ray, Vector3 beamStart, Rigidbody ignore)
    {
        if (!held) splitDone = false;
        if (!held || splitDone) { StopSplitLaser(); return; }
        SplitLaser(ray, beamStart, ignore);
    }

    /// <summary>What the split laser is doing, for a HUD: progress on the body it's on, or the last split.</summary>
    public string SplitStatus
    {
        get
        {
            if (splitTarget != null && splitProgress.TryGetValue(splitTarget, out float p))
                return $"Splitting {splitTarget.name}: {Mathf.Clamp01(p / splitSeconds) * 100f:0}%";
            return lastSplit;
        }
    }

    void MoveCamera(Mouse mouse, Keyboard keyboard)
    {
        if (mouse.middleButton.isPressed)
        {
            Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -89f, 89f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f) flySpeed = Mathf.Clamp(flySpeed * (scroll > 0f ? 1.15f : 1f / 1.15f), 5f, 1000f);

        Vector3 move = Vector3.zero;
        if (keyboard.wKey.isPressed) move += transform.forward;
        if (keyboard.sKey.isPressed) move -= transform.forward;
        if (keyboard.dKey.isPressed) move += transform.right;
        if (keyboard.aKey.isPressed) move -= transform.right;
        if (keyboard.eKey.isPressed) move += Vector3.up;
        if (keyboard.qKey.isPressed) move -= Vector3.up;
        transform.position += move * (flySpeed * Time.deltaTime);
    }

    void FireProjectile(Ray ray)
    {
        GameObject shot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shot.name = "Projectile";
        shot.transform.position = ray.origin + ray.direction * (cam.nearClipPlane + projectileRadius * 2f);
        shot.transform.localScale = Vector3.one * (projectileRadius * 2f);
        if (projectileMaterial != null) shot.GetComponent<Renderer>().sharedMaterial = projectileMaterial;

        Rigidbody body = shot.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.mass = projectileMass;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // fast and small: don't skip through thin hull pieces
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.linearVelocity = ray.direction * projectileSpeed;

        AsteroidProjectile projectile = shot.AddComponent<AsteroidProjectile>();
        projectile.CutRadius = projectileCutRadius;
    }

    void FireHitscan(Ray ray)
    {
        Vector3 end = ray.origin + ray.direction * hitscanRange;
        if (Physics.Raycast(ray, out RaycastHit hit, hitscanRange))
        {
            end = hit.point;
            if (hit.rigidbody != null) hit.rigidbody.AddForceAtPosition(ray.direction * hitscanImpulse, hit.point, ForceMode.Impulse);
            AsteroidCutter.Cut(hit.collider, hit.point, hitscanCutRadius);
        }
        StartCoroutine(FlashBeam(transform.position - transform.up * 2f + transform.right * 2f, end));
    }

    /// <summary>Removes the left half (as seen from the camera) of the body under the cursor, through its centre.</summary>
    void CrossSection(Ray ray)
    {
        Vector3 end = ray.origin + ray.direction * hitscanRange;
        if (Physics.Raycast(ray, out RaycastHit hit, hitscanRange))
        {
            end = hit.point;
            var body = hit.collider.GetComponentInParent<AsteroidBody>();
            if (body != null) AsteroidCutter.CutAway(body, body.transform.position, -transform.right); // through the body's centre
        }
        StartCoroutine(FlashBeam(transform.position - transform.up * 2f + transform.right * 2f, end));
    }

    /// <summary>
    /// Held: a steady beam at the cursor. The body it's on builds up progress, and after Split Seconds it splits
    /// along the plane that holds the beam and the camera's up (a vertical cut, as seen from here).
    /// </summary>
    void SplitLaser(Ray ray, Vector3 beamStart, Rigidbody ignore)
    {
        Vector3 end = ray.origin + ray.direction * hitscanRange;
        splitTarget = null;
        float progress = 0f;
        if (Raycast(ray, hitscanRange, ignore, out RaycastHit hit))
        {
            end = hit.point;
            AsteroidBody body = hit.collider.GetComponentInParent<AsteroidBody>();
            if (body != null)
            {
                splitTarget = body;
                splitProgress.TryGetValue(body, out progress);
                progress += Time.deltaTime;
                if (progress >= splitSeconds)
                {
                    Vector3 normal = Vector3.Cross(ray.direction, transform.up);
                    if (normal.sqrMagnitude < 0.01f) normal = transform.right;
                    AsteroidBody half = AsteroidSplitter.Split(body, hit.point, normal, splitKerf, splitSeparation, splitIgnoreSeconds);
                    if (half != null)
                    {
                        lastSplit = $"Split {body.name}: {AsteroidSplitter.LastSplitMs:0.0} ms, {AsteroidSplitter.LastCopiedVoxels:N0} voxels copied";
                        splitProgress[body] = 0f;
                        splitDone = true; // off until R is pressed again
                        StopSplitLaser();
                        return;
                    }
                    else progress = splitSeconds; // edits still being applied: try again next frame
                }
                splitProgress[body] = progress;
            }
        }

        if (splitBeam == null)
        {
            splitBeam = new GameObject("Split Laser Beam").AddComponent<LineRenderer>();
            splitBeam.positionCount = 2;
            splitBeam.useWorldSpace = true;
            splitBeam.sharedMaterial = beamMaterial;
            splitBeam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        splitBeam.SetPosition(0, beamStart);
        splitBeam.SetPosition(1, end);
        // Thin while it warms up, thicker as the cut nears completion.
        float width = splitTarget != null ? Mathf.Lerp(0.15f, 0.9f, progress / splitSeconds) : 0.1f;
        splitBeam.startWidth = splitBeam.endWidth = width;
        splitBeam.enabled = true;
    }

    /// <summary>The nearest hit along the ray that isn't on Ignore (and isn't a trigger).</summary>
    static bool Raycast(Ray ray, float range, Rigidbody ignore, out RaycastHit hit)
    {
        if (ignore == null) return Physics.Raycast(ray, out hit, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        hit = default;
        bool found = false;
        foreach (RaycastHit h in Physics.RaycastAll(ray, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.rigidbody != ignore && (!found || h.distance < hit.distance)) { hit = h; found = true; }
        return found;
    }

    void StopSplitLaser()
    {
        splitTarget = null;
        if (splitBeam != null) splitBeam.enabled = false;
        if (splitProgress.Count > 0 && Time.frameCount % 120 == 0)
        {
            var gone = new List<AsteroidBody>();
            foreach (AsteroidBody body in splitProgress.Keys) if (body == null) gone.Add(body);
            foreach (AsteroidBody body in gone) splitProgress.Remove(body);
        }
    }

    IEnumerator FlashBeam(Vector3 from, Vector3 to)
    {
        if (beam == null)
        {
            beam = new GameObject("Hitscan Beam").AddComponent<LineRenderer>();
            beam.positionCount = 2;
            beam.useWorldSpace = true;
            beam.sharedMaterial = beamMaterial;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        beam.SetPosition(0, from);
        beam.SetPosition(1, to);
        beam.enabled = true;
        for (float t = 0f; t < 0.15f; t += Time.deltaTime)
        {
            float width = Mathf.Lerp(1.5f, 0f, t / 0.15f);
            beam.startWidth = beam.endWidth = width;
            yield return null;
        }
        beam.enabled = false;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileOnGUI = new Unity.Profiling.ProfilerMarker("Stardust.Tools.OnGUI");
    void OnGUI()
    {
        using var profileOnGUI = ProfileOnGUI.Auto();
        string status = SplitStatus;
        float helpHeight = (hasGrinderPilot ? 210 : 190) + (DebugMiningLaser.Active != null ? 20 : 0);
        if (status != null) GUI.Label(new Rect(14, showHelp ? 14 + helpHeight : 10, 700, 22), status);

        if (!showHelp) return;
        string help =
            "<b>FREE-FLY CAMERA</b>\n" +
            "<b>Left click</b>  fire projectile\n" +
            "<b>Right click</b>  hitscan laser\n" +
            "<b>Shift + Left (hold)</b>  dig\n" +
            "<b>Shift + Right (hold)</b>  add rock\n" +
            "<b>R (hold)</b>  split laser: cuts the body under the cursor in two (press again for the next)\n" +
            "<b>F</b>  cross-section: cut away the left half of the body under the cursor\n" +
            "<b>Middle drag</b>  look   <b>WASD / Q E</b>  fly   <b>Scroll</b>  fly speed\n" +
            (DebugMiningLaser.Active != null ? "<b>G (hold)</b>  debug mining laser: mines away the body under the cursor\n" : "") +
            (hasGrinderPilot ? "<b>T</b>  pilot the grinder\n" : "") +
            "<b>H</b>  hide help";
        var style = new GUIStyle(GUI.skin.box) { richText = true, alignment = TextAnchor.UpperLeft, fontSize = 14, padding = new RectOffset(10, 10, 8, 8) };
        GUI.Box(new Rect(10, 10, 560, helpHeight), help, style);
    }
}
