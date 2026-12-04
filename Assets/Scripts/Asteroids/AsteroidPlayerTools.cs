using System.Collections;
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
///   F                   cross-section: cut away the left half of the body under the cursor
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
    LineRenderer beam;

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

    void Update()
    {
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        if (mouse == null || keyboard == null) return;

        if (keyboard.hKey.wasPressedThisFrame) showHelp = !showHelp;
        MoveCamera(mouse, keyboard);

        bool shift = keyboard.shiftKey.isPressed;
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
            var generator = AsteroidCutter.FindGenerator(hit.collider);
            if (generator != null)
            {
                Vector3 centre = generator.transform.TransformPoint(Vector3.one * (generator.RootSize * 0.5f));
                AsteroidCutter.CutAway(generator, centre, -transform.right);
            }
        }
        StartCoroutine(FlashBeam(transform.position - transform.up * 2f + transform.right * 2f, end));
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

    void OnGUI()
    {
        if (!showHelp) return;
        string help =
            "<b>FREE-FLY CAMERA</b>\n" +
            "<b>Left click</b>  fire projectile\n" +
            "<b>Right click</b>  hitscan laser\n" +
            "<b>Shift + Left (hold)</b>  dig\n" +
            "<b>Shift + Right (hold)</b>  add rock\n" +
            "<b>F</b>  cross-section: cut away the left half of the body under the cursor\n" +
            "<b>Middle drag</b>  look   <b>WASD / Q E</b>  fly   <b>Scroll</b>  fly speed\n" +
            (hasGrinderPilot ? "<b>T</b>  pilot the grinder\n" : "") +
            "<b>H</b>  hide help";
        var style = new GUIStyle(GUI.skin.box) { richText = true, alignment = TextAnchor.UpperLeft, fontSize = 14, padding = new RectOffset(10, 10, 8, 8) };
        GUI.Box(new Rect(10, 10, 560, hasGrinderPilot ? 190 : 170), help, style);
    }
}
