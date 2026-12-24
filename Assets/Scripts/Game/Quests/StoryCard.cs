using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A centred story card in the game's look: a title, a few paragraphs and one button. Everything behind it stops taking clicks while it is up.
/// The button and Escape both close it (Escape never leaves it stuck). Used for the First Hour's opening.
/// </summary>
public sealed class StoryCard : MonoBehaviour
{
    const float Width = 760f, Height = 520f;

    /// <summary>A card is up.</summary>
    public static bool IsOpen { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => IsOpen = false;

    Action closed;
    bool done;

    /// <summary>Shows the card; OnClosed runs once when it is closed by the button or Escape. Does nothing if one is already up.</summary>
    public static void Show(string title, string body, string button, Action onClosed)
    {
        if (IsOpen) return;
        var go = new GameObject("Story card");
        var card = go.AddComponent<StoryCard>();
        card.closed = onClosed;
        card.Build(title, body, button);
        IsOpen = true;
        ShipControls.StoryBlock = true;
    }

    void Build(string title, string body, string button)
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

        Ui.Flat(Ui.Node("Dim", root), new Color(0f, 0f, 0f, 0.7f), true);

        RectTransform panel = Ui.Node("Panel", root);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, Height);
        Ui.MakeWindow(panel, "Story card", 74f);

        TMP_Text t = Ui.Label(panel, title.ToUpperInvariant(), 26f, Ui.Accent, UiWeight.Bold);
        t.characterSpacing = 6f;
        t.rectTransform.TopBand(36f, 36f, 26f, 42f);
        Ui.Flat(Ui.Node("Line", panel).TopBand(28f, 28f, 74f, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.6f));
        TMP_Text text = Ui.Para(panel, body, 21f, Ui.Text);
        text.rectTransform.TopBand(36f, 36f, 94f, Height - 94f - 90f);

        Button ok = Ui.Button(panel, button, UiButton.Primary, Close, 22f);
        var r = (RectTransform)ok.transform;
        r.anchorMin = r.anchorMax = new Vector2(1f, 0f);
        r.pivot = new Vector2(1f, 0f);
        r.anchoredPosition = new Vector2(-36f, 26f);
        r.sizeDelta = new Vector2(220f, 52f);
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Close();
    }

    void Close()
    {
        if (done) return;
        done = true;
        IsOpen = false;
        ShipControls.StoryBlock = false;
        Action a = closed;
        closed = null;
        Destroy(gameObject);
        a?.Invoke();
    }

    void OnDestroy()
    {
        if (!done) { done = true; IsOpen = false; ShipControls.StoryBlock = false; closed?.Invoke(); }
    }
}
