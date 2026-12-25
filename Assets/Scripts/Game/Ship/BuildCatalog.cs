using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Build mode's part catalog (B): a window on the left, in the Shift look (Ui), that replaces the old text palette. A search box (with a
/// Have only switch), group chips (All and the palette pages), a grid of every part with how many you have at the tier it is set to, and
/// below it the picked part: its tiers and size, power, heat and Mass, what one takes to make at a Factory, and Place, Make and Buy.
/// Clicking a card picks the part for the ghost, as the number keys do. The window can be moved and resized like the crafting window
/// (WindowFrame), and the camera's view slides sideways so the ship sits in the middle of the room the window leaves (a lens shift: the
/// projection is offset, so orbiting still turns about the ship). Creative mode (End) shows every part as free.
/// </summary>
[DefaultExecutionOrder(-100)] // before ShipBuildMode's ray (it uses the shifted projection) and before the HUD reads PointerOver
public class BuildCatalog : MonoBehaviour
{
    const float DefaultW = 480f, DefaultH = 890f, MinW = 380f, MinH = 620f, Bar = 50f, DetailH = 360f, Tile = 104f, TileH = 104f;

    /// <summary>The pointer is over the catalog: clicks don't place or remove, and the wheel scrolls the grid instead of zooming.</summary>
    public static bool PointerOver { get; private set; }

    /// <summary>The screen x (pixels) where the HUD's build stats panel starts, or 0 when it isn't shown: the ship is centred in the room left
    /// between the catalog and that panel. Set by the HUD.</summary>
    public static float StatsLeft { get; set; }

    static Rect screenRect;
    static bool screenRectValid;

    /// <summary>The open catalog's rectangle in screen pixels (false while it is closed): the HUD keeps the job tracker clear of it.</summary>
    public static bool TryGetScreenRect(out Rect rect) { rect = screenRect; return screenRectValid; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { PointerOver = false; StatsLeft = 0f; screenRectValid = false; }

    GameObject root;
    Canvas canvas;
    RectTransform panel, body, gridBox, grid, detail, detailBody;
    TMP_InputField search;
    Button haveOnlyButton;
    readonly List<Button> chips = new List<Button>();
    readonly List<float> chipWidths = new List<float>();
    readonly List<Action> refresh = new List<Action>();
    readonly List<(PartKind kind, Image back, TMP_Text count)> tiles = new List<(PartKind, Image, TMP_Text)>();
    TMP_Text title, classTitle, classNote;
    RectTransform classFill;
    readonly Vector3[] panelCorners = new Vector3[4];
    int group = -1;           // the chip picked: -1 All, else a palette page
    bool haveOnly;
    string filter = "";
    int gridSig = int.MinValue, detailSig = int.MinValue;
    float nextRefresh;
    bool open;
    ShipBuildMode build;

    // The camera's sideways lens shift (in viewport units, -1 to 1), eased toward where the window leaves room.
    Camera shifted;
    float shift;

    /// <summary>Makes the catalog (once): the HUD calls it.</summary>
    public static BuildCatalog Ensure()
    {
        BuildCatalog c = FindAnyObjectByType<BuildCatalog>();
        if (c != null) return c;
        return new GameObject("Build catalog").AddComponent<BuildCatalog>();
    }

    void Awake() => Make();

    void OnDisable()
    {
        PointerOver = false;
        screenRectValid = false;
        ShipControls.CatalogBlock = false;
        ResetLens();
    }

    // ------------------------------------------------------------------ the frame

    void Update()
    {
        Ship ship = Pilot.Ship;
        build = ship != null ? ship.Build : null;
        bool show = build != null && build.Active;
        if (show != open) SetOpen(show);
        UpdateLens();
        if (!open)
        {
            PointerOver = false;
            screenRectValid = false;
            ShipControls.CatalogBlock = false;
            return;
        }

        panel.GetWorldCorners(panelCorners); // an overlay canvas: world corners are screen pixels
        screenRect = Rect.MinMaxRect(panelCorners[0].x, panelCorners[0].y, panelCorners[2].x, panelCorners[2].y);
        screenRectValid = true;

        LayOutChips();
        int g = GridSig();
        if (g != gridSig) { gridSig = g; BuildGrid(); }
        int d = DetailSig();
        if (d != detailSig) { detailSig = d; BuildDetail(); }
        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.2f;
            foreach (Action a in refresh) a();
            RefreshTiles();
            RefreshClass();
        }

        Mouse mouse = Mouse.current;
        Vector2 at = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        bool over = mouse != null && (RectTransformUtility.RectangleContainsScreenPoint(panel, at, null) || WindowFrame.Dragging || EdgeNear(at));
        PointerOver = over && !HudArranger.Arranging;
        ShipControls.CatalogBlock = search != null && search.isFocused;
    }

    void SetOpen(bool on)
    {
        open = on;
        panel.gameObject.SetActive(on);
        gridSig = detailSig = int.MinValue;
        nextRefresh = 0f;
        if (!on)
        {
            if (EventSystem.current != null && search != null && EventSystem.current.currentSelectedGameObject == search.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
            ResizeCursor.Hide();
        }
    }

    /// <summary>The pointer is on the grab zone just outside the window's edge.</summary>
    bool EdgeNear(Vector2 at)
    {
        Vector3[] c = new Vector3[4];
        panel.GetWorldCorners(c);
        const float m = 8f;
        return at.x >= c[0].x - m && at.x <= c[2].x + m && at.y >= c[0].y - m && at.y <= c[2].y + m;
    }

    // ------------------------------------------------------------------ the camera

    /// <summary>
    /// Slides the view so the ship (what the camera looks at) sits in the middle of the screen's free side: an off-centre projection, eased
    /// in and out. It is set before anything else this frame reads the camera, so build mode's ray and the HUD's markers agree with it.
    /// </summary>
    void UpdateLens()
    {
        Camera cam = Camera.main;
        if (shifted != null && shifted != cam) ResetLens();
        float target = 0f;
        if (open && cam != null && Screen.width > 0)
        {
            Vector3[] c = new Vector3[4];
            panel.GetWorldCorners(c); // screen pixels: the canvas is Screen Space Overlay
            float left = Mathf.Clamp(c[0].x, 0f, Screen.width), right = Mathf.Clamp(c[2].x, 0f, Screen.width);
            // The free side ends at the stats panel when that lies past the catalog with room between them.
            float end = StatsLeft > right + Screen.width * 0.15f ? Mathf.Min(StatsLeft, Screen.width) : Screen.width;
            float roomLeft = left, roomRight = end - right;
            float centre = roomRight >= roomLeft ? (right + end) * 0.5f : left * 0.5f;
            target = centre / Screen.width * 2f - 1f;
        }
        shift = Mathf.Lerp(shift, target, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
        if (Mathf.Abs(shift) < 0.0005f && Mathf.Abs(target) < 0.0005f) { shift = 0f; ResetLens(); return; }
        if (cam == null) return;
        shifted = cam;
        cam.ResetProjectionMatrix(); // picks up field of view and aspect changes
        Matrix4x4 p = cam.projectionMatrix;
        p.m02 = -shift; // a point on the view axis lands at Shift in viewport units
        cam.projectionMatrix = p;
    }

    void ResetLens()
    {
        if (shifted != null) shifted.ResetProjectionMatrix();
        shifted = null;
    }

    // ------------------------------------------------------------------ the window

    void Make()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
        }
        root = new GameObject("Build Catalog", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 15; // above the HUD (10) and the part panels (12), under the crafting window (16)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Build catalog", root.transform);
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.anchoredPosition = new Vector2(16f, -112f); // under the credits panel
        panel.sizeDelta = new Vector2(DefaultW, DefaultH);
        RectTransform bar = Ui.MakeWindow(panel, "Build catalog", Bar, new Vector2(MinW, MinH));
        title = Ui.Label(bar, "BUILD", 20f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 10f;
        title.rectTransform.TopBand(24f, 70f, 0f, Bar);
        Button close = Ui.Button(bar, "X", UiButton.Ghost, () => { if (build != null) build.Leave(); }, 18f);
        ((RectTransform)close.transform).TopRight(12f, 8f, 34f, 34f);
        if (UiSkin.Active != null && UiSkin.Active.iconClose != null)
        {
            Ui.LabelOf(close).text = "";
            Image icon = Ui.Flat(Ui.Node("Icon", close.transform).Stretch(9f, 9f, 9f, 9f), Ui.Dim);
            icon.sprite = UiSkin.Active.iconClose;
            icon.preserveAspect = true;
        }
        BuildClassBox();
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(12f, 12f, Bar, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.8f));

        body = Ui.Node("Body", panel).Stretch(14f, Bar + 12f, 14f, 14f);
        search = Ui.Search(body, "search parts...");
        search.GetComponent<RectTransform>().TopBand(0f, 112f, 0f, 38f);
        search.onValueChanged.AddListener(s => filter = s ?? "");
        haveOnlyButton = Ui.Button(body, "Have only", UiButton.Chip, () => haveOnly = !haveOnly, 15f);
        ((RectTransform)haveOnlyButton.transform).TopRight(0f, 4f, 104f, 30f);
        for (int i = -1; i < PalettePages.Count; i++)
        {
            int index = i;
            string name = i < 0 ? "All" : PalettePages.Get(i).Name.Replace(" and ", " & ");
            chips.Add(Ui.Button(body, name, UiButton.Chip, () => PickGroup(index), 15f));
            chipWidths.Add(22f + name.Length * 8.2f);
        }

        gridBox = Ui.Node("Grid", body).Stretch(0f, 90f, 0f, DetailH + 10f);
        grid = Ui.ScrollGrid(gridBox, Tile, TileH, 8f);

        detail = Ui.Node("Detail", body).BottomBand(0f, 0f, 0f, DetailH);
        Ui.Flat(Ui.Node("Line", detail).TopBand(0f, 0f, 0f, 1f), new Color(1f, 1f, 1f, 0.1f));

        panel.gameObject.SetActive(false);
    }

    /// <summary>The ship's class (Asteroid, Moon, Planet, Star) and its Mass to the next one: a small box on the catalog's top edge, so it moves with the window.</summary>
    void BuildClassBox()
    {
        RectTransform box = Ui.Node("Ship class", panel);
        box.anchorMin = new Vector2(0f, 1f); box.anchorMax = new Vector2(1f, 1f); box.pivot = new Vector2(0.5f, 0f);
        box.offsetMin = new Vector2(0f, 8f); box.offsetMax = new Vector2(0f, 8f + 66f); // 8 above the catalog's top edge, 66 tall
        Ui.Frame(box, new Color(0.02f, 0.035f, 0.055f, 0.92f), new Color(1f, 1f, 1f, 0.12f), false, 0.5f);
        classTitle = Ui.Label(box, "", 18f, HudStrip.Quest, UiWeight.Bold, TextAlignmentOptions.MidlineLeft);
        classTitle.characterSpacing = 3f;
        classTitle.rectTransform.TopBand(14f, 14f, 6f, 24f);
        RectTransform track = Ui.Node("Track", box).TopBand(14f, 14f, 34f, 8f);
        Ui.Flat(track, Ui.Track);
        classFill = Ui.Node("Fill", track);
        classFill.anchorMin = Vector2.zero; classFill.anchorMax = new Vector2(0f, 1f); classFill.offsetMin = classFill.offsetMax = Vector2.zero;
        Ui.Flat(classFill, HudStrip.Quest);
        classNote = Ui.Label(box, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineLeft);
        classNote.rectTransform.TopBand(14f, 14f, 44f, 20f);
    }

    string classShown;

    void RefreshClass()
    {
        Ship ship = Pilot.Ship;
        if (ship == null || ship.Body == null || classTitle == null) return;
        float mass = ship.Body.mass + (ship.Storage != null ? ship.Storage.Used : 0f); // the same total as PlayerState.RankOf
        RankStatus rank = Ranks.Evaluate(mass);
        string note = rank.IsTop ? "Star class: the largest there is"
            : Ranks.MassToNext(mass).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " more Mass to " + rank.NextTitle + " class";
        string head = rank.Title.ToUpperInvariant() + "-CLASS SHIP";
        if (rank.Index == 0) head = "DUST-CLASS SHIP";
        string sig = head + "|" + note;
        if (sig != classShown) { classShown = sig; classTitle.text = head; classNote.text = note; }
        float f = rank.IsTop ? 1f : Mathf.Clamp01(rank.Progress);
        if (!Mathf.Approximately(classFill.anchorMax.x, f)) classFill.anchorMax = new Vector2(f, 1f);
    }

    /// <summary>A chip picks a group; a page's chip also turns build mode to that page, so the number keys pick from what is shown.</summary>
    void PickGroup(int index)
    {
        group = index;
        if (index >= 0 && build != null) build.TurnPage(index - build.Page);
    }

    /// <summary>The chips wrap onto more rows when the window is narrow, and the grid starts below them.</summary>
    void LayOutChips()
    {
        float room = body.rect.width, x = 0f, y = 46f;
        for (int i = 0; i < chips.Count; i++)
        {
            float w = chipWidths[i];
            if (x > 0f && x + w > room) { x = 0f; y += 34f; }
            ((RectTransform)chips[i].transform).TopLeft(x, y, w, 28f);
            x += w + 6f;
            Ui.Style(chips[i], i - 1 == group ? UiButton.ChipOn : UiButton.Chip);
        }
        Ui.Style(haveOnlyButton, haveOnly ? UiButton.ChipOn : UiButton.Chip);
        gridBox.offsetMax = new Vector2(0f, -(y + 38f));
    }

    // ------------------------------------------------------------------ what is shown

    static Player Player => Player.Active;
    static bool Creative => Player != null && Player.Creative;

    static int Owned(PartKind kind, int tier) => Player != null ? Player.OwnedParts(kind, tier) : 0;

    static int OwnedAny(PartKind kind)
    {
        int n = 0;
        for (int t = 1; t <= PartDef.Of(kind).MaxTier; t++) n += Owned(kind, t);
        return n;
    }

    /// <summary>What the grid shows: the group, the search, Have only, and (for Have only) which parts are owned.</summary>
    int GridSig()
    {
        unchecked
        {
            int h = group * 31 + (haveOnly ? 7 : 0) + filter.Trim().ToLowerInvariant().GetHashCode() * 17 + (Creative ? 3 : 0);
            if (FirstHourRunner.Wanted.Count > 0) h = h * 31 + 1 + (int)FirstHourRunner.Wanted[0];
            if (haveOnly) foreach (PartDef def in PartDef.All) h = h * 3 + (OwnedAny(def.Kind) > 0 ? 1 : 0);
            return h;
        }
    }

    bool Shown(PartKind kind)
    {
        if (group >= 0 && PalettePages.PageOf(kind) != group) return false;
        if (haveOnly && !Creative && OwnedAny(kind) == 0) return false;
        string f = filter.Trim();
        if (f.Length == 0) return true;
        PartDef def = PartDef.Of(kind);
        return def.Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0
            || PalettePages.Get(PalettePages.PageOf(kind)).Name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0
            || def.Summary.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool IsWanted(IReadOnlyList<PartKind> wanted, PartKind kind)
    {
        for (int i = 0; i < wanted.Count; i++) if (wanted[i] == kind) return true;
        return false;
    }

    void BuildGrid()
    {
        for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);
        tiles.Clear();
        int shown = 0;
        IReadOnlyList<PartKind> wanted = FirstHourRunner.Wanted; // what the First Hour's goal is about comes first, whatever the group shown
        foreach (PartKind kind in wanted) { MakeTile(kind); shown++; }
        for (int p = 0; p < PalettePages.Count; p++)
            foreach (PartKind kind in PalettePages.Get(p).Kinds)
                if (Shown(kind) && !IsWanted(wanted, kind)) { MakeTile(kind); shown++; }
        if (shown == 0)
        {
            RectTransform note = Ui.Node("None", grid);
            Ui.Para(note, haveOnly ? "No parts in the cargo match. Buy them at a Trade station or make them with a Factory." : "No part matches.", 15f, Ui.Dim)
              .rectTransform.Stretch(4f, 4f, 4f, 4f);
        }
        RefreshTiles();
    }

    void MakeTile(PartKind kind)
    {
        PartDef def = PartDef.Of(kind);
        RectTransform card = Ui.Node("Card " + kind, grid);
        Image back = Ui.Frame(card, Ui.Card, Ui.CardEdge, true, 0.6f);
        var button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => { UiSkin.Click(); if (build != null) build.Select(kind); });
        GuideTag.Set(button, FirstHourGuide.BuildTileKey(kind));
        Image cube = Ui.Cube(card, PartColour(kind));
        cube.rectTransform.anchorMin = cube.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        cube.rectTransform.pivot = new Vector2(0.5f, 1f);
        cube.rectTransform.anchoredPosition = new Vector2(0f, -14f);
        cube.rectTransform.sizeDelta = new Vector2(38f, 40f);
        TMP_Text count = Ui.Label(card, "", 14f, Ui.Good, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        count.rectTransform.TopRight(6f, 3f, 60f, 18f);
        TMP_Text name = Ui.Label(card, def.Name, 14f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Top);
        name.textWrappingMode = TextWrappingModes.Normal;
        name.overflowMode = TextOverflowModes.Ellipsis;
        name.rectTransform.TopBand(4f, 4f, 60f, 40f);
        tiles.Add((kind, back, count));
    }

    /// <summary>The counts, the picked card and the key hints follow the game a few times a second.</summary>
    void RefreshTiles()
    {
        if (build == null) return;
        bool creative = Creative;
        foreach ((PartKind kind, Image back, TMP_Text count) in tiles)
        {
            if (back == null) continue;
            bool picked = kind == build.Selected;
            back.color = picked ? Ui.Selected : Ui.Card;
            Ui.EdgeOf(back.rectTransform).color = picked ? Ui.Accent : Ui.CardEdge;
            int tier = build.TierOf(kind);
            int n = Owned(kind, tier);
            string tierText = tier > 1 ? Ui.Colored("T" + tier + " ", Ui.HexDim) : "";
            count.text = tierText + (creative ? Ui.Colored("free", Ui.HexGood) : n > 0 ? "x" + n : Ui.Colored("x0", Ui.HexFaint));
        }
    }

    static Color PartColour(PartKind kind)
    {
        Color[] byPage = { new Color(0.62f, 0.68f, 0.78f), new Color(0.92f, 0.72f, 0.38f), new Color(0.88f, 0.42f, 0.46f), new Color(0.48f, 0.62f, 0.95f), new Color(0.95f, 0.5f, 0.3f) };
        Color c = byPage[PalettePages.PageOf(kind) % byPage.Length];
        float shade = 0.85f + 0.3f * Mathf.Repeat((int)kind * 0.37f, 1f);
        return new Color(Mathf.Clamp01(c.r * shade), Mathf.Clamp01(c.g * shade), Mathf.Clamp01(c.b * shade));
    }

    // ------------------------------------------------------------------ the picked part

    int DetailSig()
    {
        if (build == null) return 0;
        Player p = Player;
        unchecked
        {
            int h = (int)build.Selected * 97 + build.Tier * 13 + (Creative ? 5 : 0) + (p != null && p.CanBuyMatter ? 3 : 0);
            h = h * 31 + Mathf.RoundToInt(body.rect.width / 20f);
            if (p != null && p.State != null) h = h * 31 + p.State.Blueprints.Top(build.Selected);
            return h;
        }
    }

    void BuildDetail()
    {
        refresh.Clear();
        if (detailBody != null) Destroy(detailBody.gameObject);
        detailBody = Ui.Node("Part", detail).Stretch(0f, 10f, 0f, 0f);
        if (build == null) return;
        PartKind kind = build.Selected;
        PartDef def = PartDef.Of(kind);
        int tier = build.Tier;
        var part = new PartType(kind, tier);
        Player player = Player;
        bool creative = Creative;
        float width = detail.rect.width;

        Ui.Cube(detailBody, PartColour(kind)).rectTransform.TopLeft(0f, 4f, 64f, 66f);
        Ui.Label(detailBody, def.NameAt(tier), 24f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(78f, 0f, 0f, 32f);
        TMP_Text summary = Ui.Para(detailBody, def.Summary, 14f, Ui.Dim);
        summary.rectTransform.TopBand(78f, 0f, 32f, 40f);

        // Tier chips, wrapping, then the size at this tier.
        float x = 78f, y = 76f;
        for (int t = 1; t <= def.MaxTier; t++)
        {
            int pick = t;
            if (x + 40f > width) { x = 78f; y += 30f; }
            Button b = Ui.Button(detailBody, "T" + t, t == tier ? UiButton.ChipOn : UiButton.Chip, () => { if (build != null) build.SetTier(pick); }, 14f);
            ((RectTransform)b.transform).TopLeft(x, y, 38f, 26f);
            x += 42f;
        }
        Int3 size = def.SizeAt(tier);
        if (x + 70f > width) { x = 78f; y += 30f; }
        Ui.Label(detailBody, size.X + "x" + size.Y + "x" + size.Z, 15f, Ui.Dim).rectTransform.TopLeft(x + 4f, y, 80f, 26f);
        y += 38f;

        // Power, heat, Mass.
        float col = width / 3f;
        Stat(0f, y, col, "POWER", PowerText(def, tier));
        Stat(col, y, col, "HEAT", HeatText(def, tier));
        Stat(col * 2f, y, col, "MASS", Ui.Num(def.MassAt(tier)));
        y += 50f;

        // Everything else worth knowing at this tier, read from the game's rules (PartFacts).
        string facts = PartFacts.Lines(kind, tier, "<color=#" + Ui.HexDim + ">", "</color>", "Power", "Heat made", "Mass", "Size"); // those are above
        TMP_Text factsText = Ui.Para(detailBody, facts, 13f, Ui.Text);
        float factsHeight = factsText.GetPreferredValues(facts, width, 0f).y + 4f;
        factsText.rectTransform.TopBand(0f, 0f, y, factsHeight);
        y += factsHeight + 8f;

        // Making it.
        TMP_Text makeCaption = Ui.Label(detailBody, "", 15f, Ui.Accent, UiWeight.Bold);
        makeCaption.characterSpacing = 3f;
        makeCaption.rectTransform.TopBand(0f, 0f, y, 22f);
        y += 24f;
        TMP_Text needs = Ui.Para(detailBody, "", 14f, Ui.Text);
        needs.rectTransform.TopBand(0f, 0f, y, 40f);
        y += 46f;

        // Place, Make, Buy.
        float gap = 8f, w = (width - gap * 2f) / 3f;
        Button place = Ui.Button(detailBody, "", UiButton.Primary, () => { if (build != null) build.Select(kind); }, 15f);
        ((RectTransform)place.transform).TopLeft(0f, y, w, 36f);
        Button make = Ui.Button(detailBody, "Make 1", UiButton.Normal, () => MakeOne(part), 15f);
        ((RectTransform)make.transform).TopLeft(w + gap, y, w, 36f);
        Button buy = Ui.Button(detailBody, "Buy · " + PartShop.BuyPrice(kind, tier).ToString("N0", Ui.Culture) + " cr", UiButton.Normal,
                               () => { if (player != null) player.TryBuyPart(kind, tier); }, 15f);
        ((RectTransform)buy.transform).TopLeft((w + gap) * 2f, y, w, 36f);
        y += 42f;
        TMP_Text note = Ui.Label(detailBody, "", 13f, Ui.Dim);
        note.rectTransform.TopBand(0f, 0f, y, 20f);
        FitDetail(y + 20f + 10f);

        refresh.Add(() =>
        {
            int n = Owned(kind, tier);
            Ui.LabelOf(place).text = creative ? "Place (free)" : "Place (have " + n + ")";
            ShipCrafting crafting = Pilot.Ship != null ? Pilot.Ship.GetComponent<ShipCrafting>() : null;
            makeCaption.text = MakeCaption(part, crafting);
            needs.text = NeedsText(part, crafting);
            bool canMake = PartRecipes.CanMake(kind) && crafting != null && crafting.Settings != null && ShipCrafting.CanBuild(part);
            make.interactable = canMake;
            bool shop = player != null && player.CanBuyMatter;
            StationTrade ledger = shop ? player.Ledger : null; // what the docked station really has
            bool sold = ledger == null || ledger.SellsPart(kind, tier);
            bool inStock = ledger == null || (sold && ledger.PartsInStock(kind, tier) > 0);
            buy.interactable = shop && !creative && inStock;
            Ui.LabelOf(buy).text = shop && !creative && !inStock ? (sold ? "Out of stock" : "Not sold here") : "Buy · " + PartShop.BuyPrice(kind, tier).ToString("N0", Ui.Culture) + " cr";
            note.text = creative ? "Creative mode (" + KeyBindings.KeyText("Hud", "Creative", "End") + "): every part is free to place."
                      : !shop ? "Buy at a Trade station. Make needs a Factory and the blueprint, from a Quest station."
                      : !inStock ? (sold ? "This station has run out: stock comes back slowly." : "This station doesn't sell it.")
                      : "Bought parts go into the cargo.";
        });
        foreach (Action a in refresh) a();
    }

    void Stat(float x, float y, float w, string caption, string value)
    {
        TMP_Text c = Ui.Label(detailBody, caption, 12f, Ui.Dim, UiWeight.SemiBold);
        c.characterSpacing = 2f;
        c.rectTransform.TopLeft(x, y, w - 6f, 18f);
        Ui.Label(detailBody, value, 15f, Ui.Text, UiWeight.SemiBold).rectTransform.TopLeft(x, y + 18f, w - 6f, 24f);
    }

    /// <summary>
    /// Makes the detail area as tall as its content (at least DetailH), taking the room from the part grid above it, which keeps at least two
    /// rows of tiles.
    /// </summary>
    void FitDetail(float needed)
    {
        if (detail == null || gridBox == null || body == null) return;
        float most = Mathf.Max(DetailH, body.rect.height - 90f - TileH * 2f - 10f);
        float h = Mathf.Clamp(needed + 4f, DetailH, most);
        detail.BottomBand(0f, 0f, 0f, h);
        gridBox.Stretch(0f, 90f, 0f, h + 10f);
    }

    static string PowerText(PartDef def, int tier)
    {
        float o = def.OutputScaleAt(tier), u = def.UseScaleAt(tier);
        if (def.PowerOutput > 0f) return Ui.Colored("+" + Kw(def.PowerOutput * o), Ui.HexGood);
        if (Conversions.IsConverter(def.Kind)) return Ui.Colored("up to " + ConverterRules.PowerText(def.PowerUse * u), Ui.HexAmber);
        if (def.PowerUse > 0f) return Ui.Colored(Kw(def.PowerUse * u) + " in use", Ui.HexAmber);
        if (def.EnergyCapacity > 0f) return "stores " + Ui.Num(def.EnergyCapacity * o) + " kJ";
        return Ui.Colored("none", Ui.HexFaint);
    }

    static string HeatText(PartDef def, int tier)
    {
        float kw = PartHeat.WorkKW(def.Kind) * def.UseScaleAt(tier);
        if (kw > 0f) return Ui.Colored("+" + Kw(kw) + " at work", Ui.HexAmber);
        return Ui.Colored("none", Ui.HexFaint);
    }

    static string Kw(float kw) => kw >= 1000f ? Ui.Num(kw / 1000f) + " MW" : Ui.Num(kw) + " kW";

    static string MakeCaption(PartType part, ShipCrafting crafting)
    {
        if (!PartRecipes.CanMake(part.Kind)) return "CAN'T BE MADE";
        float rate = 0f;
        if (crafting != null && crafting.Bay != null)
            foreach (CraftingMachine m in crafting.Bay.Machines) if (m.Kind == CraftMachine.Factory) rate = Mathf.Max(rate, m.Rate);
        string at = "MAKE AT A FACTORY";
        return rate > 0f ? at + "  ·  " + Ui.Num(part.Mass / rate) + " s" : at;
    }

    static string NeedsText(PartType part, ShipCrafting crafting)
    {
        IReadOnlyList<RecipePart> r = PartRecipes.For(part.Kind);
        if (r == null) return Ui.Colored("No recipe: buy it finished at a Trade station.", Ui.HexDim);
        var sb = new System.Text.StringBuilder();
        IMatterStore store = crafting != null ? crafting.Storage : null;
        foreach (RecipePart rp in r)
        {
            float need = rp.Share * part.Mass, have = store != null ? store.Amount(rp.Matter) : 0f;
            if (sb.Length > 0) sb.Append("    ");
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(rp.Matter))).Append('>')
              .Append(MatterInfo.DisplayName(rp.Matter)).Append("</color> ")
              .Append(Ui.Colored(Ui.Num(have) + "/" + Ui.Num(need), have >= need - 0.001f ? Ui.HexGood : Ui.HexAmber));
        }
        if (!ShipCrafting.CanBuild(part)) sb.Append('\n').Append(Ui.Colored("Needs the T" + part.Tier + " blueprint, from a Quest station (Jobs tab, " + KeyBindings.KeyText("Hud", "Crafting", "J") + ").", Ui.HexAmber));
        else if (crafting == null || !HasFactory(crafting)) sb.Append('\n').Append(Ui.Colored("No Factory on this ship.", Ui.HexAmber));
        return sb.ToString();
    }

    static bool HasFactory(ShipCrafting crafting)
    {
        if (crafting.Bay == null) return false;
        foreach (CraftingMachine m in crafting.Bay.Machines) if (m.Kind == CraftMachine.Factory) return true;
        return false;
    }

    void MakeOne(PartType part)
    {
        ShipCrafting crafting = Pilot.Ship != null ? Pilot.Ship.GetComponent<ShipCrafting>() : null;
        if (crafting == null || crafting.Settings == null) return;
        bool ok = crafting.Settings.AddOrder(part, 1) != null;
        if (Player != null) Player.Say(ok ? "Ordered 1 " + part.Name + (HasFactory(crafting) ? "" : ": build a Factory to make it") : "Can't order that");
    }
}
