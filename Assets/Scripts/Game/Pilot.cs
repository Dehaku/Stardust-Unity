using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The pilot layer (milestone 18): which ship the player flies, and the one shared copy of the controls every ship's components read. There is one ship type,
/// so piloting another ship moves the player's controls, camera and HUD to it and copies nothing. Request(ship) switches at the start of the next physics
/// step: the ship that was flown goes back to its order (FleetManager does the roster side on Changed), the one flown now goes quiet to its order and reads
/// the keys, the chase or orbit camera snaps to it, and Changed is raised so the HUD and the player's business rebind. Put it on a scene object.
/// </summary>
[DefaultExecutionOrder(-100)]
public class Pilot : MonoBehaviour
{
    [Tooltip("Input Actions asset (StardustControls). The Ship map is shared by every ship's components (Pilot.Controls).")]
    [SerializeField] InputActionAsset controlsAsset;

    static Pilot active;
    static Ship current;
    static Ship pending;

    /// <summary>The ship the player flies now (null before the first one is chosen).</summary>
    public static Ship Ship => current;

    /// <summary>The id of the ship a switch is waiting for (it happens at the next physics step), or -1.</summary>
    public static int PendingId => pending != null ? pending.Id : -1;

    /// <summary>The Ship map of the controls: ONE copy for every ship (components read it only while their ship IsPiloted). Null when there is no Pilot in the scene.</summary>
    public static ShipControls Controls => active != null ? active.controls : null;

    /// <summary>The player flies another ship (old, new). Old is null at the start of a game.</summary>
    public static event Action<Ship, Ship> Changed;

    ShipControls controls;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { active = null; current = null; pending = null; Changed = null; }

    void Awake() => active = this;

    void OnEnable()
    {
        active = this;
        if (controlsAsset != null) controls = ShipControls.Shared(controlsAsset, ShipControls.DefaultMap);
    }

    void OnDisable()
    {
        controls?.Dispose();
        controls = null;
        if (active == this) active = null;
        current = null;
        pending = null;
    }

    /// <summary>Why the player can't fly this ship now (null when they can).</summary>
    public static string Refusal(Ship target)
    {
        if (target == null || target.Record == null) return "No such ship";
        if (target == current) return "You are flying that ship already";
        if (pending != null) return "Switching ships";
        if (current != null && current.Hyper != null && current.Hyper.Running) return "Switch the hyperdrive off first";
        if (current != null && current.Warp != null && current.Warp.Active) return "Warping";
        if (target.Carried) return "That ship is jumping with you";
        if (FleetManager.Active != null && FleetManager.Active.IsScuttling(target.Id)) return "Being scuttled";
        return null;
    }

    /// <summary>
    /// Asks to fly this ship from the start of the next physics step. When it is far from Unity's origin the origin moves to it first (done at the start of that
    /// step, before the switch), so nothing is ever put at a far float position. False, with the reason, when it can't be done.
    /// </summary>
    public static bool Request(Ship target, out string why)
    {
        why = Refusal(target);
        if (why != null) return false;
        if (active == null) { why = "No pilot layer"; return false; }
        GalacticPosition at = WorldOrigin.ToGalactic(target.Body.position);
        if ((at - WorldOrigin.Origin).MaxAbs > 1000.0) WorldOrigin.MoveOrigin(FloatingOrigin.NewOrigin(at));
        pending = target;
        return true;
    }

    /// <summary>Makes a ship the piloted one right now, with no hand-over (the start of a game, or a load).</summary>
    public static void Set(Ship ship) => Switch(ship);

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Pilot.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (pending == null) return;
        Ship target = pending;
        pending = null;
        if (target == null || !target.isActiveAndEnabled || target == current) return;
        if (current != null && current.Hyper != null && current.Hyper.Running) return;
        if (current != null && current.Warp != null && current.Warp.Active) return;
        // Ships held together by docking arms are let go for the switch (each keeps the group's speed); DockGroups holds them again, with the new root, right after.
        if (DockGroups.Active != null) DockGroups.Active.UnformAll();
        Switch(target);
        if (current != null && current.Assembly != null) current.Assembly.Announce($"Now flying {current.Record.Name}");
    }

    static void Switch(Ship target)
    {
        if (target == current) return;
        Ship old = current;
        bool orbit = old != null && old.Orbit != null && old.Orbit.Active;
        if (target != null && target.Record != null) target.Record.Autopilot = false; // taking a ship takes its controls: its Autopilot starts off
        current = target;
        Changed?.Invoke(old, target);
        if (target == null) return;
        // The camera goes with the player: it keeps its mode and snaps to the new ship (nothing glides across the gap).
        if (target.Orbit != null) target.Orbit.SetActive(orbit);
        if (target.Flight != null) target.Flight.SnapCamera();
    }
}
