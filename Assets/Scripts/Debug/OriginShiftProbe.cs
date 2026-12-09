using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Floating origin test (not part of the game). Add it to any object in Play with the player's ship in the scene. For Seconds it holds the ship
/// at Ship Velocity, so it flies far enough for automatic shifts, and forces extra shifts at Force Shift At seconds. Every frame, after the shift
/// and before rendering, it reads the galactic position of the ship, the camera, a few asteroids and a station, and compares how far each moved
/// with how far its velocity says it should have. A shift that makes anything jump or streak shows up as a bigger error on the frames around a
/// shift than on ordinary frames. Writes the report to origin_shift_results.txt in the persistent data folder.
/// </summary>
[DefaultExecutionOrder(20000)]
public class OriginShiftProbe : MonoBehaviour
{
    public float Seconds = 25f;
    public Vector3 ShipVelocity = new Vector3(40f, 140f, 0f);
    public float[] ForceShiftAt = { 4f, 18f };
    public Vector3 ForceMove = new Vector3(700f, -300f, 500f);
    /// <summary>Frames after a shift that count as "around a shift".</summary>
    public int ShiftWindow = 3;
    /// <summary>Seconds at the start not measured, while the ship speeds up and the camera catches up.</summary>
    public float WarmupSeconds = 1.5f;

    public bool Done { get; private set; }
    public string Report { get; private set; } = "";

    sealed class Track
    {
        public string Name;
        public Transform Transform;
        public Rigidbody Body;
        public bool Started;
        public GalacticPosition Previous;
        public double MaxShiftError, MaxNormalError;
        public int ShiftFrames, NormalFrames;
    }

    readonly List<Track> tracks = new List<Track>();
    readonly List<string> shifts = new List<string>();
    Rigidbody ship;
    float start;
    int nextForce;
    int framesSinceShift = int.MaxValue;
    GalacticPosition shipStart;

    void Start()
    {
        if (PlayerShip.Active == null) { Report = "No player ship."; Done = true; return; }
        ship = PlayerShip.Active.GetComponent<Rigidbody>();
        start = Time.time;
        shipStart = WorldOrigin.ToGalactic(ship.position);
        Add("ship", ship.transform, ship);
        if (Camera.main != null) Add("camera", Camera.main.transform, null);
        TowingTether beam = PlayerShip.Active.GetComponentInChildren<TowingTether>();
        if (beam != null && beam.Latched && beam.LatchedBody.TryGetComponent(out Rigidbody towed))
            Add("towed " + beam.LatchedBody.name, beam.LatchedBody.transform, towed);
        int asteroids = 0;
        foreach (AsteroidBody body in FindObjectsByType<AsteroidBody>())
        {
            if (asteroids >= 4 || !body.TryGetComponent(out Rigidbody rb)) continue;
            Add("asteroid " + body.name, body.transform, rb);
            asteroids++;
        }
        Station station = FindAnyObjectByType<Station>();
        if (station != null) Add("station " + station.name, station.transform, null);
    }

    void Add(string name, Transform t, Rigidbody body) => tracks.Add(new Track { Name = name, Transform = t, Body = body });

    void FixedUpdate()
    {
        if (!Done && ship != null) ship.linearVelocity = ShipVelocity;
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

        if (WorldOrigin.LastShiftFrame == Time.frameCount)
        {
            framesSinceShift = 0;
            shifts.Add($"  t {t,6:0.00} s  frame {Time.frameCount,6}  {WorldOrigin.LastShiftMs,6:0.00} ms  origin now {WorldOrigin.Origin}");
        }
        else if (framesSinceShift != int.MaxValue) framesSinceShift++;
        bool nearShift = framesSinceShift <= ShiftWindow;

        foreach (Track track in tracks)
        {
            if (track.Transform == null) continue;
            GalacticPosition now = WorldOrigin.ToGalactic(track.Transform.position);
            if (track.Started && t >= WarmupSeconds)
            {
                Vector3 v = track.Body != null ? track.Body.linearVelocity : track.Name == "camera" ? ship.linearVelocity : Vector3.zero;
                double error = ((now - track.Previous) - WorldOrigin.ToDouble3(v * Time.deltaTime)).Length;
                if (nearShift) { track.MaxShiftError = System.Math.Max(track.MaxShiftError, error); track.ShiftFrames++; }
                else { track.MaxNormalError = System.Math.Max(track.MaxNormalError, error); track.NormalFrames++; }
            }
            track.Previous = now;
            track.Started = true;
        }

        if (t >= Seconds) Finish(t);
    }

    void Finish(float elapsed)
    {
        Done = true;
        var sb = new StringBuilder();
        GalacticPosition shipEnd = WorldOrigin.ToGalactic(ship.position);
        sb.AppendLine($"Origin shift test: {elapsed:0.0} s, ship held at {ShipVelocity.magnitude:0} m/s, forced shifts by {ForceMove} at {string.Join(", ", ForceShiftAt)} s.");
        sb.AppendLine($"Ship travelled {GalacticPosition.Distance(shipStart, shipEnd):0.0} m; now {shipEnd}, {ship.position.magnitude:0.0} m from Unity's origin.");
        sb.AppendLine($"Shifts ({shifts.Count}):");
        foreach (string s in shifts) sb.AppendLine(s);
        sb.AppendLine();
        sb.AppendLine("Frame-to-frame error: how far each thing moved, minus how far its velocity says (interpolation and frame timing make some");
        sb.AppendLine($"error on every frame). 'Around shifts' is the shift frame and the {ShiftWindow} after it.");
        sb.AppendLine(string.Format("  {0,-34} {1,16} {2,16}", "", "ordinary frames", "around shifts"));
        foreach (Track track in tracks)
            sb.AppendLine(string.Format("  {0,-34} {1,16} {2,16}", track.Name, Metres(track.MaxNormalError) + $" ({track.NormalFrames})",
                Metres(track.MaxShiftError) + $" ({track.ShiftFrames})"));
        Report = sb.ToString();
        string path = Path.Combine(Application.persistentDataPath, "origin_shift_results.txt");
        File.WriteAllText(path, Report);
        Debug.Log("Origin shift test done: " + path + "\n" + Report);
    }

    static string Metres(double m) => m < 1 ? $"{m * 1000:0.###} mm" : $"{m:0.###} m";
}
