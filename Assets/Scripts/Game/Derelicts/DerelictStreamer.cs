using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps the derelict ships (DerelictLayout) alive near the player, like StationStreamer does for stations: a wreck within SpawnRange of the focus
/// (the piloted ship, else the camera) is made (Derelict.Create), one beyond DespawnRange is destroyed. It also keeps the player's chart of them:
/// a wreck within SeenRange of the ship is marked seen (it shows on the map from then on, saved with the player), and so is every wreck within a
/// sensor scan's range of the ship when a Sensor Array's scan goes out. Made at start (no scene setup); the layout follows the asteroid streamer's seed.
/// </summary>
public class DerelictStreamer : MonoBehaviour
{
    /// <summary>A wreck this near the focus is made, in metres.</summary>
    public const double SpawnRange = 6500.0;
    /// <summary>A wreck further than this is destroyed (more than SpawnRange, so one at the edge doesn't flicker).</summary>
    public const double DespawnRange = 8000.0;
    /// <summary>A wreck this near the ship is seen: it goes on the map.</summary>
    public const double SeenRange = 5000.0;
    const float RefreshSeconds = 0.5f;

    static DerelictStreamer instance;
    /// <summary>The derelicts of the galaxy being played, or null before the seed is known.</summary>
    public static DerelictLayout Layout { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; Layout = null; seen.Clear(); seenVersion = -1; seenLayout = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<DerelictStreamer>() != null) return;
        LoadingStage.Say("Setting up derelicts");
        var go = new GameObject("Derelict Streamer");
        DontDestroyOnLoad(go);
        go.AddComponent<DerelictStreamer>();
    }

    // The derelicts the player has seen, resolved to their places for the map (rebuilt when the book or the layout changes).
    static readonly List<GeneratedDerelict> seen = new List<GeneratedDerelict>();
    static int seenVersion = -1;
    static DerelictLayout seenLayout;

    /// <summary>The derelicts the player has seen or scanned, for the map. Empty before the galaxy is known.</summary>
    public static IReadOnlyList<GeneratedDerelict> Seen
    {
        get
        {
            Player player = Player.Active;
            DerelictLayout layout = Layout;
            if (player == null || player.State == null || layout == null) { seen.Clear(); seenVersion = -1; seenLayout = null; return seen; }
            StationBook book = player.State.Stations;
            if (seenLayout != layout || seenVersion != book.DerelictVersion)
            {
                seen.Clear();
                foreach (string key in book.SeenDerelicts)
                {
                    GeneratedDerelict d = layout.Find(key);
                    if (d != null) seen.Add(d);
                }
                seenLayout = layout;
                seenVersion = book.DerelictVersion;
            }
            return seen;
        }
    }

    readonly Dictionary<string, Derelict> live = new Dictionary<string, Derelict>();
    readonly List<GeneratedDerelict> near = new List<GeneratedDerelict>();
    readonly List<string> gone = new List<string>();
    SensorArray[] sensors = new SensorArray[0];
    Ship sensorShip;
    float sensorsLookedAt = -100f;
    float lastScanTime = -1f;
    long seed;
    float nextRefresh;

    /// <summary>How many wrecks are alive now (for checks).</summary>
    public int LiveCount => live.Count;

    void Awake() => instance = this;

    void OnDisable()
    {
        if (instance == this) instance = null;
        Layout = null;
        DestroyAll();
    }

    void Update()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || streamer.Seed == 0) { if (live.Count > 0) DestroyAll(); Layout = null; seed = 0; return; }
        if (Layout == null || seed != streamer.Seed)
        {
            DestroyAll();
            seed = streamer.Seed;
            Layout = new DerelictLayout(seed);
            nextRefresh = 0f;
        }
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshSeconds;

        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        GalacticPosition at = WorldOrigin.ToGalactic(focus.position);

        gone.Clear();
        foreach (KeyValuePair<string, Derelict> pair in live)
            if (pair.Value == null || GalacticPosition.Distance(at, pair.Value.Data.Position) > DespawnRange) gone.Add(pair.Key);
        foreach (string key in gone) Remove(key);

        Layout.Within(at, SpawnRange, near);
        foreach (GeneratedDerelict d in near)
            if (!live.ContainsKey(d.Key)) live[d.Key] = Derelict.Create(d);

        Chart(at);
    }

    /// <summary>Marks what is close as seen, and what a scan that just went out reached.</summary>
    void Chart(GalacticPosition at)
    {
        Player player = Player.Active;
        Ship ship = Pilot.Ship;
        if (player == null || player.State == null || ship == null || ship.Body == null) return;
        StationBook book = player.State.Stations;
        GalacticPosition shipAt = WorldOrigin.ToGalactic(ship.Body.worldCenterOfMass);
        foreach (GeneratedDerelict d in near)
            if (GalacticPosition.Distance(shipAt, d.Position) <= SeenRange) book.MarkDerelictSeen(d.Key);

        if (ScanWentOut(ship))
        {
            Layout.Within(shipAt, ScanRules.Range, near); // reuses the list: the spawn pass is over
            int found = 0;
            foreach (GeneratedDerelict d in near) if (book.MarkDerelictSeen(d.Key)) found++;
            if (found > 0) player.Say(found == 1 ? "Scan: a derelict ship is drifting nearby" : $"Scan: {found} derelict ships are drifting nearby");
        }
    }

    /// <summary>Whether any Sensor Array on the ship sent a scan since the last look (it keeps the time of its last one).</summary>
    bool ScanWentOut(Ship ship)
    {
        if (ship != sensorShip || Time.unscaledTime - sensorsLookedAt > 3f)
        {
            sensorShip = ship;
            sensors = ship.GetComponentsInChildren<SensorArray>(true);
            sensorsLookedAt = Time.unscaledTime;
        }
        float latest = -1f;
        foreach (SensorArray s in sensors)
            if (s != null && s.HasScanned && s.LastScan.Time > latest) latest = s.LastScan.Time;
        if (latest < 0f) return false;
        bool fresh = latest > lastScanTime + 0.01f;
        if (fresh && lastScanTime < 0f && Time.time - latest > 2f) fresh = false; // a scan from before this look (a ship just taken over): not news
        lastScanTime = latest;
        return fresh;
    }

    void Remove(string key)
    {
        if (!live.TryGetValue(key, out Derelict d)) return;
        live.Remove(key);
        if (d != null) Destroy(d.gameObject);
    }

    void DestroyAll()
    {
        foreach (Derelict d in live.Values) if (d != null) Destroy(d.gameObject);
        live.Clear();
    }
}
