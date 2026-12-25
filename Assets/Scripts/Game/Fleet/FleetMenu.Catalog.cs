using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Fleet menu's Catalog tab: ships kept as blueprints (ShipCatalogStore). Save any ship of the fleet into it, rename or delete one, copy one as text
/// to paste into another game, and import such a text. The debug button makes a catalog ship whole and built beside the flown ship.
/// </summary>
public partial class FleetMenu
{
    const int CatalogRows = 8;

    sealed class CatalogRow
    {
        public Button Button;
        public TMP_Text Name, Sub;
        public CatalogShipData Entry;
    }

    readonly List<CatalogRow> catalogRows = new List<CatalogRow>();
    readonly List<int> saveable = new List<int>();
    RectTransform catalogDetail;
    TMP_Text catalogEmpty, catalogSub, catalogBill, catalogSettings, catalogPage, catalogStatus;
    TMP_InputField catalogName, catalogText;
    Button catalogPrev, catalogNext, catalogSave;
    TMP_Text catalogSaveLabel;
    SearchDropdown catalogFrom;
    CatalogShipData catalogPicked;
    // Delete: two clicks (ConfirmClick). The design the first click was on; the second deletes only that one.
    ConfirmClick confirmDelete;
    CatalogShipData deleteArmedFor;
    int catalogFirst, catalogRevision = -1, catalogFromId = -1;
    string saveableShown;

    void BuildCatalog()
    {
        RectTransform page = catalogTab;
        SectionAt("List back", page, new Vector2(8f, -Top + 10f), new Vector2(ListWidth + 8f, PanelHeight - Top - 6f));
        Title(page, "SHIPS IN THE CATALOG", 24f, Top);
        for (int i = 0; i < CatalogRows; i++)
        {
            var row = new CatalogRow();
            row.Button = Btn("Catalog " + i, page, "", new Vector2(12f, -Top - 32f - i * 60f), new Vector2(ListWidth, 56f), out TMP_Text unused, 18f);
            unused.text = "";
            row.Name = FleetUi.Label("Name", row.Button.transform, "", 20, Color.white, new Vector2(14f, -4f), new Vector2(ListWidth - 28f, 28f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            row.Sub = FleetUi.Label("Sub", row.Button.transform, "", 15, FleetUi.Dim, new Vector2(14f, -30f), new Vector2(ListWidth - 28f, 22f));
            row.Name.raycastTarget = false; row.Sub.raycastTarget = false;
            row.Button.onClick.AddListener(() => { catalogPicked = row.Entry; ShowCatalogShip(); });
            catalogRows.Add(row);
        }
        float pagerY = Top + 32f + CatalogRows * 60f + 4f;
        catalogPrev = Btn("Previous", page, "<", new Vector2(12f, -pagerY), new Vector2(56f, 36f), out TMP_Text prev, 20f);
        prev.alignment = TextAlignmentOptions.Center;
        catalogPrev.onClick.AddListener(() => { catalogFirst = Mathf.Max(0, catalogFirst - CatalogRows); catalogRevision = -1; });
        catalogNext = Btn("Next", page, ">", new Vector2(12f + ListWidth - 56f, -pagerY), new Vector2(56f, 36f), out TMP_Text next, 20f);
        next.alignment = TextAlignmentOptions.Center;
        catalogNext.onClick.AddListener(() => { catalogFirst += CatalogRows; catalogRevision = -1; });
        catalogPage = FleetUi.Label("Page", page, "", 16, FleetUi.Dim, new Vector2(76f, -pagerY), new Vector2(ListWidth - 128f, 36f), TextAlignmentOptions.Center);

        Title(page, "SAVE A SHIP", 24f, PanelHeight - 168f);
        catalogFrom = SearchDropdown.Create("Ship to save", page, new Vector2(12f, -(PanelHeight - 138f)), new Vector2(ListWidth, 40f), true);
        catalogSave = Btn("Save to catalog", page, "Save to the catalog", new Vector2(12f, -(PanelHeight - 86f)), new Vector2(ListWidth, 48f), out catalogSaveLabel, 20f);
        catalogSaveLabel.alignment = TextAlignmentOptions.Center;
        catalogSave.onClick.AddListener(SaveToCatalog);

        catalogDetail = FleetUi.At("Catalog detail", page, new Vector2(DetailX, -Top), new Vector2(DetailWidth, PanelHeight - Top - 16f));
        SectionBack(catalogDetail);
        catalogEmpty = Para("Empty", page, "No ship picked. Save one of your ships with Save to the catalog, or paste a ship's text below and Import it.",
            20, FleetUi.Dim, new Vector2(DetailX + 24f, -Top - 24f), new Vector2(DetailWidth - 48f, 90f));

        catalogName = Field("Catalog name", catalogDetail, new Vector2(16f, -16f), new Vector2(420f, 46f), "Ship name", TMP_InputField.ContentType.Standard, 26);
        catalogName.characterLimit = ShipCatalog.MaxNameLength;
        catalogName.onEndEdit.AddListener(text =>
        {
            if (catalogPicked == null) return;
            catalogName.SetTextWithoutNotify(ShipCatalogStore.Rename(catalogPicked, text));
        });
        catalogSub = FleetUi.Label("Sub", catalogDetail, "", 18, new Color(0.79f, 0.84f, 0.87f), new Vector2(16f, -68f), new Vector2(DetailWidth - 32f, 26f));

        const float column = 440f;
        Title(catalogDetail, "PARTS", 16f, 104f);
        catalogBill = Para("Bill", catalogDetail, "", 17, Color.white, new Vector2(16f, -132f), new Vector2(column - 24f, 290f));
        Title(catalogDetail, "SETTINGS AND ORDER", column + 8f, 104f);
        catalogSettings = Para("Settings", catalogDetail, "", 17, Color.white, new Vector2(column + 8f, -132f), new Vector2(DetailWidth - column - 24f, 290f));

        float buttons = 432f, w = (DetailWidth - 32f - 16f) / 3f;
        Button copy = Btn("Copy text", catalogDetail, "Copy as text", new Vector2(16f, -buttons), new Vector2(w, 46f), out TMP_Text copyLabel, 19f);
        copyLabel.alignment = TextAlignmentOptions.Center;
        copy.onClick.AddListener(CopyCatalogText);
        // Only with Creative mode on (ShowSpawn): the button beside it moves up when it is hidden.
        Button spawn = Btn("Spawn built", catalogDetail, "Debug: spawn it built", new Vector2(24f + w, -buttons), new Vector2(w, 46f), out TMP_Text spawnLabel, 19f);
        spawnLabel.alignment = TextAlignmentOptions.Center;
        spawnLabel.color = Ui.Amber;
        spawn.onClick.AddListener(SpawnCatalogShip);
        catalogSpawn = spawn.gameObject;
        Button delete = Btn("Delete", catalogDetail, "Delete from the catalog", new Vector2(32f + 2f * w, -buttons), new Vector2(w, 46f), out TMP_Text deleteLabel, 19f);
        deleteLabel.alignment = TextAlignmentOptions.Center;
        catalogDelete = (RectTransform)delete.transform;
        catalogStep = w + 8f;
        confirmDelete = new ConfirmClick(delete, "Delete from the catalog", DeleteArmedDesign, null, 0f);
        delete.onClick.AddListener(() =>
        {
            if (catalogPicked == null) return;
            if (!confirmDelete.Armed) deleteArmedFor = catalogPicked; // the first click names the design
            confirmDelete.Click();
        });

        // Sharing: in the page, not the detail, so Import works with no ship picked.
        float shareTop = Top + 500f;
        Title(page, "SHARE BETWEEN GAMES", DetailX + 16f, shareTop);
        catalogText = Field("Ship text", page, new Vector2(DetailX + 16f, -(shareTop + 28f)), new Vector2(DetailWidth - 32f, 110f),
                            "Paste a ship's text here (it starts with " + ShipCatalog.TextPrefix + ")", TMP_InputField.ContentType.Standard, 16);
        catalogText.lineType = TMP_InputField.LineType.MultiLineNewline;
        catalogText.textComponent.textWrappingMode = TextWrappingModes.Normal;
        catalogText.textComponent.alignment = TextAlignmentOptions.TopLeft;
        if (catalogText.placeholder is TMP_Text ph) { ph.textWrappingMode = TextWrappingModes.Normal; ph.alignment = TextAlignmentOptions.TopLeft; }
        float row2 = shareTop + 148f, half = (DetailWidth - 32f - 8f) / 2f;
        Button import = Btn("Import", page, "Import the pasted text", new Vector2(DetailX + 16f, -row2), new Vector2(half, 46f), out TMP_Text importLabel, 19f);
        importLabel.alignment = TextAlignmentOptions.Center;
        import.onClick.AddListener(() => ImportCatalogText(catalogText.text));
        Button clip = Btn("Import clipboard", page, "Import from the clipboard", new Vector2(DetailX + 24f + half, -row2), new Vector2(half, 46f), out TMP_Text clipLabel, 19f);
        clipLabel.alignment = TextAlignmentOptions.Center;
        clip.onClick.AddListener(() => WebShell.ReadClipboard(text =>
        {
            if (string.IsNullOrWhiteSpace(text)) CatalogStatus("The clipboard is empty, or the browser didn't let the game read it: paste into the box with Ctrl+V and press Import.", true);
            else ImportCatalogText(text);
        }));
        catalogStatus = FleetUi.Label("Status", page, "", 17, FleetUi.Dim, new Vector2(DetailX + 16f, -(row2 + 52f)), new Vector2(DetailWidth - 32f, 40f));
        catalogStatus.textWrappingMode = TextWrappingModes.Normal;
        ShowCatalogShip();
    }

    RectTransform catalogTab, catalogDelete;
    GameObject catalogSpawn;
    float catalogStep;

    /// <summary>Making a ship out of nothing is for Creative mode only; Delete takes the button's place otherwise.</summary>
    void ShowSpawn()
    {
        bool on = Player.Active != null && Player.Active.Creative;
        if (catalogSpawn.activeSelf == on) return;
        catalogSpawn.SetActive(on);
        catalogDelete.anchoredPosition += new Vector2(on ? catalogStep : -catalogStep, 0f);
    }

    void UpdateCatalog(FleetManager fleet)
    {
        ShowSpawn();
        if (ShipCatalogStore.Revision != catalogRevision) ListCatalog();
        RefreshSaveable(fleet);
        if (catalogPicked != deleteArmedFor) confirmDelete.Disarm(); // another design is picked: ask again for that one
        confirmDelete.Tick();
    }

    /// <summary>The second click on Delete: removes the design the first click named, or nothing if another design is picked since.</summary>
    void DeleteArmedDesign()
    {
        if (catalogPicked == null || catalogPicked != deleteArmedFor) return;
        deleteArmedFor = null;
        string gone = catalogPicked.name;
        ShipCatalogStore.Delete(catalogPicked);
        catalogPicked = null;
        CatalogStatus($"{gone} is out of the catalog.", false);
    }

    void ListCatalog()
    {
        catalogRevision = ShipCatalogStore.Revision;
        IReadOnlyList<CatalogShipData> ships = ShipCatalogStore.Ships;
        if (catalogPicked != null && !Contains(ships, catalogPicked)) catalogPicked = null;
        if (catalogFirst >= ships.Count) catalogFirst = Mathf.Max(0, (ships.Count - 1) / CatalogRows * CatalogRows);
        for (int i = 0; i < catalogRows.Count; i++)
        {
            CatalogRow row = catalogRows[i];
            int index = catalogFirst + i;
            CatalogShipData e = index < ships.Count ? ships[index] : null;
            row.Entry = e;
            row.Button.gameObject.SetActive(e != null);
            if (e == null) continue;
            row.Name.text = e.name;
            row.Sub.text = $"{ShipCatalog.PartCount(e)} parts" + (string.IsNullOrEmpty(e.savedAt) ? "" : "  ·  " + e.savedAt);
            Picked(row.Button, e == catalogPicked);
        }
        int pages = Mathf.Max(1, (ships.Count + CatalogRows - 1) / CatalogRows);
        catalogPage.text = ships.Count == 0 ? "Empty" : $"{ships.Count} ships  ·  page {catalogFirst / CatalogRows + 1} of {pages}";
        catalogPrev.interactable = catalogFirst > 0;
        catalogNext.interactable = catalogFirst + CatalogRows < ships.Count;
        ShowCatalogShip();
    }

    static bool Contains(IReadOnlyList<CatalogShipData> list, CatalogShipData e)
    {
        foreach (CatalogShipData s in list) if (s == e) return true;
        return false;
    }

    /// <summary>The ships that can be saved: the flown one first, then the rest of the fleet.</summary>
    void RefreshSaveable(FleetManager fleet)
    {
        saveable.Clear();
        if (fleet.Roster.Piloted != null) saveable.Add(fleet.Roster.PilotedId);
        foreach (VesselRecord v in fleet.Roster.Vessels) if (v.Id != fleet.Roster.PilotedId) saveable.Add(v.Id);
        var names = new List<string>();
        var key = new StringBuilder();
        foreach (int id in saveable) { string n = ShipLabel(fleet.Roster, id); names.Add(n); key.Append(id).Append(':').Append(n).Append('|'); }
        if (catalogFromId < 0 || !saveable.Contains(catalogFromId)) catalogFromId = saveable.Count > 0 ? saveable[0] : -1;
        string k = key.ToString() + catalogFromId;
        if (k != saveableShown && !catalogFrom.IsOpen)
        {
            saveableShown = k;
            catalogFrom.Set(names, saveable.IndexOf(catalogFromId), index => { catalogFromId = saveable[index]; saveableShown = ""; }, "Pick a ship");
        }
        catalogSave.interactable = catalogFromId >= 0;
        Set(catalogSaveLabel, catalogFromId >= 0 ? $"Save {fleet.Roster.NameOf(catalogFromId)} to the catalog" : "No ship to save");
    }

    void ShowCatalogShip()
    {
        bool shown = catalogPicked != null;
        catalogDetail.gameObject.SetActive(shown);
        catalogEmpty.gameObject.SetActive(!shown);
        foreach (CatalogRow row in catalogRows) if (row.Entry != null) Picked(row.Button, row.Entry == catalogPicked);
        if (!shown) return;
        CatalogShipData e = catalogPicked;
        catalogName.SetTextWithoutNotify(e.name);

        var bill = ShipCatalog.Bill(e);
        float mass = 0f;
        var text = new StringBuilder();
        int lines = 0;
        foreach (var (kind, tier, count) in bill)
        {
            mass += PartDef.Of(kind).MassAt(tier) * count;
            if (lines++ < 12) text.Append(count).Append(" × ").Append(PartDef.Of(kind).Name).Append(tier > 1 ? " T" + tier : "").Append('\n');
        }
        if (bill.Count > 12) text.Append(Ui.Colored($"and {bill.Count - 12} more kinds", ColorUtility.ToHtmlStringRGB(Ui.Dim)));
        catalogBill.text = text.ToString();
        catalogSub.text = $"{ShipCatalog.PartCount(e)} parts  ·  {mass:0} Mass" + (string.IsNullOrEmpty(e.savedAt) ? "" : "  ·  saved " + e.savedAt);
        catalogSettings.text = SettingsText(e.ship);
    }

    /// <summary>What a blueprint carries besides its parts, in a few lines.</summary>
    static string SettingsText(ShipSaveData s)
    {
        var t = new StringBuilder();
        string dim = ColorUtility.ToHtmlStringRGB(Ui.Dim);
        OrderKind kind = OrderInfo.Parse(s.order);
        t.Append("Order  ").Append(OrderInfo.Name(kind)).Append('\n');
        if (kind == OrderKind.HarvestNearestAsteroids)
        {
            t.Append("Unloads  ").Append(s.unloadKind == UnloadKind.Station.ToString() && !string.IsNullOrEmpty(s.unloadStation) ? "at " + s.unloadStation : s.unloadKind == UnloadKind.Engine.ToString() ? "at the " + EngineDropOff.SiteName : "nowhere set").Append('\n');
            if (s.transportAbove > 0f) t.Append("Transports above  ").Append(s.transportAbove.ToString("0")).Append(" Mass\n");
        }
        t.Append("Follow band  ").Append(s.minFollow.ToString("0")).Append("–").Append(s.maxFollow.ToString("0")).Append(" m\n");
        t.Append("Autopilot  ").Append(s.autopilot ? "on" : "off").Append("   Marker  ").Append(s.hideMarker ? "hidden" : "shown").Append('\n');
        int off = 0, noFeed = 0, machines = 0, doors = 0;
        if (s.parts != null)
            foreach (PartStateData p in s.parts)
            {
                if (p == null) continue;
                if (!p.on) off++;
                if (!p.crossfeed) noFeed++;
                if (p.hasMachine || !string.IsNullOrEmpty(p.recipePart)) machines++;
                if (p.doorOpen) doors++;
            }
        t.Append("Parts switched off  ").Append(off).Append('\n');
        if (noFeed > 0) t.Append("Crossfeed off  ").Append(noFeed).Append('\n');
        if (doors > 0) t.Append("Doors open  ").Append(doors).Append('\n');
        t.Append("Machines set up  ").Append(machines).Append('\n');
        t.Append(Ui.Colored("Kept: settings and order. Left out: cargo, charge, and orders that name a ship of this game.", dim));
        return t.ToString();
    }

    void SaveToCatalog()
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || catalogFromId < 0) return;
        ShipSaveData data = fleet.ShipData(catalogFromId);
        if (data == null) { CatalogStatus("That ship is gone.", true); return; }
        if (data.design == null || data.design.parts == null || data.design.parts.Count == 0) { CatalogStatus("That ship has no parts.", true); return; }
        catalogPicked = ShipCatalogStore.Add(data, data.name);
        catalogFirst = Mathf.Max(0, (ShipCatalogStore.Ships.Count - 1) / CatalogRows * CatalogRows);
        CatalogStatus($"{data.name} is in the catalog as {catalogPicked.name}.", false);
    }

    void CopyCatalogText()
    {
        if (catalogPicked == null) return;
        string text = ShipCatalogStore.Export(catalogPicked);
        WebShell.CopyText(text);
        catalogText.SetTextWithoutNotify(text.Length <= 6000 ? text : "");
        CatalogStatus(text.Length <= 6000
            ? $"{catalogPicked.name} is on the clipboard ({text.Length} characters) and in the box below. Paste it into another game's Catalog tab."
            : $"{catalogPicked.name} is on the clipboard ({text.Length} characters, too long to show). Paste it into another game's Catalog tab.", false);
    }

    void ImportCatalogText(string text)
    {
        CatalogShipData e = ShipCatalogStore.Import(text, out string why);
        if (e == null) { CatalogStatus(why, true); return; }
        catalogPicked = e;
        catalogFirst = Mathf.Max(0, (ShipCatalogStore.Ships.Count - 1) / CatalogRows * CatalogRows);
        catalogText.SetTextWithoutNotify("");
        CatalogStatus($"Imported {e.name}: {ShipCatalog.PartCount(e)} parts.", false);
    }

    void SpawnCatalogShip()
    {
        FleetManager fleet = FleetManager.Active;
        if (fleet == null || catalogPicked == null) return;
        VesselRecord r = fleet.SpawnFromCatalog(catalogPicked, out string why);
        if (r == null) { CatalogStatus(why, true); return; }
        CatalogStatus($"{r.Name} is made beside you, built, with its order: {OrderInfo.Name(r.Order.Kind)}.", false);
    }

    void CatalogStatus(string text, bool bad)
    {
        catalogStatus.text = text ?? "";
        catalogStatus.color = bad ? Ui.Amber : FleetUi.Dim;
    }

    bool CatalogDropdownOpen() => catalogFrom != null && catalogFrom.IsOpen;
    void CloseCatalogDropdowns() => catalogFrom?.Close();
}
