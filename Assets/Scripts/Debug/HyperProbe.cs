using System.Text;
using UnityEngine;

/// <summary>
/// Hyperdrive test (not part of the game). Add it to any object in Play with the player's ship. Every frame, after the physics step and
/// before rendering, it reads the galactic position of the ship's drawn transform and of the camera, and the camera's offset in the ship's
/// own frame. While the drive is engaged the ship should advance by speed x frame time every frame with no hitch (including the frames where
/// the origin shifts), and the camera must keep its place relative to the ship. Also records frame times. Read Report any time.
/// </summary>
[DefaultExecutionOrder(20000)]
public class HyperProbe : MonoBehaviour
{
    public static HyperProbe Active { get; private set; }
    /// <summary>Count the garbage of every frame, not only the frames of the drive being engaged.</summary>
    public static bool GcAlways;

    Hyperdrive drive;
    Transform ship;
    Camera cam;
    GalacticPosition prevShip, prevCam;
    bool have;
    int frames, shiftFrames, over50, over33;
    float maxDt, sumDt;
    // Ratio of the ship's drawn step to speed x dt, over frames where the drive is engaged and steady.
    double minRatio = 1e9, maxRatio = -1e9, sumRatio;
    int ratioFrames;
    double minShiftRatio = 1e9, maxShiftRatio = -1e9;
    Vector3 offMin = new Vector3(1e9f, 1e9f, 1e9f), offMax = new Vector3(-1e9f, -1e9f, -1e9f);
    double worstCamStepErr;
    int lastShiftCount;
    Unity.Profiling.ProfilerRecorder gcRec;
    long gcMax, gcSum; int gcFrames, gcHeavy;
    readonly System.Collections.Generic.List<string> heavy = new System.Collections.Generic.List<string>();
    public string Heavy() => "frames " + gcFrames + " avgKB " + (gcSum / System.Math.Max(1, gcFrames) / 1024.0).ToString("0.0") + " maxKB " + (gcMax / 1024.0).ToString("0") + " heavy(>100KB) " + gcHeavy + " : " + string.Join(" / ", heavy);
    readonly System.Collections.Generic.List<string> slow = new System.Collections.Generic.List<string>();
    public string Slow() => string.Join(" / ", slow);
    readonly System.Collections.Generic.Queue<string> recent = new System.Collections.Generic.Queue<string>();
    GalacticPosition prevBody;
    Rigidbody bodyRb;

    public static HyperProbe Begin()
    {
        var go = new GameObject("HyperProbe");
        return go.AddComponent<HyperProbe>();
    }

    void OnEnable() { Active = this; gcRec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame"); }
    void OnDisable() { gcRec.Dispose(); if (Active == this) Active = null; }

    void LateUpdate()
    {
        if (PlayerShip.Active == null) return;
        if (drive == null) { drive = PlayerShip.Active.GetComponent<Hyperdrive>(); ship = PlayerShip.Active.transform; cam = Camera.main; }
        if (drive == null || cam == null) return;
        float dt = Time.unscaledDeltaTime;
        if (gcRec.Valid && (GcAlways || drive.State == HyperState.Engaged)) { long b = gcRec.LastValue; gcFrames++; gcSum += b; if (b > gcMax) gcMax = b; if (b > 100 * 1024) { gcHeavy++; if (heavy.Count < 30) heavy.Add((b / 1024) + "KB t" + Time.time.ToString("0.0") + (WorldOrigin.ShiftCount != lastShiftCount ? " SHIFT" : "")); } }
        frames++;
        sumDt += dt;
        if (dt > maxDt) maxDt = dt;
        if (dt > 0.05f) over50++;
        if (dt > 0.033f && slow.Count < 60) slow.Add((dt * 1000f).ToString("0") + "ms t" + Time.time.ToString("0.0") + " " + drive.State + " v" + drive.Speed.ToString("0") + (WorldOrigin.ShiftCount != lastShiftCount ? " SHIFT" : "") + " gc" + System.GC.CollectionCount(0));
        if (dt > 0.033f) over33++;
        GalacticPosition s = WorldOrigin.ToGalactic(ship.position), c = WorldOrigin.ToGalactic(cam.transform.position);
        bool shifted = WorldOrigin.ShiftCount != lastShiftCount;
        lastShiftCount = WorldOrigin.ShiftCount;
        if (have && drive.State == HyperState.Engaged && drive.Speed >= HyperRules.TopSpeed(1) * 0.999f)
        {
            double step = (s - prevShip).Length;
            double ratio = step / (drive.Speed * (double)Time.deltaTime);
            if (shifted) { shiftFrames++; minShiftRatio = System.Math.Min(minShiftRatio, ratio); maxShiftRatio = System.Math.Max(maxShiftRatio, ratio); }
            else { minRatio = System.Math.Min(minRatio, ratio); maxRatio = System.Math.Max(maxRatio, ratio); sumRatio += ratio; ratioFrames++; }
            double camStep = (c - prevCam).Length;
            if (bodyRb == null) bodyRb = ship.GetComponent<Rigidbody>();
            GalacticPosition b = WorldOrigin.ToGalactic(bodyRb.position);
            recent.Enqueue("dt " + (Time.deltaTime * 1000f).ToString("0.0") + " ship " + step.ToString("0.0") + " cam " + camStep.ToString("0.0") + " rb " + (b - prevBody).Length.ToString("0.0") + (shifted ? " SHIFT" : "") + " fixedT " + Time.fixedTime.ToString("0.000") + " t " + Time.time.ToString("0.000"));
            if (recent.Count > 60) recent.Dequeue();
            worstCamStepErr = System.Math.Max(worstCamStepErr, System.Math.Abs(camStep - step) / System.Math.Max(1.0, step));
            Vector3 off = ship.InverseTransformPoint(cam.transform.position);
            offMin = Vector3.Min(offMin, off);
            offMax = Vector3.Max(offMax, off);
        }
        if (bodyRb != null) prevBody = WorldOrigin.ToGalactic(bodyRb.position);
        prevShip = s;
        prevCam = c;
        have = true;
    }

    public string Recent() => string.Join(" / ", recent);

    public string Report()
    {
        var sb = new StringBuilder();
        sb.Append("frames ").Append(frames).Append(" avgDt ").Append((sumDt / Mathf.Max(1, frames) * 1000f).ToString("0.0")).Append(" ms maxDt ").Append((maxDt * 1000f).ToString("0.0"))
          .Append(" ms over33 ").Append(over33).Append(" over50 ").Append(over50);
        sb.Append(" | engaged steady frames ").Append(ratioFrames).Append(" ship step/(speed*dt) min ").Append(minRatio.ToString("0.000")).Append(" max ").Append(maxRatio.ToString("0.000"))
          .Append(" avg ").Append((sumRatio / System.Math.Max(1, ratioFrames)).ToString("0.000"));
        sb.Append(" | shift frames ").Append(shiftFrames).Append(" ratio min ").Append(minShiftRatio.ToString("0.000")).Append(" max ").Append(maxShiftRatio.ToString("0.000"));
        sb.Append(" | cam step vs ship step worst rel err ").Append(worstCamStepErr.ToString("0.0000"));
        sb.Append(" | cam offset in ship space min ").Append(offMin.ToString("0.00")).Append(" max ").Append(offMax.ToString("0.00"));
        return sb.ToString();
    }
}
