using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws the Builder drones of the ship's BuilderQueue (the drones are visual only, with no physics, and can't be lost). A drone
/// launches outward from its bay and curves toward the part along a Bezier arc in the ship's local frame, so it chases the moving ship;
/// it hovers beside the part while it works, its beam and spark on the piece it is putting in place (PartAssembler), then flies home. A drone
/// bringing a removed part home carries a small crate. Out of power the drones hold still with the beam off. Put it on the ship root.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class BuilderDrones : MonoBehaviour
{
    [Tooltip("The drone's look (made by Stardust/Build Game Scene).")]
    [SerializeField] BuilderDrone dronePrefab;
    [Tooltip("How far a hovering drone bobs, in metres.")]
    [SerializeField, Range(0f, 0.5f)] float bob = 0.12f;
    [Tooltip("The size of the crate a drone carries, in metres, for the biggest part.")]
    [SerializeField, Range(0.1f, 1f)] float cargoSize = 0.4f;

    ShipAssembly assembly;
    BuilderQueue seen;
    readonly Dictionary<BuildJob, BuilderDrone> out0 = new Dictionary<BuildJob, BuilderDrone>();
    readonly Stack<BuilderDrone> spare = new Stack<BuilderDrone>();
    readonly List<BuildJob> finished = new List<BuildJob>();

    void Awake() => assembly = GetComponent<ShipAssembly>();

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.BuilderDrones.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        BuilderQueue queue = assembly.Queue;
        if (queue == null || dronePrefab == null) return;
        if (queue != seen) { ReleaseAll(); seen = queue; }

        bool powered = assembly.BuildersPowered;
        IReadOnlyList<BuildJob> jobs = queue.Jobs;
        for (int i = 0; i < jobs.Count; i++)
        {
            BuildJob job = jobs[i];
            if (!job.HasDrone) continue;
            if (!out0.TryGetValue(job, out BuilderDrone drone)) { drone = Acquire(); out0[job] = drone; }
            Pose(drone, job, powered);
        }

        finished.Clear();
        foreach (KeyValuePair<BuildJob, BuilderDrone> pair in out0) if (!pair.Key.HasDrone) finished.Add(pair.Key);
        foreach (BuildJob job in finished) { Release(out0[job]); out0.Remove(job); }
    }

    void OnDisable() => ReleaseAll();

    BuilderDrone Acquire()
    {
        BuilderDrone drone = spare.Count > 0 ? spare.Pop() : Instantiate(dronePrefab, transform);
        drone.gameObject.SetActive(true);
        return drone;
    }

    void Release(BuilderDrone drone)
    {
        if (drone == null) return;
        drone.SetWorking(false);
        drone.gameObject.SetActive(false);
        spare.Push(drone);
    }

    void ReleaseAll()
    {
        foreach (BuilderDrone drone in out0.Values) Release(drone);
        out0.Clear();
    }

    void Pose(BuilderDrone drone, BuildJob job, bool powered)
    {
        float t = job.FlightFraction;
        float eased = t * t * (3f - 2f * t);
        Vector3 local = job.PathPoint(eased).ToVector3();
        bool working = job.Phase == BuildJobPhase.Working;
        Transform tf = drone.transform;
        if (working)
        {
            float clock = Time.time + job.BayId * 0.37f;
            local += new Vector3(Mathf.Sin(clock * 2.1f), Mathf.Sin(clock * 1.7f + 1f), Mathf.Cos(clock * 1.9f)) * bob;
        }
        tf.localPosition = local;
        tf.localScale = Vector3.one * PartDef.DroneScaleAt(job.DroneTier); // a higher tier drone is 50% bigger per tier above the first

        // Face where it is going; hovering, face the part.
        Vector3 ahead = working ? job.Part.Center.ToVector3() - local : job.PathPoint(Mathf.Clamp01(eased + (job.Phase == BuildJobPhase.Returning ? -0.04f : 0.04f))).ToVector3() - local;
        if (ahead.sqrMagnitude > 1e-4f) tf.localRotation = Quaternion.Slerp(tf.localRotation, Quaternion.LookRotation(ahead.normalized, Vector3.up), 1f - Mathf.Exp(-10f * Time.deltaTime));

        if (drone.Rotor != null && powered) drone.Rotor.Rotate(0f, 720f * Time.deltaTime, 0f, Space.Self);
        drone.SetPowered(powered);

        // The beam and spark show the work on a part still on the ship.
        bool beaming = working && powered && !job.Cancelled && (!job.IsRemoval || !job.Carrying);
        if (drone.Beam != null)
        {
            drone.Beam.enabled = beaming;
            if (beaming)
            {
                PartAssembler pieces = assembly.AssemblerOf(job);
                if (pieces == null || !pieces.TryWorkPoint(out Vector3 end)) end = transform.TransformPoint(job.Part.Center.ToVector3() + Random.insideUnitSphere * 0.15f); // else it holds the piece in flight
                drone.Beam.SetPosition(0, tf.position);
                drone.Beam.SetPosition(1, end);
                if (drone.Spark != null) { drone.Spark.position = end; drone.Spark.localScale = Vector3.one * Random.Range(0.12f, 0.3f); }
            }
        }
        if (drone.Spark != null) drone.Spark.gameObject.SetActive(beaming);
        drone.SetWorking(beaming);

        // A removed part rides home in a small crate under the drone.
        if (drone.Cargo != null)
        {
            bool carrying = job.Carrying && job.Part != null;
            drone.Cargo.gameObject.SetActive(carrying);
            if (carrying)
            {
                Int3 size = job.Part.Footprint;
                float biggest = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z));
                drone.Cargo.localScale = size.ToVector3() * (cargoSize / biggest);
            }
        }
    }
}
