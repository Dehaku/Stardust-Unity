using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The Exchange station's panel, opened by Interact while docked at one (ExchangePanel.Open): a small window listing what the station offers (1 to
/// 3 rare materials), how much it has on hand, and what it asks for each one in the matter picked in "Pay with" (the rare material's value times
/// ExchangeRules.Cut). Buy 1 or Buy 10 take the payment out of the flown ship's hold and put the rare material in. It closes with Esc, its Close
/// button, or when the ship leaves the dock. Built in code at start (no scene setup); its canvas sits at order 17, over the windows.
/// </summary>
public class ExchangePanel : MonoBehaviour
{
    const float Width = 560f, Pad = 18f, RowHeight = 78f, RefreshSeconds = 0.25f;

    static ExchangePanel instance;

    /// <summary>The panel is showing.</summary>
    public static bool IsOpen => instance != null && instance.station != null;
    /// <summary>Whether the screen point is over the open panel (so a click there doesn't also fire the ship's tools).</summary>
    public static bool PointerOver(Vector2 pointer) => IsOpen && instance.panel != null && RectTransformUtility.RectangleContainsScreenPoint(instance.panel, pointer, null);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<ExchangePanel>() != null) return;
        LoadingStage.Say("Setting up station windows");
        var go = new GameObject("Exchange Panel");
        DontDestroyOnLoad(go);
        go.AddComponent<ExchangePanel>();
    }

    /// <summary>Shows the panel for a station.</summary>
    public static void Open(ExchangeStation station)
    {
        if (instance == null || station == null) return;
        instance.station = station;
        instance.dirty = true;
        instance.root.gameObject.SetActive(true);
    }

    /// <summary>Hides the panel.</summary>
    public static void Close()
    {
        if (instance == null) return;
        instance.station = null;
        instance.root.gameObject.SetActive(false);
    }

    sealed class OfferRow
    {
        public RectTransform Root;
        public TMP_Text Name, Stock, Price;
        public Button One, Ten;
    }

    ExchangeStation station;
    Canvas canvas;
    RectTransform root, panel;
    TMP_Text title, payLabel, status, note;
    Button prev, next;
    readonly List<OfferRow> rows = new List<OfferRow>();
    readonly List<Matter> payable = new List<Matter>();
    readonly StringBuilder sb = new StringBuilder(128);
    Matter pay = Matter.Iron;
    bool havePay, dirty;
    float nextRefresh;
    string message;
    float messageUntil;

    void Awake()
    {
        instance = this;
        Build();
        root.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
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
        var go = new GameObject("Exchange Panel UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 17;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)go.transform;

        panel = Ui.Node("Panel", root);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(Width, 400f);
        Ui.MakeWindow(panel, "Exchange", 48f);

        title = Ui.Label(panel, "EXCHANGE", 22f, Ui.Accent, UiWeight.Bold);
        title.rectTransform.TopLeft(Pad, 12f, Width - Pad * 2f - 110f, 32f);
        Ui.Button(panel, "Close", UiButton.Ghost, Close, 17f).GetComponent<RectTransform>().TopRight(Pad, 12f, 90f, 32f);
        note = Ui.Para(panel, "Pay in any matter from the hold; the station keeps a share, so you pay " + Mathf.RoundToInt(ExchangeRules.Cut * 100f) + "% of the rare material's value. Stock comes back slowly.",
                       14f, Ui.Dim);
        note.rectTransform.TopBand(Pad, Pad, 48f, 40f);
        Ui.Node("Divider", panel).TopBand(Pad, Pad, 92f, 1f);
        Ui.Flat((RectTransform)panel.Find("Divider"), new Color(1f, 1f, 1f, 0.1f));

        TMP_Text payWord = Ui.Label(panel, "PAY WITH", 13f, Ui.Faint, UiWeight.Bold);
        payWord.rectTransform.TopLeft(Pad, 102f, 90f, 30f);
        payWord.characterSpacing = 4f;
        prev = Ui.Button(panel, "<", UiButton.Chip, () => Cycle(-1), 18f);
        prev.GetComponent<RectTransform>().TopLeft(Pad + 96f, 102f, 36f, 30f);
        payLabel = Ui.Label(panel, "", 18f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Midline);
        payLabel.rectTransform.TopLeft(Pad + 136f, 102f, Width - Pad * 2f - 96f - 80f, 30f);
        next = Ui.Button(panel, ">", UiButton.Chip, () => Cycle(1), 18f);
        next.GetComponent<RectTransform>().TopRight(Pad, 102f, 36f, 30f);

        status = Ui.Para(panel, "", 15f, Ui.Amber);
    }

    OfferRow MakeRow(int index)
    {
        var row = new OfferRow();
        row.Root = Ui.Node("Offer " + index, panel);
        Ui.Frame(row.Root, Ui.Card, Ui.CardEdge, false, 0.6f);
        row.Name = Ui.Label(row.Root, "", 20f, Ui.Text, UiWeight.Bold);
        row.Name.rectTransform.TopLeft(12f, 6f, 230f, 28f);
        row.Stock = Ui.Label(row.Root, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        row.Stock.rectTransform.TopRight(12f, 8f, 220f, 24f);
        row.Price = Ui.Label(row.Root, "", 15f, Ui.Gold, UiWeight.SemiBold);
        row.Price.rectTransform.TopLeft(12f, 42f, 270f, 26f);
        int offer = index;
        row.Ten = Ui.Button(row.Root, "Buy 10", UiButton.Normal, () => Buy(offer, 10), 16f);
        row.Ten.GetComponent<RectTransform>().TopRight(12f, 38f, 90f, 32f);
        row.One = Ui.Button(row.Root, "Buy 1", UiButton.Primary, () => Buy(offer, 1), 16f);
        row.One.GetComponent<RectTransform>().TopRight(110f, 38f, 90f, 32f);
        return row;
    }

    // ------------------------------------------------------------------ running

    void Update()
    {
        if (station == null) return;
        Player player = Player.Active;
        bool docked = player != null && player.Station == station && player.Dock == DockStatus.Ready;
        bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        if (!docked || escape) { Close(); return; }
        if (!dirty && Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + RefreshSeconds;
        dirty = false;
        Refresh(player);
    }

    void Refresh(Player player)
    {
        ExchangeStock stock = station.Stock;
        IMatterStore cargo = player.Ship != null ? player.Ship.Storage : null;
        if (stock == null) { Close(); return; }
        title.text = station.StationName.ToUpperInvariant();

        FindPayable(cargo);
        if (payable.Count > 0 && (!havePay || !payable.Contains(pay))) { pay = BestPay(cargo); havePay = true; }
        bool any = payable.Count > 0;
        prev.interactable = next.interactable = payable.Count > 1;
        payLabel.text = !any ? "Nothing in the hold to pay with" : MatterInfo.DisplayName(pay) + "  <color=#" + Ui.HexDim + ">" + Ui.Num(cargo.Amount(pay)) + " held</color>";

        DateTime now = StationBook.Now();
        while (rows.Count < stock.Offers.Length) rows.Add(MakeRow(rows.Count));
        float top = 142f;
        for (int i = 0; i < rows.Count; i++)
        {
            OfferRow row = rows[i];
            bool used = i < stock.Offers.Length;
            row.Root.gameObject.SetActive(used);
            if (!used) continue;
            row.Root.TopBand(Pad, Pad, top + i * (RowHeight + 8f), RowHeight);
            Matter rare = stock.Offers[i];
            float have = stock.Amount(i, now);
            row.Name.text = MatterInfo.DisplayName(rare);
            sb.Clear().Append("Stock ").Append(Mathf.FloorToInt(have)).Append(" / ").Append(Mathf.RoundToInt(ExchangeRules.MaxStock));
            if (have < 1f) sb.Append("  <color=#" + Ui.HexAmber + ">next in ").Append(Mathf.CeilToInt(stock.SecondsToNext(i, now))).Append(" s</color>");
            row.Stock.text = sb.ToString();
            row.Price.text = any ? "1 for " + ExchangeRules.PayMass(rare, pay, 1) + " " + MatterInfo.DisplayName(pay) : "-";
            float held = any ? cargo.Amount(pay) : 0f;
            row.One.interactable = any && ExchangeRules.MaxUnits(rare, pay, held, have) >= 1;
            row.Ten.interactable = any && ExchangeRules.MaxUnits(rare, pay, held, have) >= 10;
        }
        float bottom = top + stock.Offers.Length * (RowHeight + 8f);
        status.rectTransform.TopBand(Pad, Pad, bottom + 2f, 24f);
        status.text = Time.unscaledTime < messageUntil ? message : "";
        panel.sizeDelta = new Vector2(Width, bottom + 36f);
    }

    void FindPayable(IMatterStore cargo)
    {
        payable.Clear();
        if (cargo == null) return;
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            var m = (Matter)i;
            if (ExchangeRules.CanPayWith(m) && cargo.Amount(m) >= 1f) payable.Add(m);
        }
    }

    Matter BestPay(IMatterStore cargo)
    {
        Matter best = payable[0];
        float most = -1f;
        foreach (Matter m in payable)
        {
            float value = cargo.Amount(m) * Economy.BasePrice(m); // the most valuable pile first
            if (value > most) { most = value; best = m; }
        }
        return best;
    }

    void Cycle(int step)
    {
        if (payable.Count == 0) return;
        int at = Mathf.Max(0, payable.IndexOf(pay));
        pay = payable[((at + step) % payable.Count + payable.Count) % payable.Count];
        havePay = true;
        dirty = true;
    }

    void Buy(int offer, int units)
    {
        Player player = Player.Active;
        Ship ship = player != null ? player.Ship : null;
        ExchangeStock stock = station != null ? station.Stock : null;
        if (ship == null || ship.Storage == null || stock == null) return;
        ShipPart cockpit = ship.Assembly != null ? ship.Assembly.Design.Find(PartKind.Cockpit) : null;
        Matter rare = stock.Offers[offer];
        string why = ExchangeRules.Buy(stock, offer, pay, units, ship.Storage, cockpit != null ? cockpit.Center : Vec3.Zero, StationBook.Now());
        if (why != null) { message = why; messageUntil = Time.unscaledTime + 4f; player.Say(why); }
        else
        {
            message = "Bought " + units + " " + MatterInfo.DisplayName(rare);
            messageUntil = Time.unscaledTime + 3f;
            player.Say(message);
            player.Save();
        }
        dirty = true;
    }
}
