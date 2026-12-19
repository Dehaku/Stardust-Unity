using UnityEngine;

/// <summary>
/// The camera of the main menu's vignettes. It is not the player's: no mouse or key moves it. Each vignette has a shot (keyframes of position,
/// look-at point and field of view by time, easing between them) and the rig puts the camera there every frame after the scene has moved. The look-at point is
/// shifted so the action sits in the right two thirds of the screen and the menu on the left stays over empty space.
/// </summary>
public class MenuCameraRig : MonoBehaviour
{
    [Tooltip("How far the action is pushed to the right of the screen centre, as a share of half the screen width (0.33 puts the middle of the action a third of the way right of centre, so the left third is clear).")]
    [SerializeField, Range(0f, 0.8f)] float rightBias = 0.4f;

    Camera cam;
    ShotKey[] keys = new ShotKey[0];
    float[] times = new float[0];
    Vector3 stage;
    float time;
    float extraFov;

    /// <summary>The camera this rig drives (found or made on first use).</summary>
    public Camera Camera => cam != null ? cam : cam = FindOrMake();

    /// <summary>How far to the right of centre the action is held, from 0 to 0.8.</summary>
    public float RightBias { get => rightBias; set => rightBias = Mathf.Clamp(value, 0f, 0.8f); }

    Camera FindOrMake()
    {
        Camera found = Camera.main;
        if (found != null) return found;
        found = FindFirstObjectByType<Camera>();
        if (found != null) return found;
        var go = new GameObject("Menu camera") { tag = "MainCamera" };
        go.AddComponent<AudioListener>();
        return go.AddComponent<Camera>();
    }

    /// <summary>Takes a shot (keys in stage space, in time order) for a vignette on a stage.</summary>
    public void SetShot(ShotKey[] shot, Vector3 stageOrigin)
    {
        keys = shot ?? new ShotKey[0];
        times = new float[keys.Length];
        for (int i = 0; i < keys.Length; i++) times[i] = keys[i].time;
        stage = stageOrigin;
    }

    /// <summary>Sets the time into the shot and the extra field of view, and puts the camera there. Call it in LateUpdate.</summary>
    public void Apply(float t, float fovKick)
    {
        time = t;
        extraFov = fovKick;
        if (keys.Length == 0) return;
        Camera c = Camera;
        VignetteTimeline.Locate(times, time, out int i, out float f);
        ShotKey a = keys[i], b = keys[Mathf.Min(i + 1, keys.Length - 1)];
        Vector3 position = Vector3.Lerp(a.position, b.position, f);
        Vector3 look = Vector3.Lerp(a.look, b.look, f);
        float fov = Mathf.Lerp(a.fov, b.fov, f) + extraFov;
        position += stage;
        look += stage;
        Vector3 forward = look - position;
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
        Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
        // Push the look-at point to the left of the action, so the action lands to the right of the middle of the screen.
        float distance = forward.magnitude;
        float halfWidth = distance * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * Mathf.Max(1f, c.aspect);
        rotation = Quaternion.LookRotation(forward - (rotation * Vector3.right) * (halfWidth * rightBias), Vector3.up);
        c.transform.SetPositionAndRotation(position, rotation);
        c.fieldOfView = fov;
    }
}
