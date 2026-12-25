using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the gas giants of the galaxy (GasGiantLayout), modelled on SunView: every giant within ViewRange of the camera is a banded sphere (the
/// Stardust/GasGiant shader: latitude bands flowing at their own wind speeds, ragged edges, a storm, limb darkening, rim glow, lit from the star
/// nearest to the giant) with a glow shell around it, and some Hydrogen giants a faint flat ring. Inside the atmosphere a full-screen haze in the
/// band colour (Stardust/GasGiantFog) closes in with depth: layered by view depth so the far bodies are fogged by the atmosphere in front of them, with storm clouds.
///
/// Giants are not bodies: nothing here is physical, and everything is drawn every frame from galactic positions (never from a kept Unity position),
/// so an origin shift moves nothing (AGENTS.md, floating origin). A giant too far for the camera's far plane is drawn pulled in along the line of
/// sight and shrunk by the same ratio (same squeeze as SunView and the far planets, BigBodyLayout.StandInDistance), measured to its far edge so it
/// never pokes past the far plane: the squeeze never reorders things. The sphere writes depth (opaque, drawn before the sky).
///
/// Created at run time by the streamer (GasGiantView.Ensure, which also adds the weather), so no scene needs changing. Shaders live in
/// Resources/Shaders (so a player build keeps them), found with Resources.Load and a Shader.Find fallback; materials are made at run time, nothing to
/// generate in the editor.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(900)]
public sealed class GasGiantView : MonoBehaviour
{
    /// <summary>Giants further than this from the camera (their cloud tops) are not drawn or marked.</summary>
    public const double ViewRange = EnvelopeRules.StarlightRange;
    /// <summary>The same in a galaxy with solar systems: right across one.</summary>
    const double SystemViewRange = 360000.0;
    const double TrueDrawFraction = 0.5, MostDrawFraction = 0.8;
    const float RefreshSeconds = 0.25f;
    /// <summary>The ring runs from this to that many giant radii.</summary>
    const float RingInner = 1.9f, RingOuter = 2.9f;
    /// <summary>Share of Hydrogen giants with a ring.</summary>
    const double RingChance = 0.4;
    const float Ambient = 0.035f;

    public static GasGiantView Active { get; private set; }

    /// <summary>The giants around the camera, nearest first, refreshed a few times a second (for the HUD). Never null, may be empty.</summary>
    public static readonly List<GasGiant> Nearby = new List<GasGiant>();

    public static GasGiantView Ensure(GameObject host)
    {
        GasGiantWeather.Ensure(host);
        return host.TryGetComponent(out GasGiantView own) ? own : host.AddComponent<GasGiantView>();
    }

    /// <summary>The nearest gas giant (by cloud tops) to what the origin follows (the piloted ship, or the camera), or null. For debug scripts and tools.</summary>
    public static GasGiant NearestToFocus()
    {
        Transform focus = WorldOrigin.CurrentFocus;
        return focus == null ? null : Envelopes.NearestGasGiant(WorldOrigin.ToGalactic(focus.position));
    }

    /// <summary>The colour a giant's markers (HUD and map) use: the haze colour, a pale version of its bands.</summary>
    public static Color MarkerColour(GasGiant g) => LookOf(g).Haze;

    // ------------------------------------------------------------------ what a giant looks like (from its seed)

    /// <summary>The look of one giant, worked out once from its seed.</summary>
    sealed class Look
    {
        public readonly Vector4[] Bands = new Vector4[12]; // rgb, flow in radians a second
        public Vector4 Axis;
        public Color Haze;
        public Vector4 Storm, StormColour;
        public float Seed;
        public bool Ring;
        public Color RingColour;
    }

    /// <summary>More than the map can show at once (about 200 at 600 km): with fewer it made most of them again every frame.</summary>
    const int MaxLooks = 1024;
    static readonly Dictionary<GasGiant, Look> looks = new Dictionary<GasGiant, Look>();

    static Look LookOf(GasGiant g)
    {
        if (looks.TryGetValue(g, out Look look)) return look;
        if (looks.Count >= MaxLooks) looks.Clear();
        look = MakeLook(g);
        looks[g] = look;
        return look;
    }

    static Look MakeLook(GasGiant g)
    {
        GasGiantKindDef def = g.Def;
        int n = def.BandColourCount;
        var look = new Look();
        int prev = -1;
        Vector3 sum = Vector3.zero;
        int bands = Mathf.Clamp(g.BandCount, 1, 12);
        for (int i = 0; i < 12; i++)
        {
            int band = Mathf.Min(i, bands - 1);
            if (i >= bands) { look.Bands[i] = look.Bands[bands - 1]; continue; }
            ulong h = SeedHash.Hash(g.ColourSeed, 0x42414E44, band); // "BAND"
            int idx = (int)(h % (ulong)n);
            if (idx == prev) idx = (idx + 1 + (int)((h >> 8) % (ulong)(n - 1))) % n;
            prev = idx;
            float bright = 0.88f + 0.24f * (float)SeedHash.Unit(SeedHash.Hash(g.ColourSeed, 0x42524954, band)); // "BRIT"
            Vector3 c = new Vector3(def.BandColours[idx * 3], def.BandColours[idx * 3 + 1], def.BandColours[idx * 3 + 2]) * bright;
            c = Vector3.Min(c, Vector3.one);
            float omega = (float)(GasGiantAtmosphere.BandSpeed(g, band) * GasGiantAtmosphere.BandDirection(band) / g.Radius);
            look.Bands[i] = new Vector4(c.x, c.y, c.z, omega);
            sum += c;
        }
        sum /= bands;
        look.Haze = Color.Lerp(new Color(sum.x, sum.y, sum.z, 1f), Color.white, 0.2f);
        look.Seed = (g.ColourSeed & 0xFFFF) * 0.0137f % 1000f;
        look.Axis = new Vector4((float)g.SpinAxis.X, (float)g.SpinAxis.Y, (float)g.SpinAxis.Z, 0f);

        // The storm: somewhere between 33 degrees north and south, in a colour from the band there pushed toward red (hydrogen) or white (ice).
        Vector3 axis = new Vector3((float)g.SpinAxis.X, (float)g.SpinAxis.Y, (float)g.SpinAxis.Z);
        Vector3 e1 = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 e2 = Vector3.Cross(axis, e1);
        float sl = (float)(SeedHash.Unit(SeedHash.Hash(g.ColourSeed, 0x53544F52, 1)) * 1.1 - 0.55); // "STOR"
        float cl = Mathf.Sqrt(1f - sl * sl);
        float phi = (float)(SeedHash.Unit(SeedHash.Hash(g.ColourSeed, 0x53544F52, 2)) * 6.2831853);
        Vector3 stormDir = axis * sl + e1 * (cl * Mathf.Cos(phi)) + e2 * (cl * Mathf.Sin(phi));
        int stormBand = GasGiantAtmosphere.BandOf(g, new Double3(stormDir.x, stormDir.y, stormDir.z));
        Vector4 under = look.Bands[Mathf.Clamp(stormBand, 0, 11)];
        Color target = g.Kind == GasGiantKind.Hydrogen ? new Color(0.92f, 0.4f, 0.26f) : new Color(0.85f, 0.97f, 1f);
        Color stormColour = Color.Lerp(new Color(under.x, under.y, under.z), target, 0.5f);
        float size = 0.8f + 0.45f * (float)SeedHash.Unit(SeedHash.Hash(g.ColourSeed, 0x53544F52, 3));
        look.Storm = new Vector4(stormDir.x, stormDir.y, stormDir.z, under.w);
        look.StormColour = new Vector4(stormColour.r, stormColour.g, stormColour.b, size);

        look.Ring = g.Kind == GasGiantKind.Hydrogen && SeedHash.Unit(SeedHash.Hash(g.ColourSeed, 0x52494E47)) < RingChance; // "RING"
        look.RingColour = Color.Lerp(new Color(0.78f, 0.70f, 0.58f), look.Haze, 0.25f);
        return look;
    }

    // ------------------------------------------------------------------ drawing

    static readonly int BandColsId = Shader.PropertyToID("_BandCols");
    static readonly int AxisId = Shader.PropertyToID("_Axis");
    static readonly int SunDirId = Shader.PropertyToID("_SunDir");
    static readonly int SunColourId = Shader.PropertyToID("_SunColour");
    static readonly int ParamsId = Shader.PropertyToID("_Params");
    static readonly int HazeId = Shader.PropertyToID("_Haze");
    static readonly int StormId = Shader.PropertyToID("_Storm");
    static readonly int StormColourId = Shader.PropertyToID("_StormCol");
    static readonly int ColourId = Shader.PropertyToID("_Colour");
    static readonly int CullId = Shader.PropertyToID("_Cull");
    static readonly int EyeId = Shader.PropertyToID("_Eye");
    static readonly int LayerId = Shader.PropertyToID("_Layer");
    static readonly int FlashId = Shader.PropertyToID("_Flash");

    Mesh sphere, ringMesh, quad;
    Material surfaceOut, surfaceIn, haze, ring;
    Material[] fogLayers;
    MaterialPropertyBlock block;
    readonly List<GasGiant> around = new List<GasGiant>();
    readonly List<double> aroundDistance = new List<double>();
    readonly List<Vector3> sunDirections = new List<Vector3>();
    readonly List<Color> sunColours = new List<Color>();
    readonly List<bool> sunKnown = new List<bool>();
    GasGiantLayout layout;
    float refreshStamp = float.NegativeInfinity;
    bool warmed;

    void OnEnable() { Active = this; }

    void OnDisable()
    {
        if (Active == this) Active = null;
        Nearby.Clear();
    }

    void OnDestroy()
    {
        if (sphere != null) Destroy(sphere);
        if (ringMesh != null) Destroy(ringMesh);
        if (quad != null) Destroy(quad);
        foreach (Material m in new[] { surfaceOut, surfaceIn, haze, ring }) if (m != null) Destroy(m);
        if (fogLayers != null) foreach (Material m in fogLayers) if (m != null) Destroy(m);
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        GasGiantLayout giants = Envelopes.GasGiants;
        if (cam == null || giants == null)
        {
            if (giants == null) { layout = null; Nearby.Clear(); }
            return;
        }
        Transform eye = cam.transform;
        if (!warmed) WarmUp(eye);
        GalacticPosition eyeAt = WorldOrigin.ToGalactic(eye.position);
        if (giants != layout || Time.unscaledTime - refreshStamp >= RefreshSeconds) Refresh(giants, eyeAt);
        if (Nearby.Count == 0) return;
        EnsureResources();
        block ??= new MaterialPropertyBlock();
        if (surfaceOut == null || surfaceIn == null || sphere == null) return;

        double far = cam.farClipPlane;
        double near = far * TrueDrawFraction, most = far * MostDrawFraction;
        GasGiant inside = null;
        for (int i = 0; i < Nearby.Count; i++)
        {
            GasGiant g = Nearby[i];
            Double3 toGiant = g.Centre - eyeAt; // exact: both are galactic
            double distance = toGiant.Length;
            if (distance < 1e-3) continue;
            Vector3 direction = WorldOrigin.ToVector3(toGiant / distance);
            // Squeeze by the far edge of the glow, so the whole thing stays inside the far plane and keeps its order against the rest.
            double extent = g.AtmosphereRadius;
            double total = distance + extent;
            // Inside the atmosphere the giant is drawn true (the fog layers work from true depths there); from outside it is squeezed like the rest.
            double ratio = distance < g.AtmosphereRadius ? 1.0 : BigBodyLayout.StandInDistance(total, near, most) / total;
            Vector3 at = eye.position + WorldOrigin.ToVector3(toGiant * ratio);
            float size = (float)(g.Radius * ratio);
            if (distance < g.AtmosphereRadius && inside == null) inside = g;
            // Well behind the camera and small in the sky: nothing to draw.
            if (distance > g.AtmosphereRadius * 3.0 && Vector3.Dot(direction, eye.forward) < -0.2f) continue;
            Draw(g, at, size, distance < g.Radius, distance > g.AtmosphereRadius, sunDirections[i], sunColours[i], sunKnown[i]);
        }
        if (inside != null) DrawFog(cam, eye, eyeAt, inside, Nearby.IndexOf(inside));
    }

    /// <summary>
    /// Draws every shader here once in a game's first frame, far too small to cover a pixel. The web compiles a shader when it is first drawn and
    /// stops until it is done, so this keeps that wait inside the loading instead of at the first giant that comes into view.
    /// </summary>
    void WarmUp(Transform eye)
    {
        warmed = true;
        EnsureResources();
        Matrix4x4 at = Matrix4x4.TRS(eye.position + eye.forward * 10f, Quaternion.identity, Vector3.one * 1e-6f);
        foreach (Material m in new[] { surfaceOut, haze, ring })
            if (m != null) Graphics.RenderMesh(new RenderParams(m) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 }, sphere, 0, at);
        // The fog's quad fills the screen whatever its matrix, but with no layer set every pixel of it is discarded.
        if (fogLayers[0] != null) Graphics.RenderMesh(new RenderParams(fogLayers[0]) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 }, quad, 0, at);
    }

    void Refresh(GasGiantLayout giants, GalacticPosition eyeAt)
    {
        layout = giants;
        refreshStamp = Time.unscaledTime;
        around.Clear();
        giants.GiantsNear(eyeAt, giants.HasSystems ? SystemViewRange : ViewRange, around);
        Nearby.Clear(); aroundDistance.Clear(); sunDirections.Clear(); sunColours.Clear(); sunKnown.Clear();
        foreach (GasGiant g in around)
        {
            double d = GalacticPosition.Distance(eyeAt, g.Centre);
            int at = Nearby.Count;
            while (at > 0 && aroundDistance[at - 1] > d) at--;
            Nearby.Insert(at, g);
            aroundDistance.Insert(at, d);
            Star star = Envelopes.NearestStar(g.Centre);
            if (star != null)
            {
                StarKindDef def = star.Def;
                sunDirections.Insert(at, WorldOrigin.ToVector3((star.Centre - g.Centre).Normalized));
                sunColours.Insert(at, new Color(Mathf.Lerp(def.R, 1f, 0.35f), Mathf.Lerp(def.G, 1f, 0.35f), Mathf.Lerp(def.B, 1f, 0.35f), 1f));
                sunKnown.Insert(at, true);
            }
            else
            {
                sunDirections.Insert(at, new Vector3(0.3f, 0.6f, 0.74f).normalized);
                sunColours.Insert(at, new Color(0.5f, 0.5f, 0.55f, 1f));
                sunKnown.Insert(at, false);
            }
        }
    }

    void SetShared(Look look, Vector3 sun, Color sunColour, bool starKnown)
    {
        block.SetVector(SunDirId, new Vector4(sun.x, sun.y, sun.z, starKnown ? Ambient : Ambient * 2.5f));
        block.SetColor(SunColourId, sunColour);
    }

    void Draw(GasGiant g, Vector3 at, float size, bool cameraInside, bool outsideGlow, Vector3 sun, Color sunColour, bool starKnown)
    {
        Look look = LookOf(g);

        block.Clear();
        block.SetVectorArray(BandColsId, look.Bands);
        block.SetVector(AxisId, look.Axis);
        SetShared(look, sun, sunColour, starKnown);
        block.SetVector(ParamsId, new Vector4(g.BandCount, look.Seed, 1f, (float)g.Radius));
        block.SetColor(HazeId, look.Haze);
        block.SetVector(StormId, look.Storm);
        block.SetVector(StormColourId, look.StormColour);
        var parameters = new RenderParams(cameraInside ? surfaceIn : surfaceOut) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
        Graphics.RenderMesh(parameters, sphere, 0, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * size));

        if (outsideGlow && haze != null)
        {
            float shell = (float)(g.AtmosphereRadius / g.Radius);
            block.Clear();
            block.SetColor(HazeId, new Color(look.Haze.r, look.Haze.g, look.Haze.b, 0.9f));
            SetShared(look, sun, sunColour, starKnown);
            block.SetVector(ParamsId, new Vector4(shell, 0f, 0f, 0f));
            var hazeParameters = new RenderParams(haze) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
            Graphics.RenderMesh(hazeParameters, sphere, 0, Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * (size * shell)));
        }

        if (look.Ring && ring != null && ringMesh != null)
        {
            block.Clear();
            block.SetColor(ColourId, new Color(look.RingColour.r, look.RingColour.g, look.RingColour.b, 0.5f));
            SetShared(look, sun, sunColour, starKnown);
            block.SetVector(ParamsId, new Vector4(look.Seed, RingInner, RingOuter, 0f));
            var ringParameters = new RenderParams(ring) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
            Vector3 axis = new Vector3(look.Axis.x, look.Axis.y, look.Axis.z);
            Graphics.RenderMesh(ringParameters, ringMesh, 0, Matrix4x4.TRS(at, Quaternion.FromToRotation(Vector3.up, axis), Vector3.one * size));
        }
    }

    /// <summary>View depths of the fog layers in front of the last one (which sits at half the far plane). Close together near the camera.</summary>
    static readonly float[] LayerDepths = { 12f, 30f, 70f, 150f, 300f, 600f, 1200f, 2400f };
    const int MaxFogLayers = 10;

    /// <summary>
    /// The cloud inside the atmosphere (Stardust/GasGiantFog): a stack of full-screen layers at increasing view depths, drawn far to near, each fogging
    /// what lies beyond it by the stretch of atmosphere in front of that depth; the last one fogs everything squeezed in from far away (suns,
    /// planets, other giants, the sky) by all the atmosphere on its line. See the shader. Only light things are skipped: deep down the layers beyond
    /// where the cloud is already opaque are not drawn.
    /// </summary>
    void DrawFog(Camera cam, Transform eye, GalacticPosition eyeAt, GasGiant g, int index)
    {
        if (fogLayers == null || fogLayers[0] == null || quad == null || index < 0) return;
        Double3 off = eyeAt - g.Centre;
        double r = off.Length;
        if (r < 1.0 || r >= g.AtmosphereRadius - 0.5) return;
        double altitude = r - g.Radius;
        float densCam = (float)GasGiantAtmosphere.Density(altitude);
        Look look = LookOf(g);

        block.Clear();
        block.SetVectorArray(BandColsId, look.Bands);
        block.SetVector(AxisId, look.Axis);
        SetShared(look, sunDirections[index], sunColours[index], sunKnown[index]);
        block.SetVector(ParamsId, new Vector4(g.BandCount, look.Seed, 0f, (float)g.Radius));
        block.SetVector(StormId, look.Storm);
        block.SetVector(StormColourId, look.StormColour);
        block.SetVector(EyeId, new Vector4((float)off.X, (float)off.Y, (float)off.Z, (float)g.AtmosphereRadius));
        Vector4 flash = Lightning(g, altitude);
        block.SetVector(FlashId, flash);

        float far = cam.farClipPlane;
        float finalDepth = far * 0.5f, nearClip = cam.nearClipPlane * 1.5f;
        float maxStart = densCam > 0.5f ? 7000f / densCam : float.MaxValue; // beyond this much sight line the cloud is already opaque
        var bounds = new Bounds(eye.position, Vector3.one * 100000f);
        Matrix4x4 at = Matrix4x4.TRS(eye.position, Quaternion.identity, Vector3.one);
        float prev = 0f;
        int slot = 0;
        for (int i = 0; i < LayerDepths.Length && slot < MaxFogLayers - 1; i++)
        {
            float d = LayerDepths[i];
            if (d >= finalDepth || prev > maxStart) break;
            if (d <= nearClip) continue;
            DrawFogLayer(cam, bounds, at, slot++, d, prev, d);
            prev = d;
        }
        // The last layer: everything this far out or further (stand-ins squeezed in from much further) gets all the atmosphere left on its line.
        DrawFogLayer(cam, bounds, at, slot, finalDepth, prev, 1e9f);
    }

    void DrawFogLayer(Camera cam, Bounds bounds, Matrix4x4 at, int slot, float depth, float start, float end)
    {
        Material m = fogLayers[slot];
        if (m == null) return;
        block.SetVector(LayerId, new Vector4(depth, start, end, 0f));
        var parameters = new RenderParams(m) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0, camera = cam, worldBounds = bounds };
        Graphics.RenderMesh(parameters, quad, 0, at);
    }

    /// <summary>The lightning flash now: xyz direction, w brightness. Flashes come at random in 1.7 second slots (deterministic in time and the giant), only
    /// deep below the cloud tops, each a quick flicker lasting about half a second.</summary>
    static Vector4 Lightning(GasGiant g, double altitude)
    {
        float deep = Mathf.Clamp01((float)(-altitude - 100.0) / 700f);
        if (deep <= 0f) return Vector4.zero;
        const double Slot = 1.7;
        double t = Time.timeAsDouble;
        long n = (long)System.Math.Floor(t / Slot);
        float chance = Hash01(n, g.ColourSeed, 1);
        if (chance > 0.4f) return Vector4.zero;
        double start = n * Slot + Hash01(n, g.ColourSeed, 2) * 1.0;
        float age = (float)(t - start);
        if (age < 0f || age > 0.6f) return Vector4.zero;
        float flicker = Mathf.Exp(-age * 6f) * (0.65f + 0.35f * Mathf.Sin(age * 70f));
        float az = Hash01(n, g.ColourSeed, 3) * 6.2831853f, el = Hash01(n, g.ColourSeed, 4) * 1.2f - 0.3f;
        var dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
        return new Vector4(dir.x, dir.y, dir.z, Mathf.Max(0f, flicker) * deep);
    }

    static float Hash01(long n, int seed, int salt)
    {
        ulong h = SeedHash.Hash(seed, 0x4C49474E, (int)(n & 0x7FFFFFFF) + salt * 7919); // "LIGN"
        return (float)SeedHash.Unit(h);
    }

    // ------------------------------------------------------------------ resources

    void EnsureResources()
    {
        if (sphere == null) sphere = MakeSphere(128, 64);
        if (ringMesh == null) ringMesh = MakeRing(96);
        if (quad == null) quad = MakeQuad();
        if (surfaceOut == null) { surfaceOut = MakeMaterial("GasGiant"); if (surfaceOut != null) surfaceOut.SetFloat(CullId, 2f); }
        if (surfaceIn == null) { surfaceIn = MakeMaterial("GasGiant"); if (surfaceIn != null) surfaceIn.SetFloat(CullId, 0f); }
        if (haze == null) haze = MakeMaterial("GasGiantHaze");
        if (ring == null) ring = MakeMaterial("GasGiantRing");
        if (fogLayers == null)
        {
            // One material per layer so each has its own render queue: far layers first, so the layers composite in the right order.
            fogLayers = new Material[MaxFogLayers];
            for (int i = 0; i < MaxFogLayers; i++)
            {
                fogLayers[i] = MakeMaterial("GasGiantFog");
                if (fogLayers[i] != null) fogLayers[i].renderQueue = 3100 + (MaxFogLayers - i);
            }
        }
    }

    /// <summary>A material for a shader in Resources/Shaders (so a player build includes it), with a Shader.Find fallback for the editor.</summary>
    static Material MakeMaterial(string name)
    {
        Shader shader = Resources.Load<Shader>("Shaders/" + name);
        if (shader == null) shader = Shader.Find("Stardust/" + name);
        if (shader == null) return null;
        return new Material(shader) { name = "Stardust/" + name, hideFlags = HideFlags.DontSave };
    }

    /// <summary>A unit sphere (so a vertex's position is its direction, which the shader uses), longitude by latitude.</summary>
    static Mesh MakeSphere(int segments, int rings)
    {
        var vertices = new Vector3[(segments + 1) * (rings + 1)];
        var triangles = new int[segments * rings * 6];
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.PI * r / rings;
            for (int s = 0; s <= segments; s++)
            {
                float theta = 2f * Mathf.PI * s / segments;
                vertices[r * (segments + 1) + s] = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
            }
        }
        int t = 0;
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = r * (segments + 1) + s, b = a + segments + 1;
                // Wound so the outside faces out (Cull Back).
                triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = b;
                triangles[t++] = a + 1; triangles[t++] = b + 1; triangles[t++] = b;
            }
        var mesh = new Mesh { name = "Gas giant sphere", hideFlags = HideFlags.DontSave };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.normals = vertices;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
        return mesh;
    }

    /// <summary>A flat annulus in the XZ plane in giant radii, uv.x 0 at the inner edge to 1 at the outer.</summary>
    static Mesh MakeRing(int segments)
    {
        var vertices = new Vector3[(segments + 1) * 2];
        var uvs = new Vector2[vertices.Length];
        var triangles = new int[segments * 6];
        for (int s = 0; s <= segments; s++)
        {
            float theta = 2f * Mathf.PI * s / segments;
            float c = Mathf.Cos(theta), n = Mathf.Sin(theta);
            vertices[s * 2] = new Vector3(c * RingInner, 0f, n * RingInner);
            vertices[s * 2 + 1] = new Vector3(c * RingOuter, 0f, n * RingOuter);
            uvs[s * 2] = new Vector2(0f, (float)s / segments);
            uvs[s * 2 + 1] = new Vector2(1f, (float)s / segments);
        }
        int t = 0;
        for (int s = 0; s < segments; s++)
        {
            int a = s * 2;
            triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = a + 2;
            triangles[t++] = a + 1; triangles[t++] = a + 3; triangles[t++] = a + 2;
        }
        var mesh = new Mesh { name = "Gas giant ring", hideFlags = HideFlags.DontSave };
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(RingOuter * 2.1f, 0.2f, RingOuter * 2.1f));
        return mesh;
    }

    /// <summary>A quad from -0.5 to 0.5 in XY, uv 0 to 1 (the fog shader stretches it over the screen).</summary>
    static Mesh MakeQuad()
    {
        var mesh = new Mesh { name = "Gas giant fog quad", hideFlags = HideFlags.DontSave };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
        return mesh;
    }
}
