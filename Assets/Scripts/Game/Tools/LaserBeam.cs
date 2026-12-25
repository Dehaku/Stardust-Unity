using UnityEngine;
using UnityEngine.Rendering;

/// <summary>What one laser cutter's beam is doing this physics step.</summary>
public enum LaserBeamState
{
    /// <summary>Not built yet, or the tool is not in hand.</summary>
    Off,
    /// <summary>Nothing within range along the beam.</summary>
    NoTarget,
    /// <summary>Something that isn't a body (a station, the ship's own parts) is in the way.</summary>
    Blocked,
    /// <summary>On a body that isn't ready (still generating, or its edits are still being applied), or whose cross-section couldn't be read yet.</summary>
    Scanning,
    /// <summary>On a body, not firing.</summary>
    Aiming,
    /// <summary>Firing, but the plane only grazes the body: nothing to cut.</summary>
    TooThin,
    /// <summary>Firing, but the part is too hot to work.</summary>
    Hot,
    /// <summary>Firing, but the ship can't give it the power.</summary>
    NoPower,
    /// <summary>The cut is burned through and waiting for the body to be ready to split.</summary>
    Splitting,
    /// <summary>Cutting.</summary>
    Cutting,
}

/// <summary>
/// One built laser cutter part: where its beam starts and which way it points and cuts (all on the ship's own axes, so the ship can move), what
/// the last physics step found (the aim, the cut it is on, whether it worked), and the beam as drawn: an aiming line, a bright core and glow
/// when cutting, a light and sparks at the hit, and a preview of the plane. LaserCutter steps and draws every beam.
/// The hit is kept in the body's space (CLAUDE.md, Floating origin), and the ends of the beam are worked out from the transforms each frame.
/// </summary>
public sealed class LaserBeam
{
    public readonly ShipPart Part;
    /// <summary>The middle of the part's front face, on the ship's axes.</summary>
    public readonly Vector3 LocalOrigin;
    /// <summary>The way the beam leaves, a unit vector on the ship's axes.</summary>
    public readonly Vector3 LocalDirection;
    /// <summary>The cut plane's normal on the ship's axes: perpendicular to the beam and to the part's local X.</summary>
    public readonly Vector3 LocalNormal;
    /// <summary>The part's blocks, which scale its cutting rate and power.</summary>
    public readonly int Blocks;

    // ---- what the last physics step found
    public LaserBeamState State;
    public AsteroidBody Body;
    /// <summary>Where the beam hit, in the body's space, and the surface's normal there.</summary>
    public Vector3 HitLocal, HitNormalLocal;
    /// <summary>How far from the beam's start the hit was (or the blocking thing).</summary>
    public float HitDistance;
    /// <summary>The cut the beam is on (an old one it snapped to, or the one it is making); null when it is aiming at a fresh plane.</summary>
    public LaserCut Cut;
    /// <summary>The part is shut down for heat.</summary>
    public bool Hot;
    /// <summary>The cross-section of the plane the beam would cut where it aims, with the plane it was measured on (body space) and when.</summary>
    public LaserSection AimSection;
    public Vector3 AimPoint, AimNormal;
    public AsteroidBody AimBody;
    public bool AimComplete;
    public float AimTime = -100f;
    /// <summary>The panel's Fire fires this beam until this time (Time.time), whatever tool is in hand.</summary>
    public float PanelUntil = -1f;

    public bool Working => State == LaserBeamState.Cutting;

    // ---- what is drawn
    /// <summary>How strongly the beam is drawn, 0 to 1: it ramps up when cutting starts and down when it stops.</summary>
    public float Intensity { get; private set; }
    public readonly LaserPlaneView Preview;
    readonly LineRenderer aim, core, glow;
    readonly Light light;
    readonly ParticleSystem sparks;
    readonly float seed = Random.value * 100f;
    float smokeOwed, dustReadAt = -1f;
    Color dust;

    public LaserBeam(ShipPart part, Material glowMaterial, Transform parent, Transform viewParent)
    {
        Part = part;
        Vec3 facing = new Vec3(part.Facing);
        Vec3 right = new Vec3(part.Rotation.ColumnX);
        Int3 fp = part.Footprint;
        float half = 0.5f * (Mathf.Abs(facing.X) * fp.X + Mathf.Abs(facing.Y) * fp.Y + Mathf.Abs(facing.Z) * fp.Z);
        Vec3 origin = part.Center + facing * half;
        LocalOrigin = new Vector3(origin.X, origin.Y, origin.Z);
        LocalDirection = new Vector3(facing.X, facing.Y, facing.Z);
        Vec3 normal = LaserCutting.PlaneNormal(facing, right);
        LocalNormal = new Vector3(normal.X, normal.Y, normal.Z);
        Blocks = Mathf.Max(1, fp.Volume);

        var root = new GameObject($"Laser beam {part.Id}");
        root.transform.SetParent(parent, false);
        aim = Line(root, "Aim", glowMaterial, 2);
        core = Line(root, "Core", glowMaterial, 2);
        glow = Line(root, "Glow", glowMaterial, 2);
        var lightObject = new GameObject("Hit light");
        lightObject.transform.SetParent(root.transform, false);
        light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.shadows = LightShadows.None;
        light.enabled = false;
        sparks = MakeSparks(root.transform, glowMaterial);
        Preview = new LaserPlaneView($"Laser preview {part.Id}", glowMaterial, viewParent);
    }

    static LineRenderer Line(GameObject parent, string name, Material material, int points)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.positionCount = points;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = LightProbeUsage.Off;
        line.reflectionProbeUsage = ReflectionProbeUsage.Off;
        line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        line.enabled = false;
        return line;
    }

    /// <summary>Sparks thrown off the hit: small bright streaks in world space (WorldOrigin shifts a world-space system's particles for us).</summary>
    static ParticleSystem MakeSparks(Transform parent, Material material)
    {
        var go = new GameObject("Sparks");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 11f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.55f, 1f), new Color(1f, 0.4f, 0.15f, 1f));
        main.gravityModifier = 0f;
        main.maxParticles = 300;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.12f;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.45f, 0.15f), 0.45f), new GradientColorKey(new Color(0.6f, 0.1f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 1.6f;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    /// <summary>A burst of sparks at a world point, thrown out of a surface along its normal (the cut going through).</summary>
    public void Burst(Vector3 point, Vector3 normal, int count)
    {
        sparks.transform.SetPositionAndRotation(point, Quaternion.LookRotation(normal));
        var shape = sparks.shape;
        float angle = shape.angle;
        shape.angle = 80f;
        sparks.Emit(count);
        shape.angle = angle;
    }

    /// <summary>Clears what the last step found (the tool was put away, or the part is not built).</summary>
    public void Reset(LaserBeamState state = LaserBeamState.Off)
    {
        State = state;
        Body = null;
        Cut = null;
        Hot = false;
    }

    /// <summary>Hides everything the beam draws.</summary>
    public void Hide()
    {
        Intensity = 0f;
        aim.enabled = core.enabled = glow.enabled = false;
        light.enabled = false;
        SetSparks(0f);
        Preview.Hide();
    }

    void SetSparks(float rate)
    {
        var emission = sparks.emission;
        emission.rateOverTime = rate;
        if (rate > 0f && !sparks.isPlaying) sparks.Play();
        else if (rate <= 0f && sparks.isPlaying) sparks.Stop(false, ParticleSystemStopBehavior.StopEmitting);
    }

    public void Destroy()
    {
        Preview.Destroy();
        if (aim != null) Object.Destroy(aim.transform.parent.gameObject);
    }

    /// <summary>
    /// Draws the beam from the part's drawn position to where it hit, from the transforms (so it sits on the ship as it is seen, and on the
    /// body where it is). Called once a frame after the camera has moved.
    /// </summary>
    public void Draw(Transform ship, LaserCutter look, float deltaTime)
    {
        Vector3 start = ship.TransformPoint(LocalOrigin);
        Vector3 direction = ship.TransformDirection(LocalDirection);
        bool onBody = Body != null;
        Vector3 end = onBody ? Body.transform.TransformPoint(HitLocal) : start + direction * Mathf.Min(HitDistance > 0f ? HitDistance : look.Range, look.Range);
        Vector3 normal = onBody ? Body.transform.TransformDirection(HitNormalLocal).normalized : -direction;

        // Ramp the beam up and down.
        float target = Working ? 1f : 0f;
        Intensity = Mathf.MoveTowards(Intensity, target, deltaTime / (target > Intensity ? look.RampUpSeconds : look.RampDownSeconds));

        // The aiming line: faint, red when the beam can't work.
        bool bad = Hot || State == LaserBeamState.NoPower || State == LaserBeamState.TooThin || State == LaserBeamState.Blocked;
        Color aimColor = bad ? look.BadAimColor : look.AimColor;
        aimColor.a *= 1f - Intensity;
        aim.enabled = aimColor.a > 0.01f && State != LaserBeamState.Off;
        if (aim.enabled)
        {
            aim.SetPosition(0, start);
            aim.SetPosition(1, end);
            aim.startWidth = aim.endWidth = look.AimWidth;
            aim.startColor = aim.endColor = aimColor;
        }

        bool lit = Intensity > 0.01f;
        core.enabled = glow.enabled = lit;
        light.enabled = lit;
        if (!lit) { SetSparks(0f); return; }

        float flicker = 1f + look.Flicker * (Mathf.PerlinNoise(seed, Time.time * look.FlickerSpeed) - 0.5f) * 2f;
        if (Mathf.PerlinNoise(seed + 9f, Time.time * 6f) > 0.93f) flicker *= 0.55f; // a stutter now and then
        float width = look.BeamWidth * Intensity * flicker;
        core.SetPosition(0, start); core.SetPosition(1, end);
        glow.SetPosition(0, start); glow.SetPosition(1, end);
        core.startWidth = core.endWidth = width * 0.45f;
        glow.startWidth = width * 1.6f; glow.endWidth = width * 2.6f;
        Color c = look.CoreColor; c.a *= Intensity;
        Color g = look.GlowColor; g.a *= Intensity * Mathf.Clamp(flicker, 0.6f, 1.3f);
        core.startColor = core.endColor = c;
        glow.startColor = glow.endColor = g;

        light.color = look.LightColor;
        light.range = look.LightRange;
        light.intensity = look.LightIntensity * Intensity * flicker;
        light.transform.position = end + normal * 0.5f;

        sparks.transform.SetPositionAndRotation(end, Quaternion.LookRotation(normal));
        SetSparks(look.SparkRate * Intensity);

        // Burnt rock smoking off the cut, in its own colour (read twice a second: the beam moves over different ores).
        if (!Working || !onBody) return;
        if (Time.time >= dustReadAt) { dustReadAt = Time.time + 0.5f; dust = DigSmoke.Of(Body, end - normal * 0.3f); }
        float wide = Mathf.Pow(Blocks, 1f / 3f);
        DigSmoke.Puff(DigSmoke.Due(ref smokeOwed, 20f * Intensity, deltaTime), end, normal, 0.15f * wide, 2f + wide * 0.4f, 0.45f * wide, dust, 0.7f, DigSmoke.DriftOf(Body, end));
    }
}
