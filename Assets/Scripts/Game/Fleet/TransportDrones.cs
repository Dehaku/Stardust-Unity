using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Transport bay drones in flight. A drone is data (TransportDrone: a GalacticPosition, its cargo and where it is going): this steps them
/// every physics step in doubles, so a shift of the floating origin or the sender freezing far away changes nothing, and they keep flying and
/// deliver whether their vessel is live or stored. A small glowing box per drone is drawn at WorldOrigin.ToUnity of its position each frame.
/// On arrival it hands the cargo over: into a vessel's hold (the player's too), sold at a Trade station, or to the Celestial Engine (EngineDropOff: into
/// the planet vault, or handed over to the projects); credits go to the player.
/// What doesn't fit, or a target that is gone, sends it back to the sender; with no sender left the cargo is lost. Saved in fleet.json.
/// </summary>
[DefaultExecutionOrder(110)]
public class TransportDrones : MonoBehaviour
{
    public static TransportDrones Active { get; private set; }

    readonly List<TransportDrone> drones = new List<TransportDrone>();
    readonly Dictionary<int, Transform> views = new Dictionary<int, Transform>();
    Material viewMaterial;
    int nextId = 1;

    public IReadOnlyList<TransportDrone> Drones => drones;
    public int Delivered { get; private set; }
    /// <summary>Credits drones have sold for at Trade stations since the game started (not saved).</summary>
    public int SoldCredits { get; private set; }

    /// <summary>What drones did lately, newest first (the Fleet menu's Transport tab): when (Time.time) and a line in words. Not saved.</summary>
    public IReadOnlyList<(float time, string text)> Recent => recent;
    readonly List<(float time, string text)> recent = new List<(float, string)>();
    const int RecentKept = 12;

    void Note(string text)
    {
        recent.Insert(0, (Time.time, text));
        if (recent.Count > RecentKept) recent.RemoveAt(recent.Count - 1);
    }

    static string NameOf(int id) => FleetManager.Active != null ? FleetManager.Active.NameOf(id) : "A ship";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    void OnEnable() => Active = this;

    void OnDisable()
    {
        if (Active == this) Active = null;
        foreach (Transform t in views.Values) if (t != null) Destroy(t.gameObject);
        views.Clear();
    }

    /// <summary>Drones the fleet save had (before the first step).</summary>
    public void Restore(List<TransportDroneData> saved)
    {
        drones.Clear();
        if (saved == null) return;
        foreach (TransportDroneData d in saved)
        {
            TransportDrone drone = TransportDrone.FromData(d);
            if (drone == null) continue;
            drone.Id = nextId++;
            drones.Add(drone);
        }
    }

    public List<TransportDroneData> ToData()
    {
        var list = new List<TransportDroneData>();
        foreach (TransportDrone d in drones) list.Add(d.ToData());
        return list;
    }

    /// <summary>Loads a drone from a hold and sends it. Returns the Mass it carries (0 when there was nothing to send).</summary>
    public float Launch(int fromId, GalacticPosition at, IMatterStore hold, UnloadTarget to, float maxMass, int tier, int onlyMatter = -1)
    {
        var drone = new TransportDrone { Id = nextId++, FromId = fromId, To = to, Position = at, Tier = tier };
        return SendOff(drone, onlyMatter >= 0 ? drone.LoadOne(hold, (Matter)onlyMatter, maxMass) : drone.Load(hold, maxMass));
    }

    /// <summary>The same with these amounts (Mass by Matter): several matters that leave together.</summary>
    public float Launch(int fromId, GalacticPosition at, IMatterStore hold, UnloadTarget to, float[] cargo, int tier)
    {
        var drone = new TransportDrone { Id = nextId++, FromId = fromId, To = to, Position = at, Tier = tier };
        return SendOff(drone, drone.LoadThese(hold, cargo));
    }

    float SendOff(TransportDrone drone, float loaded)
    {
        if (!(loaded > 0f)) return 0f;
        drones.Add(drone);
        launched.Add(drone.Id);
        return loaded;
    }

    /// <summary>The Mass drones from this sender are carrying (so the order knows a delivery is under way).</summary>
    public float CarriedFrom(int fromId)
    {
        float t = 0f;
        foreach (TransportDrone d in drones) if (d.FromId == fromId) t += d.Mass;
        return t;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TransportDrones.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        float dt = Time.fixedDeltaTime;
        for (int i = drones.Count - 1; i >= 0; i--)
        {
            TransportDrone d = drones[i];
            if (!Where(d.Destination, out GalacticPosition goal))
            {
                if (d.Destination.Kind == UnloadKind.Engine) { } // the site never goes away: just after a load its place isn't known yet, so wait
                else if (!d.Returning) d.Returning = true; // the target is gone: home
                else if (!SenderExists(d)) { Remove(i); continue; } // nowhere to go
                d.Age += dt;
                continue;
            }
            if (!d.Step(goal, dt)) continue;
            if (Arrive(d)) Remove(i);
        }
    }

    bool SenderExists(TransportDrone d) => FleetManager.Active != null && FleetManager.Active.Roster.Exists(d.FromId);

    void Remove(int i)
    {
        if (views.TryGetValue(drones[i].Id, out Transform t) && t != null) Destroy(t.gameObject);
        views.Remove(drones[i].Id);
        drones.RemoveAt(i);
    }

    /// <summary>A vessel's place (live or stored), a station's or the Celestial Engine's, as a galactic position.</summary>
    public static bool PlaceOf(UnloadTarget target, out GalacticPosition at) => Where(target, out at);

    static bool Where(UnloadTarget target, out GalacticPosition at)
    {
        at = GalacticPosition.Zero;
        if (target.Kind == UnloadKind.Engine) return TransportTargets.EngineAt(out at);
        if (target.Kind == UnloadKind.Station)
        {
            foreach (Station s in Station.All)
                if (s != null && s.Kind == StationKind.Trade && s.StationName == target.StationName) { at = WorldOrigin.ToGalactic(s.MarkerPosition); return true; }
            return false;
        }
        if (target.Kind != UnloadKind.Vessel) return false;
        if (FleetManager.Active != null && FleetManager.Active.Roster.Resolve(target.VesselId) == FleetManager.Active.Roster.PilotedId)
        {
            Ship p = Pilot.Ship;
            if (p == null) return false;
            at = WorldOrigin.ToGalactic(p.Body.worldCenterOfMass);
            return true;
        }
        FleetManager fleet = FleetManager.Active;
        VesselRecord r = fleet != null ? fleet.Roster.Find(target.VesselId) : null;
        if (r == null) return false;
        Ship v = fleet.LiveShip(r.Id);
        at = v != null ? WorldOrigin.ToGalactic(v.Body.worldCenterOfMass) : r.Position;
        return true;
    }

    /// <summary>The drone is at its destination: hand over. True when it is done (empty).</summary>
    bool Arrive(TransportDrone d)
    {
        FleetManager fleet = FleetManager.Active;
        GameSounds.At(GameSounds.DroneArrive, WorldOrigin.ToUnity(d.Position), 0.8f, Random.Range(0.95f, 1.05f));
        UnloadTarget dest = d.Destination;
        var brought = (float[])d.Cargo.Clone(); // what it hands over, for the notices
        if (dest.Kind == UnloadKind.Engine) return ArriveAtEngine(d, fleet, brought);
        if (dest.Kind == UnloadKind.Station)
        {
            Player p = Player.Active;
            float rate = Economy.StationBuyRate;
            TradeStation ts = TradeStation.Named(dest.StationName);
            if (ts != null) rate = ts.BuyRate;
            StationTrade ledger = ts != null && p != null ? ts.LedgerFor(p.State) : null;
            SaleReceipt receipt = CargoSale.Sell(d.Cargo, p != null ? p.State : null, rate, ledger);   // limited by the station's credit pool
            Delivered++;
            if (p != null && receipt.TotalCredits > 0)
            {
                SoldCredits += receipt.TotalCredits;
                string sold = HandedOver(brought, d);
                Note($"{NameOf(d.FromId)}'s drone sold {sold} at {dest.StationName} for {receipt.TotalCredits:N0} cr");
                Debug.Log($"[Stardust] A drone sold {receipt.TotalMass:0.#} Mass at {dest.StationName} for {receipt.TotalCredits} credits.");
                if (TransportBays.SharesFlownHold(fleet, d.FromId)) p.Say($"Transport drone sold {sold} at {dest.StationName} for {receipt.TotalCredits:N0} cr");
            }
            if (receipt.PoolShort && d.Mass > 0.01f)
            {
                // The station couldn't pay for it all: the drone keeps the rest and flies it home rather than losing it.
                Note($"{NameOf(d.FromId)}'s drone: {dest.StationName} is out of credits, flying {d.Mass:0.#} Mass back");
                d.Returning = true;
                return !SenderExists(d); // no ship to go home to: nothing left to carry it to
            }
            return true;
        }
        IMatterStore hold = fleet != null ? fleet.Cargo(dest.VesselId) : null;
        if (hold == null) { d.Returning = true; return !SenderExists(d); }
        float before = d.Mass;
        float left = d.Unload(hold);
        Delivered++;
        if (before - left > 0.01f)
            Note(d.Returning ? $"{NameOf(d.FromId)}'s drone came back with {HandedOver(brought, d)}" : $"{NameOf(d.FromId)}'s drone delivered {HandedOver(brought, d)} to {NameOf(dest.VesselId)}");
        if (left < 0.01f) return true;
        if (!d.Returning) { d.Returning = true; Note($"{NameOf(d.FromId)}'s drone found no room for {left:0.#} Mass at {NameOf(dest.VesselId)}: flying it back"); } // carry the rest home
        return false;
    }

    /// <summary>What a drone has handed over of what it Brought, in words: "40 Iron", or "100 Mass (60 Iron, 40 Nickel)". Brought becomes it.</summary>
    static string HandedOver(float[] brought, TransportDrone d)
    {
        for (int i = 0; i < brought.Length; i++) brought[i] = Mathf.Max(0f, brought[i] - d.Cargo[i]);
        return CargoText.Total(brought);
    }

    /// <summary>The drone is at the Celestial Engine's site: into the vault or handed over. What the site won't take (Organic Goo with the vault full) flies home.</summary>
    bool ArriveAtEngine(TransportDrone d, FleetManager fleet, float[] brought)
    {
        Player p = Player.Active;
        EngineProject project = EngineRunner.Project;
        if (p == null || project == null) return false; // the game is being left: it waits
        EngineDrop drop = EngineDropOff.Deliver(project, d.Cargo);
        if (drop.Credits > 0) p.State.AddCredits(drop.Credits);
        Delivered++;
        string sender = NameOf(d.FromId);
        if (drop.Taken > 0.01)
        {
            for (int i = 0; i < brought.Length; i++) brought[i] = Mathf.Max(0f, brought[i] - d.Cargo[i]);
            string did = EngineDropOff.Describe(drop) + " (" + CargoText.Mix(brought, 3) + ")";
            Note($"{sender}'s drone {did} at the {EngineDropOff.SiteName}");
            if (TransportBays.SharesFlownHold(fleet, d.FromId)) p.Say($"Transport drone {did}");
            if (drop.ContractFilled) p.Say("Council contract filled by a Transport drone");
        }
        if (d.Mass < 0.01f) return true;
        Note($"{sender}'s drone: the {EngineDropOff.SiteName} won't take {d.Mass:0.#} Mass (the vault is full), flying it back");
        d.Returning = true;
        return !SenderExists(d);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileLateUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TransportDrones.LateUpdate");
    void LateUpdate()
    {
        using var profileLateUpdate = ProfileLateUpdate.Auto();
        foreach (TransportDrone d in drones)
        {
            if (!views.TryGetValue(d.Id, out Transform t) || t == null)
            {
                t = MakeView();
                views[d.Id] = t;
                if (launched.Remove(d.Id)) { t.position = WorldOrigin.ToUnity(d.Position); PlayLaunch(t); }
            }
            t.position = WorldOrigin.ToUnity(d.Position);
            float size = Mathf.Lerp(0.8f, 2.2f, Mathf.Clamp01((d.Tier - 1) / 4f));
            t.localScale = Vector3.one * size;
            t.Rotate(0f, 90f * Time.deltaTime, 0f, Space.Self);
        }
    }

    /// <summary>Drones sent off since the last frame: each view starts with the fly-by, which goes with it.</summary>
    readonly HashSet<int> launched = new HashSet<int>();

    static void PlayLaunch(Transform view)
    {
        AudioClip clip = GameSounds.Clip(GameSounds.DroneLaunch);
        if (clip == null) return;
        AudioSource s = view.gameObject.AddComponent<AudioSource>();
        ShipSound.Make3D(s);
        s.playOnAwake = false;
        s.clip = clip;
        s.volume = SoundLevels.Of(clip);
        s.Play();
    }

    Transform MakeView()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Transport drone";
        Destroy(go.GetComponent<Collider>());
        if (viewMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            viewMaterial = new Material(shader != null ? shader : Shader.Find("Standard")) { color = new Color(0.55f, 0.65f, 0.75f) };
            viewMaterial.EnableKeyword("_EMISSION");
            viewMaterial.SetColor("_EmissionColor", new Color(1f, 0.6f, 0.15f) * 1.5f);
        }
        go.GetComponent<MeshRenderer>().sharedMaterial = viewMaterial;
        return go.transform;
    }
}
