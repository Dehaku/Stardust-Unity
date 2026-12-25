using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The title screen (Assets/Scenes/MainMenu.unity, first in the build): "STARDUST" floating at the top, a column of buttons on the left (Continue,
/// New Game, Settings, About, Quit) and the chosen page to their right, over the scripted scenes MenuVignettes plays behind. Continue lists the save
/// profiles (unplayable ones greyed out with what is wrong in yellow, rename and delete with a confirm) and under them the autosaves and quicksaves; New Game makes a profile and starts it;
/// Settings opens the game's settings window; About says what the game is and credits the packs it uses. LoadingScreen shows the loading.
/// The scene holds only a camera, the sky and this component: everything else is built here, in code, in the game's UI look.
/// </summary>
public sealed class MainMenu : MonoBehaviour
{
    enum Page { None, Continue, New, About }

    const float ColumnX = 70f, ColumnY = 300f, ButtonW = 320f, ButtonH = 66f, ButtonGap = 14f;
    const float PageX = 450f, PageY = 300f, PageW = 920f, PageH = 720f, PageBar = 60f;
    static readonly Color Yellow = new Color(1f, 0.9f, 0.25f);

    RectTransform root, pageHost;
    readonly Dictionary<Page, RectTransform> pages = new Dictionary<Page, RectTransform>();
    readonly Dictionary<Page, Button> pageButtons = new Dictionary<Page, Button>();
    Button continueButton;
    Page page = Page.None;
    RectTransform continueList;
    TMP_InputField nameField;
    bool creative;
    StartKind start = StartKind.Standard;
    readonly Dictionary<StartKind, Button> startCards = new Dictionary<StartKind, Button>();

    void Awake()
    {
        SceneFlow.ForgetLastGame();
        Profiles.Release();
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        ShipControls.MenuBlock = false;
        EnsureEventSystem();
        LoadingStage.Say("Building the main menu");
        Build();
        // The scenes behind the menu: the menu scene holds them (built by Stardust/Build Main Menu Scene, so their prefab references are
        // saved with it); added here only when a scene lacks them, which works in the editor alone.
        if (FindAnyObjectByType<MenuVignettes>() == null)
        {
            var scenes = new GameObject("Menu Vignettes");
            scenes.AddComponent<MenuVignettes>();
            scenes.transform.SetParent(transform, false);
        }
    }

    IEnumerator Start()
    {
        LoadingStage.Say("Reading your saved games");
        RefreshProfiles(true);
        yield return null;
        LoadingStage.Say("Drawing the first picture");
        yield return null; // the browser compiles the menu's shaders in the frame that first draws them
        yield return new WaitForEndOfFrame();
        LoadingStage.Ready();
    }

    static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem));
        es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    // ------------------------------------------------------------------ layout

    void Build()
    {
        var canvasGo = new GameObject("Menu Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)canvasGo.transform;

        MenuTitle.Create(root, 40f);
        BuildColumn();

        // One window for all the pages: dragged by its title, it stays where it was put when another page is shown.
        pageHost = Ui.Node("Page host", root).TopLeft(PageX, PageY, PageW, PageH);
        Ui.MakeWindow(pageHost, "Main menu page", PageBar);
        var back = pageHost.GetComponent<Image>();
        if (back != null) back.color = new Color(back.color.r, back.color.g, back.color.b, 0.82f); // the scenes show a little through
        pages[Page.Continue] = NewPage("Continue");
        pages[Page.New] = NewPage("New Game");
        pages[Page.About] = NewPage("About");
        BuildContinue(pages[Page.Continue]);
        BuildNew(pages[Page.New]);
        BuildAbout(pages[Page.About]);
        HidePages();

        TMP_Text version = Ui.Label(root, "v" + Application.version, 18f, new Color(0.7f, 0.8f, 0.88f, 0.6f), UiWeight.Medium, TextAlignmentOptions.BottomLeft);
        version.rectTransform.anchorMin = version.rectTransform.anchorMax = version.rectTransform.pivot = new Vector2(0f, 0f);
        version.rectTransform.anchoredPosition = new Vector2(ColumnX, 22f);
        version.rectTransform.sizeDelta = new Vector2(300f, 28f);
    }

    void BuildColumn()
    {
        float y = ColumnY;
        continueButton = AddPageButton("Continue", Page.Continue, y);
        y += ButtonH + ButtonGap;
        AddPageButton("New Game", Page.New, y);
        y += ButtonH + ButtonGap;
        Button settings = Ui.Button(root, "Settings", UiButton.Normal, OpenSettings, 24f);
        ((RectTransform)settings.transform).TopLeft(ColumnX, y, ButtonW, ButtonH);
        y += ButtonH + ButtonGap;
        AddPageButton("About", Page.About, y);
        y += ButtonH + ButtonGap;
#if !UNITY_WEBGL || UNITY_EDITOR
        Button quit = Ui.Button(root, "Quit", UiButton.Normal, Quit, 24f);
        ((RectTransform)quit.transform).TopLeft(ColumnX, y, ButtonW, ButtonH);
#endif
    }

    Button AddPageButton(string label, Page p, float y)
    {
        Button b = Ui.Button(root, label, UiButton.Normal, () => TogglePage(p), 24f);
        ((RectTransform)b.transform).TopLeft(ColumnX, y, ButtonW, ButtonH);
        pageButtons[p] = b;
        return b;
    }

    RectTransform NewPage(string title)
    {
        RectTransform page = Ui.Node("Page " + title, pageHost);
        TMP_Text t = Ui.Label(page, title.ToUpperInvariant(), 22f, Ui.Accent, UiWeight.Bold);
        t.characterSpacing = 8f;
        t.rectTransform.TopBand(30f, 30f, 14f, 40f);
        Ui.Flat(Ui.Node("Line", page).TopBand(16f, 16f, PageBar, 2f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.7f));
        return page;
    }

    /// <summary>A page button: opens its page, or closes it when it is already open (the scenes behind then show in full).</summary>
    void TogglePage(Page p)
    {
        if (pageOpen && page == p) HidePages();
        else ShowPage(p);
    }

    void HidePages()
    {
        pageOpen = false;
        pageHost.gameObject.SetActive(false);
        foreach (var kv in pages) kv.Value.gameObject.SetActive(false);
        foreach (var kv in pageButtons) Ui.Style(kv.Value, UiButton.Normal);
    }

    bool pageOpen;

    void ShowPage(Page p)
    {
        pageOpen = true;
        page = p;
        pageHost.gameObject.SetActive(true);
        foreach (var kv in pages) kv.Value.gameObject.SetActive(kv.Key == p);
        foreach (var kv in pageButtons) Ui.Style(kv.Value, kv.Key == p ? UiButton.Primary : UiButton.Normal);
        if (p == Page.Continue) RefreshProfiles(false);
        if (p == Page.New && nameField != null && string.IsNullOrWhiteSpace(nameField.text)) nameField.text = Profiles.Store.DefaultName();
    }

    void OpenSettings()
    {
        if (SettingsMenu.Active != null) SettingsMenu.Open();
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ------------------------------------------------------------------ the Continue page

    void BuildContinue(RectTransform p)
    {
        RectTransform view = Ui.Node("List", p).Stretch(20f, 76f, 14f, 56f);
        continueList = Ui.Scroll(view, 10f);
        // What an export or import did (or why it failed), under the list.
        continueStatus = Ui.Label(p, "", 18f, Ui.Dim, UiWeight.Medium);
        continueStatus.rectTransform.BottomBand(24f, 24f, 14f, 34f);
        continueStatus.overflowMode = TextOverflowModes.Ellipsis;
        Button import = Ui.Button(p, "Import save", UiButton.Ghost, ImportSave, 18f);
        ((RectTransform)import.transform).TopRight(18f, 14f, 150f, 40f);
#if !UNITY_WEBGL || UNITY_EDITOR
        // The saves on disk, in a new Explorer (Finder) window. The web build keeps its saves in the browser, so it has no folder to show.
        Button folder = Ui.Button(p, "Open in Explorer", UiButton.Ghost, () => SaveTransfer.OpenFolder(Profiles.Store.ProfilesDir), 18f);
        ((RectTransform)folder.transform).TopRight(176f, 14f, 190f, 40f);
#endif
    }

    TMP_Text continueStatus;

    void Status(string text, bool ok)
    {
        if (continueStatus == null) return;
        continueStatus.text = text;
        continueStatus.color = ok ? Ui.Dim : Yellow;
    }

    void ImportSave()
    {
        SaveTransfer.Import((text, ok) =>
        {
            if (this == null) return;
            RefreshProfiles(false);
            if (!pageOpen || page != Page.Continue) ShowPage(Page.Continue);
            Status(text, ok);
        });
    }

    void ExportSave(string id) => SaveTransfer.Export(id, (text, ok) => { if (this != null) Status(text, ok); });

    /// <summary>Reads the profiles again and redraws the list. Opens a page first on the first call: Continue when something can be played, else New Game.</summary>
    void RefreshProfiles(bool first)
    {
        Profiles.MigrateIfNeeded(); // a save from before profiles becomes "Profile 1" (a copy)
        Profiles.RepairAll();
        if (first) Profiles.Slots.CleanUp();
        List<ProfileEntry> list;
        try { list = Profiles.Store.List(); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't list the profiles: {e.Message}"); list = new List<ProfileEntry>(); }
        List<SaveSlotEntry> slots;
        try { slots = Profiles.Slots.List(); }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't list the autosaves: {e.Message}"); slots = new List<SaveSlotEntry>(); }
        continueButton.gameObject.SetActive(list.Count > 0 || slots.Count > 0); // greyed-out profiles are listed there too (with their reason, and Export)
        if (continueList != null) FillList(list, slots);
        foreach (string line in Profiles.TakeWarnings()) Status(line, false); // a damaged file that was put right just now
        // The menu opens with no page, so the scenes behind show in full.
        if (!first && pageOpen && list.Count == 0 && slots.Count == 0 && page == Page.Continue) ShowPage(Page.New);
    }

    void FillList(List<ProfileEntry> list, List<SaveSlotEntry> slots)
    {
        for (int i = continueList.childCount - 1; i >= 0; i--) Destroy(continueList.GetChild(i).gameObject);
        if (list.Count == 0) Ui.Note(continueList, "No games yet. Start one with New Game, or import a save someone sent you.", 50f);
        foreach (ProfileEntry entry in list) AddCard(entry);
        if (slots.Count == 0) return;
        RectTransform head = Ui.Row(continueList, 46f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
        TMP_Text title = Ui.Label(head, "AUTOSAVES AND QUICKSAVES", 17f, Ui.Accent, UiWeight.Bold, TextAlignmentOptions.BottomLeft);
        title.characterSpacing = 6f;
        title.rectTransform.Stretch(8f, 6f, 0f, 6f);
        foreach (SaveSlotEntry slot in slots) AddSlotCard(slot);
    }

    /// <summary>An autosave or quicksave, on a lower card than a save's own. Load goes back to it (SaveSlots.Load).</summary>
    void AddSlotCard(SaveSlotEntry slot)
    {
        bool ok = slot.Playable;
        RectTransform row = Ui.Row(continueList, 78f, ok ? Ui.Card : new Color(0.05f, 0.075f, 0.095f, 1f), Ui.CardEdge);
        TMP_Text name = Ui.Label(row, slot.Name, 21f, ok ? Ui.Text : Ui.Dim, UiWeight.Bold);
        name.rectTransform.TopBand(22f, 330f, 6f, 34f);
        name.overflowMode = TextOverflowModes.Ellipsis;
        TMP_Text stats = Ui.Label(row, ok ? Describe(slot) : slot.Reason + ".", 17f, ok ? Ui.Dim : Yellow, UiWeight.Medium);
        stats.rectTransform.TopBand(22f, 330f, 40f, 26f);
        stats.overflowMode = TextOverflowModes.Ellipsis;
        Button del = Ui.Button(row, "Delete", UiButton.Ghost, () => AskDelete(slot), 18f);
        ((RectTransform)del.transform).TopRight(16f, 18f, 90f, 42f);
        Button export = Ui.Button(row, "Export", UiButton.Ghost, () => ExportSlot(slot), 18f);
        ((RectTransform)export.transform).TopRight(112f, 18f, 92f, 42f);
        if (!ok) return;
        Button load = Ui.Button(row, "Load", UiButton.Primary, () => AskLoad(slot), 19f);
        ((RectTransform)load.transform).TopRight(212f, 15f, 104f, 48f);
    }

    static string Describe(SaveSlotEntry s)
    {
        var sb = new StringBuilder();
        sb.Append(s.SavedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")).Append("  |  ").Append(s.Data.credits.ToString("#,0", Ui.Culture)).Append(" cr");
        if (!string.IsNullOrEmpty(s.Data.rank)) sb.Append("  |  ").Append(s.Data.rank);
        if (s.Data.creative) sb.Append("  |  Creative");
        return sb.Append("  |  ").Append(SaveArchive.SizeText(s.Bytes)).ToString();
    }

    void AskLoad(SaveSlotEntry slot)
    {
        if (Loading) return;
        bool there = System.IO.Directory.Exists(Profiles.Store.FolderOf(slot.Data.sourceId ?? ""));
        string game = there ? Profiles.Store.Inspect(slot.Data.sourceId).Name : slot.Data.name;
        ConfirmDialog.Confirm("Load this save?",
            there ? $"\"{game}\" goes back to {slot.SavedAt.ToLocalTime():yyyy-MM-dd HH:mm}. How it is now stays in the list, as \"{SaveSlots.BeforeName(game)}\"."
                  : $"\"{game}\" isn't in the list any more. It is made again from this save.",
            "Load", () => LoadSlot(slot), false);
    }

    void LoadSlot(SaveSlotEntry slot)
    {
        if (Loading) return;
        string source = slot.Data.sourceId ?? "";
        if (source.Length > 0 && Profiles.InUse(source)) { Status(OpenElsewhere, false); return; }
        LoadGame(() =>
        {
            string problem = Profiles.Slots.Load(slot.Kind, slot.Number, DateTime.UtcNow, out string id);
            if (problem != null) return problem;
            if (Profiles.InUse(id)) return OpenElsewhere;
            Profiles.Select(id);
            return null;
        });
    }

    void ExportSlot(SaveSlotEntry slot) => SaveTransfer.ExportFile(slot.Path, slot.Name, (text, ok) => { if (this != null) Status(text, ok); });

    void AskDelete(SaveSlotEntry slot) =>
        ConfirmDialog.Confirm("Delete this save?", $"\"{slot.Name}\" leaves the list. Its file is moved to the Profiles/_deleted folder in the save folder, not erased.", "Delete", () =>
        {
            try { Profiles.Slots.Delete(slot.Kind, slot.Number, DateTime.UtcNow); } catch (Exception e) { Status("Couldn't delete it: " + e.Message, false); }
            RefreshProfiles(false);
        });

    const string OpenElsewhere = "This game is open in another copy of Stardust. Close that one first: each would save over the other.";

    void AddCard(ProfileEntry entry)
    {
        bool ok = entry.Playable;
        RectTransform row = Ui.Row(continueList, ok ? 118f : 132f, ok ? Ui.Card : new Color(0.05f, 0.075f, 0.095f, 1f), Ui.CardEdge);
        // The info dims when the profile can't be played; its reason below stays bright.
        RectTransform info = Ui.Node("Info", row).Stretch(); // the labels below are placed inside the whole row
        info.gameObject.AddComponent<CanvasGroup>().alpha = ok ? 1f : 0.42f;
        TMP_Text name = Ui.Label(info, entry.Name, 27f, Ui.Text, UiWeight.Bold);
        name.rectTransform.TopBand(22f, 440f, 6f, 42f); // taller than the font's line, or TextMeshPro drops the text
        TMP_Text stats = Ui.Label(info, Describe(entry), 18f, Ui.Dim, UiWeight.Medium);
        stats.rectTransform.TopBand(22f, 440f, 46f, 26f);
        if (!ok)
        {
            TMP_Text why = Ui.Para(row, entry.Reason + ".", 17f, Yellow, UiWeight.SemiBold);
            why.rectTransform.TopBand(22f, 330f, 76f, 50f); // no Play button here: the reason gets the room, on two lines
        }
        string id = entry.Id, nm = entry.Name;
        Button del = Ui.Button(row, "Delete", UiButton.Ghost, () => AskDelete(id, nm), 18f);
        ((RectTransform)del.transform).TopRight(16f, 36f, 90f, 46f);
        Button ren = Ui.Button(row, "Rename", UiButton.Ghost, () => AskRename(id, nm), 18f);
        ((RectTransform)ren.transform).TopRight(112f, 36f, 96f, 46f);
        if (entry.Status != ProfileStatus.Empty) // a greyed-out one too: sending it on is how someone else can look at what went wrong
        {
            Button export = Ui.Button(row, "Export", UiButton.Ghost, () => ExportSave(id), 18f);
            ((RectTransform)export.transform).TopRight(214f, 36f, 92f, 46f);
        }
        if (ok)
        {
            Button play = Ui.Button(row, entry.Status == ProfileStatus.Empty ? "Start" : "Play", UiButton.Primary, () => Play(id), 20f);
            ((RectTransform)play.transform).TopRight(314f, 30f, 116f, 58f);
        }
    }

    static string Describe(ProfileEntry e)
    {
        if (e.Status == ProfileStatus.Empty) return "A new game: nothing played yet";
        var sb = new StringBuilder();
        DateTime at = e.LastPlayed;
        sb.Append(at <= DateTime.MinValue.AddDays(2) ? "Never played" : at.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        sb.Append("  |  ").Append(e.Data.credits.ToString("#,0", Ui.Culture)).Append(" cr");
        if (!string.IsNullOrEmpty(e.Data.rank)) sb.Append("  |  ").Append(e.Data.rank);
        if (e.Data.creative) sb.Append("  |  Creative");
        sb.Append("  |  ").Append(SaveArchive.SizeText(e.Bytes)); // the game files' size: about what an export weighs (bodies don't pack smaller)
        return sb.ToString();
    }

    void AskDelete(string id, string name) =>
        ConfirmDialog.Confirm("Delete this profile?",
            $"\"{name}\" leaves the list. Its files are moved to a Profiles/_deleted folder in the save folder, not erased, so they can be put back by hand.",
            "Delete", () => { Profiles.DeleteProfile(id); RefreshProfiles(false); });

    void AskRename(string id, string name) =>
        ConfirmDialog.Prompt("Rename profile", "A name for this game.", name, "Rename",
            text => { try { Profiles.Store.Rename(id, text); } catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't rename: {e.Message}"); } RefreshProfiles(false); });

    void Play(string id)
    {
        if (Loading) return;
        if (Profiles.InUse(id)) { Status(OpenElsewhere, false); return; }
        Profiles.Select(id);
        LoadGame();
    }

    // ------------------------------------------------------------------ the New Game page

    void BuildNew(RectTransform p)
    {
        TMP_Text intro = Ui.Para(p, "Starts a new game in its own save profile. Your other profiles are never touched.", 20f, Ui.Dim);
        intro.rectTransform.TopBand(30f, 30f, 84f, 56f);
        TMP_Text label = Ui.Label(p, "Name", 20f, Ui.Text, UiWeight.SemiBold);
        label.rectTransform.TopLeft(30f, 160f, 160f, 40f);
        nameField = Ui.Field(p, "Profile name", TMP_InputField.ContentType.Standard, 24f);
        nameField.characterLimit = 32;
        ((RectTransform)nameField.transform).TopBand(200f, 30f, 156f, 48f);

        TMP_Text cLabel = Ui.Label(p, "Creative mode", 20f, Ui.Text, UiWeight.SemiBold);
        cLabel.rectTransform.TopLeft(30f, 240f, 200f, 40f);
        Toggle sw = Ui.Switch(p, false, v => creative = v);
        ((RectTransform)sw.transform).TopLeft(240f, 249f, 44f, 22f);
        TMP_Text cNote = Ui.Para(p, "Parts are free and build at once, and the part shop is closed. It can be changed later in build mode.", 17f, Ui.Dim);
        cNote.rectTransform.TopBand(30f, 30f, 292f, 56f);

        // How the game starts: three cards side by side, the picked one lit.
        TMP_Text sLabel = Ui.Label(p, "Start", 20f, Ui.Text, UiWeight.SemiBold);
        sLabel.rectTransform.TopLeft(30f, 352f, 200f, 30f);
        const float cardGap = 16f, cardH = 156f;
        float cardW = (PageW - 60f - cardGap * (StartKinds.Menu.Length - 1)) / StartKinds.Menu.Length;
        startCards.Clear();
        for (int i = 0; i < StartKinds.Menu.Length; i++)
        {
            StartKind kind = StartKinds.Menu[i];
            Button card = Ui.Button(p, "", UiButton.Tab, () => PickStart(kind), 20f);
            ((RectTransform)card.transform).TopLeft(30f + i * (cardW + cardGap), 386f, cardW, cardH);
            TMP_Text title = Ui.Label(card.transform, StartKinds.Title(kind), 21f, Ui.Text, UiWeight.Bold);
            title.rectTransform.TopBand(14f, 14f, 10f, 32f);
            TMP_Text blurb = Ui.Para(card.transform, StartKinds.Blurb(kind), 16f, Ui.Dim);
            blurb.rectTransform.TopBand(14f, 14f, 48f, cardH - 56f);
            startCards[kind] = card;
        }
        PickStart(start);

        Button startButton = Ui.Button(p, "Start", UiButton.Primary, StartNew, 26f);
        ((RectTransform)startButton.transform).TopLeft(30f, 556f, 260f, 60f);

        // A save someone sent: it becomes a profile of its own (listed under Continue).
        TMP_Text iNote = Ui.Label(p, "Or play a save someone sent you (a .stardust file):", 18f, Ui.Dim, UiWeight.Medium);
        iNote.rectTransform.TopBand(30f, 30f, 626f, 30f);
        Button import = Ui.Button(p, "Import save", UiButton.Normal, ImportSave, 20f);
        ((RectTransform)import.transform).TopLeft(30f, 656f, 200f, 38f);
    }

    void PickStart(StartKind kind)
    {
        start = kind;
        foreach (KeyValuePair<StartKind, Button> c in startCards) Ui.Style(c.Value, c.Key == kind ? UiButton.TabOn : UiButton.Tab);
    }

    void StartNew()
    {
        if (Loading) return;
        string name = SaveProfiles.CleanName(nameField != null ? nameField.text : "");
        if (nameField != null && string.IsNullOrWhiteSpace(nameField.text)) name = Profiles.Store.DefaultName();
        string id;
        try { id = Profiles.CreateProfile(name, creative, start); }
        catch (Exception e) { Debug.LogError($"[Stardust] Couldn't make the profile: {e.Message}"); return; }
        Profiles.Select(id);
        LoadGame();
    }

    // ------------------------------------------------------------------ the About page

    static readonly string[] Credits =
    {
        "Voxelica (Fraktalia): the voxel engine every asteroid, moon and planet is made with",
        "Shift UI kit: the windows, buttons and fonts",
        "KAMGAM settings: the settings system",
        "ithappy (Industrial Sound FX): sounds and music",
        "Sci-Fi Game Sound Effects: sounds, ambience and the stations' hum",
        "Space Combat Kit: crash and alarm sounds and the hangar ambience",
        "Survival Game Sounds Pack - Lite Edition: rock impact sounds",
        "Shatter Stone (NV3D): rock cracking sounds",
        "Magic Arsenal (Archanor): the grinder sound",
        "SFX Explosions, Bullet hits, Gunshots, Rockets (Hovl Studio): the laser split, blasts and solar flares",
        "Sci-Fi Effects (FORGE3D): warp drive and drone sounds",
        "Magic Spell Sound Effects Pack Vol 1: the warp hum and the comets",
        "Discovery & Exploration Music Batch: music",
        "Music: \"Zero Point\" by Dreamstate Logic, licensed under Creative Commons Attribution 3.0 (creativecommons.org/licenses/by/3.0)",
        "Music: \"Living Voyage\" and \"Impact Lento\" by Kevin MacLeod (incompetech.com), licensed under Creative Commons Attribution 3.0 (creativecommons.org/licenses/by/3.0)",
        "Music: \"Ambient Truth\" by Komiku (CC0)",
        "Sci-Fi Arsenal (Archanor): the converters' sounds",
        "The Complete UI Sound Effects Library (CelerisLab): buying and crafting sounds",
        "UniStorm (Black Horizon Studios) and HDRP Time Of Day (Procedural Worlds): wind and thunder in gas giants",
        "kyles on Freesound (CC0): the gas scoops",
        "Feel (More Mountains): springy buttons and windows, camera kicks",
        "SineVFX: visual effects",
        "ARTnGAME: shaders and effects",
        "Archanor: models",
        "Space Stations Creator: station parts",
        "Modular Space Fighter PBR: ship parts",
        "MultiTexture URP: materials",
        "Artificer (Chris West): ship parts assembling piece by piece",
        "Beautify 3, Umbra Soft Shadows and Radiant Global Illumination (Kronnect): glow, fine shadows and bounced light",
        "Unity, with the Input System, TextMesh Pro and the Universal Render Pipeline",
    };

    void BuildAbout(RectTransform p)
    {
        RectTransform view = Ui.Node("About", p).Stretch(20f, 76f, 14f, 18f);
        RectTransform list = Ui.Scroll(view, 8f, 8f);
        TMP_Text about = Ui.Para(Ui.Row(list, 96f, new Color(0, 0, 0, 0), new Color(0, 0, 0, 0)),
            "Space game about harvesting asteroids, moons, planets, and stars, all while making yourself into a technological celestial body.", 24f, Ui.Text, UiWeight.SemiBold);
        about.rectTransform.Stretch(8f, 6f, 8f, 0f);
        TMP_Text version = Ui.Label(Ui.Row(list, 36f, new Color(0, 0, 0, 0), new Color(0, 0, 0, 0)), "Version " + Application.version, 20f, Ui.Accent, UiWeight.SemiBold);
        version.rectTransform.Stretch(8f, 0f, 8f, 0f);
        TMP_Text head = Ui.Label(Ui.Row(list, 44f, new Color(0, 0, 0, 0), new Color(0, 0, 0, 0)), "CREDITS", 18f, Ui.Dim, UiWeight.Bold);
        head.characterSpacing = 6f;
        head.rectTransform.Stretch(8f, 8f, 8f, 0f);
        foreach (string line in Credits)
        {
            TMP_Text t = Ui.Para(Ui.Row(list, 34f, new Color(0, 0, 0, 0), new Color(0, 0, 0, 0)), line, 19f, Ui.Text);
            t.rectTransform.Stretch(8f, 4f, 8f, 0f);
        }
    }

    // ------------------------------------------------------------------ loading

    /// <summary>A game is on its way: the menu's buttons do nothing more.</summary>
    static bool Loading => LoadingScreen.Showing;

    /// <summary>Into the selected profile's game. Prepare (or null) runs first, behind the loading screen, and returns what went wrong, if anything.</summary>
    void LoadGame(Func<string> prepare = null)
    {
        if (Loading) return;
        if (!Application.CanStreamedLevelBeLoaded(SceneFlow.GameScene))
        {
            Debug.LogError($"[Stardust] The scene \"{SceneFlow.GameScene}\" isn't in the build settings.");
            return;
        }
        LoadingScreen.EnterGame(prepare, problem =>
        {
            if (this == null) return;
            RefreshProfiles(false);
            Status(problem, false);
        });
    }
}
