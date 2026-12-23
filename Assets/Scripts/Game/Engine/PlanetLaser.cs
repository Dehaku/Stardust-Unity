using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The planet laser at work: called on a body (by a Laser cutter used as a beacon, or from the map), it burns each plane through every piece that lies on it,
/// one after another, as an ordinary laser cut that goes fast (LaserCutMemory does the splitting). One cut at a time, because each split stops the game for a
/// moment, and each waits until the piece has settled. The planes are kept in the body's own space, which its pieces share, so drift, spin and an origin
/// shift change nothing. Drawn as a wide beam from the home planet that sweeps along the cut.
/// </summary>
public sealed class PlanetLaser : MonoBehaviour
{
    /// <summary>A piece that isn't ready to be cut in this long is left as it is, in seconds.</summary>
    const float GiveUpSeconds = 20f;
    const float BeamStart = 6000f;
    const int MaxCells = 120;

    struct Cut { public Vector3 Point, Normal; }

    public static PlanetLaser Active { get; private set; }
    public static PlanetLaser Ensure(GameObject host) => host.TryGetComponent(out PlanetLaser own) ? own : host.AddComponent<PlanetLaser>();

    public static bool Built => EngineRunner.Has(EngineSection.PlanetLaser);
    public static bool CanDice => Built && EngineRunner.Has(EngineSection.Dicing);

    readonly List<Cut> planes = new List<Cut>();
    readonly List<AsteroidBody> pieces = new List<AsteroidBody>();
    readonly HashSet<AsteroidBody> doneOnPlane = new HashSet<AsteroidBody>();
    int plane;
    bool busy, dicing;
    float readyAt = -1f, waitingSince;
    // The cut being burned.
    AsteroidBody target;
    LaserCut cut;
    LaserSection section;
    float seconds, age;
    int made;

    Material beamMaterial;
    LineRenderer core, glow;
    Light flash;
    AudioSource hum;
    float shown;
    Vector3 lastHitLocal;
    AsteroidBody lastTarget;

    public bool Busy => busy;
    /// <summary>What is left of its recharging, 1 (just fired) to 0 (ready), for the tools bar.</summary>
    public float RechargeLeft => ToolsBarRules.Sweep(readyAt - Time.time, dicing ? PlanetLaserRules.DiceRecharge : PlanetLaserRules.CutRecharge);
    /// <summary>How many pieces the last call made, and how far it is (for the tool's line).</summary>
    public int Pieces => pieces.Count;
    public string Progress => dicing ? $"Dicing: plane {Mathf.Min(plane + 1, planes.Count)} of {planes.Count}, {pieces.Count} pieces" : "Cutting";

    void OnEnable()
    {
        Active = this;
        LaserCutMemory.CutThrough += OnCutThrough;
        LaserCutMemory.CutDropped += OnCutDropped;
    }

    void OnDisable()
    {
        LaserCutMemory.CutThrough -= OnCutThrough;
        LaserCutMemory.CutDropped -= OnCutDropped;
        if (Active == this) Active = null;
        Finish();
        readyAt = -1f;
        shown = 0f;
        if (core != null) Destroy(core.gameObject);
        core = glow = null;
    }

    /// <summary>Why it can't fire at this body now, or null when it can.</summary>
    public string Refusal(AsteroidBody body, bool dice)
    {
        if (!Built) return "The Planet laser isn't built yet";
        if (dice && !CanDice) return "Dicing isn't built yet";
        if (busy) return "Firing";
        if (Time.time < readyAt) return $"Recharging: {Mathf.CeilToInt(readyAt - Time.time)} s";
        if (body == null) return "No body marked";
        if (body.TryGetComponent(out StreamedBody streamed))
        {
            if (EngineRunner.Active != null && EngineRunner.Active.PlanetKnown && streamed.Id.Equals(EngineRunner.Active.Planet.Id)) return "It won't fire on the home planet";
            if (dice && streamed.Spec != null && streamed.Spec.mass >= BigBodyLayout.PlanetMinMass) return "A planet is too big to dice: cut it";
        }
        return null;
    }

    /// <summary>
    /// Fires at a body: a cut on the plane through Point with Normal, or a dicing round the line through the body's middle along Direction (all in the body's
    /// space). Material is the Laser cutter's glowing one (null: a plain one). Returns why not, or null when it fires.
    /// </summary>
    public string Fire(AsteroidBody body, Vector3 point, Vector3 normal, Vector3 direction, bool dice, Material material, AudioClip loop)
    {
        string why = Refusal(body, dice);
        if (why != null) return why;
        planes.Clear();
        normal = normal.normalized;
        if (!dice) planes.Add(new Cut { Point = point, Normal = normal });
        else if (!PlanDice(body, normal, direction, planes)) return "The body isn't ready: try again in a moment";
        pieces.Clear(); pieces.Add(body);
        doneOnPlane.Clear();
        plane = 0; made = 0;
        busy = true; dicing = dice;
        target = null; cut = null;
        waitingSince = Time.time;
        EnsureLook(material, loop);
        return null;
    }

    /// <summary>The four planes of a dicing: they hold the beam's direction, two square to the normal and two square to that, at the thirds of the body's outline seen along the beam.</summary>
    public static bool PlanDice(AsteroidBody body, Vector3 normal, Vector3 direction, List<(Vector3 point, Vector3 normal)> into)
    {
        into.Clear();
        direction = direction.normalized;
        if (!LaserSampler.BodyBox(body, out Bounds box)) return false;
        LaserSection across = LaserSampler.Sample(body, box.center, direction, 64, out _);
        LaserSampler.Basis(direction, out Vector3 u, out Vector3 v);
        Vector3 a = Vector3.ProjectOnPlane(normal, direction).normalized, b = Vector3.Cross(direction, a);
        foreach (Vector3 n in new[] { a, b })
        {
            if (!PlanetLaserRules.Spread(across, Vector3.Dot(n, u), Vector3.Dot(n, v), out float least, out float most)) return false;
            (float first, float second) = PlanetLaserRules.Thirds(least, most);
            into.Add((box.center + n * first, n));
            into.Add((box.center + n * second, n));
        }
        return true;
    }

    static readonly List<(Vector3 point, Vector3 normal)> planned = new List<(Vector3, Vector3)>();
    static bool PlanDice(AsteroidBody body, Vector3 normal, Vector3 direction, List<Cut> into)
    {
        if (!PlanDice(body, normal, direction, planned)) return false;
        foreach ((Vector3 point, Vector3 n) in planned) into.Add(new Cut { Point = point, Normal = n });
        return true;
    }

    // ------------------------------------------------------------------ cutting

    void FixedUpdate()
    {
        if (!busy) return;
        if (cut != null) { Burn(Time.fixedDeltaTime); return; }
        while (plane < planes.Count)
        {
            AsteroidBody next = null;
            foreach (AsteroidBody p in pieces) if (p != null && !doneOnPlane.Contains(p)) { next = p; break; }
            if (next == null) { plane++; doneOnPlane.Clear(); waitingSince = Time.time; continue; }
            if (Time.time - waitingSince > GiveUpSeconds) { Skip(next); continue; }
            if (!next.isActiveAndEnabled || !next.Settled) return; // it has just been split: wait for it
            Cut c = planes[plane];
            LaserSection found = LaserSampler.Sample(next, c.Point, c.Normal, MaxCells, out bool complete);
            if (!complete) return;
            float area = found.Area * LaserSampler.AreaScale(next);
            if (area < LaserCutting.MinArea) { Skip(next); continue; } // the plane misses this piece
            LaserCutMemory memory = LaserCutMemory.For(next);
            target = lastTarget = next;
            section = found;
            cut = memory.Begin(c.Point, c.Normal);
            memory.Adopt(cut, found, true);
            seconds = PlanetLaserRules.SecondsFor(area);
            age = 0f;
            return;
        }
        if (dicing && Player.Active != null) Player.Active.Say($"Planet laser: diced into {made + 1} pieces");
        Finish();
    }

    void Skip(AsteroidBody piece) { doneOnPlane.Add(piece); waitingSince = Time.time; }

    void Burn(float dt)
    {
        LaserCutMemory memory = target != null ? LaserCutMemory.Of(target) : null;
        if (memory == null) { Release(); return; } // the piece is gone
        age += dt;
        if (memory.IndexOf(cut) >= 0) cut.done = Mathf.Max(cut.done, cut.needed * Mathf.Clamp01(age / seconds)); // once it is through the memory splits the body, and says so
        if (age > seconds + GiveUpSeconds) { memory.Remove(cut); Skip(target); Release(); }
    }

    void OnCutThrough(AsteroidBody body, AsteroidBody half, Vector3 point, Vector3 normal, float area)
    {
        if (!busy || cut == null || body != target) return;
        made++;
        pieces.Add(half);
        doneOnPlane.Add(body); doneOnPlane.Add(half);
        waitingSince = Time.time;
        Release();
    }

    void OnCutDropped(AsteroidBody body, string why)
    {
        if (!busy || cut == null || body != target) return;
        Skip(body);
        Release();
    }

    void Release() { cut = null; target = null; section = null; waitingSince = Time.time; }

    void Finish()
    {
        if (busy) readyAt = Time.time + (dicing ? PlanetLaserRules.DiceRecharge : PlanetLaserRules.CutRecharge);
        busy = false;
        cut = null; target = null; section = null;
        pieces.Clear(); planes.Clear(); doneOnPlane.Clear();
    }

    // ------------------------------------------------------------------ the beam

    void EnsureLook(Material material, AudioClip loop)
    {
        if (core == null)
        {
            if (material == null) { if (beamMaterial == null) beamMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave }; material = beamMaterial; }
            var root = new GameObject("Planet laser beam");
            root.transform.SetParent(transform, false);
            core = Line(root, material, new Color(1f, 0.97f, 0.9f, 1f));
            var second = new GameObject("Glow");
            second.transform.SetParent(root.transform, false);
            glow = Line(second, material, new Color(1f, 0.3f, 0.22f, 0.5f));
            var at = new GameObject("Hit");
            at.transform.SetParent(root.transform, false);
            flash = at.AddComponent<Light>();
            flash.type = LightType.Point; flash.shadows = LightShadows.None; flash.color = new Color(1f, 0.55f, 0.35f); flash.enabled = false;
            hum = at.AddComponent<AudioSource>();
            hum.loop = true; hum.playOnAwake = false; hum.spatialBlend = 1f; hum.dopplerLevel = 0f; hum.minDistance = 90f; hum.maxDistance = 2500f; hum.pitch = 0.45f;
        }
        if (loop != null && hum.clip != loop) hum.clip = loop;
    }

    static LineRenderer Line(GameObject go, Material material, Color colour)
    {
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startColor = line.endColor = colour;
        line.enabled = false;
        return line;
    }

    void LateUpdate()
    {
        if (core == null) return;
        bool burning = busy && cut != null && target != null;
        shown = Mathf.MoveTowards(shown, burning ? 1f : 0f, Time.deltaTime * (burning ? 6f : 3f));
        if (burning)
        {
            // Swept from one side of the section to the other as the cut goes.
            LaserSampler.Basis(planes[plane].Normal, out Vector3 u, out Vector3 v);
            float reach = section.Extent(out float cx, out float cy) * 0.9f;
            lastHitLocal = planes[plane].Point + u * (cx + Mathf.Lerp(-reach, reach, Mathf.Clamp01(age / seconds))) + v * cy;
        }
        bool on = shown > 0.01f && lastTarget != null;
        core.enabled = glow.enabled = flash.enabled = on;
        if (!on) { if (hum.isPlaying) hum.Stop(); return; }
        Vector3 hit = lastTarget.transform.TransformPoint(lastHitLocal), from = Source(hit);
        float size = Mathf.Clamp(Vector3.Distance(hit, Camera.main != null ? Camera.main.transform.position : hit) * 0.012f, 1.5f, 40f) * shown * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 25f, 0.5f));
        // It goes through and out of the far side a little way.
        Vector3 past = hit + (hit - from).normalized * size * 6f;
        core.SetPosition(0, from); core.SetPosition(1, past);
        glow.SetPosition(0, from); glow.SetPosition(1, past);
        core.startWidth = core.endWidth = size;
        glow.startWidth = glow.endWidth = size * 3.2f;
        flash.transform.position = hit;
        flash.range = size * 40f;
        flash.intensity = 60f * size * shown;
        hum.volume = hum.clip != null ? shown * 0.9f * SoundLevels.Of(hum.clip) : 0f;
        if (hum.clip != null && !hum.isPlaying) hum.Play();
        if (burning) CameraShake.KickFrom(hit, 0.03f, 0.12f, 30f, 400f);
    }

    /// <summary>Where the beam comes from: the laser's tower when the site is there, else far off toward the home planet.</summary>
    static Vector3 Source(Vector3 hit)
    {
        EngineRunner runner = EngineRunner.Active;
        if (runner == null || !runner.PlanetKnown) return hit + Vector3.up * BeamStart;
        Double3 away = runner.SiteAt - WorldOrigin.ToGalactic(hit);
        if (runner.Site != null && away.Length < BeamStart) return runner.Site.LaserTop;
        Double3 toward = away.Length > 1.0 ? away * (BeamStart / away.Length) : new Double3(0, BeamStart, 0);
        return hit + new Vector3((float)toward.X, (float)toward.Y, (float)toward.Z);
    }

    void OnDestroy() { if (beamMaterial != null) Destroy(beamMaterial); }
}
