using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The map's right-click menu: a quick right-click (a tap: holding the button still orbits) on a thing lists what can be done with it. Esc, a click elsewhere,
/// a drag or closing the map closes it. What it lists comes from OptionsOf, which the flight view's menu (WaypointMenu) uses too: add a new line there.
/// </summary>
public sealed partial class MapScreen
{
    /// <summary>One line of a right-click menu: what it says, what it does, and why it can't be used now (null: it can).</summary>
    public struct MenuOption { public string Label, Why; public Action Act; }

    readonly List<MenuOption> menuOptions = new List<MenuOption>();
    const float MenuWidth = 270f, MenuMaxWidth = 480f, MenuHead = 62f, MenuItem = 34f;

    TapDetector menuTap;
    MapPick menuPick, menuUnder;
    /// <summary>The tap was on a line of the Active waypoints list, not on the map.</summary>
    bool menuFromList;
    RectTransform menu;
    TMP_Text menuTitle, menuKind;
    readonly List<Button> menuItems = new List<Button>();
    readonly List<Action> menuActs = new List<Action>();
    int menuUsed;

    bool MenuOpen => menu != null && menu.gameObject.activeSelf;

    void BuildMenu()
    {
        menu = Ui.Node("Map menu", uiRoot.transform);
        menu.anchorMin = menu.anchorMax = Vector2.zero;
        menu.pivot = new Vector2(0f, 1f);
        Ui.Frame(menu, Ui.Window, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f), true, 0.6f);
        menuTitle = Ui.Label(menu, "", 20f, Ui.Text, UiWeight.SemiBold);
        menuTitle.rectTransform.TopBand(14f, 14f, 6f, 28f);
        menuKind = Ui.Label(menu, "", 15f, Ui.Dim);
        menuKind.rectTransform.TopBand(14f, 14f, 32f, 22f);
        Ui.Divider(menu, 57f, 8f);
        menu.gameObject.SetActive(false);
    }

    /// <summary>One line of the menu: what it does, or why it can't (then it is dim).</summary>
    void MenuLine(string label, Action act, string why = null)
    {
        if (menuUsed == menuItems.Count)
        {
            int at = menuUsed;
            Button made = Ui.Button(menu, "", UiButton.Normal, () => { Action a = menuActs[at]; CloseMenu(); a?.Invoke(); }, 17f);
            ((RectTransform)made.transform).TopBand(6f, 6f, MenuHead + at * (MenuItem + 2f), MenuItem);
            Image edge = Ui.EdgeOf((RectTransform)made.transform);
            if (edge != null) edge.color = Color.clear;
            TMP_Text t = Ui.LabelOf(made);
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.rectTransform.Stretch(10f, 0f, 8f, 0f);
            menuItems.Add(made); menuActs.Add(null);
        }
        Button b = menuItems[menuUsed];
        menuActs[menuUsed++] = act;
        b.gameObject.SetActive(true);
        b.interactable = why == null;
        Ui.LabelOf(b).text = why == null ? label : label + "  <size=80%>" + why + "</size>";
    }

    void CloseMenu() { if (menu != null) menu.gameObject.SetActive(false); }

    /// <summary>After the hover is known: watches for a tap of the right button, and closes the open menu on a click elsewhere.</summary>
    void HandleMenu()
    {
        Mouse m = Mouse.current;
        if (m == null) { menuTap.Cancel(); CloseMenu(); return; }
        Vector2 at = m.position.ReadValue();
        if (MenuOpen)
        {
            bool pressed = m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame || m.middleButton.wasPressedThisFrame;
            if ((pressed && !RectTransformUtility.RectangleContainsScreenPoint(menu, at, null)) || !PickAt(menuPick, out _)) CloseMenu();
        }
        if (m.rightButton.wasPressedThisFrame)
        {
            menuTap.Cancel();
            bool overUi = PointerOverUi();
            menuUnder = overUi ? ListPickAt(at) : hovered;
            menuFromList = overUi && !fieldsOpen;
            if (menuUnder.Valid) menuTap.Press(Time.unscaledTime, at.x, at.y);
        }
        if (m.rightButton.isPressed) menuTap.Move(at.x, at.y);
        if (m.rightButton.wasReleasedThisFrame && menuTap.Release(Time.unscaledTime, at.x, at.y) && PickAt(menuUnder, out GalacticPosition where)) OpenMenu(menuUnder, where, at);
    }

    void OpenMenu(MapPick pick, GalacticPosition where, Vector2 pointer)
    {
        menuPick = pick;
        selected = pick;
        lastClick = default;
        string shown = ShownName(pick), real = NameOf(pick);
        menuTitle.text = shown;
        menuKind.text = (shown == real ? "" : real + "  ·  ") + KindOf(pick) + (haveShip && pick.Kind != MapPickKind.Ship ? "  ·  " + Distance(GalacticPosition.Distance(shipAt, where)) : "");
        menuUsed = 0;
        OptionsOf(pick, false, menuOptions);
        OwnOptions(pick, menuFromList, menuOptions);
        foreach (MenuOption o in menuOptions) MenuLine(o.Label, o.Act, o.Why);
        for (int i = menuUsed; i < menuItems.Count; i++) menuItems[i].gameObject.SetActive(false);
        float height = MenuHead + menuUsed * (MenuItem + 2f) + 6f;
        float width = Mathf.Max(menuTitle.GetPreferredValues(menuTitle.text).x, menuKind.GetPreferredValues(menuKind.text).x) + 32f;
        for (int i = 0; i < menuUsed; i++) { TMP_Text t = Ui.LabelOf(menuItems[i]); width = Mathf.Max(width, t.GetPreferredValues(t.text).x + 36f); }
        width = Mathf.Clamp(width, MenuWidth, MenuMaxWidth);
        menu.sizeDelta = new Vector2(width, height);
        float w = screenW / uiScale, x = pointer.x / uiScale, y = pointer.y / uiScale;
        if (x + width > w) x -= width;
        if (y - height < 0f) y += height;
        menu.anchoredPosition = new Vector2(Mathf.Max(0f, x), Mathf.Min(y, screenH / uiScale));
        menu.SetAsLastSibling();
        menu.gameObject.SetActive(true);
        UiSkin.Click();
    }

    // ------------------------------------------------------------------ what can be done with a thing

    static void Option(List<MenuOption> into, string label, Action act, string why = null) => into.Add(new MenuOption { Label = label, Act = act, Why = why });

    /// <summary>
    /// What can be done with a thing, for the map's menu and the flight view's alike. InFlight: the map is closed, and what only makes sense on it opens it on
    /// the thing first.
    /// </summary>
    void OptionsOf(MapPick pick, bool inFlight, List<MenuOption> into)
    {
        into.Clear();
        if (pick.Kind != MapPickKind.Ship)
        {
            Option(into, AligningTo(pick) ? "Stop aligning" : "Align", () => AlignTo(pick), haveShip ? null : "no ship");
            WarpDrive warp = Pilot.Ship != null ? Pilot.Ship.Warp : null;
            bool busy = WarpBusy(warp);
            string why = busy ? null : warp == null ? "no warp drive" : PickAt(pick, out GalacticPosition at) ? warp.RefusalTo(at, WarpStandOff(pick)) : "gone";
            Option(into, busy ? "Cancel warp" : "Warp", () => { Prime(); WarpTo(pick); }, why);
        }
        Option(into, "Centre the map here", () => { if (inFlight) ShowThing(pick); else if (PickAt(pick, out GalacticPosition at)) cam.GlideTo(at); });
        // The Celestial Engine's window, from anywhere: the map closes first (Esc would close both, and the window's own keys are off under it).
        if (pick.Kind == MapPickKind.Engine || (pick.Kind == MapPickKind.Station && pick.Station is EngineSite))
            Option(into, "Open the engine's menu", () => { Close(); if (!EnginePanel.OpenRemote()) Say("The Celestial Engine has no project yet"); }, EngineRunner.Project != null ? null : "no project yet");
        // What the engine's sections add. In flight a scan is always offered: its card is on the map.
        if (CanScan(pick) && (inFlight || !Scanned(pick)))
            Option(into, "[Observatory] Scan matter", () => { if (!inFlight || ShowThing(pick)) ScanMatter(pick); }, HasObservatory ? null : "not built yet");
        if (pick.Kind == MapPickKind.Body && PlanetLaser.Built)
        {
            AsteroidBody body = AsteroidStreamer.Active != null ? AsteroidStreamer.Active.LiveBodyOf(pick.Body.Id) : null;
            string why = body == null ? "fly nearer first" : PlanetLaser.Active != null ? PlanetLaser.Active.Refusal(body, false) : "not ready";
            Option(into, "[Planet laser] Cut in two", () => FirePlanetLaser(pick.Body.Id), why);
        }
    }

    /// <summary>Adds flying and naming ships, and the player's own waypoints on anything that stays where it is.</summary>
    void OwnOptions(MapPick pick, bool fromList, List<MenuOption> into)
    {
        if (pick.Kind == MapPickKind.Ship) { Option(into, "Rename ship", () => WaypointActions.AskRenameShip(FleetRoster.Me)); return; }
        if (pick.Kind == MapPickKind.Vessel)
        {
            int ship = pick.VesselId;
            Option(into, "Pilot", () => { if (WaypointActions.PilotShip(ship)) Close(); }, WaypointActions.PilotRefusal(ship)); // the view goes to the new ship
            Option(into, "Rename ship", () => WaypointActions.AskRenameShip(ship));
            return;
        }
        PlayerWaypoint own = OwnOf(pick);
        if (own != null)
        {
            int id = own.Id;
            Option(into, "Rename waypoint", () => WaypointActions.AskRename(Waypoints.Own?.Find(id)));
            Option(into, "Remove waypoint", () => WaypointActions.Remove(id));
        }
        else if (ThingOf(pick, out WaypointKind thing, out GalacticPosition at, out double radius))
        {
            string name = NameOf(pick);
            Option(into, fromList ? "Rename" : "Add waypoint", () => WaypointActions.AskAdd(name, at, thing, radius), WaypointActions.AddRefusal(thing));
        }
    }

    static void Say(string message) { if (Player.Active != null) Player.Active.Say(message); }

    /// <summary>The ship is turning to this very thing (and not for a warp).</summary>
    bool AligningTo(MapPick pick)
    {
        Ship ship = Pilot.Ship;
        ShipAlign align = ship != null ? ship.GetComponent<ShipAlign>() : null;
        if (align == null || !align.IsActive || (ship.Warp != null && ship.Warp.Active) || !PickAt(pick, out GalacticPosition at)) return false;
        return GalacticPosition.Distance(align.Target, at) <= System.Math.Max(20.0, GalacticPosition.Distance(shipAt, at) * 0.002); // a moving thing has moved on since
    }

    /// <summary>The menus' Align: turns the ship to a thing, whatever it was turning to (or stops, when that was this one), or says why it can't.</summary>
    void AlignTo(MapPick pick)
    {
        Prime();
        Ship ship = Pilot.Ship;
        if (AligningTo(pick)) { ShipAlign.For(ship).Stop(); return; }
        string why = WaypointMenu.WhyNotAlign(ship) ?? (PickAt(pick, out _) ? null : "It is gone");
        if (why != null) { Say(why); return; }
        PickAt(pick, out GalacticPosition at);
        AlignAndLook(ship, ShipAlign.For(ship), at);
    }

    /// <summary>Cuts a loaded moon or planet in two through its middle, on a plane that holds the line from the home planet.</summary>
    static void FirePlanetLaser(BodyId id)
    {
        AsteroidBody body = AsteroidStreamer.Active != null ? AsteroidStreamer.Active.LiveBodyOf(id) : null;
        PlanetLaser laser = PlanetLaser.Active;
        if (body == null || laser == null || EngineRunner.Active == null) return;
        Double3 line = WorldOrigin.ToGalactic(body.transform.position) - EngineRunner.Active.SiteAt;
        Vector3 along = body.transform.InverseTransformDirection(new Vector3((float)line.X, (float)line.Y, (float)line.Z).normalized);
        Vector3 normal = Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        LaserCutter look = Pilot.Ship != null ? Pilot.Ship.GetComponent<LaserCutter>() : null;
        string why = laser.Fire(body, Vector3.zero, normal, along, false, look != null ? look.Glow : null, look != null ? look.Hum : null);
        if (Player.Active != null) Player.Active.Say(why ?? "Planet laser: firing");
    }
}
