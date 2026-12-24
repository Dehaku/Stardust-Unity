using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Jobs tab's Blueprint finder: what every Quest station the player has docked at sells (BlueprintFinder), searched by part name, with the way there
/// (a waypoint), the target blueprint and, when docked at the station, buying it. A station's own window shows its whole stock. A blueprint is bought with
/// two clicks when it is dear.
/// </summary>
public partial class CraftingWindow
{
    /// <summary>A blueprint at or over this price needs a second click.</summary>
    const int SureOverPrice = 50000;
    /// <summary>Rows listed at most; the search narrows the rest.</summary>
    const int FinderRows = 60;

    string finderFilter = "";

    void BuildBlueprintShop(RectTransform page)
    {
        RectTransform box = Ui.Node("Blueprints", page).Anchors(new Vector2(0f, 0f), new Vector2(0.5f, 0.52f), Vector2.zero, new Vector2(-8f, -6f));
        RectTransform body = Ui.Section(box, "BLUEPRINT FINDER", "visited stations");
        TMP_InputField search = Ui.Search(body, "search parts...", 17f);
        search.GetComponent<RectTransform>().TopBand(12f, 12f, 0f, 34f);
        search.onValueChanged.AddListener(s => finderFilter = s ?? "");
        fields.Add(search);
        RectTransform list = Ui.Scroll(Ui.Node("List", body).Stretch(12f, 40f, 6f, 12f), 6f);
        AddRegion(Tab.Jobs, list, FinderSig, r => BuildFinderList(r));
    }

    /// <summary>The docked Quest station's shop, where blueprints can be bought now, or null (not docked at one, too fast, or Creative mode).</summary>
    static StationTrade BlueprintDock()
    {
        Player player = Player.Active;
        return player != null && player.BlueprintShopClosedReason == null ? player.BlueprintShop : null;
    }

    static int BlueprintDockSig()
    {
        StationTrade shop = BlueprintDock();
        return shop == null ? 0 : unchecked((shop.Key.GetHashCode() * 5 + shop.UnlockedSlots) * 101 + Mathf.RoundToInt(shop.Discount * 100f) + 1);
    }

    /// <summary>Changes with the search, the visited stations and their standing, the owned blueprints, the target and the waypoints.</summary>
    int FinderSig()
    {
        PlayerState state = JobState;
        if (state == null) return 1;
        unchecked
        {
            int h = finderFilter.ToLowerInvariant().GetHashCode() * 31 + BlueprintSig();
            foreach (QuestRecord q in state.Stations.Quests)
                if (q.Visited) h = ((h * 31 + q.Key.GetHashCode()) * 31 + q.Name.GetHashCode()) * 31 + q.Points;
            BlueprintTarget t = state.Stations.Target;
            if (t != null) h = (h * 31 + t.StationKey.GetHashCode()) * 31 + t.Part.Slot + 1;
            return h * 31 + state.Waypoints.Version;
        }
    }

    void BuildFinderList(Region region)
    {
        PlayerState state = JobState;
        if (state == null) return;
        if (Player.Active.Creative) { Ui.Note(region.Root, "Creative mode: every blueprint is owned"); return; }
        bool visited = false;
        foreach (QuestRecord q in state.Stations.Quests) if (q.Visited) { visited = true; break; }
        if (!visited) { Ui.Note(region.Root, "No Quest station visited yet"); return; }
        List<BlueprintSource> found = BlueprintFinder.Find(state.Stations, finderFilter, state.Blueprints);
        if (found.Count == 0) { Ui.Note(region.Root, finderFilter.Trim().Length > 0 ? "Nothing matches" : "You own all they sell"); return; }
        for (int i = 0; i < found.Count && i < FinderRows; i++) FinderRow(region, found[i]);
        if (found.Count > FinderRows) Ui.Note(region.Root, "+" + (found.Count - FinderRows) + " more", 30f);
    }

    void FinderRow(Region region, BlueprintSource source)
    {
        QuestRecord station = source.Station;
        PartKind kind = source.Part.Kind;
        int tier = source.Part.Tier, price = source.Price;
        RectTransform row = Ui.Row(region.Root, 66f, Ui.Card, Ui.CardEdge);

        string name = PartDef.Of(kind).Name + " T" + tier;
        if (source.Offer.Rare) name += Ui.Colored("  RARE", Ui.HexGold);
        if (!source.Open) name += Ui.Colored("  needs " + StandingRules.NameOf(source.NeedLevel), Ui.HexAmber);
        Ui.Label(row, name, 18f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 132f, 5f, 26f);
        TMP_Text cost = Ui.Label(row, price.ToString("N0", Ui.Culture) + " cr", 18f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        cost.rectTransform.TopRight(14f, 5f, 112f, 26f);
        TMP_Text where = Ui.Label(row, station.Name, 16f, Ui.Dim, UiWeight.Medium); // distance first, so a long name is what gets cut
        where.rectTransform.TopBand(14f, 294f, 34f, 26f);

        bool marked = JobState.Waypoints.On(WaypointKind.Station, station.At) != null;
        Button mark = Ui.Button(row, marked ? "Waypoint set" : "Add waypoint", UiButton.Normal,
                                () => WaypointActions.AskAdd(station.Name, station.At, WaypointKind.Station, 0.0), 15f);
        ((RectTransform)mark.transform).TopRight(162f, 33f, 124f, 27f);
        mark.interactable = !marked && WaypointActions.AddRefusal(WaypointKind.Station) == null;
        Button target = Ui.Button(row, "Target", JobState.Stations.IsTarget(station.Key, source.Part) ? UiButton.ChipOn : UiButton.Normal,
                                  () => QuestDesk.ToggleTarget(station.Key, source.Part), 15f);
        ((RectTransform)target.transform).TopRight(80f, 33f, 76f, 27f);

        ConfirmClick sure = null;
        Button buy = Ui.Button(row, "Buy", UiButton.Primary, () => { if (sure != null) sure.Click(); else Player.Active.TryBuyBlueprint(kind, tier); }, 16f);
        ((RectTransform)buy.transform).TopRight(14f, 33f, 60f, 27f);
        if (price >= SureOverPrice) sure = new ConfirmClick(buy, "Buy", () => Player.Active.TryBuyBlueprint(kind, tier), null, 0f);
        buy.gameObject.SetActive(false);

        double shown = -1.0;
        region.Refresh.Add(() =>
        {
            if (sure != null) sure.Tick();
            bool afford = JobState != null && JobState.Credits >= price;
            cost.color = afford ? Ui.Gold : Ui.Bad;
            StationTrade dock = BlueprintDock();
            bool here = source.Open && afford && dock != null && dock.Key == station.Key;
            if (buy.gameObject.activeSelf != here) buy.gameObject.SetActive(here);
            Ship ship = Pilot.Ship;
            if (ship == null) return;
            double metres = GalacticPosition.Distance(WorldOrigin.ToGalactic(ship.transform.position), station.At);
            double step = Math.Floor(metres >= 1000.0 ? metres / 100.0 : metres); // the precision shown
            if (step == shown) return;
            shown = step;
            where.text = Dist(metres) + "  ·  " + station.Name;
        });
    }
}
