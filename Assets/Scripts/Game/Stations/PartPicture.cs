using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// A still picture of a ship part at a tier, for a window: the part's own look (its PartView prefab) is made far below the world, drawn once into a small
/// texture by a camera that is never switched on, and removed again, all within one call. So nothing of it is ever in the game's own picture: the model is
/// off before the frame is drawn, it is on a layer of its own, its colliders are off, and its two lights only shine during that call (the star's light is
/// off meanwhile, so every picture is lit the same). Free gives the texture back.
/// </summary>
public sealed class PartPicture
{
    /// <summary>A layer nothing else uses (the map has 31).</summary>
    public const int Layer = 30;
    const int Pixels = 320;
    const float FieldOfView = 25f, Margin = 1.08f;
    static readonly Vector3 Stage = new Vector3(0f, -5000f, 0f);

    readonly Transform parent;
    Camera camera;
    Light key, fill;
    RenderTexture texture;

    public PartPicture(Transform parent) => this.parent = parent;

    /// <summary>The picture is there (a lost graphics device can take it away).</summary>
    public bool Ready => texture != null && texture.IsCreated();

    /// <summary>Draws the part and returns the picture; null when it has no look. The same texture is used again for every part.</summary>
    public Texture Draw(PartView prefab, int tier)
    {
        if (prefab == null) return null;
        Prepare();
        PartView view = Object.Instantiate(prefab, Stage, Quaternion.identity);
        try
        {
            view.name = "Part picture";
            view.Part = null;
            view.SetCollidersEnabled(false);
            view.SetTier(tier);
            foreach (Transform t in view.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            if (!Frame(view)) return null;
            Render();
        }
        finally
        {
            view.gameObject.SetActive(false); // Destroy waits for the end of the frame's scripts
            Object.Destroy(view.gameObject);
        }
        return texture;
    }

    /// <summary>Gives the texture's memory back.</summary>
    public void Free()
    {
        if (texture == null) return;
        texture.Release();
        Object.Destroy(texture);
        texture = null;
    }

    void Prepare()
    {
        if (camera == null)
        {
            var go = new GameObject("Part picture camera") { layer = Layer }; // off the default layer: PictureEffects leaves it out
            go.transform.SetParent(parent, false);
            camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Ui.FieldColor;
            camera.cullingMask = 1 << Layer;
            camera.fieldOfView = FieldOfView;
            camera.aspect = 1f;
            camera.allowHDR = false;
            camera.useOcclusionCulling = false;
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            key = MakeLight("Key", new Vector3(35f, 35f, 0f), new Color(1f, 0.97f, 0.92f), 1.6f);
            fill = MakeLight("Fill", new Vector3(-10f, -60f, 0f), new Color(0.6f, 0.8f, 1f), 0.6f);
        }
        if (texture == null)
            texture = new RenderTexture(Pixels, Pixels, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Part picture", antiAliasing = 4, hideFlags = HideFlags.DontSave };
        if (!texture.IsCreated()) texture.Create();
    }

    /// <summary>A light that turns with the camera, off until the picture is drawn.</summary>
    Light MakeLight(string name, Vector3 angles, Color color, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(camera.transform, false);
        go.transform.localRotation = Quaternion.Euler(angles);
        var light = go.AddComponent<Light>();
        light.enabled = false;
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        light.cullingMask = 1 << Layer;
        return light;
    }

    /// <summary>Puts the camera where the whole part fills the picture, whatever its size. False when nothing of it is drawn.</summary>
    bool Frame(PartView view)
    {
        PartDef def = PartDef.Of(view.Kind);
        bool any = false;
        Bounds b = default;
        foreach (Renderer r in view.GetComponentsInChildren<Renderer>())
        {
            if (view.Kind == PartKind.Grinder && view.transform.InverseTransformPoint(r.bounds.center).z > def.Size.Z * 0.5f) { r.enabled = false; continue; } // the box that marks its harvest zone
            if (!r.enabled) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        if (!any) return false;

        // From the front, a little above and to the side; a thruster from behind, where its nozzle is.
        bool behind = def.Thrust > 0f && !def.Omni;
        Vector3 toCamera = new Vector3(behind ? -0.75f : 0.75f, 0.55f, behind ? -1f : 1f).normalized;
        Quaternion look = Quaternion.LookRotation(-toCamera, Vector3.up), back = Quaternion.Inverse(look);
        float tan = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad), distance = 0f;
        Vector3 e = b.extents;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = back * new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
            distance = Mathf.Max(distance, Mathf.Max(Mathf.Abs(c.x), Mathf.Abs(c.y)) * Margin / tan - c.z);
        }
        float radius = e.magnitude;
        camera.transform.SetPositionAndRotation(b.center + toCamera * distance, look);
        camera.nearClipPlane = Mathf.Max(0.02f, distance - radius * 1.1f);
        camera.farClipPlane = distance + radius * 1.1f;
        return true;
    }

    /// <summary>Draws the camera once into the texture, with only its own lights on.</summary>
    void Render()
    {
        var request = new RenderPipeline.StandardRequest { destination = texture };
        if (!RenderPipeline.SupportsRenderRequest(camera, request)) return;
        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        var off = new bool[lights.Length];
        for (int i = 0; i < lights.Length; i++)
            if (lights[i].enabled && lights[i].type == LightType.Directional) { off[i] = true; lights[i].enabled = false; }
#if UNITY_EDITOR
        bool async = UnityEditor.ShaderUtil.allowAsyncCompilation; // else a shader still compiling would be drawn plain cyan, and stay so
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        key.enabled = fill.enabled = true;
        try { RenderPipeline.SubmitRenderRequest(camera, request); }
        finally
        {
            key.enabled = fill.enabled = false;
            for (int i = 0; i < lights.Length; i++) if (off[i]) lights[i].enabled = true;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = async;
#endif
        }
    }
}
