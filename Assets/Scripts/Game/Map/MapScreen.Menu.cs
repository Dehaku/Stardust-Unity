using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The map's right-click menu: a quick right-click (a tap: holding the button still orbits) on a thing lists what can be done with it. Esc, a click elsewhere,
/// a drag or closing the map closes it.
/// </summary>
public sealed partial class MapScreen
{
    const float MenuWidth = 270f, MenuHead = 62f, MenuItem = 34f;

    TapDetector menuTap;
    MapPick menuPick, menuUnder;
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
            if (hovered.Valid && !PointerOverUi()) { menuUnder = hovered; menuTap.Press(Time.unscaledTime, at.x, at.y); }
        }
        if (m.rightButton.isPressed) menuTap.Move(at.x, at.y);
        if (m.rightButton.wasReleasedThisFrame && menuTap.Release(Time.unscaledTime, at.x, at.y) && PickAt(menuUnder, out GalacticPosition where)) OpenMenu(menuUnder, where, at);
    }

    void OpenMenu(MapPick pick, GalacticPosition where, Vector2 pointer)
    {
        menuPick = pick;
        selected = pick;
        lastClick = default;
        menuTitle.text = NameOf(pick);
        menuKind.text = KindOf(pick) + (haveShip && pick.Kind != MapPickKind.Ship ? "  ·  " + Distance(GalacticPosition.Distance(shipAt, where)) : "");
        menuUsed = 0;
        if (pick.Kind != MapPickKind.Ship)
        {
            MenuLine("Align", ToggleAlign, haveShip ? null : "no ship");
            WarpDrive warp = Pilot.Ship != null ? Pilot.Ship.Warp : null;
            bool busy = warp != null && (warp.State == WarpState.Aligning || warp.State == WarpState.Charging);
            MenuLine(busy ? "Cancel warp" : "Warp", WarpToSelection, busy ? null : warp == null ? "no warp drive" : warp.RefusalTo(where, WarpStandOff(pick)));
        }
        MenuLine("Centre the map here", () => { if (PickAt(menuPick, out GalacticPosition at)) cam.GlideTo(at); });
        MenuExtras(pick);
        for (int i = menuUsed; i < menuItems.Count; i++) menuItems[i].gameObject.SetActive(false);
        float height = MenuHead + menuUsed * (MenuItem + 2f) + 6f;
        menu.sizeDelta = new Vector2(MenuWidth, height);
        float w = screenW / uiScale, x = pointer.x / uiScale, y = pointer.y / uiScale;
        if (x + MenuWidth > w) x -= MenuWidth;
        if (y - height < 0f) y += height;
        menu.anchoredPosition = new Vector2(Mathf.Max(0f, x), Mathf.Min(y, screenH / uiScale));
        menu.SetAsLastSibling();
        menu.gameObject.SetActive(true);
        UiSkin.Click();
    }

    /// <summary>What the Celestial Engine's sections add to the menu.</summary>
    void MenuExtras(MapPick pick)
    {
        if (pick.Kind == MapPickKind.Body && !scannedBodies.Contains(pick.Body.Id)) MenuLine("Scan matter", () => ScanMatter(menuPick), HasObservatory ? null : "needs the Observatory");
        if (pick.Kind == MapPickKind.Body && PlanetLaser.Built)
        {
            AsteroidBody body = AsteroidStreamer.Active != null ? AsteroidStreamer.Active.LiveBodyOf(pick.Body.Id) : null;
            string why = body == null ? "fly nearer first" : PlanetLaser.Active != null ? PlanetLaser.Active.Refusal(body, false) : "not ready";
            MenuLine("Planet laser: cut in two", () => FirePlanetLaser(pick.Body.Id), why);
        }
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
