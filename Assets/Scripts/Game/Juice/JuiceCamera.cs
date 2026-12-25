using MoreMountains.Feedbacks;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The feel of the main camera: springs (Feel's) that tip it and widen or narrow its view, a turning shake that goes with CameraShake, and a wider view
/// while the flown ship boosts. It is only put on while the camera draws (begin and end of its rendering), so nothing in the game, the pointer's aim, the
/// orbit's smoothing or HyperdriveFx, ever sees it, and a floating-origin shift means nothing to it.
/// </summary>
public sealed class JuiceCamera : MonoBehaviour
{
    /// <summary>The most it may tip and widen, in degrees, however much happens at once.</summary>
    const float MostTilt = 5f, MostZoom = 16f, BoostZoom = 5f, ShakeTurn = 4f;

    static JuiceCamera instance;
    Camera cam;
    readonly MMSpringVector3 tilt = new MMSpringVector3();
    readonly MMSpringFloat zoom = new MMSpringFloat(), boost = new MMSpringFloat();
    bool applied;
    Quaternion savedRotation;
    float savedFov;
    int steppedAt = -1;
    float seed;

    static JuiceCamera Get()
    {
        if (instance != null) return instance;
        Camera main = Camera.main;
        if (main == null) return null;
        return instance = main.TryGetComponent(out JuiceCamera j) ? j : main.gameObject.AddComponent<JuiceCamera>();
    }

    /// <summary>Makes sure the game's camera has one (its boost and shake need no call).</summary>
    public static void Wake() => Get();

    public static void Tilt(Vector3 degrees)
    {
        JuiceCamera j = Get();
        if (j != null) j.tilt.Bump(degrees * JuiceMath.BumpFor(1f, j.tilt.SpringX.Frequency));
    }

    public static void Zoom(float degrees)
    {
        JuiceCamera j = Get();
        if (j != null) j.zoom.Bump(JuiceMath.BumpFor(degrees, j.zoom.Frequency));
    }

    void Awake()
    {
        cam = GetComponent<Camera>();
        seed = Random.value * 50f;
        tilt.SetDamping(new Vector3(0.4f, 0.4f, 0.4f));
        tilt.SetFrequency(new Vector3(2.6f, 2.6f, 2.2f));
        zoom.Damping = 0.5f; zoom.Frequency = 1.7f;
        boost.Damping = 0.75f; boost.Frequency = 1f;
    }

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += Begin;
        RenderPipelineManager.endCameraRendering += End;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Begin;
        RenderPipelineManager.endCameraRendering -= End;
        TakeOff();
    }

    void OnDestroy() { if (instance == this) instance = null; }

    void Step()
    {
        if (steppedAt == Time.frameCount) return;
        steppedAt = Time.frameCount;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Ship ship = Pilot.Ship;
        bool boosting = Juice.Shake > 0f && Juice.InGame && ship != null && ship.Flight != null && ship.Flight.Boosting && ship.Flight.MoveInput.sqrMagnitude > 0.01f && ship.Flight.ThrustDelivered > 0.005f;
        boost.MoveTo(boosting ? BoostZoom * Mathf.Min(1f, Juice.Shake) : 0f);
        tilt.UpdateSpringValue(dt);
        zoom.UpdateSpringValue(dt);
        boost.UpdateSpringValue(dt);
    }

    void Begin(ScriptableRenderContext context, Camera drawing)
    {
        if (drawing != cam || applied) return;
        Step();
        Vector3 turn = Vector3.ClampMagnitude(tilt.CurrentValue, MostTilt);
        float shake = CameraShake.Strength * ShakeTurn;
        if (shake > 0.001f)
        {
            float t = Time.time * 19f;
            turn += new Vector3(Mathf.PerlinNoise(seed, t) - 0.5f, Mathf.PerlinNoise(seed + 9f, t) - 0.5f, (Mathf.PerlinNoise(seed + 21f, t) - 0.5f) * 1.6f) * (2f * shake);
        }
        float wide = Mathf.Clamp(zoom.CurrentValue, -MostZoom, MostZoom) + boost.CurrentValue;
        if (turn.sqrMagnitude < 1e-6f && Mathf.Abs(wide) < 0.01f) return;
        savedRotation = transform.localRotation;
        savedFov = cam.fieldOfView;
        applied = true;
        transform.localRotation = savedRotation * Quaternion.Euler(turn);
        cam.fieldOfView = Mathf.Clamp(savedFov + wide, 10f, 140f);
    }

    void End(ScriptableRenderContext context, Camera drawing) { if (drawing == cam) TakeOff(); }

    void TakeOff()
    {
        if (!applied) return;
        applied = false;
        transform.localRotation = savedRotation;
        cam.fieldOfView = savedFov;
    }
}
