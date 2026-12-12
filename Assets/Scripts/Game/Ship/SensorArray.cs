using UnityEngine;

/// <summary>
/// The Sensor Array's reading (SensorRules): the counted body under the aim within the sensor's range, on whichever ship the player flies.
/// Aim is the Towing Tether's rule: the camera's centre when orbiting, the sensor part's forward (the ship's) otherwise. It keeps only the
/// AsteroidBody and a distance (a number), never a world position, so an origin shift changes nothing. Scans about 10 times a second.
/// It draws 10 kW while a body is being read (under the reticle or on the tether). GameHud asks Why() before it prints Mass, value, the makeup
/// table and the quest line: null means the ship can read the body.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class SensorArray : MonoBehaviour
{
    const float ScanInterval = 0.1f;
    Rigidbody shipBody;
    ShipAssembly assembly;
    ShipPower power;
    Ship ship;
    OrbitCamera orbit;
    TowingTether tether;
    ShipPart part;
    Transform emitter;
    float nextScan;
    bool powered = true;

    /// <summary>The counted body under the aim within range (null when none).</summary>
    public AsteroidBody Target { get; private set; }
    /// <summary>Distance from the sensor to the aim point on Target, in metres.</summary>
    public float TargetDistance { get; private set; }
    Vector3 targetLocal;
    /// <summary>Where the aim hit Target, now: kept local to the body, so an origin shift cannot move it.</summary>
    public Vector3 TargetPoint => Target != null ? Target.transform.TransformPoint(targetLocal) : Vector3.zero;
    /// <summary>A built sensor is on the ship.</summary>
    public bool Installed => part != null && part.Built;
    public float Range => SensorRules.Range;
    Vector3 From => emitter != null ? emitter.position : transform.position;

    void Awake()
    {
        shipBody = GetComponent<Rigidbody>();
        assembly = GetComponent<ShipAssembly>();
        power = GetComponent<ShipPower>();
        ship = GetComponent<Ship>();
        orbit = GetComponent<OrbitCamera>();
        tether = GetComponent<TowingTether>();
    }

    /// <summary>Called by ShipAssembly after a rebuild: the first built Sensor Array and its look (null for none).</summary>
    public void SetPart(ShipPart sensor, Transform view)
    {
        part = sensor;
        emitter = view;
        if (sensor == null) { Target = null; powered = true; }
    }

    /// <summary>The sensor is switched Off (PartState.On): it reads nothing and draws nothing.</summary>
    public bool SwitchedOff => part != null && ship != null && ship.IsOff(part);

    bool Hot => part != null && assembly != null && assembly.Heat != null && assembly.Heat.IsShutdown(part);

    /// <summary>
    /// Why the ship cannot read this body now: SensorRules.Unknown (no sensor), "Sensor Array unpowered" or "out of sensor range". Null: it can.
    /// distance is how far the body is (the tether's length when it is latched, the hit distance when it is the target).
    /// </summary>
    public string Why(AsteroidBody body, float distance) => body == null ? null : Installed && SwitchedOff ? "Sensor Array switched off" : SensorRules.WhyNot(Installed, powered, Hot, distance);

    /// <summary>The reason for the body the player is looking at: the target (its hit distance), or a latched body at the tether's distance.</summary>
    public string Why(AsteroidBody body)
    {
        if (body == null) return null;
        float d = body == Target ? TargetDistance : tether != null && tether.Latched && tether.LatchedBody == body ? tether.Distance : float.MaxValue;
        return Why(body, d);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.SensorArray.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (!Installed) return;
        if (SwitchedOff) { powered = true; return; }
        bool reading = Target != null || (tether != null && tether.Latched);
        powered = !reading || power == null || power.Draw(PowerUser.Sensor, part.PowerUse);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.SensorArray.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (!Installed || Time.time < nextScan) return;
        if (SwitchedOff) { Target = null; return; }
        nextScan = Time.time + ScanInterval;
        Target = null;
        Camera cam = Camera.main;
        Vector3 from = From;
        Ray ray;
        float lead = 0f;
        if (orbit != null && orbit.Active && cam != null) { ray = new Ray(cam.transform.position, cam.transform.forward); lead = Vector3.Distance(ray.origin, from); }
        else ray = new Ray(from, emitter != null ? emitter.forward : transform.forward);
        if (!BodyRaycast.Raycast(ray, Range + lead, shipBody, out BodyHit hit) || hit.body == null) return;
        float distance = Vector3.Distance(from, hit.point);
        if (distance > Range) return;
        Target = hit.body;
        TargetDistance = distance;
        targetLocal = hit.body.transform.InverseTransformPoint(hit.point);
    }
}
