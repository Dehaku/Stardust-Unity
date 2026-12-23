using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A warning in the middle of the screen, above everything (build menu and windows included), for a step that needs a second press to
/// confirm: losing a part, resetting the ship. It shows for a few seconds and fades; it never takes a click. It makes itself the first time
/// it is shown.
/// </summary>
public sealed class CenterWarning : MonoBehaviour
{
    const float Width = 720f;
    const float Pad = 22f;

    static CenterWarning instance;
    RectTransform panel;
    CanvasGroup group;
    TMP_Text title, body;
    float until;

    /// <summary>Shows Heading and Text for Seconds, replacing any warning showing now.</summary>
    public static void Show(string heading, string text, float seconds)
    {
        MessageLog.Add(heading + ": " + text, MessageKind.Warning);
        if (instance == null)
        {
            var go = new GameObject("Center warning");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CenterWarning>();
        }
        instance.Set(heading, text, seconds);
    }

    /// <summary>Takes the warning away now (the step was confirmed or no longer applies).</summary>
    public static void Hide()
    {
        if (instance != null) instance.until = 0f;
    }

    void Awake()
    {
        var root = new GameObject("Center Warning Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40; // above the changelog (30) and the Fleet menu (20)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Warning", root.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = new Vector2(0f, 150f); // above the ship, below the top of the screen
        Ui.WindowBack(panel);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        RectTransform stripe = Ui.Node("Stripe", panel);
        stripe.anchorMin = new Vector2(0f, 0f); stripe.anchorMax = new Vector2(0f, 1f); stripe.pivot = new Vector2(0f, 0.5f);
        stripe.offsetMin = new Vector2(8f, 10f); stripe.offsetMax = new Vector2(12f, -10f); // inside the frame
        Ui.Flat(stripe, Ui.Amber);

        title = Ui.Label(panel, "", 18f, Ui.Amber, UiWeight.Bold);
        title.rectTransform.anchorMin = new Vector2(0f, 1f); title.rectTransform.anchorMax = new Vector2(1f, 1f); title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.rectTransform.offsetMin = new Vector2(Pad + 6f, -Pad - 26f); title.rectTransform.offsetMax = new Vector2(-Pad, -Pad);
        body = Ui.Para(panel, "", 21f, Ui.Text);
        body.overflowMode = TextOverflowModes.Overflow;
        body.rectTransform.anchorMin = new Vector2(0f, 1f); body.rectTransform.anchorMax = new Vector2(1f, 1f); body.rectTransform.pivot = new Vector2(0.5f, 1f);
        panel.gameObject.SetActive(false);
    }

    void Set(string heading, string text, float seconds)
    {
        title.text = heading.ToUpperInvariant();
        body.text = text;
        float bodyHeight = body.GetPreferredValues(text, Width - 2f * Pad - 6f, 0f).y;
        body.rectTransform.offsetMin = new Vector2(Pad + 6f, -Pad - 34f - bodyHeight);
        body.rectTransform.offsetMax = new Vector2(-Pad, -Pad - 34f);
        panel.sizeDelta = new Vector2(Width, 2f * Pad + 34f + bodyHeight);
        until = Time.unscaledTime + seconds;
        group.alpha = 1f;
        panel.gameObject.SetActive(true);
    }

    void Update()
    {
        if (!panel.gameObject.activeSelf) return;
        float left = until - Time.unscaledTime;
        if (left <= 0f) { panel.gameObject.SetActive(false); return; }
        group.alpha = Mathf.Clamp01(left / 0.35f);
    }
}
