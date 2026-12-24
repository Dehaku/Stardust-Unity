using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The right-click menu of a waypoint: a quick right-click (a tap, as the part panels take it; holding the button still steers) on a HUD marker's icon or label,
/// on the screen or at its edge, opens a small list at the pointer with the name of the thing at the top, then Align, Show on map, what the thing itself offers
/// (Pilot for a fleet ship, the Celestial Engine's window), Rename, Hide, and Remove for the player's own. A line that can't be used now is dim and says why.
/// Choosing, Esc, a click elsewhere, the map or another window closes it. The marker under the pointer when the button went down is the one meant, even if the
/// ship turns during the tap. Made at start (no scene setup).
/// </summary>
[DefaultExecutionOrder(-60)] // before PartPanels (-50), so a click on a waypoint is known by the time it looks
public sealed class WaypointMenu : MonoBehaviour
{
    const float MinWidth = 230f, MaxWidth = 480f, Head = 66f, ItemHeight = 34f, Gap = 2f, Foot = 8f;

    static WaypointMenu instance;

    /// <summary>The menu is up.</summary>
    public static bool IsOpen => instance != null && instance.open;
    /// <summary>The menu is up, or used this frame's Escape to close, or its name prompt did: nothing else should act on it.</summary>
    public static bool UsesEscape => ConfirmDialog.UsesEscape || (instance != null && (instance.open || instance.escapeFrame == Time.frameCount));

    /// <summary>A right-click here is for a waypoint (or for the open menu): the part behind it doesn't open its panel.</summary>
    public static bool Claims(Vector2 pointer) => instance != null && (PointerOver(pointer) || (CanOpen(pointer) && Waypoints.At(pointer) != null));

    /// <summary>The point is on the open menu, or the left click that closes it is still down: the game's tools and wheel leave the mouse alone.</summary>
    public static bool PointerOver(Vector2 pointer)
    {
        if (instance == null) return false;
        if (instance.swallow) return true;
        return instance.open && (instance.Contains(pointer) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<WaypointMenu>() != null) return;
        var go = new GameObject("Waypoint Menu");
        DontDestroyOnLoad(go);
        go.AddComponent<WaypointMenu>();
    }

    readonly Waypoint picked = new Waypoint(); // a copy: the reported ones are used again every frame
    TapDetector tap;
    bool open, swallow;
    int escapeFrame = -1, windowsAtOpen;
    Canvas canvas;
    RectTransform panel;
    TMP_Text title, kind;
    readonly List<Button> items = new List<Button>();
    readonly List<System.Action> acts = new List<System.Action>();
    int used;

    void Awake()
    {
        instance = this;
        Build();
    }

    void OnDestroy() { if (instance == this) instance = null; }

    // ------------------------------------------------------------------ building

    void Build()
    {
        var root = new GameObject("Waypoint Menu UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 35; // above the HUD, the panels and the windows (up to 30), under a dropdown's list (40) and Settings (45)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Panel", root.transform);
        panel.anchorMin = panel.anchorMax = Vector2.zero;
        panel.pivot = new Vector2(0f, 1f);
        Ui.Frame(panel, Ui.Window, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f), true, 0.6f);
        title = Ui.Label(panel, "", 21f, Ui.Text, UiWeight.SemiBold);
        title.rectTransform.TopBand(14f, 14f, 7f, 28f);
        kind = Ui.Label(panel, "", 16f, Ui.Dim);
        kind.rectTransform.TopBand(14f, 14f, 34f, 22f);
        Ui.Divider(panel, 60f, 8f);

        panel.gameObject.SetActive(false);
    }

    /// <summary>One line of the menu being filled: what it does, or why it can't now (then it is dim).</summary>
    void Item(string label, System.Action act, string why = null)
    {
        if (used == items.Count) { items.Add(NewItem(used)); acts.Add(null); }
        Button b = items[used];
        acts[used++] = act;
        b.gameObject.SetActive(true);
        b.interactable = why == null;
        Ui.LabelOf(b).text = why == null ? label : label + "  <size=80%>" + why + "</size>";
    }

    Button NewItem(int row)
    {
        Button b = Ui.Button(panel, "", UiButton.Normal, () => { System.Action act = acts[row]; Close(); act?.Invoke(); }, 18f);
        ((RectTransform)b.transform).TopBand(6f, 6f, Head + row * (ItemHeight + Gap), ItemHeight);
        Image edge = Ui.EdgeOf((RectTransform)b.transform);
        if (edge != null) edge.color = Color.clear; // a menu's row, not a boxed button
        TMP_Text text = Ui.LabelOf(b);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.rectTransform.Stretch(10f, 0f, 8f, 0f);
        return b;
    }

    // ------------------------------------------------------------------ every frame

    void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) { swallow = false; tap.Cancel(); Close(); return; }
        Vector2 pointer = mouse.position.ReadValue();
        if (!mouse.leftButton.isPressed) swallow = false;

        if (open)
        {
            Keyboard keys = Keyboard.current;
            bool pressed = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) { escapeFrame = Time.frameCount; Close(); }
            else if ((WindowsOpen() & ~windowsAtOpen) != 0 || Pilot.Ship == null) Close();
            else if (pressed && !Contains(pointer))
            {
                swallow = mouse.leftButton.wasPressedThisFrame; // the click only closes the menu: it doesn't fire
                Close();
            }
        }

        if (mouse.rightButton.wasPressedThisFrame)
        {
            tap.Cancel();
            Waypoint under = CanOpen(pointer) ? Waypoints.At(pointer) : null;
            if (under != null) { picked.CopyFrom(under); tap.Press(Time.unscaledTime, pointer.x, pointer.y); }
        }
        if (mouse.rightButton.isPressed) tap.Move(pointer.x, pointer.y);
        if (mouse.rightButton.wasReleasedThisFrame && tap.Release(Time.unscaledTime, pointer.x, pointer.y) && CanOpen(pointer)) Open(pointer);
    }

    /// <summary>The same rules as the part panels': not while arranging, building or on the map, and not over a panel or window.</summary>
    static bool CanOpen(Vector2 pointer)
    {
        if (Pilot.Ship == null || ShipControls.Blocked || PartPanels.PointerOver) return false;
        if ((WindowsOpen() & Never) != 0) return false;
        return !GameHud.PointerOverHud(pointer);
    }

    /// <summary>Things that keep the menu from opening at all; with the windows after them it may open beside them.</summary>
    const int Never = 63;

    /// <summary>One bit for each window or mode that is on now.</summary>
    static int WindowsOpen()
    {
        Ship ship = Pilot.Ship;
        int bits = 0;
        if (MapScreen.IsOpen) bits |= 1;
        if (SettingsMenu.IsOpen) bits |= 2;
        if (StoryCard.IsOpen) bits |= 4;
        if (ConfirmDialog.IsOpen) bits |= 8;
        if (HudArranger.Arranging) bits |= 16;
        if (ship != null && ship.Build != null && ship.Build.Active) bits |= 32;
        if (CraftingWindow.Showing) bits |= 64;
        if (FleetMenu.AnyOpen) bits |= 128;
        if (ExchangePanel.IsOpen || QuestPanel.IsOpen) bits |= 256;
        if (HoldDrawer.IsOpen) bits |= 512;
        if (EnginePanel.IsOpen) bits |= 1024;
        return bits;
    }

    bool Contains(Vector2 pointer) => RectTransformUtility.RectangleContainsScreenPoint(panel, pointer, null);

    void Open(Vector2 pointer)
    {
        title.text = picked.Name;
        Ship ship = Pilot.Ship;
        kind.text = WaypointRules.TypeName(picked.Key) + "  ·  " + Waypoints.Distance(picked.DistanceFrom(WorldOrigin.ToGalactic(ship.transform.position)));
        Fill();

        float wide = Mathf.Max(title.GetPreferredValues(title.text).x, kind.GetPreferredValues(kind.text).x) + 32f;
        for (int i = 0; i < used; i++) { TMP_Text t = Ui.LabelOf(items[i]); wide = Mathf.Max(wide, t.GetPreferredValues(t.text).x + 36f); }
        float width = Mathf.Clamp(wide, MinWidth, MaxWidth);
        float height = Head + used * (ItemHeight + Gap) + Foot;
        panel.sizeDelta = new Vector2(width, height);
        // Its top left at the pointer; on the other side of the pointer where it would leave the screen, as a window's menu does.
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        float screenW = Screen.width / scale, screenH = Screen.height / scale, x = pointer.x / scale, y = pointer.y / scale;
        if (x + width > screenW) x -= width;
        if (y - height < 0f) y += height;
        panel.anchoredPosition = new Vector2(Mathf.Clamp(x, 0f, Mathf.Max(0f, screenW - width)), Mathf.Clamp(y, Mathf.Min(height, screenH), screenH));
        panel.gameObject.SetActive(true);
        windowsAtOpen = WindowsOpen();
        open = true;
        UiSkin.Click();
    }

    void Fill()
    {
        WaypointKind sort = picked.Key.Kind;
        used = 0;
        Item("Align", Align); // it says why when it can't
        Item("Show on map", ShowOnMap);
        if (picked.IsEngine) Item("Open the engine's menu", OpenEngine);
        if (sort == WaypointKind.Ship) Item("Pilot", () => WaypointActions.PilotShip(picked.Key.Slot), WaypointActions.PilotRefusal(picked.Key.Slot));
        Item(sort == WaypointKind.Ship ? "Rename ship" : "Rename", () => WaypointActions.Rename(picked), WaypointActions.RenameRefusal(picked));
        Item(sort == WaypointKind.Job ? "Hide this job's waypoints" : sort == WaypointKind.Comet ? "Hide comet waypoints" : "Hide waypoint", Hide);
        if (sort == WaypointKind.Player) Item("Remove waypoint", () => WaypointActions.Remove(picked.Key.Slot));
        for (int i = used; i < items.Count; i++) items[i].gameObject.SetActive(false);
    }

    void Close()
    {
        if (!open) return;
        open = false;
        panel.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ what it does

    static void Say(string message) { if (Player.Active != null) Player.Active.Say(message); }

    void Align()
    {
        Ship ship = Pilot.Ship;
        string why = WhyNotAlign(ship);
        if (why != null) { Say(why); return; }
        // A fleet ship may have flown on while the menu was up: where it is now.
        GalacticPosition at = picked.At;
        if (picked.Key.Kind == WaypointKind.Ship)
        {
            Waypoint now = Waypoints.Find(picked.Key, at);
            if (now != null) at = now.At;
        }
        ShipAlign.For(ship).Begin(at);
    }

    /// <summary>Why the ship can't turn to face something now, or null when it can.</summary>
    static string WhyNotAlign(Ship ship)
    {
        if (ship == null || ship.Flight == null) return "No ship to align";
        if (ship.Anchor != null && ship.Anchor.Anchored) return "Anchored: release the anchor in the grinder's panel to align";
        if (ship.Warp != null && ship.Warp.Active) return "Warping: cancel the warp to align";
        if (ship.Flight.Commander != null) return "The autopilot flies this ship: switch it off in the Fleet menu to align";
        ShipStats stats = ship.Assembly != null ? ship.Assembly.Stats : null;
        if (stats == null || stats.GyroCount == 0) return "No gyroscope: the ship can't turn";
        return null;
    }

    static void OpenEngine()
    {
        if (!EnginePanel.OpenRemote()) Say("The Celestial Engine has no project yet");
    }

    void ShowOnMap()
    {
        if (!MapScreen.ShowWaypoint(picked, out string why)) Say(why);
    }

    void Hide()
    {
        Waypoints.SetOn(picked.Key, false);
        Say("Waypoint hidden: the map (" + KeyBindings.KeyText("Hud", "Map", "M") + ") can show it again");
    }
}
