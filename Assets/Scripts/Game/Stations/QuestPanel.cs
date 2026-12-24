using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The Quest station's window, opened by Interact while docked at one: the player's standing there across the top, its jobs on the left (QuestPanel.Jobs),
/// its blueprints in the middle and the picked blueprint's details on the right (QuestPanel.Blueprints). The business itself is QuestDesk's. It closes with
/// Esc, its Close button, or when the ship leaves the dock. Built in code when first opened, at the Exchange panel's canvas order. Four times a second the
/// lists are made anew if what they show changed (a signature), and their numbers are refreshed; a text is only set when it changed.
/// </summary>
public sealed partial class QuestPanel : MonoBehaviour
{
    const float Width = 1180f, Height = 760f, Pad = 18f, TopBar = 58f, Gap = 10f, RefreshSeconds = 0.25f;
    const float StripTop = TopBar + 8f, StripTall = 62f, ColumnsTop = StripTop + StripTall + Gap;
    // The three columns: 420 + 10 + 330 + 10 + 374 = 1144, the window less its sides.
    const float JobsWide = 420f, ShopWide = 330f, DetailWide = Width - Pad * 2f - JobsWide - ShopWide - Gap * 2f;
    static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

    static QuestPanel instance;

    public static bool IsOpen => instance != null && instance.open;
    /// <summary>Whether the screen point is over the open window (so a click there doesn't also fire the ship's tools).</summary>
    public static bool PointerOver(Vector2 pointer) => IsOpen && RectTransformUtility.RectangleContainsScreenPoint(instance.panel, pointer, null);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    /// <summary>Shows the window for a station.</summary>
    public static void Open(QuestStation station)
    {
        if (station == null) return;
        if (instance == null)
        {
            var go = new GameObject("Quest Panel");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<QuestPanel>();
            instance.Build();
        }
        instance.Show(station);
    }

    /// <summary>Hides the window and frees the part's picture.</summary>
    public static void Close()
    {
        if (instance == null || !instance.open) return;
        instance.open = false;
        instance.station = null;
        instance.HideDetails();
        instance.root.gameObject.SetActive(false);
    }

    bool open;
    QuestStation station;
    string stationKey;
    RectTransform root, panel;
    float nextRefresh;

    TMP_Text title, credits, level, points, discount, next;
    Ui.Bar levelBar;
    int shownPoints = -1, shownCredits = -1;

    void Show(QuestStation at)
    {
        if (open && station == at) return;
        station = at;
        open = true;
        string key = at.JobKey;
        if (key != stationKey) { stationKey = key; picked = null; }
        jobsSig = shopSig = detailSig = int.MinValue; // everything anew
        shownPoints = shownCredits = -1;
        nextRefresh = 0f;
        root.gameObject.SetActive(true);
    }

    void OnDestroy()
    {
        picture?.Free();
        if (instance == this) instance = null;
    }

    // ------------------------------------------------------------------ building

    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        var go = new GameObject("Quest Panel UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 17;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)go.transform;

        panel = Ui.Node("Panel", root);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, Height);
        RectTransform bar = Ui.MakeWindow(panel, "Quest station", TopBar);
        title = Ui.Label(bar, "", 22f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 4f;
        title.rectTransform.TopBand(Pad, 340f, 14f, 32f);
        credits = Ui.Label(bar, "", 19f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        credits.rectTransform.TopRight(Pad + 100f, 14f, 210f, 32f);
        Ui.Button(bar, "Close", UiButton.Ghost, Close, 17f).GetComponent<RectTransform>().TopRight(Pad, 14f, 90f, 32f);
        Ui.Flat(Ui.Node("Bar line", panel).TopBand(0f, 0f, TopBar, 1f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.4f));

        RectTransform strip = Ui.Node("Standing", panel).TopBand(Pad, Pad, StripTop, StripTall);
        Ui.Frame(strip, Ui.Card, Ui.CardEdge, false, 0.6f);
        level = Ui.Label(strip, "", 20f, Ui.Text, UiWeight.Bold);
        level.rectTransform.TopLeft(14f, 6f, 250f, 26f);
        points = Ui.Label(strip, "", 16f, Ui.Dim, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        points.rectTransform.TopLeft(264f, 6f, 150f, 26f);
        levelBar = new Ui.Bar(strip, false, false, 10f);
        levelBar.Track.TopLeft(14f, 40f, 400f, 10f);
        discount = Ui.Label(strip, "", 17f, Ui.Good, UiWeight.SemiBold);
        discount.rectTransform.TopBand(436f, 14f, 6f, 26f);
        next = Ui.Label(strip, "", 16f, Ui.Dim);
        next.rectTransform.TopBand(436f, 14f, 33f, 24f);

        BuildJobsColumn(Column("Jobs", Pad, JobsWide));
        BuildShopColumn(Column("Blueprints", Pad + JobsWide + Gap, ShopWide));
        BuildDetailColumn(Column("Details", Pad + JobsWide + Gap + ShopWide + Gap, DetailWide));
    }

    RectTransform Column(string name, float x, float wide)
    {
        RectTransform rt = Ui.Node(name, panel);
        rt.anchorMin = Vector2.zero; rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
        rt.offsetMin = new Vector2(x, 16f); rt.offsetMax = new Vector2(x + wide, -ColumnsTop);
        return rt;
    }

    // ------------------------------------------------------------------ running

    void Update()
    {
        if (!open) return;
        Player player = Player.Active;
        bool docked = station != null && player != null && player.State != null && player.Station == station && player.Dock == DockStatus.Ready;
        bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !ConfirmDialog.UsesEscape;
        if (!docked || escape) { Close(); return; }
        for (int i = 0; i < sures.Count; i++) sures[i].Tick();
        sureBuy.Tick();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshSeconds;
        PlayerState state = player.State;
        StationTrade shop = station.BlueprintShop(state);
        RefreshStanding(state, shop);
        RefreshJobs(state);
        RefreshShop(player, state, shop);
        RefreshDetails(player, state, shop);
    }

    void RefreshStanding(PlayerState state, StationTrade shop)
    {
        if (state.Credits != shownCredits)
        {
            shownCredits = state.Credits;
            credits.text = Cr(shownCredits);
        }
        QuestRecord q = state.Stations.QuestOf(stationKey);
        if (q.Points == shownPoints) return;
        shownPoints = q.Points;
        string theme = StationThemes.Name(q.Theme);
        title.text = station.StationName.ToUpperInvariant() + (theme.Length > 0 ? Ui.Colored("   " + theme, Ui.HexDim) : "");
        bool top = q.Level >= StandingRules.MaxLevel;
        level.text = StandingRules.NameOf(q.Level) + Ui.Colored("  <size=80%>level " + q.Level + " of " + StandingRules.MaxLevel + "</size>", Ui.HexDim);
        points.text = top ? N(q.Points) + " points" : N(q.Points) + " / " + N(StandingRules.LevelPoints[q.Level]) + " points"; // LevelPoints[level] is the next one's start
        levelBar.Show(StandingRules.LevelFraction(q.Points), 0f, 1f, 1f, Ui.Accent);
        float off = StandingRules.Discount(q.Level);
        discount.text = off > 0f ? Percent(off) + " off every blueprint here" : Ui.Colored("No discount yet", Ui.HexDim);
        next.text = top ? "Top standing" : Ui.Colored("Next, ", Ui.HexFaint) + Ui.Colored(StandingRules.NameOf(q.Level + 1), Ui.HexAccent) + Ui.Colored(": ", Ui.HexFaint) + Gives(q.Level + 1, shop);
    }

    /// <summary>What reaching a level gives, in a few words.</summary>
    static string Gives(int level, StationTrade shop)
    {
        var words = new List<string>();
        for (int slot = 0; slot < StandingRules.SlotLevels.Length; slot++)
            if (StandingRules.SlotLevels[slot] == level && shop != null && shop.LockedOffer(slot) is StockOffer o) words.Add(PartDef.Of(o.Part).NameAt(o.Tier) + " blueprint");
        if (level == StandingRules.ChainLevel) words.Add("job chains");
        words.Add("bigger jobs");
        words.Add(Percent(StandingRules.Discount(level)) + " off");
        return string.Join(", ", words);
    }

    // ------------------------------------------------------------------ shared pieces

    static string N(double v) => v.ToString("N0", Ui.Culture);
    static string Cr(int credits) => N(credits) + " cr";
    static string Percent(float share) => Mathf.RoundToInt(share * 100f).ToString(Ui.Culture) + "%";
    static string Coloured(Matter m) => Ui.Colored(MatterInfo.DisplayName(m), ColorUtility.ToHtmlStringRGB(CraftingWindow.ColorOfMatter(m)));

    static void Put(TMP_Text t, string text) { if (t.text != text) t.text = text; }

    static TMP_Text Caption(Transform parent, string text, Color color)
    {
        TMP_Text t = Ui.Label(parent, text, 14f, color, UiWeight.SemiBold);
        t.characterSpacing = 6f;
        return t;
    }

    /// <summary>A button of this window: it refreshes at once after a click, and lets go of the keyboard, or Space would press it again.</summary>
    Button Act(Transform parent, string label, UiButton style, Action click, float size = 17f) => Ui.Button(parent, label, style, () =>
    {
        click();
        nextRefresh = 0f;
        LetGo();
    }, size);

    static void LetGo() { if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); }

    /// <summary>A blueprint's name to click for its details.</summary>
    Button NameLink(Transform parent, string text, PartType part, float size = 17f)
    {
        Button b = Act(parent, text, UiButton.Link, () => Pick(part), size);
        TMP_Text label = Ui.LabelOf(b);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.rectTransform.Stretch();
        return b;
    }

    /// <summary>Empties a list to be made anew.</summary>
    static void Empty(RectTransform list)
    {
        for (int i = list.childCount - 1; i >= 0; i--)
        {
            GameObject child = list.GetChild(i).gameObject;
            child.SetActive(false);
            Destroy(child);
        }
    }

    static void Refresh(List<Action> refreshers) { for (int i = 0; i < refreshers.Count; i++) refreshers[i](); }
}
