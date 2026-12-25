using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A soft glowing frame that pulses round a piece of UI to draw the eye: the Make tab after an order, and the First Hour's guiding. It is a child
/// of the target reaching a little past its edges (a mask round the target clips that), takes no clicks, and goes by itself when its time is up
/// or the target is switched off or destroyed. Unscaled time.
/// </summary>
public static class UiPulse
{
    const string ChildName = "UiPulse glow";
    const float Reach = 10f, PulsesPerSecond = 1.3f, FadeSeconds = 0.35f;
    const int Size = 48, Border = 18;

    static Sprite sprite;

    /// <summary>Glows round Target in this colour for this long; calling it again starts it over. Nothing for a target that isn't showing.</summary>
    public static void Glow(RectTransform target, Color colour, float seconds)
    {
        if (target == null || !target.gameObject.activeInHierarchy || seconds <= 0f) return;
        Transform old = target.Find(ChildName);
        Frame frame = old != null ? old.GetComponent<Frame>() : null;
        if (frame == null || frame.Ending) frame = Make(target);
        frame.Restart(colour, seconds);
    }

    /// <summary>Keeps a glow going round Target for as long as this is called at least every half second or so; it goes by itself when the calls stop.</summary>
    public static void Keep(RectTransform target, Color colour)
    {
        const float hold = 0.7f;
        if (target == null || !target.gameObject.activeInHierarchy) return;
        Transform old = target.Find(ChildName);
        Frame frame = old != null ? old.GetComponent<Frame>() : null;
        if (frame == null || frame.Ending) { Make(target).Restart(colour, hold); return; }
        frame.Extend(colour, hold);
    }

    static Frame Make(RectTransform target)
    {
        RectTransform rt = Ui.Node(ChildName, target).Stretch(-Reach, -Reach, -Reach, -Reach);
        rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = FrameSprite();
        image.type = Image.Type.Sliced;
        image.fillCenter = false;
        image.raycastTarget = false;
        var frame = rt.gameObject.AddComponent<Frame>();
        frame.Image = image;
        return frame;
    }

    /// <summary>A rounded outline with light falling off both ways, made once: its line lies Reach units inside its edge, on the target's edge.</summary>
    static Sprite FrameSprite()
    {
        if (sprite != null) return sprite;
        const float corner = 6f, inward = 6f;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[Size * Size];
        float half = Size * 0.5f, box = half - Reach - corner;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // The signed distance to the rounded rectangle: above 0 outside it.
                float qx = Mathf.Abs(x + 0.5f - half) - box, qy = Mathf.Abs(y + 0.5f - half) - box;
                float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
                float d = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
                float fade = Mathf.Clamp01(1f - (d > 0f ? d / Reach : -d / inward));
                float alpha = Mathf.Abs(d) <= 1.2f ? 1f : fade * fade * 0.8f;
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        sprite = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(Border, Border, Border, Border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    sealed class Frame : MonoBehaviour
    {
        public Image Image;
        /// <summary>It is on its way out (destroyed at the end of the frame): don't use it again.</summary>
        public bool Ending { get; private set; }
        float from, until;

        public void Restart(Color colour, float seconds)
        {
            Image.color = colour;
            from = Time.unscaledTime;
            until = from + seconds;
            Update();
        }

        public void Extend(Color colour, float seconds)
        {
            Image.color = colour;
            until = Mathf.Max(until, Time.unscaledTime + seconds);
        }

        void Update()
        {
            if (Ending) return;
            float now = Time.unscaledTime, left = until - now;
            if (left <= 0f) { End(); return; }
            // Bright at the start, then breathing; the renderer's alpha, so the canvas isn't rebuilt each frame.
            float wave = 0.5f + 0.5f * Mathf.Cos((now - from) * PulsesPerSecond * 2f * Mathf.PI);
            Image.canvasRenderer.SetAlpha((0.35f + 0.65f * wave) * Mathf.Clamp01(left / FadeSeconds));
        }

        void OnDisable() => End();

        void End()
        {
            if (Ending) return;
            Ending = true;
            Destroy(gameObject);
        }
    }
}
