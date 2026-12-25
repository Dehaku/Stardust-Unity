using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// F1: a small window with the game's version (Player Settings' version, Application.version) and two tabs. Changelog: newest version first, each
/// with a line per change (Resources/Changelog.txt, read by Changelog.Parse), lines added since the player last played marked NEW. Messages: the
/// last messages the game showed (MessageLog). It scrolls, and makes the changelog's text only as far as it is scrolled, letting go of it when closed (all of it
/// took over 50 MB for the rest of the session). F1 or its X closes it. It makes itself when a scene loads, so no
/// scene has to hold it. While the pointer is over it the game's actions are off (ShipControls.OverlayBlock), so the wheel scrolls the list instead of
/// zooming the camera. F1 does nothing while a text field has focus.
/// </summary>
public class ChangelogPanel : MonoBehaviour
{
    const float Width = 640f, Height = 700f, Bar = 58f, TabHeight = 34f, ListTop = Bar + TabHeight + 18f;
    const string SeenPref = "Stardust.ChangelogSeen";

    GameObject root;
    RectTransform panel;
    bool open;

    Button[] tabs;
    GameObject changelogView, messageView;
    RectTransform messageList;
    readonly List<TMP_Text> messageRows = new List<TMP_Text>();
    GameObject noMessages;
    int tab, shownVersion = -1;

    // The changelog as read, and how far down its text is made: the entry and the change the next block starts at.
    const int BlockLines = 10;
    List<ChangelogEntry> entries;
    ChangelogNews news;
    RectTransform changelogList;
    int nextEntry, nextChange;

    /// <summary>The changelog as the player last saw it before this session: read once, so lines stay marked until the game is closed.</summary>
    static string seenBefore;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => seenBefore = null;

    public bool IsOpen => open;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<ChangelogPanel>() != null) return;
        LoadingStage.Say("Reading the changelog");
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
        RectTransform bar = Ui.MakeWindow(panel, "Changelog", Bar, new Vector2(520f, 360f));
        TMP_Text title = Ui.Label(bar, "STARDUST", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 10f;
        title.rectTransform.TopLeft(28f, 0f, 150f, Bar);
        TMP_Text version = Ui.Label(bar, "v" + Application.version, 20f, Ui.Text, UiWeight.SemiBold);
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

        tabs = new[]
        {
            Ui.Button(panel, "Changelog", UiButton.Tab, () => ShowTab(0), 17f),
            Ui.Button(panel, "Messages", UiButton.Tab, () => ShowTab(1), 17f),
        };
        Ui.TabRow(tabs, 24f, Bar + 8f, TabHeight);

        RectTransform changelog = Ui.Node("List", panel).Stretch(24f, ListTop, 12f, 44f);
        changelogView = changelog.gameObject;
        changelogList = Ui.Scroll(changelog, 1.5f);
        ReadChangelog();
        RectTransform messages = Ui.Node("Messages", panel).Stretch(24f, ListTop, 12f, 44f);
        messageView = messages.gameObject;
        messageList = Ui.Scroll(messages, 10f);
        Ui.Label(panel, "F1 closes", 15f, Ui.Faint).rectTransform.BottomBand(28f, 28f, 12f, 24f);

        ShowTab(0);
        panel.gameObject.SetActive(false);
    }

    void ReadChangelog()
    {
        TextAsset file = Resources.Load<TextAsset>("Changelog");
        entries = Changelog.Parse(file != null ? file.text : "");
        if (seenBefore == null && entries.Count > 0)
        {
            string key = SaveRoot.Key(SeenPref);
            seenBefore = Prefs.GetString(key, "");
            Prefs.SetString(key, Changelog.Snapshot(entries));
            Prefs.Save();
        }
        news = Changelog.NewSince(entries, seenBefore);
        if (entries.Count == 0) Ui.Note(changelogList, "No changelog found.");
    }

    /// <summary>Makes the text down to a screen below what shows, a block a frame (its height is known the frame after).</summary>
    void FillChangelog()
    {
        if (nextEntry == 0 && nextChange == 0) for (int i = 0; i < 2 && nextEntry < entries.Count; i++) AddBlock(); // just opened: about a screenful at once
        if (nextEntry >= entries.Count) return;
        float view = ((RectTransform)changelogList.parent).rect.height;
        if (changelogList.rect.height - changelogList.anchoredPosition.y < view * 2f) AddBlock();
    }

    /// <summary>The next few changes, with their version's heading when they are its first.</summary>
    void AddBlock()
    {
        string dim = ColorUtility.ToHtmlStringRGB(Ui.Dim), accent = ColorUtility.ToHtmlStringRGB(Ui.Accent), amber = ColorUtility.ToHtmlStringRGB(Ui.Amber);
        string tag = "<size=13><b><color=#" + amber + ">NEW</color></b></size>";
        ChangelogEntry e = entries[nextEntry];
        var text = new StringBuilder();
        if (nextChange == 0)
        {
            if (nextEntry > 0) Ui.Height(Ui.Node("Gap", changelogList), 16f);
            text.Append("<size=22><b>").Append(e.Version).Append("</b></size>");
            if (e.Date.Length > 0) text.Append("   ").Append(Ui.Colored(Changelog.DateLabel(e.Date), dim));
            if (e.Version == Application.version) text.Append("   ").Append(Ui.Colored("this version", accent));
            if (news.Versions[nextEntry]) text.Append("   ").Append(tag);
        }
        for (int end = Mathf.Min(nextChange + BlockLines, e.Changes.Count); nextChange < end; nextChange++)
        {
            bool isNew = news.Lines[nextEntry][nextChange];
            if (text.Length > 0) text.Append('\n');
            text.Append("  <color=#").Append(isNew ? amber : accent).Append(">•</color><indent=1.3em>").Append(e.Changes[nextChange]); // wrapped lines line up under the text
            if (isNew) text.Append("  ").Append(tag);
            text.Append("</indent>");
        }
        if (nextChange >= e.Changes.Count) { nextEntry++; nextChange = 0; }
        TMP_Text block = Ui.Para(changelogList, text.ToString(), 18f, Ui.Text);
        block.overflowMode = TextOverflowModes.Overflow;
        block.lineSpacing = 8f;
    }

    /// <summary>Lets go of the changelog's text. It is made again, from the top, when it shows again.</summary>
    void EmptyChangelog()
    {
        if (nextEntry == 0 && nextChange == 0) return;
        foreach (Transform child in changelogList) Destroy(child.gameObject);
        changelogList.anchoredPosition = Vector2.zero;
        changelogList.sizeDelta = new Vector2(changelogList.sizeDelta.x, 0f); // it is measured before the layout next runs
        nextEntry = nextChange = 0;
    }

    void ShowTab(int index)
    {
        tab = index;
        for (int i = 0; i < tabs.Length; i++) Ui.Style(tabs[i], i == tab ? UiButton.TabOn : UiButton.Tab);
        changelogView.SetActive(tab == 0);
        messageView.SetActive(tab == 1);
        if (tab != 0) EmptyChangelog();
        if (tab == 1) ShowMessages();
    }

    /// <summary>Fills the Messages list, newest first. Called when it is opened and when a message arrives while it shows.</summary>
    void ShowMessages()
    {
        MessageHistory history = MessageLog.History;
        shownVersion = history.Version;
        IReadOnlyList<MessageEntry> entries = history.Entries;
        if (noMessages == null) noMessages = Ui.Note(messageList, "No messages yet.").transform.parent.gameObject;
        noMessages.SetActive(entries.Count == 0);
        string dim = ColorUtility.ToHtmlStringRGB(Ui.Dim);
        var text = new StringBuilder();
        for (int i = 0; i < entries.Count; i++)
        {
            if (i >= messageRows.Count)
            {
                TMP_Text made = Ui.Para(messageList, "", 17f, Ui.Text);
                made.overflowMode = TextOverflowModes.Overflow;
                messageRows.Add(made);
            }
            MessageEntry e = entries[i];
            text.Clear();
            text.Append("<size=14><color=#").Append(dim).Append('>').Append(e.At.ToString("HH:mm", CultureInfo.InvariantCulture)).Append("</color></size><indent=3.2em>").Append(e.Text);
            if (e.Count > 1) text.Append("  <color=#").Append(dim).Append(">x").Append(e.Count).Append("</color>");
            if (e.Detail.Length > 0) text.Append("\n<size=15><color=#").Append(dim).Append('>').Append(e.Detail).Append("</color></size>");
            text.Append("</indent>");
            TMP_Text row = messageRows[i];
            row.color = e.Kind == MessageKind.Good ? Ui.Good : e.Kind == MessageKind.Warning ? Ui.Amber : Ui.Text;
            row.text = text.ToString();
            row.gameObject.SetActive(true);
        }
        for (int i = entries.Count; i < messageRows.Count; i++) messageRows[i].gameObject.SetActive(false);
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f1Key.wasPressedThisFrame && !IsTyping()) SetOpen(!open);
        if (open && tab == 0) FillChangelog();
        if (open && tab == 1 && MessageLog.History.Version != shownVersion) ShowMessages();
        Mouse mouse = Mouse.current;
        ShipControls.OverlayBlock = open && mouse != null && RectTransformUtility.RectangleContainsScreenPoint(panel, mouse.position.ReadValue(), null);
    }

    public void SetOpen(bool on)
    {
        open = on;
        panel.gameObject.SetActive(on);
        if (on && tab == 1) ShowMessages();
        if (!on) { ShipControls.OverlayBlock = false; EmptyChangelog(); }
    }

    static bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }
}
