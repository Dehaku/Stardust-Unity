using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Sensor Array's reading (SensorRules): the counted body under the aim within the sensor's range, on whichever ship the player flies.
/// Aim is the Towing Tether's rule: the camera's centre when orbiting, the sensor part's forward (the ship's) otherwise. It keeps only the
/// AsteroidBody, distances and points local to the body, never a world position, so an origin shift changes nothing. Looks about 10 times a second.
/// With nothing under the aim it reads the body the Towing tether holds. While the player flies the ship, a beam (SensorBeam) runs from the dish to the point it reads.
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
    /// <summary>The body the sensor reads: Target, or with nothing under the aim the body the Towing tether holds, in range (null when none). Why says whether it can.</summary>
    public AsteroidBody Reading { get; private set; }
    /// <summary>Distance from the sensor to the point it reads on Reading, in metres.</summary>
    public float ReadDistance { get; private set; }
    Vector3 readLocal, readNormal; // on Reading, in its own space
    float depth, shownDepth;       // how far along the aim Target's rock is, past the sensor; the shown one glides between looks
    SensorBeam beam;
    /// <summary>The element of the rock at the point it reads (TargetMatterKnown says whether it could be read).</summary>
    public Matter TargetMatter { get; private set; }
    public bool TargetMatterKnown { get; private set; }
    /// <summary>
    /// The point the sensor reads, now, or with nothing to read the end of its reach along the aim. Worked out from this frame's aim, so it moves smoothly
    /// with the ship between looks (nothing to shift with the origin).
    /// </summary>
    public Vector3 AimPoint
    {
        get
        {
            if (Reading != null && Target == null) return Reading.transform.TransformPoint(readLocal);
            Ray ray = AimRay();
            return ray.GetPoint(Vector3.Dot(From - ray.origin, ray.direction) + (Target != null ? shownDepth : Range));
        }
    }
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
        if (sensor == null) { Target = Reading = null; powered = true; }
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
        if (!Installed) { if (Scanning) CancelScan(); return; }
        ChargeScan();
        if (SwitchedOff) { powered = true; return; }
        bool reading = Target != null || (tether != null && tether.Latched);
        powered = !reading || power == null || power.Draw(PowerUser.Sensor, part.PowerUse);
    }

    // ------------------------------------------------------------------ the scan pulse (ScanRules)

    /// <summary>What the last finished scan found.</summary>
    public struct ScanResult
    {
        public Matter Matter;
        /// <summary>Bodies within range holding it.</summary>
        public int Found;
        /// <summary>Metres to the nearest one's surface (when Found is above 0).</summary>
        public double Nearest;
        /// <summary>When it went out (Time.time).</summary>
        public float Time;
    }

    /// <summary>A scan is charging.</summary>
    public bool Scanning => scanMatter >= 0;
    /// <summary>What the charging scan looks for (when Scanning).</summary>
    public Matter ScanMatter => (Matter)Mathf.Max(0, scanMatter);
    /// <summary>The scan's charge so far, in kJ (of ScanRules.EnergyKJ).</summary>
    public float ScanCharge { get; private set; }
    /// <summary>Why the charge did not grow in the last physics step (null: it did): no power, switched off or overheated.</summary>
    public string ScanStall { get; private set; }
    /// <summary>The last scan that went out (HasScanned says whether there was one).</summary>
    public ScanResult LastScan { get; private set; }
    public bool HasScanned { get; private set; }

    int scanMatter = -1;
    Ship reportTo; // the ship that asked for the scan (a ship docked to this one may scan with it): told what it found
    readonly List<AsteroidStreamer.ScanHit> scanHits = new List<AsteroidStreamer.ScanHit>();

    /// <summary>
    /// Starts charging a scan for a matter (a charge under way carries over to it). Returns why it can't (null: it started). reportTo is the ship
    /// that asked (this one when null): when it is the flown ship, the player is told what the scan found.
    /// </summary>
    public string StartScan(Matter matter, Ship reportTo = null)
    {
        if (!Installed) return "No Sensor Array";
        if (!ScanRules.Scannable(matter)) return MatterInfo.DisplayName(matter) + " is not found in bodies";
        scanMatter = (int)matter;
        this.reportTo = reportTo;
        ScanStall = null;
        return null;
    }

    /// <summary>Stops a charging scan; its charge is lost.</summary>
    public void CancelScan()
    {
        scanMatter = -1;
        ScanCharge = 0f;
        ScanStall = null;
    }

    void ChargeScan()
    {
        if (!Scanning) return;
        if (SwitchedOff) { ScanStall = "Sensor Array switched off"; return; }
        if (Hot) { ScanStall = "Sensor Array overheated"; return; }
        bool granted = power == null || power.Draw(PowerUser.Sensor, part.Id, ScanRules.ChargeKW);
        ScanStall = granted ? null : "waiting for power";
        if (!granted) return;
        ScanCharge = ScanRules.Charged(ScanCharge, Time.fixedDeltaTime);
        if (AsteroidStreamer.Active != null) AsteroidStreamer.Active.WarmScan(60); // the bodies' makeups, a few a step, so the pulse itself is quick
        if (ScanCharge >= ScanRules.EnergyKJ) FireScan();
    }

    /// <summary>Lets the pulse out: the ship's wave, and an answering pulse from every body within range holding the matter.</summary>
    void FireScan()
    {
        HitchLog.Tag("scan pulse");
        Matter matter = ScanMatter;
        scanMatter = -1;
        ScanCharge = 0f;
        Vector3 from = shipBody != null ? shipBody.worldCenterOfMass : transform.position;
        GalacticPosition origin = WorldOrigin.ToGalactic(from);
        float size = 4f;
        foreach (Collider c in GetComponentsInChildren<Collider>())
            if (!c.isTrigger && c.attachedRigidbody == shipBody) size = Mathf.Max(size, (c.bounds.center - from).magnitude + c.bounds.extents.magnitude * 0.5f);
        ScanPulses.ShipPulse(origin, transform.rotation, size);

        int found = 0;
        double nearest = double.MaxValue;
        foreach (AsteroidBody b in AsteroidBody.All)
        {
            if (b == null || !BodyHolds(b, matter)) continue;
            Rigidbody rb = b.GetComponent<Rigidbody>();
            Vector3 centre = rb != null ? rb.worldCenterOfMass : b.transform.position;
            float radius = MeanRadius(b.VisibleMass);
            double distance = Vector3.Distance(from, centre);
            if (!ScanRules.InRange(distance, radius)) continue;
            ScanPulses.BodyPulse(WorldOrigin.ToGalactic(centre), b.transform, b.transform.InverseTransformPoint(centre), radius, (float)ScanRules.Delay(distance, radius));
            found++;
            nearest = System.Math.Min(nearest, System.Math.Max(0.0, distance - radius));
        }
        scanHits.Clear();
        if (AsteroidStreamer.Active != null) AsteroidStreamer.Active.ScanStandIns(origin, matter, scanHits);
        foreach (AsteroidStreamer.ScanHit h in scanHits)
        {
            ScanPulses.BodyPulse(h.At, null, Vector3.zero, h.Radius, (float)ScanRules.Delay(h.Distance, h.Radius));
            found++;
            nearest = System.Math.Min(nearest, System.Math.Max(0.0, h.Distance - h.Radius));
        }
        scanHits.Clear();
        LastScan = new ScanResult { Matter = matter, Found = found, Nearest = nearest, Time = Time.time };
        HasScanned = true;
        bool asked = Pilot.Ship != null && (Pilot.Ship.gameObject == gameObject || Pilot.Ship == reportTo);
        reportTo = null;
        if (asked && Player.Active != null) Player.Active.Say(ScanLine(LastScan));
    }

    /// <summary>What a scan found, in a line: "Iron in 12 bodies, nearest 340 m" or "No Iron within 4 km".</summary>
    public static string ScanLine(ScanResult r)
    {
        string name = MatterInfo.DisplayName(r.Matter);
        if (r.Found == 0) return $"Scan: no {name} within {ScanRules.Range / 1000.0:0.#} km";
        return $"Scan: {name} in {r.Found} {(r.Found == 1 ? "body" : "bodies")}, nearest {Distance(r.Nearest)}";
    }

    static string Distance(double metres) => metres >= 1000.0 ? $"{metres / 1000.0:0.0} km" : $"{metres:0} m";

    /// <summary>A live body holds the matter: one of its palette's slots is it (and, once counted, still has some).</summary>
    static bool BodyHolds(AsteroidBody b, Matter matter)
    {
        for (int slot = 0; slot < b.SlotCount; slot++)
            if (b.SlotMatter(slot) == matter && (!b.HasComposition || b.SlotMass(slot) > 0.01f)) return true;
        return false;
    }

    /// <summary>The radius of a sphere of this Mass, in metres (as stand-ins are drawn).</summary>
    static float MeanRadius(float mass)
    {
        if (!(mass > 0f)) return 8f;
        double volume = mass / BodyResolution.MassPerCubicMetre;
        return (float)System.Math.Pow(3.0 * volume / (4.0 * System.Math.PI), 1.0 / 3.0);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.SensorArray.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (!Installed) return;
        if (SwitchedOff) { Target = Reading = null; return; }
        shownDepth = Mathf.Lerp(shownDepth, depth, 1f - Mathf.Exp(-20f * Time.deltaTime));
        if (Time.time < nextScan) return;
        nextScan = Time.time + ScanInterval;
        AsteroidBody before = Target;
        Target = Reading = null;
        TargetMatterKnown = false;
        if (!LookAlongAim()) LookAtHeld();
        if (Target != before) shownDepth = depth;
    }

    /// <summary>The aim: the camera's centre when orbiting, the sensor part's forward (the ship's) otherwise.</summary>
    Ray AimRay()
    {
        Camera cam = Camera.main;
        if (orbit != null && orbit.Active && cam != null) return new Ray(cam.transform.position, cam.transform.forward);
        return new Ray(From, emitter != null ? emitter.forward : transform.forward);
    }

    bool LookAlongAim()
    {
        Vector3 from = From;
        Ray ray = AimRay();
        if (!BodyRaycast.Raycast(ray, Range + Vector3.Distance(ray.origin, from), shipBody, out BodyHit hit) || hit.body == null) return false;
        float distance = Vector3.Distance(from, hit.point);
        if (distance > Range) return false;
        Target = hit.body;
        TargetDistance = distance;
        depth = Vector3.Dot(hit.point - from, ray.direction);
        Read(hit.body, hit.point, hit.normal, ray.direction, distance);
        return true;
    }

    /// <summary>Nothing under the aim: the body on the Towing tether, at its rock nearest the line to its middle.</summary>
    void LookAtHeld()
    {
        AsteroidBody held = tether != null && tether.Latched ? tether.LatchedBody : null;
        if (held == null) return;
        Rigidbody rb = held.GetComponent<Rigidbody>();
        Vector3 from = From, to = (rb != null ? rb.worldCenterOfMass : held.transform.position) - from;
        float reach = to.magnitude;
        if (reach < 0.01f) return;
        var ray = new Ray(from, to / reach);
        if (BodyRaycast.RaycastBody(held, ray, reach, out float d)) reach = d; // else a rock with a hole there: its middle
        if (reach <= Range) Read(held, ray.GetPoint(reach), -ray.direction, ray.direction, reach);
    }

    void Read(AsteroidBody body, Vector3 point, Vector3 normal, Vector3 along, float distance)
    {
        Reading = body;
        ReadDistance = distance;
        readLocal = body.transform.InverseTransformPoint(point);
        readNormal = body.transform.InverseTransformDirection(normal);
        // What it is on: the rock just inside the surface (half a voxel in along the ray).
        TargetMatterKnown = BodyRefill.MatterAt(body, point + along * (0.5f * BodyRefill.SpacingOf(body)), out Matter m);
        TargetMatter = m;
    }

    // ------------------------------------------------------------------ the beam

    /// <summary>The front of the dish in the part's own space: its feed (the new look's dish sits a little off the middle).</summary>
    static Vector3 Dish => PartLooks.Original ? new Vector3(0f, 0f, 0.48f) : new Vector3(-0.1f, -0.1f, 0.47f);

    /// <summary>The beam shows it reads a body, on the ship the player flies (not while building).</summary>
    void LateUpdate()
    {
        if (ship == null || !ship.IsPiloted || Reading == null || emitter == null || (assembly != null && assembly.Building) || Why(Reading, ReadDistance) != null)
        {
            beam?.Hide();
            return;
        }
        if (beam == null) beam = new SensorBeam(transform, tether != null ? tether.BeamMaterial : null);
        Vector3 normal = Reading.transform.TransformDirection(readNormal);
        beam.Draw(emitter.TransformPoint(Dish), AimPoint, normal.sqrMagnitude > 1e-4f ? normal.normalized : -transform.forward);
    }

    void OnDisable() => beam?.Hide();
    void OnDestroy() => beam?.Destroy();
}
