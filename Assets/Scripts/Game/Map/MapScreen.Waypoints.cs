using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The map's Active waypoints panel (left side): a line for every HUD marker there is now (Waypoints), each with its colour, name, distance and an on / off
/// switch. A single thing that is switched off leaves the list (the button at the bottom shows those again); a "nearest X" stays, dimmed, so it can be switched
/// on again. Clicking a line selects the thing on the map and glides there. The marker scripts go on reporting while the map covers the HUD.
/// </summary>
public sealed partial class MapScreen
{
    const float WaypointLeft = 24f, WaypointTop = 100f, WaypointWidth = 330f, WaypointBottom = 136f; // clear of the top bar and the hint box
    const float WaypointHead = 48f, WaypointRowHeight = 46f, WaypointRowGap = 4f, WaypointFoot = 52f;
    const float WaypointSeconds = 0.25f;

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

    RectTransform waypointPanel, waypointView, waypointList;
    TMP_Text waypointEmpty;
    Button waypointShowHidden;
    int waypointHiddenShown = -1;
    float nextWaypoints;
    readonly List<WaypointRow> waypointRows = new List<WaypointRow>();
    readonly List<WaypointLine> waypointLines = new List<WaypointLine>();

    void BuildWaypointPanel()
    {
        waypointPanel = Ui.Node("Active waypoints", uiRoot.transform).TopLeft(WaypointLeft, WaypointTop, WaypointWidth, 120f);
        Ui.WindowBack(waypointPanel);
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

    /// <summary>A few times a second: the lines there are now. Texts are made only when what they say changes.</summary>
    void RefreshWaypointPanel()
    {
        if (waypointPanel == null || Time.unscaledTime < nextWaypoints) return;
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
        // Below the F3 readout while that is up (it is drawn over everything, 230 pixels tall).
        float top = DebugReadout.Visible ? Mathf.Max(WaypointTop, 240f / uiScale) : WaypointTop;
        if (!Mathf.Approximately(waypointPanel.anchoredPosition.y, -top)) waypointPanel.anchoredPosition = new Vector2(WaypointLeft, -top);
        // As tall as its lines, up to the room between the top bar and the hint box; then the list scrolls.
        float rows = empty ? 30f : waypointRows.Count * (WaypointRowHeight + WaypointRowGap) - WaypointRowGap;
        float height = Mathf.Min(WaypointHead + rows + (hidden > 0 ? WaypointFoot : 12f), Mathf.Max(160f, screenH / uiScale - top - WaypointBottom));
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

    /// <summary>Selects a waypoint's thing (when the map can select that kind of thing and its filters show it) and glides to it.</summary>
    void SelectWaypoint(Waypoint w)
    {
        MapPick pick = PickOf(w);
        if (pick.Valid) { selected = pick; lastClick = default; }
        cam.GlideTo(w.At);
    }

    static MapPick PickOf(Waypoint w)
    {
        switch (w.Key.Kind)
        {
            case WaypointKind.Station: return w.Thing is Station station && station != null ? new MapPick { Kind = MapPickKind.Station, Station = station, At = w.At } : default;
            case WaypointKind.Ship: return new MapPick { Kind = MapPickKind.Vessel, VesselId = w.Key.Slot, VesselName = w.Name, At = w.At };
            case WaypointKind.Derelict: return w.Thing is GeneratedDerelict wreck ? new MapPick { Kind = MapPickKind.Derelict, Wreck = wreck, At = w.At } : default;
            case WaypointKind.Star: return w.Thing is Star star ? new MapPick { Kind = MapPickKind.Star, Star = star, At = w.At } : default;
            case WaypointKind.Giant: return w.Thing is GasGiant giant ? new MapPick { Kind = MapPickKind.Giant, Giant = giant, At = w.At } : default;
            case WaypointKind.Planet:
            case WaypointKind.Moon: return new MapPick { Kind = MapPickKind.Body, Body = w.Body, BodyKind = BodySweep.KindOf(w.Body), At = w.At };
            case WaypointKind.Field: return w.Thing is GalaxyField field ? PickOfField(field) : default;
            default: return default; // a comet or a rock: the map has nothing to select for it
        }
    }

    /// <summary>Opens the map on a waypoint (its right-click menu's Show on map). False, with why, when the map can't open now.</summary>
    public static bool ShowWaypoint(Waypoint w, out string why)
    {
        why = Active == null ? "The map isn't ready yet" : OpenRefusal();
        if (why != null) return false;
        Active.Open();
        if (!Active.open) { why = "The map isn't ready yet"; return false; }
        Active.checkSelection = false; // the selection is this one, wherever it is, not the one kept from the last time
        Active.SelectWaypoint(w);
        return true;
    }
}
