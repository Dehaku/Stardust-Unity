using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// Debug tool (not part of the game): finds where the time goes in slow frames. Add it to any object in Play. Every frame longer than
/// Threshold milliseconds is kept with how long each of the project's profiler markers (and the main thread, physics and rendering) took in
/// it, and Report lists the slowest. Read it from a script eval: FindAnyObjectByType&lt;FrameBreakdown&gt;().Report.
/// </summary>
[DefaultExecutionOrder(20000)]
public class FrameBreakdown : MonoBehaviour
{
    public float Threshold = 40f;
    public int Keep = 400;

    static readonly (ProfilerCategory category, string name)[] Watched =
    {
        (ProfilerCategory.Internal, "Main Thread"),
        (ProfilerCategory.Physics, "Physics.Simulate"),
        (ProfilerCategory.Physics, "Physics.Processing"),
        (ProfilerCategory.Physics, "Physics.SyncTransforms"),
        (ProfilerCategory.Physics, "Physics.UpdateBodies"),
        (ProfilerCategory.Physics, "Physics.ProcessReports"),
        (ProfilerCategory.Physics, "Physics.FetchResults"),
        (ProfilerCategory.Physics, "Physics.SyncColliderTransform"),
        (ProfilerCategory.Physics, "Physics.UpdateCollisionShapes"),
        (ProfilerCategory.Physics, "Physics.Contacts"),
        (ProfilerCategory.Physics, "Physics.Interpolation"),
        (ProfilerCategory.Physics, "Physics.Overlap"),
        (ProfilerCategory.Physics, "Physics.Raycast"),
        (ProfilerCategory.Scripts, "Stardust.Pilot.FixedUpdate"),
        (ProfilerCategory.Render, "Camera.Render"),
        (ProfilerCategory.Scripts, "Voxelica.WorldGen"),
        (ProfilerCategory.Scripts, "Voxelica.TreesAndHulls"),
        (ProfilerCategory.Scripts, "Voxelica.ApplyEdits"),
        (ProfilerCategory.Scripts, "Voxelica.HullFinish"),
        (ProfilerCategory.Scripts, "Voxelica.Hull.Grid"),
        (ProfilerCategory.Scripts, "Voxelica.Hull.Surface"),
        (ProfilerCategory.Scripts, "Voxelica.Hull.PostProcess"),
        (ProfilerCategory.Scripts, "Stardust.Body.FixedUpdate"),
        (ProfilerCategory.Scripts, "Stardust.Body.Update"),
        (ProfilerCategory.Scripts, "Stardust.Poly.Update"),
        (ProfilerCategory.Scripts, "Stardust.Lod.Update"),
        (ProfilerCategory.Scripts, "Stardust.Skirts"),
        (ProfilerCategory.Scripts, "Stardust.ChunkLinks"),
        (ProfilerCategory.Scripts, "Stardust.ColliderCut"),
        (ProfilerCategory.Scripts, "Stardust.ColliderAssign"),
        (ProfilerCategory.Scripts, "Stardust.ColliderBaker.Update"),
        (ProfilerCategory.Scripts, "Stardust.ColliderBaker.LateUpdate"),
        (ProfilerCategory.Scripts, "Stardust.ColliderProximity"),
        (ProfilerCategory.Scripts, "Stardust.Palette.LateUpdate"),
        (ProfilerCategory.Scripts, "Stardust.StandIn.LateUpdate"),
        (ProfilerCategory.Scripts, "Stardust.Streamer.Scan"),
        (ProfilerCategory.Scripts, "Stardust.Streamer.Spawn"),
        (ProfilerCategory.Scripts, "Stardust.Streamer.Unload"),
        (ProfilerCategory.Scripts, "Stardust.Streamer.Draw"),
        (ProfilerCategory.Scripts, "FixedBehaviourUpdate"),
        (ProfilerCategory.Scripts, "BehaviourUpdate"),
        (ProfilerCategory.Scripts, "PreLateUpdate.ScriptRunBehaviourLateUpdate"),
        (ProfilerCategory.Internal, "GC.Collect"),
        (ProfilerCategory.Gui, "Canvas.SendWillRenderCanvases"),
        (ProfilerCategory.Gui, "Canvas.BuildBatch"),
        (ProfilerCategory.Physics, "Physics.BakeCollisionMeshes"),
        (ProfilerCategory.Physics, "Mesh.Bake PhysX CollisionData"),
        (ProfilerCategory.Internal, "Gfx.WaitForPresentOnGfxThread"),
        (ProfilerCategory.Render, "RenderPipelineManager.DoRenderLoop_Internal()"),
        (ProfilerCategory.Scripts, "Stardust.SensorArray.FixedUpdate"),
        (ProfilerCategory.Scripts, "Stardust.SensorArray.Update"),
        (ProfilerCategory.Memory, "GC Allocated In Frame"),
    };

    readonly List<ProfilerRecorder> recorders = new List<ProfilerRecorder>();
    readonly List<string> names = new List<string>();
    readonly List<(float time, float ms, float[] values)> slow = new List<(float, float, float[])>();
    int frames;

    void OnEnable()
    {
        foreach ((ProfilerCategory category, string name) in Watched)
        {
            ProfilerRecorder recorder = ProfilerRecorder.StartNew(category, name, 1);
            recorders.Add(recorder);
            names.Add(name);
        }
    }

    void OnDisable()
    {
        foreach (ProfilerRecorder recorder in recorders) recorder.Dispose();
        recorders.Clear();
        names.Clear();
    }

    void LateUpdate()
    {
        frames++;
        float ms = Time.unscaledDeltaTime * 1000f; // the previous frame's length, and the recorders hold the previous frame's samples
        if (frames < 30 || ms < Threshold) return;
        var values = new float[recorders.Count];
        for (int i = 0; i < values.Length; i++) values[i] = recorders[i].Valid ? (float)recorders[i].LastValue : -1f;
        slow.Add((Time.unscaledTime, ms, values));
        if (slow.Count > Keep) slow.RemoveAt(0);
    }

    public void Clear() => slow.Clear();

    /// <summary>The slowest frames, each with the markers that took 3 ms or more (milliseconds; the GC figure is kilobytes).</summary>
    public string Report
    {
        get
        {
            var sorted = new List<(float time, float ms, float[] values)>(slow);
            sorted.Sort((a, b) => b.ms.CompareTo(a.ms));
            var sb = new StringBuilder();
            sb.AppendLine($"{slow.Count} frames over {Threshold} ms");
            for (int k = 0; k < sorted.Count && k < 12; k++)
            {
                sb.Append($"t {sorted[k].time:0.0}  {sorted[k].ms:0} ms:");
                for (int i = 0; i < names.Count; i++)
                {
                    float v = sorted[k].values[i];
                    if (v < 0f) continue;
                    if (names[i].StartsWith("GC")) { if (v > 100000f) sb.Append($"  GC {v / 1024f:0} KB"); }
                    else if (v / 1e6f >= 3f) sb.Append($"  {names[i].Replace("Stardust.", "").Replace("Voxelica.", "V.")} {v / 1e6f:0.0}");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
