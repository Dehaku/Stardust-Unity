using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A small modal window in the game's look: a title, a few lines, optionally a text field, and Cancel / OK buttons. Everything behind it stops
/// taking clicks while it is up. Used for the real confirms: delete a profile, rename one, erase a game.
/// </summary>
public sealed class ConfirmDialog : MonoBehaviour
{
    const float Width = 640f;

    /// <summary>A dialog is up (the game's keys should stay off while it is).</summary>
    public static bool IsOpen { get; private set; }
    static int closedFrame = -1;
    /// <summary>A dialog is up, or closed this frame: this frame's Escape (or Enter) was for it.</summary>
    public static bool UsesEscape => IsOpen || closedFrame == Time.frameCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; closedFrame = -1; }

    TMP_InputField field;
    Action<string> accepted;
    bool done;

    /// <summary>Asks a yes / no question. Yes runs OnYes. The yes button is styled as a warning when Danger is set.</summary>
    public static void Confirm(string title, string body, string yes, Action onYes, bool danger = true) =>
        Open(title, body, null, yes, danger, _ => onYes?.Invoke(), false);

    /// <summary>Asks for a line of text (Initial is filled in); OK hands it to OnOk.</summary>
    public static void Prompt(string title, string body, string initial, string ok, Action<string> onOk) =>
        Open(title, body, initial, ok, false, onOk, true);

    static void Open(string title, string body, string initial, string yes, bool danger, Action<string> accept, bool input)
    {
        var go = new GameObject("Confirm dialog");
        var d = go.AddComponent<ConfirmDialog>();
        d.accepted = accept;
        d.Build(title, body, initial, yes, danger, input);
        IsOpen = true;
        ShipControls.DialogBlock = true;
    }

    void Update()
    {
        if (!done && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
    }

    void Build(string title, string body, string initial, string yes, bool danger, bool input)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 80;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        RectTransform root = (RectTransform)transform;

        Ui.Flat(Ui.Node("Dim", root), new Color(0f, 0f, 0f, 0.62f), true);

        float height = input ? 300f : 250f;
        RectTransform panel = Ui.Node("Panel", root);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, height);
        Ui.MakeWindow(panel, "Confirm", 62f);

        TMP_Text t = Ui.Label(panel, title.ToUpperInvariant(), 22f, danger ? Ui.Amber : Ui.Accent, UiWeight.Bold);
        t.characterSpacing = 6f;
        t.rectTransform.TopBand(28f, 28f, 20f, 36f);
        Ui.Flat(Ui.Node("Line", panel).TopBand(20f, 20f, 62f, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.6f));
        TMP_Text text = Ui.Para(panel, body, 19f, Ui.Text);
        text.rectTransform.TopBand(28f, 28f, 76f, input ? 76f : 100f);

        if (input)
        {
            field = Ui.Field(panel, "Name", TMP_InputField.ContentType.Standard, 22f);
            field.characterLimit = 32;
            field.text = initial ?? "";
            field.onSubmit.AddListener(_ => Accept());
            ((RectTransform)field.transform).TopBand(28f, 28f, 160f, 44f);
            field.ActivateInputField();
        }

        Button cancel = Ui.Button(panel, "Cancel", UiButton.Normal, Close, 20f);
        PlaceButton(cancel, true);
        Button ok = Ui.Button(panel, yes, danger ? UiButton.Normal : UiButton.Primary, Accept, 20f);
        PlaceButton(ok, false);
        if (danger) ((Image)ok.targetGraphic).color = new Color(1f, 0.62f, 0.5f);
    }

    static void PlaceButton(Button b, bool left)
    {
        var r = (RectTransform)b.transform;
        r.anchorMin = r.anchorMax = new Vector2(left ? 0f : 1f, 0f);
        r.pivot = new Vector2(left ? 0f : 1f, 0f);
        r.anchoredPosition = new Vector2(left ? 28f : -28f, 22f);
        r.sizeDelta = new Vector2(190f, 48f);
    }

    void Accept()
    {
        if (done) return;
        string value = field != null ? field.text : null;
        Action<string> a = accepted;
        Close();
        a?.Invoke(value);
    }

    void Close()
    {
        done = true;
        accepted = null;
        IsOpen = false;
        closedFrame = Time.frameCount;
        ShipControls.DialogBlock = false;
        Destroy(gameObject);
    }

    void OnDestroy() { if (!done) { IsOpen = false; ShipControls.DialogBlock = false; } }
}
