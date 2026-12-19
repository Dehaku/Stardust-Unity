using UnityEngine;

/// <summary>
/// A real ship (the Ship prefab with all its parts, power, heat, clamps and tools) made for a menu vignette: nobody pilots it and no fleet owns
/// it. The flight code is switched off and the scene moves the ship itself (a kinematic path, or a throw with a plain Rigidbody); this keeps
/// the flames of its thrusters and the glow of a Hyperdrive in step with what the script says it is doing. Everything keyboard-driven on the ship
/// (flight, build mode, shortcuts, the orbit camera, its sounds) is off, so nothing the player presses reaches it.
/// </summary>
public class ShowShip : MonoBehaviour
{
    public Ship Ship { get; private set; }
    public ShipAssembly Assembly { get; private set; }
    public Rigidbody Body { get; private set; }

    /// <summary>Makes a ship object into a show ship: switches off what reads input and what needs the game, and stops it falling or drifting.</summary>
    public static ShowShip Wrap(Ship ship)
    {
        var show = ship.gameObject.AddComponent<ShowShip>();
        show.Ship = ship;
        show.Assembly = ship.Assembly;
        show.Body = ship.Body;
        show.Body.useGravity = false;
        show.Body.linearVelocity = Vector3.zero;
        show.Body.angularVelocity = Vector3.zero;
        Off<ShipFlight>(ship);
        Off<OrbitCamera>(ship);
        Off<BuildShortcuts>(ship);
        Off<ShipBuildMode>(ship);
        Off<ShipAudio>(ship);
        Off<HarvestRunner>(ship);
        return show;
    }

    static void Off<T>(Ship ship) where T : Behaviour
    {
        T c = ship.GetComponent<T>();
        if (c != null) c.enabled = false;
    }

    /// <summary>Moves the ship by script: it is kinematic and its pose is set outright (no interpolation to fight it).</summary>
    public void SetKinematic(bool on)
    {
        Body.isKinematic = on;
        Body.interpolation = on ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
    }

    /// <summary>Puts the ship at a pose in the scene (a scripted ship).</summary>
    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        if (Body.isKinematic) { Body.position = position; Body.rotation = rotation; }
    }

    /// <summary>Fires every thruster whose push points along a world direction (in proportion), so its flames show: 0 puts them all out. The ship is not pushed.</summary>
    public void Thrust(Vector3 worldDirection, float level)
    {
        ShipStats stats = Assembly != null ? Assembly.Stats : null;
        if (stats == null) return;
        float[] throttles = Assembly.Throttles;
        Vector3 local = worldDirection.sqrMagnitude > 1e-6f ? transform.InverseTransformDirection(worldDirection.normalized) : Vector3.zero;
        for (int i = 0; i < stats.Thrusters.Count && i < throttles.Length; i++)
        {
            Int3 d = stats.Thrusters[i].Direction;
            throttles[i] = Mathf.Clamp01(Vector3.Dot(new Vector3(d.X, d.Y, d.Z), local)) * Mathf.Clamp01(level);
        }
    }

    /// <summary>Lights the glow of every built part of a kind (a Hyperdrive's field projector), 0 to 1.</summary>
    public void Glow(PartKind kind, float level)
    {
        if (Assembly == null || Assembly.Design == null) return;
        foreach (ShipPart p in Assembly.Design.Parts)
            if (p.Kind == kind) Assembly.ViewOf(p)?.SetFlame(Mathf.Clamp01(level));
    }

    /// <summary>The first part of a kind, or null.</summary>
    public ShipPart PartOf(PartKind kind) => Assembly != null && Assembly.Design != null ? Assembly.Design.Find(kind) : null;

    /// <summary>The ship's own point in the world: its centre of mass.</summary>
    public Vector3 Centre => Body.worldCenterOfMass;
}
