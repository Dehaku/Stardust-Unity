using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The map's Active waypoints: a drawer at the left edge, like the hold's at the right (HoldDrawer). Its tab slides it out and in, and the map remembers which
/// (in, until the player opens it). It holds a line for every HUD marker there is now (Waypoints), each with its colour, name, distance and an on / off
/// switch. A single thing that is switched off leaves the list (the button at the bottom shows those again); a "nearest X" stays, dimmed, so it can be switched
/// on again. Clicking a line selects the thing on the map and glides there; a right-click on it opens
/// the map's menu for it (Rename, Remove, Align...). The marker scripts go on reporting while the map covers the HUD.
/// </summary>
public sealed partial class MapScreen
{
    const float WaypointTop = 100f, WaypointWidth = 330f, WaypointBottom = 136f; // clear of the top bar and the hint box
    const float WaypointHead = 48f, WaypointRowHeight = 46f, WaypointRowGap = 4f, WaypointFoot = 52f;
    const float WaypointSeconds = 0.25f;
    const float DrawerTabWidth = 34f, DrawerTabHeight = 168f, DrawerSlideSeconds = 0.2f;

    sealed class WaypointLine
    {
        public RectTransform Root;
        public Image Dot;
        public TMP_Text Name, Sub;
        public Toggle Switch;
        public WaypointKey Key;
        public string ShownName, ShownDistance;
        public int ShownStep = int.MinValue;
        public WaypointKey ShownKey;
    }

    /// <summary>The drawer is wanted out; it still slides in while the Find fields panel stands there.</summary>
    bool drawerOut;
    float drawerSlide;
    RectTransform waypointPanel, waypointView, waypointList;
    TMP_Text waypointEmpty;
    Button waypointShowHidden;
    int waypointHiddenShown = -1;
    float nextWaypoints;
    readonly List<WaypointRow> waypointRows = new List<WaypointRow>();
    readonly List<WaypointLine> waypointLines = new List<WaypointLine>();

    void BuildWaypointPanel()
    {
        drawerSlide = drawerOut ? 1f : 0f;
        waypointPanel = Ui.Node("Active waypoints", uiRoot.transform).TopLeft(DrawerLeft, WaypointTop, WaypointWidth, DrawerTabHeight);
        Ui.Frame(waypointPanel, new Color(0.03f, 0.055f, 0.08f, 0.94f), Ui.CardEdge, true, 0.8f);
        WindowFrame.Movable(waypointPanel, "Active waypoints", 42f, default, true); // it slides up and down the edge
        BuildDrawerTab();
        TMP_Text title = Ui.Label(waypointPanel, "ACTIVE WAYPOINTS", 19f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 6f;
        title.rectTransform.TopBand(20f, 16f, 10f, 30f);
        waypointView = Ui.Node("List", waypointPanel).Stretch(12f, WaypointHead, 8f, 12f);
        waypointList = Ui.Scroll(waypointView, WaypointRowGap);
        waypointEmpty = Ui.Label(waypointPanel, "Nothing to point at here", 17f, Ui.Dim);
        waypointEmpty.rectTransform.TopBand(20f, 16f, WaypointHead, 30f);
        waypointShowHidden = Ui.Button(waypointPanel, "Show hidden", UiButton.Normal, () => { Waypoints.ShowHidden(); nextWaypoints = 0f; }, 17f);
        ((RectTransform)waypointShowHidden.transform).BottomBand(12f, 12f, 12f, 34f);
        waypointShowHidden.gameObject.SetActive(false);
    }

    void BuildDrawerTab()
    {
        RectTransform tab = Ui.Node("Tab", waypointPanel);
        tab.anchorMin = tab.anchorMax = new Vector2(1f, 1f); // at the top, so it stays put as the list grows
        tab.pivot = new Vector2(0f, 1f);
        tab.anchoredPosition = Vector2.zero;
        tab.sizeDelta = new Vector2(DrawerTabWidth, DrawerTabHeight);
        Image back = Ui.Frame(tab, new Color(0.03f, 0.055f, 0.08f, 0.94f), Ui.CardEdge, true, 0.8f);
        var button = tab.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white; colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f); colors.pressedColor = new Color(0.8f, 0.8f, 0.8f); colors.selectedColor = Color.white;
        button.colors = colors;
        button.onClick.AddListener(() => { UiSkin.Click(); ToggleDrawer(); });
        waypointPanel.GetComponent<WindowFrame>().MoveBy(tab, false);

        TMP_Text word = Ui.Label(tab, "WAYPOINTS", 15f, Ui.Accent, UiWeight.Bold, TextAlignmentOptions.Midline);
        word.characterSpacing = 8f;
        RectTransform w = word.rectTransform;
        w.anchorMin = w.anchorMax = w.pivot = new Vector2(0.5f, 0.5f);
        w.sizeDelta = new Vector2(DrawerTabHeight - 12f, 26f);
        w.anchoredPosition = Vector2.zero;
        w.localRotation = Quaternion.Euler(0f, 0f, 90f); // read from the bottom up, on the left edge
    }

    /// <summary>The tab was clicked: out, or back in. With the Find fields panel open it takes that one's place.</summary>
    void ToggleDrawer()
    {
        drawerOut = fieldsOpen || !drawerOut;
        if (fieldsOpen) ShowFields(false);
        MapPrefs.SaveDrawer(drawerOut);
        nextWaypoints = 0f;
    }

    float DrawerEased => drawerSlide * drawerSlide * (3f - 2f * drawerSlide);
    float DrawerLeft => (DrawerEased - 1f) * WaypointWidth;

    /// <summary>The top of what stands at the left: below the F3 readout while that is up (it is drawn over everything, 230 pixels tall).</summary>
    float LeftTop => DebugReadout.Visible ? Mathf.Max(WaypointTop, 240f / uiScale) : WaypointTop;

    /// <summary>How far in from the left edge the drawer or the Find fields panel reaches, in canvas units (the edge pins keep clear of it).</summary>
    float LeftTaken => fieldsOpen ? FieldPanelLeft + FieldPanelWidth : DrawerEased * WaypointWidth + DrawerTabWidth;

    WaypointLine NewWaypointLine()
    {
        var line = new WaypointLine { Root = Ui.Row(waypointList, WaypointRowHeight, Ui.Card, new Color(1f, 1f, 1f, 0f)) };
        // The whole line but its switch is the button.
        Button pick = Ui.Button(line.Root, "", UiButton.Normal, () => PickWaypoint(line.Key), 18f);
        ((RectTransform)pick.transform).Stretch(0f, 0f, 60f, 0f);
        Image edge = Ui.EdgeOf((RectTransform)pick.transform);
        if (edge != null) edge.color = Color.clear;
        line.Name = Ui.LabelOf(pick);
        line.Name.alignment = TextAlignmentOptions.MidlineLeft;
        line.Name.rectTransform.TopBand(32f, 4f, 3f, 23f);
        line.Sub = Ui.Label(pick.transform, "", 15f, Ui.Dim);
        line.Sub.rectTransform.TopBand(32f, 4f, 22f, 23f); // lower than its line height, it would show nothing at all
        line.Dot = Ui.Swatch(pick.transform, Color.white, 11f);
        RectTransform dot = line.Dot.rectTransform;
        dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
        dot.anchoredPosition = new Vector2(17f, 0f);
        dot.localRotation = Quaternion.Euler(0f, 0f, 45f);
        line.Switch = Ui.Switch(line.Root, true, on => { Waypoints.SetOn(line.Key, on); nextWaypoints = 0f; });
        ((RectTransform)line.Switch.transform).TopRight(8f, 12f, 44f, 22f);
        return line;
    }

    /// <summary>Every frame the drawer's slide; a few times a second, while any of it is out, the lines there are now. Texts are made only when what they say changes.</summary>
    void RefreshWaypointPanel()
    {
        if (waypointPanel == null) return;
        float goal = drawerOut && !fieldsOpen ? 1f : 0f;
        if (drawerSlide != goal) drawerSlide = Mathf.MoveTowards(drawerSlide, goal, Time.unscaledDeltaTime / DrawerSlideSeconds);
        HudArranger.SetHome(waypointPanel, new Vector2(DrawerLeft, -LeftTop));
        if ((drawerSlide <= 0f && goal <= 0f) || Time.unscaledTime < nextWaypoints) return;
        nextWaypoints = Time.unscaledTime + WaypointSeconds;
        GalacticPosition from = haveShip ? shipAt : cam.Centre;
        Waypoints.Gather(from, waypointRows);
        for (int i = 0; i < waypointRows.Count; i++)
        {
            if (i == waypointLines.Count) waypointLines.Add(NewWaypointLine());
            WaypointLine line = waypointLines[i];
            if (!line.Root.gameObject.activeSelf) line.Root.gameObject.SetActive(true);
            ShowWaypointLine(line, waypointRows[i], from);
        }
        for (int i = waypointRows.Count; i < waypointLines.Count; i++)
            if (waypointLines[i].Root.gameObject.activeSelf) waypointLines[i].Root.gameObject.SetActive(false);
        bool empty = waypointRows.Count == 0;
        if (waypointEmpty.gameObject.activeSelf != empty) waypointEmpty.gameObject.SetActive(empty);

        int hidden = Waypoints.HiddenCount();
        if (hidden != waypointHiddenShown)
        {
            waypointHiddenShown = hidden;
            waypointShowHidden.gameObject.SetActive(hidden > 0);
            Ui.LabelOf(waypointShowHidden).text = "Show hidden (" + hidden.ToString(Culture) + ")";
            waypointView.Stretch(12f, WaypointHead, 8f, hidden > 0 ? WaypointFoot : 12f);
        }

        // As tall as its lines, up to the room between the top bar and the hint box; then the list scrolls.
        float rows = empty ? 30f : waypointRows.Count * (WaypointRowHeight + WaypointRowGap) - WaypointRowGap;
        float height = Mathf.Clamp(WaypointHead + rows + (hidden > 0 ? WaypointFoot : 12f), DrawerTabHeight, Mathf.Max(DrawerTabHeight, screenH / uiScale - LeftTop - WaypointBottom));
        if (!Mathf.Approximately(waypointPanel.sizeDelta.y, height)) waypointPanel.sizeDelta = new Vector2(WaypointWidth, height);
    }

    void ShowWaypointLine(WaypointLine line, WaypointRow row, GalacticPosition from)
    {
        line.Key = row.Key;
        if (!string.Equals(line.ShownName, row.Name)) { line.ShownName = row.Name; line.Name.text = row.Name; }
        // Metres near, tenths of a kilometre further off, as Distance says it; -1 for a type with nothing near.
        int step = row.Distance < 0.0 ? -1 : row.Distance < 1000.0 ? (int)row.Distance : 1000 + (int)System.Math.Min(1e9, row.Distance / 100.0);
        if (step != line.ShownStep || line.ShownKey != row.Key)
        {
            line.ShownStep = step;
            line.ShownKey = row.Key;
            line.Sub.text = row.Distance < 0.0 ? "None near" : WaypointRules.TypeName(row.Key) + "  ·  " + Waypoints.Distance(row.Distance);
        }
        Ui.SetSwitch(line.Switch, row.On);
        Waypoint w = Waypoints.Find(row.Key, from);
        Color dot = w != null ? w.Colour : Ui.Dim;
        dot.a = row.On ? 1f : 0.3f;
        line.Dot.color = dot;
        line.Name.color = row.On ? Ui.Text : Ui.Faint;
        line.Sub.color = row.On ? Ui.Dim : Ui.Faint;
    }

    void PickWaypoint(WaypointKey key)
    {
        Waypoint w = Waypoints.Find(key, haveShip ? shipAt : cam.Centre);
        if (w != null) SelectWaypoint(w);
    }

    /// <summary>Selects a waypoint's thing and glides to it.</summary>
    void SelectWaypoint(Waypoint w)
    {
        GatherLive(); // the map may have only just opened
        selected = PickFor(w);
        lastClick = default;
        cam.GlideTo(w.ThingAt);
    }

    readonly List<RaycastResult> under = new List<RaycastResult>();

    /// <summary>What a line of the open list on the left (the waypoints, or the found fields) under the pointer stands for, or nothing.</summary>
    MapPick ListPickAt(Vector2 pointer)
    {
        if (EventSystem.current == null) return default;
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pointer }, under); // the topmost thing: a window or the menu may lie over the list
        Transform hit = under.Count > 0 && under[0].gameObject != null ? under[0].gameObject.transform : null;
        under.Clear();
        if (hit == null) return default;
        if (fieldsOpen)
        {
            foreach (FieldLine line in fieldLines) if (line.Field != null && hit.IsChildOf(line.Root)) return PickOfField(line.Field);
        }
        foreach (WaypointLine line in waypointLines)
        {
            if (!hit.IsChildOf(line.Root)) continue;
            Waypoint w = Waypoints.Find(line.Key, haveShip ? shipAt : cam.Centre);
            return w != null ? PickFor(w) : default;
        }
        return default;
    }
}
