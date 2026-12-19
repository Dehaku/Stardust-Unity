using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A live derelict ship: a dark, unpowered wreck tumbling slowly, made by DerelictStreamer from a GeneratedDerelict while the player is near. Within
/// DockRadius of its centre and below MaxDockSpeed, Interact loots it (DerelictLooter). It is a root object with a kinematic Rigidbody (like a
/// station: nothing shoves it, and the asteroid colliders switch on near it), so the floating origin moves it with everything else; after each
/// shift it is set to its exact place again, and its tumble is a rotation of the body only, so it never drifts. Its look is built in code
/// (DerelictVisuals) with a failing light that flickers.
/// </summary>
public class Derelict : MonoBehaviour
{
    /// <summary>How close to the wreck's centre a ship must be to loot it, in metres.</summary>
    public const float DockRadius = 30f;
    /// <summary>Fastest a ship may go to loot, in m/s (the same as a station's).</summary>
    public const float MaxDockSpeed = 8f;
    /// <summary>The wreck shows on the HUD from this far, in metres.</summary>
    public const float MarkerRange = 5000f;
    /// <summary>The marker colour of a derelict.</summary>
    public static readonly Color MarkerColour = new Color(1f, 0.62f, 0.3f);

    static readonly List<Derelict> all = new List<Derelict>();
    /// <summary>Every live derelict.</summary>
    public static IReadOnlyList<Derelict> All => all;

    /// <summary>What this wreck is (kind, place, seed, key).</summary>
    public GeneratedDerelict Data { get; private set; }

    Rigidbody body;
    Vector3 spinAxis;
    float spinDegrees;
    Light glow;
    float flickerSeed;
    float baseIntensity;

    /// <summary>The key saves and the map know this wreck by.</summary>
    public string Key => Data != null ? Data.Key : "";
    public string WreckName => Data != null ? Data.Name : "Derelict";
    public DerelictKind Kind => Data != null ? Data.Kind : DerelictKind.Freighter;

    /// <summary>Makes a wreck at its place from its data, with its look. Returns it (not yet named in the scene's sense: the caller may parent nothing: it is a root).</summary>
    public static Derelict Create(GeneratedDerelict data)
    {
        var go = new GameObject(data.Name);
        go.transform.position = WorldOrigin.ToUnity(data.Position);
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var d = go.AddComponent<Derelict>();
        d.Data = data;
        d.body = rb;
        var rng = new System.Random((int)(data.Seed & 0x7FFFFFFF));
        go.transform.rotation = Random.rotationUniform; // where it starts to tumble
        d.spinAxis = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f).normalized;
        if (d.spinAxis.sqrMagnitude < 0.5f) d.spinAxis = Vector3.up;
        d.spinDegrees = 1.5f + (float)rng.NextDouble() * 3f; // a slow turn, degrees per second
        d.flickerSeed = (float)rng.NextDouble() * 100f;
        d.glow = DerelictVisuals.Build(data.Kind, data.Seed, go.transform);
        if (d.glow != null) d.baseIntensity = d.glow.intensity;
        return d;
    }

    void OnEnable()
    {
        if (!all.Contains(this)) all.Add(this);
        WorldOrigin.Shifted += OnShifted;
    }

    void OnDisable()
    {
        all.Remove(this);
        WorldOrigin.Shifted -= OnShifted;
    }

    void FixedUpdate()
    {
        if (body != null) body.MoveRotation(body.rotation * Quaternion.AngleAxis(spinDegrees * Time.fixedDeltaTime, spinAxis));
    }

    void Update()
    {
        if (glow == null) return;
        Camera cam = Camera.main;
        bool near = cam != null && (cam.transform.position - transform.position).sqrMagnitude < 600f * 600f; // lights only matter up close
        if (glow.enabled != near) glow.enabled = near;
        if (!near) return;
        // A failing lamp: mostly dim, with stutters and the odd bright blink.
        float t = Time.time * 7f + flickerSeed;
        float noise = Mathf.PerlinNoise(t, flickerSeed) * Mathf.PerlinNoise(t * 0.37f, flickerSeed + 9f);
        bool dead = Mathf.PerlinNoise(Time.time * 0.8f, flickerSeed + 3f) > 0.72f;
        glow.intensity = dead ? 0f : baseIntensity * Mathf.Clamp01(noise * 2.2f);
    }

    /// <summary>The origin moved: every root object moved by the same delta, so only the exact place is set again (floats drift when carried far).</summary>
    void OnShifted(Vector3 delta)
    {
        if (Data == null) return;
        Vector3 exact = WorldOrigin.ToUnity(Data.Position);
        transform.position = exact;
        if (body != null) body.position = exact;
    }

    /// <summary>Whether the player has emptied this wreck.</summary>
    public bool Looted
    {
        get
        {
            Player player = Player.Active;
            return player != null && player.State != null && player.State.Stations.DerelictLooted(Key);
        }
    }

    /// <summary>The nearest live wreck that is not looted and within DockRadius of a point, or null.</summary>
    public static Derelict InReach(Vector3 from, out float distance)
    {
        Derelict best = null;
        distance = float.PositiveInfinity;
        foreach (Derelict d in all)
        {
            if (d == null) continue;
            float dist = Vector3.Distance(from, d.transform.position);
            if (dist <= DockRadius && dist < distance && !d.Looted) { distance = dist; best = d; }
        }
        return best;
    }
}
