using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Debug tool: hold G to mine away the body under the cursor, to check that bodies leave the game when their rock
/// is gone. After Warmup Seconds on a body, a plane sweeps through it from the side facing the beam and clears
/// every voxel it passes (all layers, so the memory is freed too). Strength sets how fast it sweeps; at 1 the
/// whole body is cleared the moment the warmup ends.
///
/// Once a body is cleared, the laser watches it: the status line (and the console) report how long the body took
/// to be removed, or warn if it's still there after Removal Timeout. Works in free-fly and while piloting the
/// grinder (the beam then comes from the grinder's nose). Put it on its own GameObject ("Debug Mining Laser").
/// </summary>
public class DebugMiningLaser : MonoBehaviour
{
    [Tooltip("How fast it mines once warmed up: the share of the body swept per second. 1 = the whole body at once.")]
    [SerializeField, Range(0.01f, 1f)] float strength = 1f;
    [Tooltip("Seconds the beam must be on a body before it starts mining.")]
    [SerializeField, Range(0f, 5f)] float warmupSeconds = 1f;
    [Tooltip("Shortest time between cuts while sweeping, in seconds. Each cut queues voxel edits and a recount.")]
    [SerializeField, Range(0.02f, 1f)] float cutInterval = 0.1f;
    [Tooltip("Seconds a cleared body may take to be removed before the laser warns that it's still there.")]
    [SerializeField, Range(1f, 60f)] float removalTimeout = 10f;
    [SerializeField] float range = 5000f;
    [SerializeField] Material beamMaterial;
    [SerializeField] Color beamColor = new Color(1f, 0.2f, 0.9f);

    /// <summary>The enabled laser, if the scene has one (the help panels list G when it does).</summary>
    public static DebugMiningLaser Active { get; private set; }

    struct Watched { public AsteroidBody Body; public string Name; public float ClearedAt; public bool Warned; }

    readonly List<Watched> watched = new List<Watched>();
    readonly Vector3[] corners = new Vector3[8];
    readonly StringBuilder text = new StringBuilder(256);
    Camera cam;
    GrinderPilot pilot;
    Grinder grinder;
    Rigidbody pilotBody;
    LineRenderer beam;
    MaterialPropertyBlock beamBlock;
    GUIStyle style;

    AsteroidBody aimed;      // body the warmup is building on
    float warm;              // seconds on Aimed
    AsteroidBody locked;     // body being mined; stays locked while G is held
    string lockedName;       // to report it if it's removed before the sweep ends
    float lockedAt;
    Vector3 lockedDirection; // sweep direction, from the beam when the lock started
    float mined;             // share of Locked swept so far
    float nextCut;
    string lastResult;
    int bodyCount;
    float nextBodyCount;

    void OnEnable() => Active = this;

    void OnDisable()
    {
        if (Active == this) Active = null;
        if (beam != null) beam.enabled = false;
    }

    void Start()
    {
        cam = Camera.main;
        pilot = FindAnyObjectByType<GrinderPilot>();
        if (pilot != null) { pilotBody = pilot.GetComponent<Rigidbody>(); grinder = pilot.GetComponent<Grinder>(); }
    }

    void Update()
    {
        CheckWatched();
        if (Time.time >= nextBodyCount)
        {
            nextBodyCount = Time.time + 1f;
            bodyCount = FindObjectsByType<AsteroidBody>(FindObjectsSortMode.None).Length;
        }

        // The body went while the sweep was still running: its rock ran out before the plane reached its far side.
        if (lockedName != null && locked == null)
        {
            lastResult = $"<color=#7CFC9A>{lockedName} removed while being mined, {Time.time - lockedAt:0.0} s after mining began</color>";
            lockedName = null;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null || mouse == null || cam == null) return;
        if (!keyboard.gKey.isPressed || keyboard.shiftKey.isPressed) { Release(); return; }

        bool piloting = pilot != null && pilot.Piloting;
        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        Vector3 start = piloting
            ? pilot.transform.position + pilot.transform.forward * ((grinder != null ? grinder.Width : 5f) * 0.6f)
            : cam.transform.position - cam.transform.up * 2f + cam.transform.right * 2f;
        Rigidbody ignore = piloting ? pilotBody : null;

        Vector3 end = ray.origin + ray.direction * range;
        AsteroidBody hitBody = null;
        if (Raycast(ray, ignore, out RaycastHit hit))
        {
            end = hit.point;
            hitBody = hit.collider.GetComponentInParent<AsteroidBody>();
        }

        if (locked != null)
        {
            if (hitBody != locked) end = locked.GetComponent<Rigidbody>() is Rigidbody lb ? lb.worldCenterOfMass : locked.transform.position;
            Mine();
        }
        else if (hitBody != null)
        {
            if (hitBody != aimed) { aimed = hitBody; warm = 0f; }
            warm += Time.deltaTime;
            if (warm >= warmupSeconds)
            {
                locked = hitBody;
                lockedName = hitBody.name;
                lockedAt = Time.time;
                lockedDirection = ray.direction;
                mined = 0f;
                nextCut = 0f;
                Mine();
            }
        }
        else { aimed = null; warm = 0f; }

        DrawBeam(start, end, locked != null ? 1.2f : Mathf.Lerp(0.1f, 0.6f, warmupSeconds > 0f ? warm / warmupSeconds : 1f));
    }

    void Mine()
    {
        mined = strength >= 0.999f ? 1f : Mathf.Min(1f, mined + strength * Time.deltaTime);
        if (Time.time < nextCut && mined < 1f) return;
        nextCut = Time.time + cutInterval;

        // The body's extent along the sweep, from its chunks' corners. The plane removes the side facing the beam.
        float near = float.MaxValue, far = float.MinValue;
        foreach (var g in locked.Chunks)
        {
            if (g == null) continue;
            BodyChunks.WorldCorners(g, corners);
            foreach (Vector3 c in corners)
            {
                float d = Vector3.Dot(c, lockedDirection);
                near = Mathf.Min(near, d);
                far = Mathf.Max(far, d);
            }
        }
        if (near > far) return;
        float depth = mined >= 1f ? far + 1f : Mathf.Lerp(near, far, mined);
        Vector3 point = lockedDirection * depth;
        AsteroidCutter.CutAway(locked, point, -lockedDirection, allLayers: true);

        if (mined >= 1f)
        {
            if (locked.RemoveWhenEmpty)
            {
                watched.Add(new Watched { Body = locked, Name = locked.name, ClearedAt = Time.time });
                lastResult = $"Cleared {locked.name}; waiting for it to be removed";
            }
            else
            {
                lastResult = $"<color=#FFD36A>Cleared {locked.name}; it stays, since its Remove When Empty is off</color>";
                Debug.Log($"[DebugMiningLaser] Cleared {locked.name}; it isn't removed because its Remove When Empty is off.", locked);
            }
            locked = null;
            lockedName = null;
            aimed = null;
            warm = 0f;
        }
    }

    void CheckWatched()
    {
        for (int i = watched.Count - 1; i >= 0; i--)
        {
            Watched w = watched[i];
            float waited = Time.time - w.ClearedAt;
            if (w.Body == null)
            {
                lastResult = $"<color=#7CFC9A>{w.Name} removed {waited:0.0} s after it was cleared</color>";
                Debug.Log($"[DebugMiningLaser] {w.Name} removed {waited:0.00} s after it was cleared.");
                watched.RemoveAt(i);
            }
            else if (!w.Warned && waited > removalTimeout)
            {
                w.Warned = true;
                watched[i] = w;
                string state = $"{w.Body.Chunks.Count} chunks, mass {w.Body.VisibleMass:N1}, counted {w.Body.HasComposition}, recounting {w.Body.Recounting}";
                lastResult = $"<color=#FF8A6A>{w.Name} still here {waited:0} s after it was cleared ({state})</color>";
                Debug.LogWarning($"[DebugMiningLaser] {w.Name} still here {waited:0.0} s after it was cleared: {state}.", w.Body);
            }
        }
    }

    void Release()
    {
        aimed = null;
        if (locked != null) lastResult = $"Stopped mining {locked.name} at {mined * 100f:0}%";
        locked = null;
        lockedName = null;
        warm = 0f;
        if (beam != null) beam.enabled = false;
    }

    static bool Raycast(Ray ray, Rigidbody ignore, out RaycastHit hit)
    {
        hit = default;
        bool found = false;
        foreach (RaycastHit h in Physics.RaycastAll(ray, Active != null ? Active.range : 5000f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if ((ignore == null || h.rigidbody != ignore) && (!found || h.distance < hit.distance)) { hit = h; found = true; }
        return found;
    }

    void DrawBeam(Vector3 from, Vector3 to, float width)
    {
        if (beam == null)
        {
            beam = new GameObject("Debug Mining Beam").AddComponent<LineRenderer>();
            beam.transform.SetParent(transform, false);
            beam.positionCount = 2;
            beam.useWorldSpace = true;
            beam.sharedMaterial = beamMaterial;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.startColor = beam.endColor = beamColor;
            beamBlock = new MaterialPropertyBlock();
            beamBlock.SetColor("_BaseColor", beamColor);
            beamBlock.SetColor("_Color", beamColor);
            beam.SetPropertyBlock(beamBlock);
        }
        beam.SetPosition(0, from);
        beam.SetPosition(1, to);
        beam.startWidth = beam.endWidth = width;
        beam.enabled = true;
    }

    void OnGUI()
    {
        style ??= new GUIStyle(GUI.skin.label) { richText = true, fontSize = 14, alignment = TextAnchor.UpperRight };
        text.Clear();
        text.Append("Debug laser (G)   bodies: ").Append(bodyCount).Append("   strength ").Append(strength.ToString("0.00"));
        if (locked != null) text.Append("\nMining ").Append(locked.name).Append(": ").Append((mined * 100f).ToString("0")).Append('%');
        else if (aimed != null && warm > 0f) text.Append("\nWarming up on ").Append(aimed.name).Append(": ").Append((Mathf.Clamp01(warm / Mathf.Max(0.001f, warmupSeconds)) * 100f).ToString("0")).Append('%');
        if (lastResult != null) text.Append('\n').Append(lastResult);
        GUI.Label(new Rect(Screen.width - 710, 10, 700, 70), text.ToString(), style);
    }
}
