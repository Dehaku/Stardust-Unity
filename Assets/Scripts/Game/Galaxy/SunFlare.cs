using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// SunView's lens flare, drawn by hand: a glare on the nearest star and a line of ghosts through the middle of the screen, from the CC0
/// textures in Resources/Sun. URP's own flare (LensFlareComponentSRP) only runs inside the post-processing pass, and switching that on for
/// the game's camera also applies the default volume profile, which changes the look of the whole game, so this is separate.
/// Every quad lies on one plane facing the camera at the depth just in front of the star's sphere, depth tested, so anything nearer than
/// the star (a ship, a planet) hides the flare where it covers it, and it fades when the star leaves the screen. Nothing is kept between frames.
/// </summary>
public sealed partial class SunView
{
    struct FlareElement
    {
        public string Texture;
        /// <summary>Where on the line from the star through the screen's centre: 0 at the star, 1 at the centre, 2 opposite the star.</summary>
        public float Along;
        /// <summary>Size, in screen heights (the glare ones also grow with the star's size in the sky).</summary>
        public float Size;
        public float Alpha;
        public bool Glare;
        public FlareElement(string texture, float along, float size, float alpha, bool glare = false) { Texture = texture; Along = along; Size = size; Alpha = alpha; Glare = glare; }
    }

    static readonly FlareElement[] FlareElements =
    {
        new FlareElement("Flare_aura", 0f, 0.55f, 0.10f, true),
        new FlareElement("Flare_nova", 0f, 0.30f, 0.12f, true),
        new FlareElement("Flare_star", 0f, 0.85f, 0.10f, true),
        new FlareElement("Flare_x0", 0.55f, 0.08f, 0.40f),
        new FlareElement("Flare_x2", 0.85f, 0.05f, 0.40f),
        new FlareElement("Flare_ring", 1.35f, 0.18f, 0.22f),
        new FlareElement("Flare_x4", 1.7f, 0.07f, 0.35f),
        new FlareElement("Flare_iris", 2.1f, 0.14f, 0.20f),
    };

    static readonly int MainTexId = Shader.PropertyToID("_MainTex");

    Material flareMaterial;
    Texture2D[] flareTextures;
    bool flareLoaded;

    void LoadFlare()
    {
        flareLoaded = true;
        flareMaterial = LoadMaterial("Sun/SunFlare", "Stardust/SunFlare");
        flareTextures = new Texture2D[FlareElements.Length];
        for (int i = 0; i < FlareElements.Length; i++) flareTextures[i] = Resources.Load<Texture2D>("Sun/" + FlareElements[i].Texture);
    }

    /// <summary>Draws the flare for a star whose (pulled in) centre is at `at` with drawn radius `size`.</summary>
    void DrawFlare(Camera cam, Star star, Vector3 at, float size)
    {
        if (!flareLoaded) LoadFlare();
        if (flareMaterial == null || quad == null || block == null) return;
        Transform eye = cam.transform;
        float depth = Vector3.Dot(at - eye.position, eye.forward); // distance along the view axis
        float front = depth - size * 1.1f;                          // just in front of the sphere
        if (front < cam.nearClipPlane * 4f) return;
        Vector3 viewport = cam.WorldToViewportPoint(at);
        if (viewport.z <= 0f) return;
        Vector2 offset = new Vector2(viewport.x - 0.5f, viewport.y - 0.5f);
        // Fades away as the star leaves the screen, a little beyond its edge.
        float onScreen = 1f - Mathf.Clamp01((Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y)) - 0.45f) / 0.35f);
        if (onScreen <= 0f) return;

        float halfHeight = front * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad); // world half height of the plane at that depth
        float sunSky = size / Mathf.Max(depth, 1f) / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad); // the star's radius in half screen heights
        StarKindDef def = star.Def;
        Color tint = Color.Lerp(Color.white, new Color(def.R, def.G, def.B), 0.7f);
        Vector2 sun = new Vector2(viewport.x, viewport.y);
        Vector2 centre = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < FlareElements.Length; i++)
        {
            FlareElement e = FlareElements[i];
            Texture2D texture = flareTextures[i];
            if (texture == null) continue;
            Vector2 at2 = sun + (centre - sun) * e.Along;
            float screenSize = e.Glare ? Mathf.Max(e.Size, sunSky * e.Size * 5f) : e.Size;
            float world = screenSize * halfHeight * 2f;
            // Ghosts are brightest with the star near the middle of the screen.
            float alpha = e.Alpha * onScreen * (e.Glare ? 1f : Mathf.Clamp01(1.2f - offset.magnitude * 1.4f));
            if (alpha <= 0.001f) continue;
            Vector3 position = cam.ViewportToWorldPoint(new Vector3(at2.x, at2.y, front));
            block.Clear();
            block.SetTexture(MainTexId, texture);
            block.SetColor(ColorId, new Color(tint.r, tint.g, tint.b, alpha));
            var parameters = new RenderParams(flareMaterial) { matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0 };
            Graphics.RenderMesh(parameters, quad, 0, Matrix4x4.TRS(position, eye.rotation, new Vector3(world, world, 1f)));
        }
    }
}
