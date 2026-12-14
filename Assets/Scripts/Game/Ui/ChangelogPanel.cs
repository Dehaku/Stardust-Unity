using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// F1: a small window with the game's version (Player Settings' version, Application.version) and the changelog, newest version first, each with a
/// line per change (Resources/Changelog.txt, read by Changelog.Parse). It scrolls; F1 or its X closes it. It makes itself when a scene loads, so no
/// scene has to hold it. While the pointer is over it the game's actions are off (ShipControls.OverlayBlock), so the wheel scrolls the list instead of
/// zooming the camera. F1 does nothing while a text field has focus.
/// </summary>
public class ChangelogPanel : MonoBehaviour
{
    const float Width = 640f, Height = 700f, Bar = 58f;

    GameObject root;
    RectTransform panel;
    bool open;

    public bool IsOpen => open;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<ChangelogPanel>() != null) return;
        var go = new GameObject("Changelog");
        DontDestroyOnLoad(go);
        go.AddComponent<ChangelogPanel>();
    }

    void Awake() => Build();

    void OnDisable() => ShipControls.OverlayBlock = false;

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        root = new GameObject("Changelog Window", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30; // above the Fleet menu (20)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Changelog", root.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, Height);
        Ui.WindowBack(panel);

        RectTransform bar = Ui.Node("Title bar", panel).TopBand(0f, 0f, 0f, Bar);
        TMP_Text title = Ui.Label(bar, "STARDUST", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 10f;
        title.rectTransform.TopLeft(28f, 0f, 150f, Bar);
        TMP_Text version = Ui.Label(bar, "v" + Application.version + Ui.Colored("   CHANGELOG", ColorUtility.ToHtmlStringRGB(Ui.Dim)), 20f, Ui.Text, UiWeight.SemiBold);
        version.rectTransform.TopLeft(176f, 0f, 360f, Bar);
        Button close = Ui.Button(bar, "", UiButton.Ghost, () => SetOpen(false));
        ((RectTransform)close.transform).TopRight(14f, 11f, 36f, 36f);
        Sprite x = UiSkin.Active != null ? UiSkin.Active.iconClose : null;
        if (x != null)
        {
            RectTransform icon = Ui.Node("Icon", close.transform);
            icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 0.5f);
            icon.sizeDelta = new Vector2(18f, 18f);
            var image = icon.gameObject.AddComponent<Image>();
            image.sprite = x; image.color = Ui.Dim; image.preserveAspect = true; image.raycastTarget = false;
        }
        else Ui.Label(close.transform, "X", 18f, Ui.Dim, UiWeight.Bold, TextAlignmentOptions.Midline).rectTransform.Stretch();
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(14f, 14f, Bar, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.8f));

        RectTransform list = Ui.Scroll(Ui.Node("List", panel).Stretch(24f, Bar + 14f, 12f, 44f), 18f);
        TextAsset file = Resources.Load<TextAsset>("Changelog");
        var entries = Changelog.Parse(file != null ? file.text : "");
        string dim = ColorUtility.ToHtmlStringRGB(Ui.Dim), accent = ColorUtility.ToHtmlStringRGB(Ui.Accent);
        foreach (ChangelogEntry e in entries)
        {
            var text = new System.Text.StringBuilder();
            text.Append("<size=22><b>").Append(e.Version).Append("</b></size>");
            if (e.Date.Length > 0) text.Append("   ").Append(Ui.Colored(Changelog.DateLabel(e.Date), dim));
            if (e.Version == Application.version) text.Append("   ").Append(Ui.Colored("this version", accent));
            foreach (string change in e.Changes) text.Append("\n  <color=#").Append(accent).Append(">•</color><indent=1.3em>").Append(change).Append("</indent>"); // wrapped lines line up under the text
            TMP_Text block = Ui.Para(list, text.ToString(), 18f, Ui.Text);
            block.overflowMode = TextOverflowModes.Overflow;
            block.lineSpacing = 8f;
        }
        if (entries.Count == 0) Ui.Note(list, "No changelog found.");
        Ui.Label(panel, "F1 closes", 15f, Ui.Faint).rectTransform.BottomBand(28f, 28f, 12f, 24f);

        panel.gameObject.SetActive(false);
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f1Key.wasPressedThisFrame && !IsTyping()) SetOpen(!open);
        Mouse mouse = Mouse.current;
        ShipControls.OverlayBlock = open && mouse != null && RectTransformUtility.RectangleContainsScreenPoint(panel, mouse.position.ReadValue(), null);
    }

    public void SetOpen(bool on)
    {
        open = on;
        panel.gameObject.SetActive(on);
        if (!on) ShipControls.OverlayBlock = false;
    }

    static bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }
}
