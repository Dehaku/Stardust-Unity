using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Fleet menu's Transport tab: every drone in the air (from, to, what it carries, how far and how long, what it will sell for), every
/// ship's Transport bays (ready or cooling down, the load of one launch, the Harvest rule that launches them by themselves), what drones did
/// lately, and a launch by hand from any live ship with a bay: to another ship, to a Trade station to sell or to the Celestial Engine, all its cargo or one matter.
/// </summary>
public partial class FleetMenu
{
    const int FlightRows = 6, BayRows = 5, RecentRows = 4, MatterChips = 6;
    const float FlightTop = Top, BayTop = 432f, RecentTop = 706f, LineHeight = 40f;

    sealed class Cells
    {
        public GameObject Root;
        public TMP_Text[] Text;
    }

    readonly List<Cells> flightRows = new List<Cells>();
    readonly List<Cells> bayRows = new List<Cells>();
    readonly List<TMP_Text> recentLines = new List<TMP_Text>();
    TMP_Text flightCount, soldLine, noFlights, noBays;

    SearchDropdown sendFrom, sendTo;
    readonly Button[] chips = new Button[MatterChips];
    readonly TMP_Text[] chipLabels = new TMP_Text[MatterChips];
    readonly int[] chipMatter = new int[MatterChips];
    readonly TMP_Text[] estimate = new TMP_Text[4];
    TMP_Text sendWhy;
    Button sendLaunch;
    TMP_Text sendLaunchLabel;
    int sendFromId = -1, sendOnly = -1;
    UnloadTarget sendDest = UnloadTarget.None;
    readonly List<int> sources = new List<int>();
    readonly List<UnloadTarget> sendDests = new List<UnloadTarget>();
    readonly List<string> sendNames = new List<string>();
    string sourcesShown = "", destsShown = "";
    float transportSlowAt;

    static readonly Color Ready = new Color(0.37f, 0.88f, 0.54f);

    void BuildTransport()
    {
        RectTransform page = transportPage;
        SectionAt("Flights back", page, new Vector2(8f, -FlightTop + 10f), new Vector2(TableWidth + 8f, BayTop - FlightTop - 18f));
        SectionAt("Bays back", page, new Vector2(8f, -BayTop + 10f), new Vector2(TableWidth + 8f, RecentTop - BayTop - 18f));
        SectionAt("Recent back", page, new Vector2(8f, -RecentTop + 10f), new Vector2(TableWidth + 8f, PanelHeight - RecentTop - 6f));
        // In flight.
        Title(page, "IN FLIGHT", 24f, FlightTop);
        flightCount = FleetUi.Label("Flight count", page, "", 16, FleetUi.Dim, new Vector2(150f, -FlightTop), new Vector2(400f, 26f));
        RectTransform head = FleetUi.At("Flight head", page, new Vector2(12f, -FlightTop - 30f), new Vector2(TableWidth, 28f));
        Header(head, "FROM  >  TO", 12f, 300f);
        Header(head, "CARRYING", 318f, 248f);
        Header(head, "LEFT", 570f, 76f, TextAlignmentOptions.MidlineRight);
        Header(head, "ARRIVES", 650f, 76f, TextAlignmentOptions.MidlineRight);
        Header(head, "VALUE", 730f, 84f, TextAlignmentOptions.MidlineRight);
        Line(page, FlightTop + 58f);
        for (int i = 0; i < FlightRows; i++)
            flightRows.Add(CellRow(page, "Flight " + i, FlightTop + 60f + i * LineHeight, new[] { (12f, 300f), (318f, 248f), (570f, 76f), (650f, 76f), (730f, 84f) },
                new[] { TextAlignmentOptions.MidlineLeft, TextAlignmentOptions.MidlineLeft, TextAlignmentOptions.MidlineRight, TextAlignmentOptions.MidlineRight, TextAlignmentOptions.MidlineRight }));
        noFlights = FleetUi.Label("No flights", page, "No drones in the air.", 18, FleetUi.Dim, new Vector2(24f, -FlightTop - 60f), new Vector2(600f, LineHeight));

        // The bays.
        Title(page, "TRANSPORT BAYS", 24f, BayTop);
        RectTransform bayHead = FleetUi.At("Bay head", page, new Vector2(12f, -BayTop - 30f), new Vector2(TableWidth, 28f));
        Header(bayHead, "SHIP", 12f, 196f);
        Header(bayHead, "BAY", 214f, 236f);
        Header(bayHead, "SENDS BY ITSELF", 456f, 360f);
        Line(page, BayTop + 58f);
        for (int i = 0; i < BayRows; i++)
            bayRows.Add(CellRow(page, "Bay " + i, BayTop + 60f + i * LineHeight, new[] { (12f, 196f), (214f, 236f), (456f, 360f) },
                new[] { TextAlignmentOptions.MidlineLeft, TextAlignmentOptions.MidlineLeft, TextAlignmentOptions.MidlineLeft }));
        noBays = FleetUi.Label("No bays", page, "No ship has a Transport bay. Add one in build mode (B).", 18, FleetUi.Dim, new Vector2(24f, -BayTop - 60f), new Vector2(780f, LineHeight));

        // Lately.
        Title(page, "RECENT", 24f, RecentTop);
        soldLine = FleetUi.Label("Sold", page, "", 16, FleetUi.Dim, new Vector2(130f, -RecentTop), new Vector2(600f, 26f));
        for (int i = 0; i < RecentRows; i++)
            recentLines.Add(FleetUi.Label("Recent " + i, page, "", 17, new Color(0.79f, 0.84f, 0.87f), new Vector2(24f, -RecentTop - 30f - i * 26f), new Vector2(TableWidth - 12f, 26f)));

        BuildSend(page);
    }

    void BuildSend(RectTransform page)
    {
        RectTransform side = FleetUi.At("Send now", page, new Vector2(SideX, -Top), new Vector2(SideWidth, PanelHeight - Top - 16f));
        SectionBack(side);
        FleetUi.Label("Send title", side, "Send now", 26, Color.white, new Vector2(16f, -12f), new Vector2(SideInner, 36f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        FleetUi.Label("From label", side, "From", 17, FleetUi.Dim, new Vector2(16f, -54f), new Vector2(SideInner, 24f));
        sendFrom = SearchDropdown.Create("Send from", side, new Vector2(16f, -80f), new Vector2(SideInner, 40f));
        FleetUi.Label("To label", side, "To", 17, FleetUi.Dim, new Vector2(16f, -128f), new Vector2(SideInner, 24f));
        sendTo = SearchDropdown.Create("Send to", side, new Vector2(16f, -154f), new Vector2(SideInner, 40f));
        FleetUi.Label("What label", side, "What to send", 17, FleetUi.Dim, new Vector2(16f, -204f), new Vector2(SideInner, 24f));
        float chipWidth = (SideInner - 12f) / 3f;
        for (int i = 0; i < MatterChips; i++)
        {
            int index = i;
            chips[i] = Btn("Chip " + i, side, "", new Vector2(16f + (i % 3) * (chipWidth + 6f), -230f - (i / 3) * 42f), new Vector2(chipWidth, 36f), out chipLabels[i], 17f);
            chipLabels[i].alignment = TextAlignmentOptions.Center;
            chips[i].onClick.AddListener(() => sendOnly = chipMatter[index]);
        }
        RectTransform box = FleetUi.At("Estimate", side, new Vector2(16f, -324f), new Vector2(SideInner, 112f));
        Ui.Frame(box, Ui.Card, Ui.CardEdge, false, 0.6f);
        string[] names = { "DISTANCE", "FLIGHT", "LAUNCH COSTS", "SELLS FOR" };
        for (int i = 0; i < 4; i++)
        {
            var at = new Vector2(14f + (i % 2) * (SideInner / 2f), -10f - (i / 2) * 50f);
            FleetUi.Label(names[i], box, names[i], 14, FleetUi.Dim, at, new Vector2(SideInner / 2f - 20f, 20f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold).characterSpacing = 6f;
            estimate[i] = FleetUi.Label(names[i] + " value", box, "", 19, Color.white, at + new Vector2(0f, -20f), new Vector2(SideInner / 2f - 20f, 26f));
        }
        Para("Send note", side, "A bay launches once its cooldown ends, and carries up to its load. A drone sells at a Trade station; at the Celestial Engine it fills the vault, or hands over for pay.",
            16, FleetUi.Dim, new Vector2(16f, -448f), new Vector2(SideInner, 60f));
        float bottom = PanelHeight - Top - 16f;
        sendWhy = Para("Send why", side, "", 17, Warm, new Vector2(16f, -(bottom - 120f)), new Vector2(SideInner, 50f));
        sendLaunch = Btn("Launch", side, "Launch", new Vector2(16f, -(bottom - 66f)), new Vector2(SideInner, 52f), out sendLaunchLabel, 21f);
        sendLaunchLabel.alignment = TextAlignmentOptions.Center;
        sendLaunch.onClick.AddListener(() =>
        {
            FleetManager fleet = FleetManager.Active;
            if (fleet != null && !fleet.Launch(sendFromId, sendDest, sendOnly, out string why) && why != null) Announce(why);
        });
    }

    static void Title(RectTransform page, string text, float x, float y) =>
        FleetUi.Label(text, page, text, 15, FleetUi.Accent, new Vector2(x, -y), new Vector2(200f, 26f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold).characterSpacing = 8f;

    static void Line(RectTransform page, float y) =>
        FleetUi.Box(FleetUi.At("Line", page, new Vector2(12f, -y), new Vector2(TableWidth, 1f)), new Color(1f, 1f, 1f, 0.14f), false);

    static Cells CellRow(RectTransform page, string name, float y, (float x, float width)[] columns, TextAlignmentOptions[] align)
    {
        RectTransform rt = FleetUi.At(name, page, new Vector2(12f, -y), new Vector2(TableWidth, LineHeight));
        FleetUi.Box(FleetUi.Rect("Line", rt, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 1f), new Vector2(0.5f, 0f)), RowLine, false);
        var cells = new Cells { Root = rt.gameObject, Text = new TMP_Text[columns.Length] };
        for (int i = 0; i < columns.Length; i++)
            cells.Text[i] = FleetUi.Label("Cell " + i, rt, "", i == 0 ? 19 : 18, i == 0 ? Color.white : new Color(0.79f, 0.84f, 0.87f),
                new Vector2(columns[i].x, 0f), new Vector2(columns[i].width, LineHeight), align[i], i == 0 ? FontStyles.Bold : FontStyles.Normal);
        return cells;
    }

    bool TransportDropdownOpen() => (sendFrom != null && sendFrom.IsOpen) || (sendTo != null && sendTo.IsOpen);

    void CloseTransportDropdowns() { sendFrom?.Close(); sendTo?.Close(); }

    // ------------------------------------------------------------------ every frame

    void UpdateTransport(FleetManager fleet, Ship player)
    {
        UpdateFlights(fleet);
        if (Time.unscaledTime >= transportSlowAt)
        {
            transportSlowAt = Time.unscaledTime + 0.25f;
            UpdateBays(fleet);
            UpdateRecent();
            RefreshSendChoices(fleet);
        }
        UpdateSend(fleet);
    }

    static string TargetName(FleetManager fleet, UnloadTarget t) =>
        t.Kind == UnloadKind.Station ? t.StationName : t.Kind == UnloadKind.Vessel ? fleet.NameOf(t.VesselId) : t.Kind == UnloadKind.Engine ? EngineDropOff.Label(EngineRunner.Project) : "nowhere yet";

    /// <summary>What the Celestial Engine does with a load: "to the vault", "hands over ~120 cr", or both.</summary>
    static string EngineValue(double vaultMass, int credits) =>
        credits <= 0 ? "to the vault" : vaultMass < 0.01 ? $"<color=#FFB873>hands over ~{credits:N0} cr</color>" : $"vault, <color=#FFB873>~{credits:N0} cr</color>";

    /// <summary>"62 Iron, 38 Nickel": the two biggest matters a cargo holds (and "+2 more").</summary>
    static string MixText(float[] cargo)
    {
        int first = -1, second = -1, kinds = 0;
        for (int i = 0; i < cargo.Length; i++)
        {
            if (!(cargo[i] > 0.05f)) continue;
            kinds++;
            if (first < 0 || cargo[i] > cargo[first]) { second = first; first = i; }
            else if (second < 0 || cargo[i] > cargo[second]) second = i;
        }
        if (first < 0) return "empty";
        string text = $"{cargo[first]:0.#} {MatterInfo.DisplayName((Matter)first)}";
        if (second >= 0) text += $", {cargo[second]:0.#} {MatterInfo.DisplayName((Matter)second)}";
        if (kinds > 2) text += $" +{kinds - 2}";
        return text;
    }

    void UpdateFlights(FleetManager fleet)
    {
        TransportDrones drones = TransportDrones.Active;
        int count = drones != null ? drones.Drones.Count : 0;
        Set(flightCount, count == 0 ? "" : count == 1 ? "1 drone" : $"{count} drones");
        noFlights.gameObject.SetActive(count == 0);
        for (int i = 0; i < flightRows.Count; i++)
        {
            Cells row = flightRows[i];
            bool shown = i < count;
            if (row.Root.activeSelf != shown) row.Root.SetActive(shown);
            if (!shown) continue;
            if (i == FlightRows - 1 && count > FlightRows)
            {
                Set(row.Text[0], $"+{count - FlightRows + 1} more");
                for (int c = 1; c < row.Text.Length; c++) Set(row.Text[c], "");
                continue;
            }
            TransportDrone d = drones.Drones[i];
            string from = fleet.NameOf(d.FromId);
            Set(row.Text[0], d.Returning ? $"{from} <color=#4F6A7D><</color> back home" : $"{from} <color=#4F6A7D>></color> {TargetName(fleet, d.To)}");
            Set(row.Text[1], $"{d.Mass:0.#} Mass <color=#8CA6B8><size=85%>{MixText(d.Cargo)}</size></color>");
            double metres = TransportDrones.PlaceOf(d.Destination, out GalacticPosition goal) ? (goal - d.Position).Length : -1.0;
            Set(row.Text[2], metres < 0 ? "?" : metres < 1000 ? $"{metres:0} m" : $"{metres / 1000:0.0} km");
            Set(row.Text[3], metres < 0 ? "" : $"{metres / TransportRules.DroneSpeed:0} s");
            string value;
            if (d.Returning) value = "coming back";
            else if (d.To.Kind == UnloadKind.Station) value = $"<color=#FFB873>sells ~{CargoSale.Quote(d.Cargo, StationRate(d.To.StationName), StationLedger(d.To.StationName)):N0} cr</color>";
            else if (d.To.Kind == UnloadKind.Engine) { EngineDrop drop = EngineDropOff.Quote(EngineRunner.Project, d.Cargo); value = EngineValue(drop.Stored, drop.Credits); }
            else value = "to its bays";
            Set(row.Text[4], value);
        }
    }

    /// <summary>The credit pool of the named Trade station for the current player (null when there is none), which limits what a drone's sale pays.</summary>
    static StationTrade StationLedger(string name)
    {
        TradeStation station = TradeStation.Named(name);
        Player p = Player.Active;
        return station != null && p != null ? station.LedgerFor(p.State) : null;
    }

    static float StationRate(string name)
    {
        foreach (Station s in Station.All) if (s is TradeStation t && t.StationName == name) return t.BuyRate;
        return Economy.StationBuyRate;
    }

    void UpdateBays(FleetManager fleet)
    {
        int shown = 0;
        void Show(VesselRecord r, bool own)
        {
            if (r == null || shown >= BayRows) return;
            Ship live = own ? Pilot.Ship : fleet.LiveShip(r.Id);
            ShipDesign design = live != null && live.Assembly != null ? live.Assembly.Design : r.Design;
            float load = TransportPlanner.TotalLoad(design.Parts);
            if (!(load > 0f)) return;
            Cells row = bayRows[shown++];
            if (!row.Root.activeSelf) row.Root.SetActive(true);
            Set(row.Text[0], own ? r.Name + " <size=70%><color=#80E3FF>YOU</color></size>" : r.Name);
            float cooling = TransportBays.CooldownLeft(design, TransportBays.ReadyAt(r.Id));
            string state = live == null ? "<color=#8CA6B8>Frozen (far away)</color>" : cooling > 0f ? $"<color=#FFB873>Cooling {cooling:0.#} s</color>" : "<color=#5FE08A>Ready</color>";
            Set(row.Text[1], $"{state} <color=#8CA6B8>· {load:0} a launch</color>");
            string rule;
            if (r.Order.Kind != OrderKind.HarvestNearestAsteroids) rule = "<color=#8CA6B8>Only when launched by hand</color>";
            else if (r.Order.Unload.Kind == UnloadKind.None) rule = "<color=#8CA6B8>Harvesting: pick where it unloads</color>";
            else rule = $"To {TargetName(fleet, r.Order.Unload)} when above {TransportPlanner.Threshold(r.Order.TransportAbove, load):0} Mass";
            if (own && !r.Autopilot && r.Order.Kind == OrderKind.HarvestNearestAsteroids) rule += " <color=#8CA6B8>(Autopilot off)</color>";
            Set(row.Text[2], rule);
        }
        Show(fleet.Roster.Piloted, true);
        foreach (VesselRecord v in fleet.Roster.Vessels) if (fleet.Roster.Resolve(v.Id) != fleet.Roster.PilotedId) Show(v, false);
        for (int i = shown; i < bayRows.Count; i++) if (bayRows[i].Root.activeSelf) bayRows[i].Root.SetActive(false);
        noBays.gameObject.SetActive(shown == 0);
    }

    void UpdateRecent()
    {
        TransportDrones drones = TransportDrones.Active;
        int sold = drones != null ? drones.SoldCredits : 0;
        Set(soldLine, sold > 0 ? $"sold by drone this session: <color=#FFB873><b>{sold:N0} cr</b></color>" : "");
        for (int i = 0; i < recentLines.Count; i++)
        {
            string text = "";
            if (drones != null && i < drones.Recent.Count)
            {
                (float time, string line) = drones.Recent[i];
                float ago = Time.time - time;
                string when = ago < 60f ? $"{ago:0} s ago" : $"{ago / 60f:0} min ago";
                text = $"<color=#4F6A7D>{when}</color>   {line}";
            }
            else if (i == 0) text = "<color=#8CA6B8>Nothing yet: sales and deliveries show here.</color>";
            Set(recentLines[i], text);
        }
    }

    /// <summary>The From and To lists (set again only when they change, so an open list isn't reset under the pointer).</summary>
    void RefreshSendChoices(FleetManager fleet)
    {
        fleet.LaunchSources(sources);
        if (!sources.Contains(sendFromId)) { sendFromId = sources.Count > 0 ? sources[0] : -1; sendOnly = -1; }
        var names = new List<string>();
        foreach (int id in sources) names.Add(id == fleet.Roster.PilotedId ? fleet.NameOf(id) + " (you)" : fleet.NameOf(id));
        string key = string.Join("|", names) + "#" + sendFromId;
        if (key != sourcesShown && !sendFrom.IsOpen)
        {
            sourcesShown = key;
            sendFrom.Set(names, sources.IndexOf(sendFromId), index => { sendFromId = sources[index]; sendOnly = -1; sourcesShown = ""; destsShown = ""; RefreshSendChoices(fleet); },
                "No ship nearby has a Transport bay");
        }
        if (sendFromId >= 0) fleet.LaunchTargets(sendFromId, sendDests, sendNames);
        else { sendDests.Clear(); sendNames.Clear(); }
        if (!sendDests.Contains(sendDest)) sendDest = UnloadTarget.None;
        string destKey = string.Join("|", sendNames) + "#" + sendDests.IndexOf(sendDest);
        if (destKey != destsShown && !sendTo.IsOpen)
        {
            destsShown = destKey;
            sendTo.Set(new List<string>(sendNames), sendDests.IndexOf(sendDest), index => { sendDest = sendDests[index]; destsShown = ""; RefreshSendChoices(fleet); },
                "Choose a ship or station...");
        }
    }

    void UpdateSend(FleetManager fleet)
    {
        Ship from = sendFromId >= 0 ? fleet.LaunchShip(sendFromId) : null;
        IMatterStore hold = from != null ? from.Storage : null;
        // The chips: All, then the matters held, most first.
        int chip = 0;
        if (hold != null)
        {
            SetChip(chip++, -1, $"All · {hold.Used:0}");
            var held = new List<int>();
            for (int m = 0; m < ShipStorage.MatterCount; m++) if (hold.Amount((Matter)m) > 0.05f) held.Add(m);
            held.Sort((a, b) => hold.Amount((Matter)b).CompareTo(hold.Amount((Matter)a)));
            for (int i = 0; i < held.Count && chip < MatterChips; i++) SetChip(chip++, held[i], $"{MatterInfo.DisplayName((Matter)held[i])} · {hold.Amount((Matter)held[i]):0}");
            if (sendOnly >= 0 && !held.Contains(sendOnly)) sendOnly = -1;
        }
        for (int i = chip; i < MatterChips; i++) if (chips[i].gameObject.activeSelf) chips[i].gameObject.SetActive(false);

        ManualLaunchPlan plan = sendFromId >= 0 ? fleet.PlanLaunch(sendFromId, sendDest, sendOnly) : default;
        bool known = sendFromId >= 0 && sendDest.Kind != UnloadKind.None && plan.Why != "Choose a vessel or station to send to";
        Set(estimate[0], known ? (plan.Metres < 1000 ? $"{plan.Metres:0} m" : $"{plan.Metres / 1000:0.0} km") : "-");
        Set(estimate[1], known ? $"about {plan.FlightSeconds:0} s" : "-");
        Set(estimate[2], known ? $"{plan.CostKJ:0} kJ" : "-");
        Set(estimate[3], !known ? "-" : sendDest.Kind == UnloadKind.Station ? $"<color=#FFB873>about {plan.SaleCredits:N0} cr</color>" : sendDest.Kind == UnloadKind.Engine ? EngineValue(plan.VaultMass, plan.SaleCredits) : "goes to its bays");
        string why = sendFromId < 0 ? "No ship nearby has a Transport bay. Add one in build mode (B)." : plan.Why;
        Set(sendWhy, why ?? $"Sends {plan.Mass:0} Mass ({plan.CostKJ:0} kJ of {plan.StoredKJ:0} kJ stored)");
        sendWhy.color = why != null ? Warm : FleetUi.Dim;
        sendLaunch.interactable = plan.CanLaunch;
        Set(sendLaunchLabel, sendFromId >= 0 ? $"Launch from {fleet.NameOf(sendFromId)}" : "Launch");
    }

    void SetChip(int i, int matter, string label)
    {
        chipMatter[i] = matter;
        if (!chips[i].gameObject.activeSelf) chips[i].gameObject.SetActive(true);
        Set(chipLabels[i], label);
        Picked(chips[i], sendOnly == matter);
    }
}
