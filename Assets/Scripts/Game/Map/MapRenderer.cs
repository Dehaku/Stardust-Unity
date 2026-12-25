using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The region map's eye and its two materials: a camera of its own that renders only the map layer (a clear dark sky, no depth to speak of), and the
/// sprite and line materials (Resources/Map/MapSprite and MapLine, so a player build keeps the shaders; Shader.Find as a fallback). Everything
/// is drawn in MAP SPACE (1 unit = 1 km, the map centre at (0,0,0)) with explicit matrices, and the camera's pose is set from the map state every
/// frame, so a floating-origin shift (which moves every root object) changes nothing here.
/// </summary>
public sealed class MapRenderer
{
    /// <summary>The layer the map's meshes are drawn on (an unused one; only the map camera sees it).</summary>
    public const int Layer = 31;
    public const float FieldOfView = 50f;
    public static readonly Color Sky = new Color(0.012f, 0.02f, 0.034f, 1f);

    public Camera Camera { get; private set; }
    GameObject cameraObject;
    Material sprite, line;

    public MapRenderer(Transform parent)
    {
        cameraObject = new GameObject("Map Camera") { layer = Layer }; // off the default layer: PictureEffects leaves it out
        cameraObject.transform.SetParent(parent, false);
        Camera = cameraObject.AddComponent<Camera>();
        Camera.clearFlags = CameraClearFlags.SolidColor;
        Camera.backgroundColor = Sky;
        Camera.cullingMask = 1 << Layer;
        Camera.depth = 100f;
        Camera.fieldOfView = FieldOfView;
        Camera.nearClipPlane = 0.02f;
        Camera.farClipPlane = 20000f;
        Camera.allowHDR = false;
        Camera.allowMSAA = false;
        Camera.useOcclusionCulling = false;
        Camera.enabled = false;
    }

    public bool Enabled { get => Camera != null && Camera.enabled; set { if (Camera != null) Camera.enabled = value; } }

    /// <summary>Puts the camera where the map says (map space, so near Unity's origin however far the map is from the ship).</summary>
    public void SetPose(Vector3 eye, Vector3 forward, Vector3 up)
    {
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
        Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(forward, up));
    }

    Material Load(ref Material material, string resource, string shaderName)
    {
        if (material != null) return material;
        material = Resources.Load<Material>(resource);
        if (material != null) return material;
        Shader shader = Shader.Find(shaderName);
        if (shader != null) material = new Material(shader) { name = shaderName, hideFlags = HideFlags.DontSave };
        return material;
    }

    /// <summary>Draws a batch with its matrix (a translation from map space).</summary>
    public void Draw(MapBatch batch, bool sprites, Matrix4x4 matrix)
    {
        if (batch == null || !batch.HasMesh) return;
        Material material = sprites ? Load(ref sprite, "Map/MapSprite", "Stardust/MapSprite") : Load(ref line, "Map/MapLine", "Stardust/MapLine");
        if (material == null) return;
        var parameters = new RenderParams(material)
        {
            camera = Camera,
            layer = Layer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            worldBounds = new Bounds(Vector3.zero, Vector3.one * 200000f),
        };
        Graphics.RenderMesh(parameters, batch.Mesh, 0, matrix);
    }

    public void Destroy()
    {
        if (cameraObject != null) Object.Destroy(cameraObject);
        if (sprite != null && sprite.hideFlags == HideFlags.DontSave) Object.Destroy(sprite);
        if (line != null && line.hideFlags == HideFlags.DontSave) Object.Destroy(line);
    }
}
