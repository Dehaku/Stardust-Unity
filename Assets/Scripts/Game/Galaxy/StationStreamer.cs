using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps the generated stations (StationLayout) alive near the player: a station within SpawnRange of the focus (the piloted ship, else the
/// camera) is made from its role's prefab, put where its galactic position is, named and given its id; one beyond DespawnRange is destroyed.
/// A live station is a root object, so the floating origin moves it with everything else; after each shift it is set to its exact place again.
///
/// The prefabs come from Resources/Stations/{Trade,Cargo,Quest,Exchange}Station (the Exchange one is made by the poi_exchange_prefab eval script); when they are not there the hand-placed home station of that role is
/// cloned instead. Created at run time by the streamer (StationStreamer.Ensure), so no scene needs changing.
/// </summary>
public class StationStreamer : MonoBehaviour
{
    /// <summary>A station this near the focus is made, in metres.</summary>
    public const double SpawnRange = 25000.0;
    /// <summary>A station further than this is destroyed (more than SpawnRange, so one at the edge doesn't flicker).</summary>
    public const double DespawnRange = 30000.0;
    const float RefreshSeconds = 0.5f;

    /// <summary>The generated stations of the galaxy being played (same seed as the asteroid streamer), or null before the seed is known.</summary>
    public static StationLayout Layout { get; private set; }
    public static StationStreamer Active { get; private set; }

    public static StationStreamer Ensure(GameObject host) => host.TryGetComponent(out StationStreamer own) ? own : host.AddComponent<StationStreamer>();

    sealed class Live
    {
        public GeneratedStation Data;
        public Station Station;
    }

    readonly Dictionary<long, Live> live = new Dictionary<long, Live>();
    readonly List<GeneratedStation> near = new List<GeneratedStation>();
    readonly List<long> gone = new List<long>();
    readonly Dictionary<StationRole, GameObject> prefabs = new Dictionary<StationRole, GameObject>();
    readonly HashSet<StationRole> missing = new HashSet<StationRole>();
    long seed;
    float nextRefresh;

    /// <summary>How many generated stations are alive now (for checks).</summary>
    public int LiveCount => live.Count;

    void OnEnable()
    {
        Active = this;
        WorldOrigin.Shifted += OnShifted;
    }

    void OnDisable()
    {
        WorldOrigin.Shifted -= OnShifted;
        if (Active == this) Active = null;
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
            Layout = new StationLayout(seed);
            nextRefresh = 0f;
        }
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshSeconds;

        Transform focus = WorldOrigin.CurrentFocus;
        if (focus == null) return;
        GalacticPosition at = WorldOrigin.ToGalactic(focus.position);

        // Despawn first: anything dead, or beyond the hysteresis range.
        gone.Clear();
        foreach (KeyValuePair<long, Live> pair in live)
            if (pair.Value.Station == null || GalacticPosition.Distance(at, pair.Value.Data.Position) > DespawnRange) gone.Add(pair.Key);
        foreach (long id in gone) Remove(id);

        Layout.WithinAll(at, SpawnRange, near);
        foreach (GeneratedStation s in near)
            if (!live.ContainsKey(s.Id)) Spawn(s);
    }

    void Spawn(GeneratedStation data)
    {
        GameObject prefab = PrefabFor(data.Role);
        if (prefab == null) return;
        GameObject made = Instantiate(prefab, WorldOrigin.ToUnity(data.Position), Quaternion.identity);
        made.name = data.Name;
        if (!made.TryGetComponent(out Station station)) { Destroy(made); return; }
        station.SetName(data.Name);
        station.GeneratedId = data.Id;
        made.SetActive(true);
        live[data.Id] = new Live { Data = data, Station = station };
    }

    /// <summary>The prefab of a role: the one in Resources/Stations, else a clone source (a hand-placed home station of that role).</summary>
    GameObject PrefabFor(StationRole role)
    {
        if (prefabs.TryGetValue(role, out GameObject known) && known != null) return known;
        if (missing.Contains(role)) return null;
        GameObject found = Resources.Load<GameObject>("Stations/" + role + "Station");
        if (found == null)
        {
            StationKind kind = (StationKind)(int)role;
            foreach (Station s in Station.All)
                if (s != null && s.GeneratedId == 0 && s.Kind == kind) { found = s.gameObject; break; }
        }
        if (found != null) prefabs[role] = found;
        else if (missing.Add(role)) Debug.LogWarning($"[Stardust] No prefab for {role} stations (Resources/Stations/{role}Station): none will appear. Run the poi_exchange_prefab eval script for Exchange.");
        return found;
    }

    void Remove(long id)
    {
        if (!live.TryGetValue(id, out Live l)) return;
        live.Remove(id);
        if (l.Station != null) Destroy(l.Station.gameObject);
    }

    void DestroyAll()
    {
        foreach (Live l in live.Values) if (l.Station != null) Destroy(l.Station.gameObject);
        live.Clear();
    }

    /// <summary>The origin moved: every root object moved by the same delta, so a station only needs its exact place again (floats drift when carried far).</summary>
    void OnShifted(Vector3 delta)
    {
        foreach (Live l in live.Values)
        {
            if (l.Station == null) continue;
            Vector3 exact = WorldOrigin.ToUnity(l.Data.Position);
            l.Station.transform.position = exact;
            if (l.Station.TryGetComponent(out Rigidbody rb)) rb.position = exact;
        }
    }
}
