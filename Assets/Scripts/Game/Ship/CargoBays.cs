using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Runs every cargo bay on the ship (PARTS.md Cargo bay). The Ship map's CargoDoors key (K) opens all the bays' doors, or closes them if
/// any is open or opening; they take as long as their sounds (Heavy_Steel_Door_Open_v1 to open, Heavy_Steel_Door_Close_v2 to close), collide
/// only when fully shut, and turn back on their own if a body is in the doorway.
/// When a door finishes closing, every free body whose centre is inside the bay is frozen and welded to the ship (BodyWeld): it
/// moves with the ship exactly and its Mass joins the ship's through ShipAssembly.SetCarried. When the doors start to open again the
/// bodies are let go with the ship's speed. While a body is welded, or a door moves, the bays draw their 10 kW (PowerUser.CargoBays);
/// without power, or while a bay is shut down by heat, its doors can't move, but the weld holds. Put it on the ship root.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class CargoBays : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls). Its Ship map's CargoDoors action opens and closes the doors.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    [Header("Doors")]
    [Tooltip("Seconds the HUD keeps saying a door turned back for a body in the way.")]
    [SerializeField, Min(0f)] float blockedShownSeconds = 2.5f;
    [Tooltip("Played while the doors open. The doors take exactly its length to open (1 s with none).")]
    [SerializeField] AudioClip openSound;
    [Tooltip("Played while the doors close. The doors take exactly its length to close (1 s with none).")]
    [SerializeField] AudioClip closeSound;
    [SerializeField, Range(0f, 1f)] float doorVolume = 0.6f;

    AudioSource doorSound;

    ShipAssembly assembly;
    Rigidbody body;
    ShipControls actions;
    InputAction aDoors;
    readonly List<CargoBay> bays = new List<CargoBay>();
    readonly Collider[] overlaps = new Collider[64];
    readonly List<AsteroidBody> snapshot = new List<AsteroidBody>();
    bool powered = true, syncing;

    /// <summary>Built cargo bays on the ship.</summary>
    public int Count => bays.Count;
    /// <summary>The bays have the power they asked for in the last physics step.</summary>
    public bool Powered => powered;
    /// <summary>A door turned back lately because a body was in the way.</summary>
    public bool RecentlyBlocked
    {
        get
        {
            foreach (CargoBay bay in bays) if (Time.time - bay.BlockedAt < blockedShownSeconds) return true;
            return false;
        }
    }

    /// <summary>What the doors are doing, for the HUD: opening or closing if any is, else open if any is, else closed.</summary>
    public DoorState State
    {
        get
        {
            bool open = false;
            foreach (CargoBay bay in bays)
            {
                DoorState s = bay.Door.State;
                if (s == DoorState.Opening || s == DoorState.Closing) return s;
                if (s == DoorState.Open) open = true;
            }
            return open ? DoorState.Open : DoorState.Closed;
        }
    }

    /// <summary>How many bodies are welded in the bays.</summary>
    public int WeldedCount
    {
        get
        {
            int n = 0;
            foreach (CargoBay bay in bays) n += bay.Welds.Count;
            return n;
        }
    }

    /// <summary>The Mass of everything welded in the bays.</summary>
    public float WeldedMass
    {
        get
        {
            float mass = 0f;
            foreach (CargoBay bay in bays) mass += bay.WeldedMass;
            return mass;
        }
    }

    /// <summary>A bay is too hot to work (its doors can't move).</summary>
    public bool AnyShutDown
    {
        get
        {
            foreach (CargoBay bay in bays) if (IsShutDown(bay.Part)) return true;
            return false;
        }
    }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        body = GetComponent<Rigidbody>();
        doorSound = gameObject.AddComponent<AudioSource>();
        doorSound.playOnAwake = false;
        doorSound.loop = false;
        doorSound.spatialBlend = 0f; // the ship's own sounds: heard in the cockpit, whatever the camera does (as ShipAudio)
        doorSound.volume = doorVolume;
    }

    float OpenSeconds => openSound != null ? openSound.length : CargoDoor.DefaultTravelSeconds;
    float CloseSeconds => closeSound != null ? closeSound.length : CargoDoor.DefaultTravelSeconds;

    void OnEnable()
    {
        if (controls != null)
        {
            actions = new ShipControls(controls, actionMap);
            aDoors = actions["CargoDoors"];
            actions.Enable();
        }
        assembly.Changed += Sync;
        Sync();
    }

    void OnDisable()
    {
        assembly.Changed -= Sync;
        foreach (CargoBay bay in bays) ReleaseAll(bay);
        bays.Clear();
        actions?.Dispose();
        actions = null;
    }

    bool IsShutDown(ShipPart part) => assembly.Heat != null && assembly.Heat.IsShutdown(part);

    /// <summary>Makes a bay for each built cargo bay part, and lets go of what a bay that is gone was holding.</summary>
    void Sync()
    {
        if (syncing || assembly.Design == null) return;
        syncing = true;
        for (int i = bays.Count - 1; i >= 0; i--)
        {
            ShipPart part = bays[i].Part;
            if (part.Built && Contains(part)) continue;
            ReleaseAll(bays[i]);
            bays.RemoveAt(i);
        }
        foreach (ShipPart part in assembly.Design.Parts)
        {
            if (part.Kind != PartKind.CargoBay || !part.Built || BayOf(part) != null) continue;
            var bay = new CargoBay(part);
            bay.Door.SetTimes(OpenSeconds, CloseSeconds); // the doors move for exactly as long as their sounds play
            bays.Add(bay);
        }
        syncing = false;
    }

    bool Contains(ShipPart part)
    {
        foreach (ShipPart p in assembly.Design.Parts) if (p == part) return true;
        return false;
    }

    CargoBay BayOf(ShipPart part)
    {
        foreach (CargoBay bay in bays) if (bay.Part == part) return bay;
        return null;
    }

    void Update()
    {
        if (aDoors != null && aDoors.WasPressedThisFrame()) Toggle();
        foreach (CargoBay bay in bays)
        {
            if (bay.View == null)
            {
                PartView view = assembly.ViewOf(bay.Part);
                bay.View = view != null ? view.GetComponent<CargoDoorView>() : null;
                if (bay.View == null) continue;
            }
            bay.View.SetOpen(bay.Door.Open);
            bay.View.SetBlocking(bay.Door.Collides && !assembly.Building); // while building the doors don't stop the build cursor reaching what is inside
        }
    }

    /// <summary>Whether a bay has this body welded inside.</summary>
    public bool Holds(AsteroidBody held)
    {
        foreach (CargoBay bay in bays)
            foreach (BodyWeld weld in bay.Welds) if (weld.Body == held) return true;
        return false;
    }

    /// <summary>Lets go of a body welded in a bay, cleanly: its Mass leaves the ship and it keeps the ship's speed (the doors stay as they are). False when no bay had it.</summary>
    public bool LetGo(AsteroidBody held)
    {
        if (held == null) return false;
        foreach (CargoBay bay in bays)
            for (int i = 0; i < bay.Welds.Count; i++)
            {
                BodyWeld weld = bay.Welds[i];
                if (weld.Body != held) continue;
                assembly.ClearCarried(weld);
                weld.Release();
                bay.Welds.RemoveAt(i);
                return true;
            }
        return false;
    }


    /// <summary>
    /// The player flies another ship: every welded body leaves with the ship that is left. Its Mass stops counting here and the welds are handed
    /// over (the caller moves them to the other ship with BodyWeld.Rebind); the doors stay as they are.
    /// </summary>
    public void TakeWelds(List<BodyWeld> into)
    {
        foreach (CargoBay bay in bays)
        {
            foreach (BodyWeld weld in bay.Welds)
            {
                assembly.ClearCarried(weld);
                into.Add(weld);
            }
            bay.Welds.Clear();
        }
    }

    /// <summary>
    /// A weld that was carried by another ship comes here (the player flies the ship that holds it again): into the bay whose inside holds the body,
    /// else the first bay. Its Mass counts again. False, and the body let go, when this ship has no bay.
    /// </summary>
    public bool Adopt(BodyWeld weld)
    {
        if (weld == null || !weld.Alive) return false;
        CargoBay target = null;
        foreach (CargoBay bay in bays)
        {
            target ??= bay;
            if (CargoGeometry.InInner(bay.Part, new Vec3(weld.LocalCentre.x, weld.LocalCentre.y, weld.LocalCentre.z))) { target = bay; break; }
        }
        if (target == null) { weld.Release(); return false; }
        weld.Rebind(body);
        target.Welds.Add(weld);
        assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
        return true;
    }

    /// <summary>Every body welded in the bays, with the Id of the bay part that holds it (what a save keeps).</summary>
    public void CollectWelds(List<(int bayPartId, BodyWeld weld)> into)
    {
        foreach (CargoBay bay in bays)
            foreach (BodyWeld weld in bay.Welds) if (weld.Alive) into.Add((bay.Part.Id, weld));
    }

    /// <summary>
    /// Welds a body into a bay again (a load: the body was held when the game was saved). The bay is the one with this part Id, else the one whose inside holds the body,
    /// else the first. Null, and nothing done, when the ship has no bay or the body can't be held.
    /// </summary>
    public BodyWeld WeldBody(AsteroidBody found, int bayPartId)
    {
        if (found == null || bays.Count == 0) return null;
        BodyWeld weld = BodyWeld.Create(body, found);
        if (weld == null) return null;
        CargoBay target = null;
        foreach (CargoBay bay in bays) if (bay.Part.Id == bayPartId) { target = bay; break; }
        if (target == null)
            foreach (CargoBay bay in bays)
            {
                target ??= bay;
                if (CargoGeometry.InInner(bay.Part, new Vec3(weld.LocalCentre.x, weld.LocalCentre.y, weld.LocalCentre.z))) { target = bay; break; }
            }
        target.Welds.Add(weld);
        assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
        return weld;
    }

    /// <summary>Opens every bay's doors, or closes them all if any is open or opening.</summary>
    public void Toggle()
    {
        bool anyOpen = false;
        foreach (CargoBay bay in bays) if (bay.Door.WantsOpen) anyOpen = true;
        foreach (CargoBay bay in bays) bay.Door.Set(!anyOpen);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.CargoBays.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (bays.Count == 0) return;
        float dt = Time.fixedDeltaTime;

        float draw = 0f;
        foreach (CargoBay bay in bays)
        {
            PruneDead(bay);
            if (bay.Welds.Count > 0 || (bay.Door.Moving && !IsShutDown(bay.Part))) draw += bay.Part.PowerUse;
        }
        powered = draw <= 0f || assembly.Power == null || assembly.Power.Draw(PowerUser.CargoBays, draw);

        foreach (CargoBay bay in bays)
        {
            if (!powered || IsShutDown(bay.Part)) continue;
            CargoDoor door = bay.Door;
            if (!door.WantsOpen && !door.IsClosed && InDoorway(bay))
            {
                door.Set(true); // "doors open straight away if they touch the body before they can close"
                bay.BlockedAt = Time.time;
            }
            bool closed = door.Step(dt);
            if (door.Open > 0f && bay.Welds.Count > 0) ReleaseAll(bay);
            if (closed || (bay.Scanning && door.Collides)) Weld(bay);
        }
        UpdateDoorSound();
    }

    /// <summary>
    /// Plays the opening or closing sound while a door moves, from the point that matches how far the door has gone, so the sound ends as
    /// the door does (a door that turns back part way starts the other sound part way). A door stopped part way (no power, too hot) falls
    /// silent; one that reached its end lets the sound finish.
    /// </summary>
    void UpdateDoorSound()
    {
        if (doorSound == null) return;
        CargoBay lead = null;
        bool stalled = false;
        foreach (CargoBay bay in bays)
        {
            if (!bay.Door.Moving) continue;
            if (powered && !IsShutDown(bay.Part)) { lead = bay; break; }
            stalled = true;
        }
        if (lead == null)
        {
            if (stalled && doorSound.isPlaying) doorSound.Stop();
            return;
        }
        AudioClip want = lead.Door.WantsOpen ? openSound : closeSound;
        if (want == null || (doorSound.clip == want && doorSound.isPlaying)) return;
        doorSound.clip = want;
        doorSound.volume = doorVolume;
        doorSound.time = Mathf.Clamp(lead.Door.TravelDone * want.length, 0f, Mathf.Max(0f, want.length - 0.02f));
        doorSound.Play();
    }

    /// <summary>A body (one that isn't welded) is in the doorway, so the doors can't shut.</summary>
    bool InDoorway(CargoBay bay)
    {
        Vec3 centre = CargoGeometry.DoorCentre(bay.Part), size = CargoGeometry.DoorSize(bay.Part);
        int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(new Vector3(centre.X, centre.Y, centre.Z)),
            new Vector3(size.X, size.Y, size.Z) * 0.5f, overlaps, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            AsteroidBody found = overlaps[i].GetComponentInParent<AsteroidBody>();
            if (found != null && !BodyWeld.IsHeld(found)) return true;
        }
        return false;
    }

    /// <summary>The doors have shut: freezes every free body whose centre is inside the bay and adds its Mass to the ship's.</summary>
    void Weld(CargoBay bay)
    {
        bay.Scanning = false;
        snapshot.Clear();
        snapshot.AddRange(AsteroidBody.All);
        foreach (AsteroidBody found in snapshot)
        {
            if (found == null || !found.isActiveAndEnabled || BodyWeld.IsHeld(found)) continue;
            Rigidbody rb = found.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic) continue;
            Vector3 centre = transform.InverseTransformPoint(rb.worldCenterOfMass);
            if (!CargoGeometry.InInner(bay.Part, new Vec3(centre.x, centre.y, centre.z))) continue;
            if (!found.HasComposition) { bay.Scanning = true; continue; } // its Mass isn't counted yet: try again in a moment
            BodyWeld weld = BodyWeld.Create(body, found);
            if (weld == null) continue;
            bay.Welds.Add(weld);
            assembly.SetCarried(weld, weld.Mass, weld.LocalCentre, weld.Radius);
        }
        snapshot.Clear();
    }

    void PruneDead(CargoBay bay)
    {
        for (int i = bay.Welds.Count - 1; i >= 0; i--)
        {
            BodyWeld weld = bay.Welds[i];
            if (weld.Alive) continue;
            assembly.ClearCarried(weld);
            weld.Release();
            bay.Welds.RemoveAt(i);
        }
    }

    void ReleaseAll(CargoBay bay)
    {
        foreach (BodyWeld weld in bay.Welds)
        {
            assembly.ClearCarried(weld);
            weld.Release();
        }
        bay.Welds.Clear();
    }
}
