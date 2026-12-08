using UnityEngine;

/// <summary>
/// Draws the hyperdrive's ship smoothly. The drive carries the ship along by moving its Rigidbody a step at a time (about 50 m a physics step at
/// 2.5 km/s), and a Rigidbody moved like that is not interpolated: the drawn ship would hold still for a few frames and then jump 50 m, flicking
/// back and forth against the camera, which is carried smoothly. So while the drive is on, the ship's own interpolation is switched off, and every
/// frame the drawn ship (and a towed body, which does not ride on the ship's transform) is put where it would be by now: the pose physics left it
/// at plus the speed times the time since that step. The offset is taken off again at the start of the next physics step, first of everything
/// (before the origin shifts), so physics never sees it and a shift cannot carry it into the Rigidbody. Everything that rides on the ship's
/// transform comes along. Runs before the camera follows (LateUpdate).
/// </summary>
[DefaultExecutionOrder(-20000)]
[RequireComponent(typeof(Hyperdrive))]
public class HyperGlide : MonoBehaviour
{
    Hyperdrive drive;
    Rigidbody body;
    RigidbodyInterpolation interpolation;
    bool interpolationSaved;
    Rigidbody towed;
    Vector3 pose, towedPose;
    bool applied, stepped;

    void Awake()
    {
        drive = GetComponent<Hyperdrive>();
        body = GetComponent<Rigidbody>();
    }

    void OnDisable()
    {
        Remove();
        RestoreInterpolation();
    }

    /// <summary>The drive carried the ship (and a body it tows) in this physics step: those are the bodies to draw along.</summary>
    public void Carried(Rigidbody towedBody) => towed = towedBody;

    // Before the physics step (and before WorldOrigin's shift): the drawn pose goes back to the pose physics left the bodies at.
    void FixedUpdate()
    {
        Remove();
        stepped = true;
    }

    void Remove()
    {
        if (!applied) return;
        applied = false;
        transform.position = pose;
        if (towed != null) towed.transform.position = towedPose;
        Physics.SyncTransforms(); // the transforms are back on the physics poses: nothing is left to be fed into the Rigidbodies later in the step
    }

    void RestoreInterpolation()
    {
        if (!interpolationSaved) return;
        interpolationSaved = false;
        if (body != null) body.interpolation = interpolation;
    }

    void LateUpdate()
    {
        bool active = drive.State != HyperState.Off;
        if (active && !interpolationSaved)
        {
            interpolation = body.interpolation;
            interpolationSaved = true;
            body.interpolation = RigidbodyInterpolation.None;
        }
        if (drive.Speed <= 0f)
        {
            Remove();
            if (!active) RestoreInterpolation();
            return;
        }
        // The poses physics left them at: the transforms, as the physics step wrote them (not drawn on from an earlier frame).
        if (!applied || stepped)
        {
            pose = transform.position;
            if (towed != null) towedPose = towed.transform.position;
            stepped = false;
        }
        Vector3 offset = drive.Velocity * Mathf.Clamp(Time.time - Time.fixedTime, 0f, Time.fixedDeltaTime);
        transform.position = pose + offset;
        if (towed != null) towed.transform.position = towedPose + offset;
        applied = true;
    }
}
