using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Jobs tab's Blueprints section: what the Quest station the ship is docked at sells, or the nearest one's list to look at from afar. Quest stations
/// are the only sellers (BlueprintStock). A line is bought with two clicks when it is dear; the locked ones say how much more Mass to hand in here.
/// </summary>
public partial class CraftingWindow
{
    /// <summary>A blueprint at or over this price needs a second click.</summary>
    const int SureOverPrice = 50000;

    void BuildBlueprintShop(RectTransform page)
    {
        RectTransform box = Ui.Node("Blueprints", page).Anchors(new Vector2(0f, 0f), new Vector2(0.5f, 0.52f), Vector2.zero, new Vector2(-8f, -6f));
        RectTransform body = Ui.Section(box, "BLUEPRINTS", "a Factory needs one to make a part");
        RectTransform list = Ui.Scroll(Ui.Node("List", body).Stretch(12f, 0f, 6f, 12f), 6f);
        AddRegion(Tab.Jobs, list, BlueprintShopSig, r => BuildBlueprintList(r));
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
        return shop == null ? 0 : unchecked(shop.Key.GetHashCode() * 5 + shop.UnlockedSlots + 1);
    }

    /// <summary>The Quest station whose blueprints are listed: the one the ship is at, or the nearest loaded one.</summary>
    QuestStation BlueprintStation()
    {
        Player player = Player.Active;
        if (player != null && player.Station is QuestStation here && player.Dock != DockStatus.NoStation && player.Dock != DockStatus.Far) return here;
        GatherJobStations(jobStations);
        return jobStations.Count > 0 ? jobStations[0] : null;
    }

    int BlueprintShopSig()
    {
        QuestStation station = BlueprintStation();
        StationTrade shop = station != null ? station.BlueprintShop(JobState) : null;
        return shop == null ? 1 : unchecked((shop.Key.GetHashCode() * 31 + shop.UnlockedSlots) * 31 + BlueprintSig());
    }

    void BuildBlueprintList(Region region)
    {
        QuestStation station = BlueprintStation();
        StationTrade shop = station != null ? station.BlueprintShop(JobState) : null;
        if (shop == null)
        {
            Ui.Note(region.Root, "Fly near a Quest station to see the blueprints it sells.", 60f);
            return;
        }
        RectTransform head = Ui.Row(region.Root, 34f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
        Ui.Label(head, station.StationName, 20f, Ui.Accent, UiWeight.Bold).rectTransform.TopBand(4f, 330f, 4f, 28f);
        TMP_Text state = Ui.Label(head, "", 16f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        state.rectTransform.TopRight(4f, 4f, 320f, 28f);
        region.Refresh.Add(() =>
        {
            if (station == null) return;
            Player player = Player.Active;
            string closed = player != null ? player.BlueprintShopClosedReason : null;
            state.text = closed == null ? Ui.Colored("open: you are docked", Ui.HexGood) : player.Creative ? closed : StationDistance(station) + Ui.Colored("  ·  dock to buy", Ui.HexFaint);
        });
        foreach (StockOffer o in shop.Offers) BlueprintRow(region, shop, o);
    }

    void BlueprintRow(Region region, StationTrade shop, StockOffer offer)
    {
        RectTransform row = Ui.Row(region.Root, 48f, Ui.Card, Ui.CardEdge);
        if (offer.Lock >= 0 && shop.MassToUnlock(offer.Lock) > 0f)
        {
            TMP_Text locked = Ui.Label(row, "", 17f, Ui.Dim, UiWeight.Medium);
            locked.rectTransform.TopBand(14f, 14f, 10f, 28f);
            region.Refresh.Add(() => locked.text = "Locked: hand in " + Mathf.CeilToInt(shop.MassToUnlock(offer.Lock)).ToString("N0", Ui.Culture) + " more Mass here (bodies or deliveries)");
            return;
        }
        PartKind kind = offer.Part;
        int tier = offer.Tier;
        Blueprints owned = OwnedBlueprints;
        bool creative = Player.Active != null && Player.Active.Creative;
        bool has = creative || (owned != null && owned.Has(kind, tier));
        int price = Blueprints.Price(kind, tier);
        Ui.Label(row, PartDef.Of(kind).NameAt(tier) + (tier > 1 ? Ui.Colored("  unlocks T1–T" + tier, Ui.HexFaint) : ""), 18f, has ? Ui.Dim : Ui.Text, UiWeight.Bold).rectTransform.TopBand(14f, 270f, 10f, 28f);
        if (has)
        {
            Ui.Label(row, "Owned", 17f, Ui.Good, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(14f, 10f, 110f, 28f);
            return;
        }
        TMP_Text cost = Ui.Label(row, price.ToString("N0", Ui.Culture) + " cr", 18f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        cost.rectTransform.TopRight(120f, 10f, 140f, 28f);
        ConfirmClick sure = null;
        Button buy = Ui.Button(row, "Buy", UiButton.Primary, () => { if (sure != null) sure.Click(); else Player.Active.TryBuyBlueprint(kind, tier); }, 17f);
        ((RectTransform)buy.transform).TopRight(14f, 7f, 96f, 34f);
        if (price >= SureOverPrice) sure = new ConfirmClick(buy, "Buy", () => Player.Active.TryBuyBlueprint(kind, tier), null, 0f);
        region.Refresh.Add(() =>
        {
            if (sure != null) sure.Tick();
            bool afford = JobState != null && JobState.Credits >= price;
            buy.interactable = afford && BlueprintDock() == shop;
            cost.color = afford ? Ui.Gold : Ui.Bad;
        });
    }
}
