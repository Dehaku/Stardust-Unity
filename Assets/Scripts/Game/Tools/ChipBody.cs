using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One chip: a small loose piece of rock knocked off a body. A plain Rigidbody (no voxels, so it is cheap) that carries Mass and what its source
/// body was made of (a CannonMakeup shared with the rest of its burst). It drifts under physics, the tractor can tow it (ChipTow), and the
/// ship's grinder collects it (ChipCollector). Chips are not saved: each lasts CannonChips.LifetimeSeconds and shrinks away at the end, at
/// most CannonChips.MaxAlive exist (the oldest go first), and one far from the ship is cleared.
///
/// Chips are on the Ignore Raycast layer, so aiming rays (the tractor, the cannon's slug, BodyRaycast) look through them; only the physics
/// engine and ChipTow's own cast see them. They are root objects with nothing that remembers a world position, so a floating origin shift
/// moves them like everything else.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ChipBody : MonoBehaviour
{
    /// <summary>The layer chips are on (Ignore Raycast).</summary>
    public const int Layer = 2;

    static readonly List<ChipBody> all = new List<ChipBody>();
    static readonly List<ChipBody> sweep = new List<ChipBody>();
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
    static MaterialPropertyBlock block;

    /// <summary>Every chip that exists.</summary>
    public static IReadOnlyList<ChipBody> All => all;

    /// <summary>The Mass the chip carries (paid into the cargo when it is collected).</summary>
    public float Mass { get; private set; }
    /// <summary>What it is made of.</summary>
    public CannonMakeup Makeup { get; private set; }
    public Rigidbody Body { get; private set; }
    /// <summary>Seconds since it was made.</summary>
    public float Age => Time.time - born;
    /// <summary>True once it is being swallowed by the grinder (it can't be collected or towed again).</summary>
    public bool Collected { get; private set; }

    float born, fullSize, swallow;
    bool shrinking;
    /// <summary>The ship's colliders this chip passes through for now (IgnoreShip), and when it may collide with them again.</summary>
    readonly List<Collider> ignored = new List<Collider>();
    float ignoreUntil;
    Transform swallowParent;
    Vector3 swallowLocal;

    /// <summary>
    /// Makes a chip from Template (a prefab with a Rigidbody, a collider and a child mesh; null makes a plain cube) at a place, with a velocity.
    /// Mass is what it carries, Colour the matter its look is tinted for.
    /// </summary>
    public static ChipBody Spawn(ChipBody template, Vector3 position, Vector3 velocity, float mass, CannonMakeup makeup, Matter colour, System.Random random)
    {
        ChipBody chip = template != null ? Instantiate(template, position, Random.rotation) : Plain(position);
        chip.Setup(mass, makeup, colour, random);
        chip.Body.linearVelocity = velocity;
        chip.Body.angularVelocity = Random.insideUnitSphere * 3f;
        EnforceCap();
        return chip;
    }

    static ChipBody Plain(Vector3 position)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Chip";
        go.transform.SetPositionAndRotation(position, Random.rotation);
        Object.Destroy(go.GetComponent<Collider>());
        go.AddComponent<SphereCollider>().radius = 0.5f;
        go.AddComponent<Rigidbody>();
        return go.AddComponent<ChipBody>();
    }

    void Setup(float mass, CannonMakeup makeup, Matter colour, System.Random random)
    {
        Body = GetComponent<Rigidbody>();
        Mass = Mathf.Max(CannonChips.MinMass, mass);
        Makeup = makeup ?? CannonMakeup.Regolith;
        born = Time.time;
        gameObject.layer = Layer;
        foreach (Transform t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;

        // A cube of rock of its Mass: the root is the size (the sphere collider with it), the look is squashed and turned a little.
        fullSize = Mathf.Max(0.05f, CannonChips.SizeOf(Mass));
        transform.localScale = Vector3.one * fullSize;
        Transform rock = transform.childCount > 0 ? transform.GetChild(0) : null;
        if (rock != null)
        {
            // A partly melted, faceted chunk instead of the template's cube (ChipMeshes).
            if (rock.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = ChipMeshes.Pick(random);
            Vector3 squash = new Vector3(Roll(random, 0.7f, 1.25f), Roll(random, 0.7f, 1.25f), Roll(random, 0.7f, 1.25f));
            squash /= Mathf.Pow(squash.x * squash.y * squash.z, 1f / 3f); // keeps the volume
            rock.localScale = squash;
            rock.localRotation = Quaternion.Euler(Roll(random, 0f, 360f), Roll(random, 0f, 360f), Roll(random, 0f, 360f));
        }

        Body.mass = Mass;
        Body.useGravity = false;
        Body.linearDamping = 0.25f;
        Body.angularDamping = 0.15f;
        Body.interpolation = RigidbodyInterpolation.Interpolate;
        Body.collisionDetectionMode = CollisionDetectionMode.Discrete;

        Color tint = AsteroidOres.UiColor(colour);
        float shade = Roll(random, 0.75f, 1.05f);
        tint = new Color(tint.r * shade, tint.g * shade, tint.b * shade, 1f);
        block ??= new MaterialPropertyBlock();
        block.SetColor(BaseColor, tint);
        block.SetFloat(Smoothness, Roll(random, 0.55f, 0.75f)); // glassy where it melted, bright on the facets
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.SetPropertyBlock(block);
    }

    static float Roll(System.Random random, float min, float max) => min + (float)(random != null ? random.NextDouble() : Random.value) * (max - min);

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    /// <summary>
    /// Changes the Mass the chip carries by a factor (the Mass cannon's chips are thrown before the body's recount says how much rock really
    /// came off, then settled by CannonChipLedger). Its size follows. A chip left with next to nothing goes.
    /// </summary>
    public void Rescale(float factor)
    {
        if (Collected || Body == null) return;
        factor = Mathf.Max(0f, factor);
        if (Mass * factor < CannonChips.MinMass * 0.5f) { Destroy(gameObject); return; }
        Mass *= factor;
        Body.mass = Mass;
        fullSize = Mathf.Max(0.05f, CannonChips.SizeOf(Mass));
        if (!shrinking) transform.localScale = Vector3.one * fullSize;
    }

    /// <summary>Clears away the oldest chips while there are more than the cap.</summary>
    public static void EnforceCap()
    {
        int excess = CannonChips.Excess(all.Count);
        if (excess <= 0) return;
        sweep.Clear();
        sweep.AddRange(all);
        sweep.Sort((a, b) => b.Age.CompareTo(a.Age));
        for (int i = 0; i < excess && i < sweep.Count; i++) if (sweep[i] != null) Destroy(sweep[i].gameObject);
        sweep.Clear();
    }

    /// <summary>
    /// The grinder takes it: it can no longer be collected, towed or collide, and it slides into the Target over a moment while it shrinks,
    /// then it is gone. The Mass is the caller's to deposit.
    /// </summary>
    public void Swallow(Transform parent)
    {
        if (Collected) return;
        Collected = true;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        Body.interpolation = RigidbodyInterpolation.None;
        Body.isKinematic = true;
        swallowParent = parent;
        swallowLocal = parent != null ? parent.InverseTransformPoint(transform.position) : Vector3.zero;
        swallow = 0f;
    }

    /// <summary>
    /// The chip passes through the ship's own colliders for Seconds (an ejected chip must not hit the hull it came out of), and after that until
    /// it is clear of them, so it never comes back into a hull it overlaps and knocks the part away.
    /// </summary>
    public void IgnoreShip(Rigidbody ship, float seconds)
    {
        if (ship == null) return;
        foreach (Collider mine in GetComponentsInChildren<Collider>())
            foreach (Collider c in ship.GetComponentsInChildren<Collider>())
                if (!c.isTrigger && c.attachedRigidbody == ship)
                {
                    Physics.IgnoreCollision(mine, c, true);
                    if (!ignored.Contains(c)) ignored.Add(c);
                }
        ignoreUntil = Time.time + seconds;
    }

    /// <summary>Collides with the ship again once its time is up and nothing of the ship overlaps it (checked twice a second until then).</summary>
    void EndIgnore()
    {
        Collider[] mine = GetComponentsInChildren<Collider>();
        foreach (Collider c in ignored)
        {
            if (c == null || !c.enabled) continue;
            foreach (Collider m in mine)
                if (m.bounds.Intersects(c.bounds)
                    && Physics.ComputePenetration(m, m.transform.position, m.transform.rotation, c, c.transform.position, c.transform.rotation, out _, out _))
                {
                    ignoreUntil = Time.time + 0.5f;
                    return;
                }
        }
        foreach (Collider c in ignored)
            if (c != null) foreach (Collider m in mine) Physics.IgnoreCollision(m, c, false);
        ignored.Clear();
    }

    void Update()
    {
        if (ignored.Count > 0 && !Collected && Time.time >= ignoreUntil) EndIgnore();
        if (Collected)
        {
            swallow += Time.deltaTime / 0.18f;
            if (swallowParent == null || swallow >= 1f) { Destroy(gameObject); return; }
            // Sinks into the middle of what swallowed it. The place is kept in its frame, so a shift or the ship's motion don't matter.
            Vector3 from = swallowParent.TransformPoint(swallowLocal);
            transform.position = Vector3.Lerp(from, swallowParent.position, swallow * swallow);
            transform.localScale = Vector3.one * (fullSize * (1f - swallow));
            return;
        }

        float age = Age;
        float scale = CannonChips.Scale(age);
        if (scale < 1f || shrinking) // resizing a collider costs physics time, so only the last seconds of a chip's life do it
        {
            shrinking = true;
            transform.localScale = Vector3.one * (fullSize * scale);
        }
        if (age >= CannonChips.LifetimeSeconds) { Destroy(gameObject); return; }
        Ship ship = Pilot.Ship;
        if (ship != null && (transform.position - ship.transform.position).sqrMagnitude > CannonChips.MaxDistance * CannonChips.MaxDistance) Destroy(gameObject);
    }
}
