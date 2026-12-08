using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Asteroid streaming test (not part of the game). Add it to any object in Play with the player's ship and the streamer in the scene. For
/// Seconds it holds the ship at Velocity (so it flies through fields, across sector borders and automatic origin shifts), forces extra
/// shifts at Force Shift At seconds, and every frame checks the streamed bodies: an untouched one must stay where it was generated (any
/// jump would show), no body may exist twice, and frame times are kept apart for the frames around a shift. Writes the report to
/// streaming_probe_results.txt in the persistent data folder.
/// </summary>
[DefaultExecutionOrder(20000)]
public class StreamingProbe : MonoBehaviour
{
    public float Seconds = 40f;
    public Vector3 Velocity = new Vector3(60f, 0f, 0f);
    public float[] ForceShiftAt = { 8f, 20f };
    public Vector3 ForceMove = new Vector3(700f, -300f, 500f);
    /// <summary>Frames after a shift that count as around it.</summary>
    public int ShiftWindow = 3;

    public bool Done { get; private set; }
    public string Report { get; private set; } = "";

    Rigidbody ship;
    float start;
    int nextForce;
    int framesSinceShift = int.MaxValue;
    int lastShiftCount;
    GalacticPosition shipStart;

    double maxDeviation;
    string worstBody = "";
    int checkedFrames, duplicateFrames;
    float worstFrame, worstShiftFrame;
    readonly List<float> frames = new List<float>();
    int maxLive, maxBacklog, maxStandIns, sectorsCrossed;
    Long3 lastSector;
    readonly HashSet<string> seen = new HashSet<string>();
    readonly List<string> shifts = new List<string>();
    readonly List<(float dt, float time, float work, int made, int removed, int live)> slow = new List<(float, float, float, int, int, int)>();

    void Start()
    {
        if (PlayerShip.Active == null) { Report = "No player ship."; Done = true; return; }
        ship = PlayerShip.Active.GetComponent<Rigidbody>();
        start = Time.time;
        shipStart = WorldOrigin.ToGalactic(ship.position);
        lastSector = shipStart.Sector;
        lastShiftCount = WorldOrigin.ShiftCount;
        AsteroidStreamer.Active?.ResetFrameStats();
    }

    void FixedUpdate()
    {
        if (!Done && ship != null) ship.linearVelocity = Velocity;
    }

    void LateUpdate()
    {
        if (Done) return;
        float t = Time.time - start;
        if (nextForce < ForceShiftAt.Length && t >= ForceShiftAt[nextForce])
        {
            nextForce++;
            WorldOrigin.ForceShift(ForceMove);
        }

        if (WorldOrigin.ShiftCount != lastShiftCount)
        {
            lastShiftCount = WorldOrigin.ShiftCount;
            framesSinceShift = 0;
            shifts.Add($"  t {t,6:0.00} s  {WorldOrigin.LastShiftMs,6:0.00} ms  origin now {WorldOrigin.Origin}");
        }
        else if (framesSinceShift != int.MaxValue) framesSinceShift++;
        bool nearShift = framesSinceShift <= ShiftWindow;

        float dt = Time.unscaledDeltaTime;
        if (t > 1f)
        {
            frames.Add(dt);
            worstFrame = Mathf.Max(worstFrame, dt);
            if (nearShift) worstShiftFrame = Mathf.Max(worstShiftFrame, dt);
            AsteroidStreamer s = AsteroidStreamer.Active;
            if (dt > 0.05f && s != null) slow.Add((dt, t, s.FrameWorkMs, s.FrameMade, s.FrameRemoved, s.LiveBodies));
        }

        GalacticPosition at = WorldOrigin.ToGalactic(ship.position);
        if (at.Sector != lastSector) { sectorsCrossed++; lastSector = at.Sector; }

        seen.Clear();
        bool duplicate = false;
        foreach (StreamedBody body in StreamedBody.All)
        {
            if (!body.Registered) continue;
            if (!seen.Add(body.Id.Key)) duplicate = true;
            if (!body.TryGetComponent(out Rigidbody rb) || body.FromRecord || rb.linearVelocity.sqrMagnitude > 0.0004f || rb.angularVelocity.sqrMagnitude > 1e-6f) continue; // a spinning body turns about its centre of mass, so its pivot moves a little
            double deviation = (WorldOrigin.ToGalactic(rb.position) - body.GeneratedAt).Length;
            if (deviation > maxDeviation)
            {
                maxDeviation = deviation;
                worstBody = $"{body.Id.Key} at {t:0.0} s, {Vector3.Distance(rb.position, ship.position):0} m from the ship, moving {rb.linearVelocity.magnitude * 1000f:0.0} mm/s";
            }
        }
        if (duplicate) duplicateFrames++;
        checkedFrames++;

        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer != null)
        {
            maxLive = Mathf.Max(maxLive, streamer.LiveBodies);
            maxBacklog = Mathf.Max(maxBacklog, streamer.Backlog);
            maxStandIns = Mathf.Max(maxStandIns, streamer.StandInsDrawn);
        }

        if (t >= Seconds) Finish(t);
    }

    void Finish(float elapsed)
    {
        Done = true;
        frames.Sort();
        float sum = 0f;
        foreach (float f in frames) sum += f;
        int n = frames.Count;
        var sb = new StringBuilder();
        GalacticPosition end = WorldOrigin.ToGalactic(ship.position);
        sb.AppendLine($"Streaming test: {elapsed:0.0} s, ship held at {Velocity.magnitude:0} m/s, forced shifts by {ForceMove} at {string.Join(", ", ForceShiftAt)} s.");
        sb.AppendLine($"Ship travelled {GalacticPosition.Distance(shipStart, end):0} m, crossed {sectorsCrossed} sector borders, {shifts.Count} origin shifts.");
        foreach (string s in shifts) sb.AppendLine(s);
        sb.AppendLine($"Frames: {n}, average {sum / System.Math.Max(1, n) * 1000f:0.0} ms, p99 {(n > 0 ? frames[Mathf.Min(n - 1, (int)(n * 0.99f))] * 1000f : 0f):0.0} ms, worst {worstFrame * 1000f:0.0} ms, worst around a shift {worstShiftFrame * 1000f:0.0} ms.");
        int over33 = frames.FindAll(f => f > 0.033f).Count, over50 = frames.FindAll(f => f > 0.05f).Count, over100 = frames.FindAll(f => f > 0.1f).Count;
        sb.AppendLine($"Frames over 33 ms: {over33}, over 50 ms: {over50}, over 100 ms: {over100}. Slowest ({slow.Count} over 50 ms; time, frame ms, streamer ms, made, removed, live):");
        slow.Sort((a, b) => b.dt.CompareTo(a.dt));
        for (int i = 0; i < Mathf.Min(12, slow.Count); i++)
            sb.AppendLine($"  t {slow[i].time,5:0.0}  {slow[i].dt * 1000f,6:0}  {slow[i].work,6:0.0}  {slow[i].made}  {slow[i].removed}  {slow[i].live}");
        sb.AppendLine($"Most real bodies at once {maxLive}, most stand-ins drawn {maxStandIns}, longest backlog {maxBacklog}.");
        sb.AppendLine($"Untouched bodies' furthest move from where they were generated: {maxDeviation * 1000:0.##} mm ({worstBody}).");
        sb.AppendLine($"Frames with the same body twice: {duplicateFrames} of {checkedFrames}.");
        if (AsteroidStreamer.Active != null) sb.AppendLine(AsteroidStreamer.Active.Report());
        Report = sb.ToString();
        string path = Path.Combine(Application.persistentDataPath, "streaming_probe_results.txt");
        File.WriteAllText(path, Report);
        Debug.Log("Streaming test done: " + path + "\n" + Report);
    }
}
