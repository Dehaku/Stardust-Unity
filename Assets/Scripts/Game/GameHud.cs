using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The game's HUD (uGUI + TextMeshPro): credits, storage bar and what's in it, rank, a marker for the nearest station,
/// dock and sale prompts, a storage-full warning and the last sale's receipt. The scene builder makes the canvas and fills in
/// the references below; this only updates them. It finds the ship through PlayerShip.Active.
/// </summary>
public class GameHud : MonoBehaviour
{
    [Header("Wiring (set by Stardust/Build Game Scene)")]
    [SerializeField] Canvas canvas;
    [SerializeField] TMP_Text creditsValue;
    [SerializeField] TMP_Text rankText;
    [SerializeField] RectTransform rankFill;
    [SerializeField] TMP_Text cargoLabel;
    [SerializeField] RectTransform cargoFill;
    [SerializeField] UnityEngine.UI.Image cargoFillImage;
    [SerializeField] TMP_Text cargoList;
    [SerializeField] TMP_Text warning;
    [SerializeField] TMP_Text prompt;
    [SerializeField] TMP_Text promptSub;
    [SerializeField] TMP_Text notice;
    [SerializeField] CanvasGroup salePanel;
    [SerializeField] TMP_Text saleText;
    [SerializeField] TMP_Text flightText;
    [SerializeField] RectTransform marker;
    [SerializeField] RectTransform markerPointer;
    [SerializeField] TMP_Text markerLabel;

    [Header("Look")]
    [SerializeField] Color accent = new Color(0.5f, 0.89f, 1f);
    [SerializeField] Color good = new Color(0.55f, 1f, 0.7f);
    [SerializeField] Color alert = new Color(1f, 0.55f, 0.3f);
    [Tooltip("Kinds of matter listed under the storage bar.")]
    [SerializeField, Range(1, 8)] int listedMatters = 5;
    [Tooltip("Pixels the station marker keeps from the screen edge.")]
    [SerializeField, Range(10, 200)] float markerMargin = 70f;
    [SerializeField, Range(1f, 20f)] float saleSeconds = 7f;
    [SerializeField, Range(0.5f, 10f)] float noticeSeconds = 2.5f;

    PlayerShip ship;
    float noticeUntil;
    readonly StringBuilder sb = new StringBuilder(256);
    readonly List<KeyValuePair<Matter, float>> top = new List<KeyValuePair<Matter, float>>();
    int shownCredits = int.MinValue, shownUsed = int.MinValue, shownCapacity = int.MinValue, shownRank = -1, shownDistance = -1;
    float shownRankProgress = -1f, shownListStamp = -1f;
    string listCache = "";
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    void OnDisable() => Unhook();

    void Unhook()
    {
        if (ship == null) return;
        ship.Sold -= OnSold;
        ship.Notice -= OnNotice;
        ship = null;
    }

    void Hook(PlayerShip s)
    {
        ship = s;
        ship.Sold += OnSold;
        ship.Notice += OnNotice;
    }

    void OnSold(SaleReceipt receipt)
    {
        sb.Clear();
        sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(accent)).Append("><b>SALE COMPLETE</b></color>   <size=70%>station pays ")
          .Append(Mathf.RoundToInt(receipt.BuyRate * 100f)).Append("% of price</size>\n");
        foreach (SaleReceipt.Line line in receipt.Lines)
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(line.Matter))).Append('>').Append(Pretty(line.Matter)).Append("</color>")
              .Append("<pos=45%>").Append(line.Mass.ToString("0.0", Culture)).Append(" Mass<pos=78%>+").Append(line.Credits.ToString("N0", Culture)).Append('\n');
        sb.Append("<b>TOTAL</b><pos=45%>").Append(receipt.TotalMass.ToString("0.0", Culture)).Append(" Mass<pos=78%><color=#")
          .Append(ColorUtility.ToHtmlStringRGB(good)).Append("><b>+").Append(receipt.TotalCredits.ToString("N0", Culture)).Append("</b></color>");
        if (saleText != null) saleText.SetText(sb);
    }

    void OnNotice(string message)
    {
        if (notice == null) return;
        notice.SetText(message);
        noticeUntil = Time.unscaledTime + noticeSeconds;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Hud.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (ship == null)
        {
            if (PlayerShip.Active == null) return;
            Hook(PlayerShip.Active);
        }
        PlayerState state = ship.State;
        if (state == null) return;

        UpdateCredits(state);
        UpdateRank(state);
        UpdateCargo(state);
        UpdatePrompts(state);
        UpdateMarker();
        UpdateSale();
        UpdateFlight();
        if (notice != null) notice.gameObject.SetActive(Time.unscaledTime < noticeUntil);
    }

    void UpdateCredits(PlayerState state)
    {
        if (creditsValue == null || state.Credits == shownCredits) return;
        shownCredits = state.Credits;
        sb.Clear();
        sb.Append(state.Credits.ToString("N0", Culture)).Append(" <size=50%>CR</size>");
        creditsValue.SetText(sb);
    }

    void UpdateRank(PlayerState state)
    {
        RankStatus rank = state.Rank;
        int percent = Mathf.RoundToInt(rank.Progress * 100f);
        if (rank.Index != shownRank || percent != Mathf.RoundToInt(shownRankProgress * 100f))
        {
            shownRank = rank.Index;
            shownRankProgress = rank.Progress;
            sb.Clear();
            sb.Append("<size=70%>RANK</size>  <b>").Append(rank.Title.ToUpperInvariant()).Append("</b>");
            if (rank.IsTop) sb.Append("  <size=70%>top rank</size>");
            else sb.Append("   <size=70%>").Append(percent).Append("% to ").Append(rank.NextTitle.ToUpperInvariant()).Append("</size>");
            if (rankText != null) rankText.SetText(sb);
            if (rankFill != null) rankFill.anchorMax = new Vector2(rank.Progress, 1f);
        }
    }

    void UpdateCargo(PlayerState state)
    {
        ShipStorage storage = state.Storage;
        int used = Mathf.RoundToInt(storage.Used), capacity = Mathf.RoundToInt(storage.Capacity);
        if (used != shownUsed || capacity != shownCapacity)
        {
            shownUsed = used;
            shownCapacity = capacity;
            sb.Clear();
            sb.Append("<size=70%>CARGO</size>  <b>").Append(used.ToString("N0", Culture)).Append("</b> / ").Append(capacity.ToString("N0", Culture)).Append(" <size=70%>Mass</size>");
            if (cargoLabel != null) cargoLabel.SetText(sb);
            if (cargoFill != null) cargoFill.anchorMax = new Vector2(storage.Fraction, 1f);
        }
        if (cargoFillImage != null) cargoFillImage.color = storage.IsFull ? alert : accent;

        // The list changes with every step of grinding: refresh it a few times a second.
        if (cargoList != null && Time.unscaledTime - shownListStamp > 0.2f)
        {
            shownListStamp = Time.unscaledTime;
            storage.Top(top, listedMatters);
            sb.Clear();
            if (top.Count == 0) sb.Append("<color=#7B8794>Empty. Grind an asteroid.</color>");
            foreach (var entry in top)
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(AsteroidOres.UiColor(entry.Key))).Append('>').Append(Pretty(entry.Key))
                  .Append("</color><pos=62%>").Append(entry.Value.ToString("0.0", Culture)).Append('\n');
            string text = sb.ToString();
            if (text != listCache) { listCache = text; cargoList.SetText(text); }
        }
    }

    void UpdatePrompts(PlayerState state)
    {
        bool full = state.Storage.IsFull;
        if (warning != null)
        {
            warning.gameObject.SetActive(full);
            if (full)
            {
                Color c = alert;
                c.a = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
                warning.color = c;
            }
        }

        string main = null, sub = null;
        Color color = accent;
        switch (ship.Dock)
        {
            case DockStatus.Ready:
                main = "[T]  SELL ALL CARGO";
                int worth = state.QuoteSellAll(ship.Station.BuyRate);
                sub = state.Storage.IsEmpty ? "Cargo hold is empty" : $"Worth {worth.ToString("N0", Culture)} credits at {Mathf.RoundToInt(ship.Station.BuyRate * 100f)}% of price";
                color = good;
                break;
            case DockStatus.TooFast:
                main = "SLOW DOWN TO DOCK";
                sub = $"{ship.Speed:0.0} / {ship.Station.MaxDockSpeed:0} m/s     [X] brake";
                color = alert;
                break;
            default:
                if (full) { main = "FLY TO THE TRADE STATION TO SELL"; color = alert; }
                break;
        }
        if (prompt != null)
        {
            prompt.gameObject.SetActive(main != null);
            if (main != null) { prompt.SetText(main); prompt.color = color; }
        }
        if (promptSub != null)
        {
            promptSub.gameObject.SetActive(sub != null);
            if (sub != null) promptSub.SetText(sub);
        }
    }

    void UpdateMarker()
    {
        Camera cam = Camera.main;
        TradeStation station = ship.Station;
        if (marker == null || cam == null || station == null || canvas == null)
        {
            if (marker != null) marker.gameObject.SetActive(false);
            return;
        }
        marker.gameObject.SetActive(true);

        Vector3 view = cam.WorldToScreenPoint(station.MarkerPosition);
        bool behind = view.z < 0f;
        Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Vector2 offset = new Vector2(view.x, view.y) - centre;
        if (behind) offset = -offset; // WorldToScreenPoint mirrors points behind the camera
        if (offset.sqrMagnitude < 1f) offset = Vector2.up;

        float halfW = Mathf.Max(1f, centre.x - markerMargin), halfH = Mathf.Max(1f, centre.y - markerMargin);
        float scale = Mathf.Min(halfW / Mathf.Max(1e-3f, Mathf.Abs(offset.x)), halfH / Mathf.Max(1e-3f, Mathf.Abs(offset.y)));
        bool offScreen = behind || scale < 1f;
        Vector2 screen = offScreen ? centre + offset * Mathf.Min(scale, 1e6f) : centre + offset;

        marker.anchoredPosition = screen / Mathf.Max(0.01f, canvas.scaleFactor);
        if (markerPointer != null)
        {
            markerPointer.gameObject.SetActive(offScreen);
            if (offScreen) markerPointer.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg);
        }

        int metres = Mathf.RoundToInt(ship.StationDistance);
        if (markerLabel != null && metres != shownDistance)
        {
            shownDistance = metres;
            sb.Clear();
            sb.Append(station.StationName.ToUpperInvariant()).Append("\n<size=80%>").Append(metres.ToString("N0", Culture)).Append(" m</size>");
            markerLabel.SetText(sb);
        }
        if (markerLabel != null) markerLabel.color = ship.Dock == DockStatus.Ready ? good : accent;
    }

    void UpdateSale()
    {
        if (salePanel == null) return;
        float age = Time.time - ship.LastSaleTime;
        bool show = ship.LastSale != null && age < saleSeconds;
        salePanel.gameObject.SetActive(show);
        if (show) salePanel.alpha = Mathf.Clamp01((saleSeconds - age) / 1.5f);
    }

    void UpdateFlight()
    {
        if (flightText == null) return;
        sb.Clear();
        sb.Append("<size=70%>SPEED</size>  <b>").Append(ship.Speed.ToString("0.0", Culture)).Append("</b> m/s");
        if (ship.Pilot != null)
            sb.Append("\n<size=70%>ASSIST ").Append(ship.Pilot.FlightAssist ? "ON" : "OFF").Append("</size>");
        flightText.SetText(sb);
    }

    static string Pretty(Matter m) => m == Matter.WaterIce ? "Water Ice" : AsteroidOres.Name(m);
}
