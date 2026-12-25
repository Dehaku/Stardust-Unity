using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What the Celestial Engine's Observatory adds to the map (ENDGAME.md): the Find fields panel (the nearest asteroid fields, or the nearest with a matter,
/// drawn as coloured clouds) and scanning a planet or moon for what it is made of, from any distance. Both are worked out from how things are generated,
/// so nothing is loaded and nothing is saved.
/// </summary>
public sealed partial class MapScreen
{
    /// <summary>Beside the Active waypoints' tab, which stays at the edge.</summary>
    const float FieldPanelLeft = 44f;
    const float FieldPanelWidth = 372f, FieldRowHeight = 58f, FieldChipHeight = 25f;
    const int FieldsWanted = 30, FieldCellsPerStep = 16;
    const double FieldBudgetMs = 2.5;

    /// <summary>A found field as the list and the map show it.</summary>
    sealed class FieldLine
    {
        public RectTransform Root;
        public TMP_Text Name, Sub, Right;
        public Image Dot;
        public GalaxyField Field;
    }

    /// <summary>What is known of a field: its colour on the map, and its text. Worked out once.</summary>
    sealed class FieldLook { public Color Colour; public string Matters; }

    RectTransform fieldPanel, matterCard;
    TMP_Text fieldNote, matterText;
    Button fieldButton, fieldWaypoint;
    int fieldWaypointShown = -1;
    bool fieldsOpen;
    int fieldPick = -1; // into FieldFacts.Searchable; -1 is any field
    FieldSearch fieldSearch;
    float nextFieldRefresh;
    readonly List<Button> fieldChips = new List<Button>();
    readonly List<FieldLine> fieldLines = new List<FieldLine>();
    readonly Dictionary<Long3, FieldLook> fieldLooks = new Dictionary<Long3, FieldLook>();
    RectTransform fieldList;
    readonly HashSet<BodyId> scannedBodies = new HashSet<BodyId>();
    MapPick matterShown;
    bool matterCardOn;

    static bool HasObservatory => EngineRunner.Has(EngineSection.Observatory) || (Player.Active != null && Player.Active.Creative);

    void BuildFieldPanel(RectTransform topBar)
    {
        fieldButton = Ui.Button(topBar, "Find fields", UiButton.Normal, () => ShowFields(!fieldsOpen), 19f);
        ((RectTransform)fieldButton.transform).TopRight(250f, 10f, 140f, 40f);

        fieldPanel = Ui.Node("Find fields", uiRoot.transform).TopLeft(FieldPanelLeft, WaypointTop, FieldPanelWidth, 800f);
        Ui.MakeWindow(fieldPanel, "Find fields", 42f);
        TMP_Text title = Ui.Label(fieldPanel, "FIND ASTEROID FIELDS", 19f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 6f;
        title.rectTransform.TopBand(20f, 16f, 10f, 30f);
        // Chips: any field, then every matter a field can be made of.
        const int across = 4;
        float w = (FieldPanelWidth - 32f - (across - 1) * 4f) / across;
        for (int i = -1; i < FieldFacts.Searchable.Length; i++)
        {
            int at = i, slot = i + 1;
            Button b = Ui.Button(fieldPanel, i < 0 ? "Any" : MatterInfo.DisplayName(FieldFacts.Searchable[i]), UiButton.Chip, () => StartFieldSearch(at), 14f);
            ((RectTransform)b.transform).TopLeft(16f + slot % across * (w + 4f), 46f + slot / across * (FieldChipHeight + 4f), w, FieldChipHeight);
            TMP_Text chip = Ui.LabelOf(b); // the long names shrink to fit
            chip.enableAutoSizing = true; chip.fontSizeMin = 10f; chip.fontSizeMax = 14f;
            fieldChips.Add(b);
        }
        float y = 46f + ((FieldFacts.Searchable.Length + across) / across) * (FieldChipHeight + 4f) + 4f;
        fieldNote = Ui.Para(fieldPanel, "", 15f, Ui.Dim);
        fieldNote.rectTransform.TopBand(18f, 14f, y, 42f);
        fieldList = Ui.Scroll(Ui.Node("List", fieldPanel).Stretch(12f, y + 44f, 8f, 12f), 4f);
        fieldPanel.gameObject.SetActive(false);

        // What a scanned body or a field is made of: beside the panel, where a star's scoop card goes.
        matterCard = Ui.Node("Matter card", uiRoot.transform).TopRight(PanelRight + PanelWidth + 10f, PanelTop, 330f, 200f);
        Ui.Frame(matterCard, new Color(0.03f, 0.055f, 0.08f, 0.94f), Ui.CardEdge, false, 0.8f);
        TMP_Text head = Ui.Label(matterCard, "MATTER", 18f, Ui.Accent, UiWeight.Bold);
        head.characterSpacing = 6f;
        head.rectTransform.TopLeft(16f, 10f, 298f, 28f);
        matterText = Ui.Para(matterCard, "", 17f, Ui.Text, UiWeight.Medium);
        matterText.rectTransform.TopLeft(16f, 44f, 298f, 140f);
        fieldWaypoint = Ui.Button(matterCard, "", UiButton.Normal, ToggleFieldWaypoint, 17f); // a field's own: it has no mark of its own on the map
        ((RectTransform)fieldWaypoint.transform).BottomBand(16f, 16f, 12f, 34f);
        WindowFrame.Movable(matterCard, "Map matter card", 42f);
        matterCard.gameObject.SetActive(false);
    }

    void ToggleFieldWaypoint()
    {
        if (selected.Kind != MapPickKind.Field) return;
        PlayerWaypoint own = OwnOf(selected);
        if (own != null) WaypointActions.Remove(own.Id);
        else WaypointActions.AskAdd(NameOf(selected), selected.Field.Centre, WaypointKind.Field, selected.Field.Reach);
    }

    /// <summary>The field card's button: 0 hidden (a planet's card), 1 Add, 2 Remove, 3 as many as there can be.</summary>
    void RefreshFieldWaypoint()
    {
        int state = selected.Kind != MapPickKind.Field ? 0 : OwnOf(selected) != null ? 2 : WaypointActions.AddRefusal(WaypointKind.Field) == null ? 1 : 3;
        if (state == fieldWaypointShown) return;
        fieldWaypointShown = state;
        fieldWaypoint.gameObject.SetActive(state != 0);
        fieldWaypoint.interactable = state != 3;
        Ui.LabelOf(fieldWaypoint).text = state == 2 ? "Remove waypoint" : "Add waypoint";
    }

    /// <summary>Opens or closes the Find fields panel. It stands where the Active waypoints slide out: they slide in while it is open, and back out after.</summary>
    void ShowFields(bool on)
    {
        fieldsOpen = on;
        fieldPanel.gameObject.SetActive(on);

        Ui.Style(fieldButton, on ? UiButton.Primary : UiButton.Normal);
        if (on && fieldSearch == null && HasObservatory) StartFieldSearch(fieldPick);
        nextFieldRefresh = 0f;
    }

    void StartFieldSearch(int pick)
    {
        fieldPick = pick;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        fieldSearch = HasObservatory && streamer != null && streamer.Seed != 0
            ? new FieldSearch(streamer.Seed, cam.Centre, pick < 0 ? (Matter?)null : FieldFacts.Searchable[pick], FieldsWanted) : null;
        for (int i = 0; i < fieldChips.Count; i++) Ui.Style(fieldChips[i], i - 1 == pick ? UiButton.ChipOn : UiButton.Chip);
        nextFieldRefresh = 0f;
    }

    FieldLook LookOf(GalaxyField field)
    {
        if (fieldLooks.TryGetValue(field.Cell, out FieldLook look)) return look;
        if (fieldLooks.Count > 500) fieldLooks.Clear();
        var matter = new Matter[3]; var share = new float[3];
        FieldFacts.Top(field.Family, matter, share);
        var sb = new StringBuilder(120);
        for (int i = 0; i < 3; i++) AppendShare(sb, matter[i], share[i], i > 0 ? "   " : "");
        look = new FieldLook { Matters = sb.ToString(), Colour = AsteroidOres.UiColor(field.Family.Signature) };
        fieldLooks[field.Cell] = look;
        return look;
    }

    static void AppendShare(StringBuilder sb, Matter m, float share, string before)
    {
        Color c = Color.Lerp(AsteroidOres.UiColor(m), Color.white, 0.25f);
        sb.Append(before).Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(MatterInfo.DisplayName(m)).Append("</color> ")
          .Append(share >= 0.01f ? (share * 100f).ToString("0", Culture) : "<1").Append('%');
    }

    /// <summary>Every frame while the map is open: goes on with a search, and refreshes the list a few times a second.</summary>
    void RefreshFieldPanel()
    {
        if (fieldSearch != null && !fieldSearch.Done)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!fieldSearch.Step(FieldCellsPerStep) && watch.Elapsed.TotalMilliseconds < FieldBudgetMs) { }
            if (fieldSearch.Done) nextFieldRefresh = 0f;
        }
        if (!fieldsOpen || Time.unscaledTime < nextFieldRefresh) return;
        nextFieldRefresh = Time.unscaledTime + 0.25f;
        bool has = HasObservatory;
        int found = fieldSearch != null ? fieldSearch.Found.Count : 0;
        string note = !has ? "Needs the Observatory: a section of the Celestial Engine, at its site on the home planet."
            : fieldSearch == null ? "Pick a matter."
            : !fieldSearch.Done ? "Looking further out..."
            : found == 0 ? "No such field within 200 km of here."
            : $"The nearest {found} to where the map was centred. Move the map and pick again to look elsewhere.";
        if (fieldNote.text != note) fieldNote.text = note;
        for (int i = 0; i < fieldChips.Count; i++) if (fieldChips[i].interactable != has) fieldChips[i].interactable = has;
        for (int i = 0; i < found; i++)
        {
            if (i == fieldLines.Count) fieldLines.Add(NewFieldLine());
            FieldLine line = fieldLines[i];
            if (!line.Root.gameObject.activeSelf) line.Root.gameObject.SetActive(true);
            GalaxyField field = fieldSearch.Found[i].Field;
            if (line.Field != field)
            {
                FieldLook look = LookOf(field);
                line.Field = field;
                line.Name.text = field.Name;
                line.Sub.text = look.Matters;
                line.Dot.color = look.Colour;
            }
            string far = Distance(GalacticPosition.Distance(haveShip ? shipAt : cam.Centre, field.Centre));
            if (line.Right.text != far) line.Right.text = far;
        }
        for (int i = found; i < fieldLines.Count; i++) if (fieldLines[i].Root.gameObject.activeSelf) fieldLines[i].Root.gameObject.SetActive(false);
        float top = LeftTop, height = Mathf.Max(420f, screenH / uiScale - top - WaypointBottom);
        HudArranger.SetHome(fieldPanel, new Vector2(FieldPanelLeft, -top));
        if (!Mathf.Approximately(fieldPanel.sizeDelta.y, height)) fieldPanel.sizeDelta = new Vector2(FieldPanelWidth, height);
    }

    FieldLine NewFieldLine()
    {
        var line = new FieldLine { Root = Ui.Row(fieldList, FieldRowHeight, Ui.Card, new Color(1f, 1f, 1f, 0f)) };
        Button pick = Ui.Button(line.Root, "", UiButton.Normal, () => { SelectField(line.Field); }, 17f);
        ((RectTransform)pick.transform).Stretch(0f, 0f, 0f, 0f);
        Image edge = Ui.EdgeOf((RectTransform)pick.transform);
        if (edge != null) edge.color = Color.clear;
        line.Name = Ui.LabelOf(pick);
        line.Name.alignment = TextAlignmentOptions.MidlineLeft;
        line.Name.rectTransform.TopBand(28f, 74f, 5f, 24f);
        line.Right = Ui.Label(pick.transform, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        line.Right.rectTransform.TopRight(8f, 5f, 70f, 24f);
        line.Sub = Ui.Label(pick.transform, "", 14f, Ui.Dim);
        line.Sub.rectTransform.TopBand(28f, 4f, 30f, 22f);
        line.Dot = Ui.Swatch(pick.transform, Color.white, 11f);
        RectTransform dot = line.Dot.rectTransform;
        dot.anchorMin = dot.anchorMax = new Vector2(0f, 0.5f);
        dot.anchoredPosition = new Vector2(14f, 0f);
        return line;
    }

    static MapPick PickOfField(GalaxyField field) => new MapPick { Kind = MapPickKind.Field, Field = field, At = field.Centre };

    void SelectField(GalaxyField field)
    {
        if (field == null) return;
        selected = PickOfField(field);
        lastClick = default;
        cam.GlideTo(field.Centre);
    }

    // ------------------------------------------------------------------ on the map

    bool FieldsShown => fieldsOpen && fieldSearch != null;

    void AddFields()
    {
        if (FieldsShown) for (int i = 0; i < fieldSearch.Found.Count; i++) AddFieldCloud(fieldSearch.Found[i].Field);
        if (selected.Kind == MapPickKind.Field && !(FieldsShown && FoundField(selected.Field))) AddFieldCloud(selected.Field);
    }

    bool FoundField(GalaxyField field)
    {
        for (int i = 0; i < fieldSearch.Found.Count; i++) if (fieldSearch.Found[i].Field.Cell == field.Cell) return true;
        return false;
    }

    /// <summary>A field as soft clouds the size of its lobes (never too small to see), in its main ore's colour.</summary>
    void AddFieldCloud(GalaxyField field)
    {
        Color colour = LookOf(field).Colour;
        float perKm = screenH / (2f * Mathf.Tan(MapRenderer.FieldOfView * 0.5f * Mathf.Deg2Rad));
        for (int i = 0; i < field.Lobes.Length; i++)
        {
            Vector3 at = Rel(field.Centre + field.Lobes[i].Offset);
            float depth = Vector3.Dot(at, mapForward) + (float)(cam.Distance * 0.001);
            if (depth <= 0.01f) continue;
            float px = Mathf.Clamp((float)(field.Lobes[i].Radius * 0.001) * perKm / depth * 1.4f, 9f, 400f);
            sprites.Sprite(at, px, MapBatch.SpriteStar, 1.2f / px, 0.9f, Px(colour, 0.55f));
        }
    }

    // ------------------------------------------------------------------ what a body is made of

    /// <summary>What a scan can tell of: planets and moons, and an asteroid pointed at in flight while it is known what it was made of.</summary>
    static bool CanScan(MapPick pick) => pick.Kind == MapPickKind.Body || (pick.Kind == MapPickKind.Rock && pick.Rock.Makeup != null && pick.Rock.Mass > 0.0);
    bool Scanned(MapPick pick) => CanScan(pick) && scannedBodies.Contains(pick.Kind == MapPickKind.Body ? pick.Body.Id : pick.Rock.Id);

    /// <summary>Scans a planet, moon or asteroid from here (the right-click menu): its card stays for as long as the game runs.</summary>
    void ScanMatter(MapPick pick)
    {
        if (!CanScan(pick) || !HasObservatory) return;
        if (scannedBodies.Count > 5000) scannedBodies.Clear();
        scannedBodies.Add(pick.Kind == MapPickKind.Body ? pick.Body.Id : pick.Rock.Id);
        selected = pick;
        UiSkin.Click();
    }

    /// <summary>The matter card: a selected field's three main matters, or everything in a scanned planet, moon or asteroid.</summary>
    void RefreshMatterCard()
    {
        bool on = selected.Kind == MapPickKind.Field || Scanned(selected);
        if (matterCardOn != on) { matterCardOn = on; matterCard.gameObject.SetActive(on); matterShown = default; }
        if (!on) return;
        RefreshFieldWaypoint();
        if (matterShown.Valid && matterShown.Same(selected)) return;
        matterShown = selected;
        var sb = new StringBuilder(400);
        if (selected.Kind == MapPickKind.Field)
        {
            var matter = new Matter[3]; var share = new float[3];
            FieldFacts.Top(selected.Field.Family, matter, share);
            for (int i = 0; i < 3; i++) AppendShare(sb, matter[i], share[i], i > 0 ? "\n" : "");
            sb.Append("\n<size=88%><color=#8FA3B2>and 2 or 3 traces that differ from rock to rock</color></size>");
        }
        else
        {
            bool rock = selected.Kind == MapPickKind.Rock;
            AsteroidMakeup makeup = rock ? selected.Rock.Makeup : selected.Body.Makeup();
            double mass = rock ? selected.Rock.Mass : selected.Body.Mass;
            Matter[] palette = makeup.Palette();
            float[] shares = makeup.Shares();
            System.Array.Sort(shares, palette);
            for (int i = palette.Length - 1; i >= 0; i--)
            {
                AppendShare(sb, palette[i], shares[i], i < palette.Length - 1 ? "\n" : "");
                sb.Append("   <color=#8FA3B2>").Append(CompactMass(shares[i] * mass)).Append("</color>");
            }
        }
        matterText.text = sb.ToString();
        matterText.ForceMeshUpdate();
        float height = Mathf.Max(40f, matterText.preferredHeight);
        matterText.rectTransform.sizeDelta = new Vector2(298f, height);
        matterCard.sizeDelta = new Vector2(330f, height + (selected.Kind == MapPickKind.Field ? 106f : 60f));
    }

    /// <summary>The map closed: the search's list goes (it is quick to make again), the scans stay.</summary>
    void DisposeFields()
    {
        fieldSearch = null;
        fieldLooks.Clear();
        foreach (FieldLine l in fieldLines) l.Field = null;
        if (fieldsOpen) ShowFields(false);
    }
}
