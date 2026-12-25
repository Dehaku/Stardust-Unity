using System.Collections.Generic;
using MoreMountains.Feedbacks;
using MoreMountains.Tools;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The moving parts behind Juice: size springs (Feel's MMSpringFloat) on UI and other transforms, the glow round the screen's edge, flashes and confetti.
/// A spring's size is put on last thing in the frame and taken off again at the start of the next (as CameraShake does), so whatever else sets a scale,
/// HudArranger for one, never sees it. All of it runs on unscaled time and costs nothing while nothing moves.
/// </summary>
[DefaultExecutionOrder(9500)]
public sealed class JuiceRig : MonoBehaviour
{
    sealed class Size
    {
        public Transform Target;
        public readonly MMSpringFloat Spring = new MMSpringFloat();
        public float Applied = 1f;
    }

    readonly List<Size> sizes = new List<Size>();
    readonly Stack<Size> spare = new Stack<Size>();

    Size Of(Transform t, float frequency, float damping)
    {
        Size s = null;
        for (int i = 0; i < sizes.Count; i++) if (sizes[i].Target == t) { s = sizes[i]; break; }
        if (s == null)
        {
            s = spare.Count > 0 ? spare.Pop() : new Size();
            s.Target = t;
            s.Applied = 1f;
            s.Spring.MoveToInstant(0f);
            sizes.Add(s);
        }
        s.Spring.Frequency = frequency;
        s.Spring.Damping = damping;
        return s;
    }

    public void Punch(Transform t, float amount, float frequency, float damping)
    {
        Size s = Of(t, frequency, damping);
        // Many at once must not blow it up: a new punch replaces what is left of one the same way.
        float speed = JuiceMath.BumpFor(amount, frequency);
        if (Mathf.Abs(s.Spring.Velocity) < Mathf.Abs(speed)) s.Spring.Velocity = speed;
    }

    public void PopIn(Transform t, float from)
    {
        Size s = Of(t, 3.2f, 0.55f);
        s.Spring.MoveToInstant(from);
        s.Spring.MoveTo(0f);
    }

    public void Rest(Transform t, float scale)
    {
        bool moving = false;
        for (int i = 0; i < sizes.Count && !moving; i++) moving = sizes[i].Target == t;
        if (!moving && Mathf.Approximately(scale, 1f)) return;
        Of(t, 5f, 0.45f).Spring.MoveTo(scale - 1f);
    }

    void Update()
    {
        for (int i = sizes.Count - 1; i >= 0; i--)
        {
            Size s = sizes[i];
            if (s.Target == null) { Drop(i); continue; }
            if (s.Applied != 1f) s.Target.localScale /= s.Applied;
            s.Applied = 1f;
        }
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        for (int i = sizes.Count - 1; i >= 0; i--)
        {
            Size s = sizes[i];
            if (s.Target == null || !s.Target.gameObject.activeInHierarchy) { Drop(i); continue; }
            s.Spring.UpdateSpringValue(dt);
            float v = s.Spring.CurrentValue;
            if (Mathf.Abs(v - s.Spring.TargetValue) < 0.0004f && Mathf.Abs(s.Spring.Velocity) < 0.01f)
            {
                if (s.Spring.TargetValue == 0f) { Drop(i); continue; }
                v = s.Spring.TargetValue;
            }
            s.Applied = Mathf.Clamp(1f + v, 0.5f, 1.6f);
            s.Target.localScale *= s.Applied;
        }
        Screen(dt);
        FlyConfetti(dt);
    }

    void Drop(int i)
    {
        Size s = sizes[i];
        sizes.RemoveAt(i);
        s.Target = null;
        spare.Push(s);
    }

    // ------------------------------------------------------------------ the screen's edge and flashes

    Canvas canvas;
    Image edge, flash;
    Color edgeColour, flashColour;
    float edgeStrength, edgeSeconds, edgeAge = 99f, flashStrength, flashSeconds, flashAge = 99f;
    int pulsesLeft, flickersLeft;

    public void Edge(Color colour, float strength, float seconds)
    {
        // A weak glow never hides a strong one still showing.
        if (edgeAge < edgeSeconds && EdgeLevel > strength) return;
        edgeColour = colour; edgeStrength = strength; edgeSeconds = Mathf.Max(0.1f, seconds); edgeAge = 0f; pulsesLeft = 0;
    }

    public void Pulse(Color colour, float strength, float seconds, int times) { Edge(colour, strength, seconds); if (edgeAge == 0f) pulsesLeft = times - 1; }

    public void Flash(Color colour, float strength, float seconds)
    {
        flashColour = colour; flashStrength = strength; flashSeconds = Mathf.Max(0.05f, seconds); flashAge = 0f; flickersLeft = 0;
    }

    /// <summary>A flash that comes twice, the second time weaker: lightning.</summary>
    public void Flicker(Color colour, float strength) { Flash(colour, strength, 0.16f); flickersLeft = 1; }

    /// <summary>Quickly up, slowly down.</summary>
    static float Swell(float age, float seconds)
    {
        float t = Mathf.Clamp01(age / seconds);
        const float Rise = 0.12f;
        return t < Rise ? MMTween.Evaluate(t / Rise, MMTween.MMTweenCurve.EaseOutQuadratic) : 1f - MMTween.Evaluate((t - Rise) / (1f - Rise), MMTween.MMTweenCurve.EaseOutQuadratic);
    }

    float EdgeLevel => edgeStrength * Swell(edgeAge, edgeSeconds);

    void Screen(float dt)
    {
        bool any = edgeAge < edgeSeconds || flashAge < flashSeconds;
        if (!any)
        {
            if (pulsesLeft > 0) { pulsesLeft--; edgeAge = 0f; }
            else if (flickersLeft > 0) { flickersLeft--; flashAge = 0f; flashStrength *= 0.6f; flashSeconds *= 2.5f; }
            else { if (edge != null && edge.enabled) edge.enabled = false; if (flash != null && flash.enabled) flash.enabled = false; return; }
        }
        if (canvas == null) MakeCanvas();
        Show(edge, edgeColour, edgeAge < edgeSeconds ? EdgeLevel * 0.7f : 0f);
        Show(flash, flashColour, flashAge < flashSeconds ? flashStrength * Swell(flashAge, flashSeconds) : 0f);
        edgeAge += dt;
        flashAge += dt;
        if (edgeAge >= edgeSeconds && pulsesLeft > 0) { pulsesLeft--; edgeAge = 0f; }
        if (flashAge >= flashSeconds && flickersLeft > 0) { flickersLeft--; flashAge = 0f; flashStrength *= 0.6f; flashSeconds *= 2.5f; }
    }

    static void Show(Image image, Color colour, float alpha)
    {
        bool on = alpha > 0.003f;
        if (image.enabled != on) image.enabled = on;
        if (on) image.color = new Color(colour.r, colour.g, colour.b, alpha);
    }

    /// <summary>Under the HUD (10) so its numbers stay readable, over the world. The map hides it with the other overlay canvases.</summary>
    void MakeCanvas()
    {
        var go = new GameObject("Screen glow", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9;
        flash = Full("Flash", go.transform);
        edge = Full("Edge", go.transform);
        edge.sprite = EdgeSprite();
    }

    static Image Full(string name, Transform parent)
    {
        RectTransform rt = Ui.Node(name, parent);
        rt.Stretch();
        Image image = rt.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    static Sprite edgeSprite;

    static Sprite EdgeSprite()
    {
        if (edgeSprite != null) return edgeSprite;
        const int N = 128;
        var pixels = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 4f) + Mathf.Pow(Mathf.Abs(v), 4f), 0.25f); // a rounded square, to follow the screen
                float a = Mathf.InverseLerp(0.72f, 1.12f, d);
                pixels[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(a * a * 1.3f)));
            }
        var texture = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "Screen edge", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        edgeSprite = Sprite.Create(texture, new Rect(0f, 0f, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        edgeSprite.hideFlags = HideFlags.HideAndDontSave;
        return edgeSprite;
    }

    // ------------------------------------------------------------------ confetti

    const int MostConfetti = 110;

    struct Bit { public RectTransform Rect; public Image Image; public Vector2 Velocity; public float Spin, Age, Life; }

    readonly List<Bit> bits = new List<Bit>();
    readonly Stack<Bit> spareBits = new Stack<Bit>();
    RectTransform confettiRoot;

    /// <summary>Small squares thrown up from the toast, turning as they fall.</summary>
    public void Confetti(int count, Color colour, float reach)
    {
        if (confettiRoot == null)
        {
            var go = new GameObject("Confetti", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            Canvas c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 11;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            confettiRoot = (RectTransform)go.transform;
        }
        bool below = HudStrip.AtBottom;
        for (int i = 0; i < count && bits.Count < MostConfetti; i++)
        {
            Bit b;
            if (spareBits.Count > 0) { b = spareBits.Pop(); b.Rect.gameObject.SetActive(true); }
            else
            {
                b = new Bit { Rect = Ui.Node("Bit", confettiRoot) };
                b.Image = Ui.Flat(b.Rect, Color.white);
            }
            b.Rect.anchorMin = b.Rect.anchorMax = new Vector2(0.5f, below ? 0f : 1f);
            b.Rect.anchoredPosition = new Vector2(Random.Range(-230f, 230f), below ? 100f : -100f);
            b.Rect.sizeDelta = new Vector2(Random.Range(5f, 10f), Random.Range(5f, 13f));
            float up = Random.Range(380f, 860f) * reach;
            b.Velocity = new Vector2(Random.Range(-420f, 420f) * reach, below ? up : up * 0.2f);
            b.Spin = Random.Range(-620f, 620f);
            b.Age = 0f;
            b.Life = Random.Range(0.9f, 1.7f);
            b.Image.color = Random.value < 0.3f ? Color.white : Color.Lerp(colour, Random.value < 0.5f ? Ui.Gold : Ui.Accent, Random.Range(0f, 0.6f));
            bits.Add(b);
        }
    }

    void FlyConfetti(float dt)
    {
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            Bit b = bits[i];
            b.Age += dt;
            if (b.Age >= b.Life) { b.Rect.gameObject.SetActive(false); bits.RemoveAt(i); spareBits.Push(b); continue; }
            b.Velocity.y -= 1150f * dt;
            b.Velocity *= Mathf.Exp(-0.9f * dt);
            b.Rect.anchoredPosition += b.Velocity * dt;
            b.Rect.localRotation = Quaternion.Euler(b.Age * b.Spin * 0.7f, 0f, b.Age * b.Spin);
            Color c = b.Image.color;
            c.a = Mathf.Clamp01((b.Life - b.Age) / 0.4f);
            b.Image.color = c;
            bits[i] = b;
        }
    }
}

/// <summary>Numbers shared by the springs.</summary>
public static class JuiceMath
{
    /// <summary>The push that makes a spring of this frequency swing out by about Amount at its first peak.</summary>
    public static float BumpFor(float amount, float frequency) => amount * 2f * Mathf.PI * frequency * 1.5f;
}
