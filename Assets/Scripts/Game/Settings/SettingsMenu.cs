using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The settings menu, in the game's own look (Ui, UiSkin): a window with Keys (a reference of every control, read from the live bindings), Graphics, Audio and Controls pages, drawn from the settings KAMGAM keeps (GameSettings) in our own
/// uGUI, with rows of a label and a slider, a switch, a few choices or a key. Every change applies and saves at once; each page has a Reset to defaults. It opens from the
/// crafting window's Settings tab (which closes the crafting window) and from Escape when nothing else wants it: the map, build mode, a part panel, an open dropdown or a
/// text field being edited keep their own Escape first (the state of the frame before is checked too, since one of them may already have used the key this frame). Escape
/// or the close button closes it; Escape while a key waits to be bound cancels that. Open, the ship's keys are off (ShipControls.MenuBlock) and nothing pauses.
/// It makes itself when a scene loads; partial files: Rows (the row builders), Pages (what each page holds).
/// </summary>
public sealed partial class SettingsMenu : MonoBehaviour
{
    enum Page { General, Keys, Graphics, Audio, Controls }
    static readonly string[] PageNames = { "General", "Keys", "Graphics", "Audio", "Controls" };
    const int PageCount = 5;
    const float Width = 1100f, Height = 820f, Bar = 60f, Foot = 64f;

    public static SettingsMenu Active { get; private set; }
    public static bool IsOpen => Active != null && Active.open;

    GameObject root;
    Canvas canvas;
    RectTransform panel;
    readonly RectTransform[] pages = new RectTransform[PageCount];
    readonly RectTransform[] contents = new RectTransform[PageCount];
    readonly Button[] tabs = new Button[PageCount];
    readonly List<Action>[] refreshers = { new List<Action>(), new List<Action>(), new List<Action>(), new List<Action>(), new List<Action>() };
    Page page = Page.General;
    Button resetButton, menuButton;
    bool open, dirty, othersPrev;
    float nextRefresh;

    /// <summary>Opens the menu (closing the crafting window first).</summary>
    public static void Open()
    {
        if (Active == null) return;
        Active.CloseCrafting();
        Active.SetOpen(true);
    }

    public static void Close() { if (Active != null) Active.SetOpen(false); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindAnyObjectByType<SettingsMenu>() != null) return;
        LoadingStage.Say("Building the settings window");
        var go = new GameObject("Settings Menu");
        DontDestroyOnLoad(go);
        go.AddComponent<SettingsMenu>();
    }

    void Awake() => Build();

    void OnEnable()
    {
        Active = this;
        GameSettings.Changed += MarkDirty;
        KeyBindings.Ended += OnKeyEnded;
    }

    void OnDisable()
    {
        GameSettings.Changed -= MarkDirty;
        KeyBindings.Ended -= OnKeyEnded;
        if (Active == this) Active = null;
        ShipControls.MenuBlock = false;
    }

    void MarkDirty() => dirty = true;
    void OnKeyEnded(KeyRow row, bool got) => dirty = true;

    // ------------------------------------------------------------------ the frame

    void Update()
    {
        UpdateHint();
        TickSaved();
        Keyboard keys = Keyboard.current;
        bool escape = keys != null && keys.escapeKey.wasPressedThisFrame && !LoadingScreen.Showing;
        // A key waiting to be bound, or one that just ended (Escape cancels it), has used this Escape.
        bool usedByKeyCapture = KeyBindings.Capturing != null || KeyBindings.EndedFrame == Time.frameCount;
        if (escape && !usedByKeyCapture)
        {
            if (open) SetOpen(false);
            else if (!othersPrev && !OthersWantEscape() && !CloseTopmostWindow()) Open();
        }
        if (!open) return;
        if (dirty || Time.unscaledTime >= nextRefresh)
        {
            dirty = false;
            nextRefresh = Time.unscaledTime + 0.25f;
            foreach (Action a in refreshers[(int)page]) a();
        }
    }

    // Last: what other things wanted Escape this frame, for the next frame's check (one of them may have used the key before this script's Update ran).
    void LateUpdate() => othersPrev = OthersWantEscape();

    static bool OthersWantEscape() =>
        WaypointMenu.UsesEscape || EngineSiteMenu.UsesEscape || MapScreen.IsOpen || ShipBuildMode.AnyActive || PartPanels.AnyOpen || ExchangePanel.IsOpen || QuestPanel.IsOpen || EnginePanel.IsOpen || SearchDropdown.AnyOpen || IsTyping();

    /// <summary>Escape closes the topmost open window (Crafting, then the Fleet menu, then the hold drawer) before it opens Settings; true if it closed one.</summary>
    static bool CloseTopmostWindow()
    {
        if (CraftingWindow.Showing)
        {
            Ship ship = Pilot.Ship;
            ShipCrafting crafting = ship != null ? ship.GetComponent<ShipCrafting>() : null;
            if (crafting != null) { crafting.PanelOpen = false; return true; }
        }
        if (FleetMenu.AnyOpen) { FleetMenu.CloseOpen(); return true; }
        if (HoldDrawer.AnyOpen) { HoldDrawer.CloseOpen(); return true; }
        return false;
    }

    static bool IsTyping()
    {
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
    }

    void CloseCrafting()
    {
        Ship ship = Pilot.Ship;
        ShipCrafting crafting = ship != null ? ship.GetComponent<ShipCrafting>() : null;
        if (crafting != null) crafting.PanelOpen = false;
    }

    void SetOpen(bool on)
    {
        if (open == on) return;
        open = on;
        panel.gameObject.SetActive(on);
        ShipControls.MenuBlock = on;
        if (on)
        {
            ShowPage(page);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
        else
        {
            KeyBindings.Cancel();
            GameSettings.SaveNow();
        }
    }

    void ShowPage(Page p)
    {
        page = p;
        for (int i = 0; i < PageCount; i++)
        {
            pages[i].gameObject.SetActive(i == (int)p);
            Ui.Style(tabs[i], i == (int)p ? UiButton.TabOn : UiButton.Tab);
        }
        if (resetButton != null) resetButton.gameObject.SetActive(p != Page.Keys);
        if (menuButton != null) menuButton.gameObject.SetActive(!SceneFlow.InMenu);
        dirty = true;
    }

    // ------------------------------------------------------------------ the window

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        root = new GameObject("Settings Window", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45; // above the changelog (30) and a dropdown's list (40)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Settings", root.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, Height);
        RectTransform bar = Ui.MakeWindow(panel, "Settings", Bar, new Vector2(Width, 480f));
        TMP_Text title = Ui.Label(bar, "SETTINGS", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 10f;
        title.rectTransform.TopLeft(28f, 0f, 160f, Bar);
        for (int i = 0; i < PageCount; i++)
        {
            Page p = (Page)i;
            tabs[i] = Ui.Button(bar, PageNames[i], UiButton.Tab, () => ShowPage(p), 21f);
        }
        Ui.TabRow(tabs, 190f, 12f, Bar - 12f);
        Button close = Ui.Button(bar, "", UiButton.Ghost, () => SetOpen(false));
        ((RectTransform)close.transform).TopRight(14f, 12f, 36f, 36f);
        RectTransform iconRect = Ui.Node("Icon", close.transform);
        if (UiSkin.Active != null && UiSkin.Active.iconClose != null)
        {
            Image icon = iconRect.gameObject.AddComponent<Image>();
            icon.sprite = UiSkin.Active.iconClose; icon.color = Ui.Dim; icon.raycastTarget = false; icon.preserveAspect = true;
            iconRect.Stretch(9f, 9f, 9f, 9f);
        }
        else
        {
            Destroy(iconRect.gameObject);
            Ui.LabelOf(close).text = "X";
        }
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(14f, 14f, Bar, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.8f));

        for (int i = 0; i < PageCount; i++)
        {
            pages[i] = Ui.Node("Page " + PageNames[i], panel).Stretch(18f, Bar + 16f, 18f, Foot + 6f);
            contents[i] = Ui.Scroll(pages[i], 6f, 0f);
            pages[i].gameObject.SetActive(false);
        }
        BuildGeneral(contents[(int)Page.General], refreshers[(int)Page.General]);
        BuildKeys(contents[(int)Page.Keys], refreshers[(int)Page.Keys]);
        BuildGraphics(contents[(int)Page.Graphics], refreshers[(int)Page.Graphics]);
        BuildAudio(contents[(int)Page.Audio], refreshers[(int)Page.Audio]);
        BuildControls(contents[(int)Page.Controls], refreshers[(int)Page.Controls]);

        // The foot: reset this page, and what the menu does with a change.
        Ui.Flat(Ui.Node("Foot line", panel).BottomBand(14f, 14f, Foot, 1f), new Color(1f, 1f, 1f, 0.08f));
        Button reset = Ui.Button(panel, "Reset this page to defaults", UiButton.Normal, ResetPage, 18f);
        resetButton = reset;
        var rr = (RectTransform)reset.transform;
        rr.anchorMin = rr.anchorMax = new Vector2(0f, 0f);
        rr.pivot = new Vector2(0f, 0f);
        rr.anchoredPosition = new Vector2(22f, 12f);
        rr.sizeDelta = new Vector2(330f, 40f);
        // Back to the title screen (saves first). Not shown on the title screen itself.
        menuButton = Ui.Button(panel, "Main menu", UiButton.Normal, () => { SetOpen(false); SceneFlow.LeaveToMenu(); }, 18f);
        var mr = (RectTransform)menuButton.transform;
        mr.anchorMin = mr.anchorMax = new Vector2(0f, 0f);
        mr.pivot = new Vector2(0f, 0f);
        mr.anchoredPosition = new Vector2(372f, 12f);
        mr.sizeDelta = new Vector2(170f, 40f);
        TMP_Text note = Ui.Label(panel, "Changes apply at once and are saved.", 16f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        var nr = note.rectTransform;
        nr.anchorMin = nr.anchorMax = new Vector2(1f, 0f);
        nr.pivot = new Vector2(1f, 0f);
        nr.anchoredPosition = new Vector2(-24f, 12f);
        nr.sizeDelta = new Vector2(520f, 40f);

        BuildHint();
        panel.gameObject.SetActive(false);
    }

    void ResetPage()
    {
        KeyBindings.Cancel();
        switch (page)
        {
            case Page.General: GameSettings.ResetGroup(GameSettings.GeneralGroup); break;
            case Page.Graphics: GameSettings.ResetGroup(GameSettings.GraphicsGroup); break;
            case Page.Audio: GameSettings.ResetGroup(GameSettings.AudioGroup); break;
            case Page.Controls:
                GameSettings.ResetGroup(GameSettings.MouseGroup);
                GameSettings.ResetGroup(GameSettings.KeysGroup);
                break;
        }
        dirty = true;
    }
}
