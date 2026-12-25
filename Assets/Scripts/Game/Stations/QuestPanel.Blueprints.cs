using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Quest window's blueprints: every line of the station's shop, the locked ones with how far the standing is toward opening them, and the picked one's
/// details: its picture (PartPicture), what the part does, what it takes to make, its price, how many pay it off, and buying it or making it the target.
/// </summary>
public sealed partial class QuestPanel
{
    /// <summary>A blueprint at or over this price needs a second click (as in the Operations window).</summary>
    const int SureOverPrice = 50000;
    // The details: 14 in from the sides (346 wide), the picture at the top left, the text between it and the buttons.
    const float Inset = 14f, PictureSize = 160f, TextTop = 182f, TextBottom = 92f;
    const float TextWide = DetailWide - Inset - 6f - 10f; // less the scroll bar

    sealed class ShopRow
    {
        public PartType Part;
        public Image Back, Edge;
        /// <summary>The price of one that can be bought; null for a locked or an owned one.</summary>
        public TMP_Text Price;
        public int Cost;
        public GameObject Target;
        public RectTransform Name;
    }

    RectTransform shopList;
    int shopSig, detailSig;
    readonly List<ShopRow> shopRows = new List<ShopRow>();
    /// <summary>The blueprint whose details show: one of the shop's, or a job's prize.</summary>
    PartType? picked;

    PartPicture picture;
    PartType? pictured;
    RawImage pictureImage;
    TMP_Text partName, makes, rare, price, wasPrice, about, status;
    RectTransform aboutRow, aboutList;
    Ui.Bar lockBar;
    Button buy, target;
    ConfirmClick sureBuy;

    static bool Owns(Player player, PlayerState state, PartType part) => player.Creative || state.Blueprints.Has(part);

    // ------------------------------------------------------------------ the list

    void BuildShopColumn(RectTransform column)
    {
        RectTransform body = Ui.Section(column, "BLUEPRINTS", "");
        GuideTag.Set(column, FirstHourGuide.BlueprintsKey);
        shopList = Ui.Scroll(Ui.Node("List", body).Stretch(10f, 0f, 4f, 10f), 5f); // rows 306 wide
    }

    void RefreshShop(Player player, PlayerState state, StationTrade shop)
    {
        if (shop == null) return;
        int sig;
        unchecked
        {
            sig = ((shownPoints * 31 + shop.UnlockedSlots) * 2 + (player.Creative ? 1 : 0)) * 31 + (FirstHourRunner.WantedBlueprint.HasValue ? 1 : 0);
            for (int i = 0; i < shop.Offers.Count; i++) sig = sig * 31 + (state.Blueprints.Has(shop.Offers[i].Part, shop.Offers[i].Tier) ? 1 : 0);
        }
        if (sig != shopSig)
        {
            shopSig = sig;
            Empty(shopList);
            shopRows.Clear();
            // What the First Hour's goal is about comes first.
            foreach (bool wanted in new[] { true, false })
                for (int i = 0; i < shop.Offers.Count; i++)
                    if (IsWanted(shop.Offers[i]) == wanted) shopRows.Add(MakeShopRow(player, state, shop, shop.Offers[i]));
        }
        if (picked == null) picked = FirstPick(player, state, shop);
        for (int i = 0; i < shopRows.Count; i++)
        {
            ShopRow r = shopRows[i];
            bool on = picked == r.Part, wanted = state.Stations.IsTarget(stationKey, r.Part);
            r.Back.color = on ? Ui.Selected : Ui.Card;
            if (r.Edge != null) r.Edge.color = on ? Ui.Accent : Ui.CardEdge;
            if (r.Price != null) r.Price.color = state.Credits >= r.Cost ? Ui.Gold : Ui.Bad;
            if (r.Target.activeSelf == wanted) continue;
            r.Target.SetActive(wanted);
            r.Name.TopBand(10f, wanted ? 78f : 10f, 4f, 22f);
        }
    }

    ShopRow MakeShopRow(Player player, PlayerState state, StationTrade shop, StockOffer offer)
    {
        var part = new PartType(offer.Part, offer.Tier);
        bool owned = Owns(player, state, part), open = shop.SellsBlueprint(offer.Part, offer.Tier);
        RectTransform row = Ui.Row(shopList, 48f, Ui.Card, Ui.CardEdge);
        var r = new ShopRow { Part = part, Back = row.GetComponent<Image>(), Edge = Ui.EdgeOf(row) };
        r.Back.raycastTarget = true;
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = r.Back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f); colors.selectedColor = Color.white;
        button.colors = colors;
        button.onClick.AddListener(() => { UiSkin.Click(); Pick(part); LetGo(); });
        if (offer.Tier == 1) GuideTag.Set(button, FirstHourGuide.BlueprintRowKey(offer.Part));

        TMP_Text name = Ui.Label(row, part.Name, 17f, owned ? Ui.Faint : open ? Ui.Text : Ui.Dim, UiWeight.Bold);
        r.Name = name.rectTransform;
        r.Name.TopBand(10f, 10f, 4f, 22f);
        TMP_Text tag = Ui.Label(row, "TARGET", 13f, Ui.Amber, UiWeight.Bold, TextAlignmentOptions.MidlineRight);
        tag.rectTransform.TopRight(10f, 4f, 64f, 22f);
        r.Target = tag.gameObject;
        r.Target.SetActive(false);

        if (owned) Ui.Label(row, "Owned", 15f, Ui.Faint, UiWeight.SemiBold).rectTransform.TopLeft(10f, 24f, 120f, 20f);
        else if (open)
        {
            r.Cost = shop.BlueprintPrice(offer.Part, offer.Tier);
            r.Price = Ui.Label(row, Cr(r.Cost), 16f, Ui.Gold, UiWeight.SemiBold);
            r.Price.rectTransform.TopLeft(10f, 23f, 150f, 22f);
        }
        else
        {
            int need = StandingRules.LevelForSlot(offer.Lock), points = state.Stations.QuestOf(stationKey).Points;
            var bar = new Ui.Bar(row, false, false, 8f);
            bar.Track.TopLeft(10f, 31f, 128f, 8f);
            bar.Show(StandingRules.FractionTo(points, need), 0f, 1f, 1f, Ui.Accent);
            Ui.Label(row, StandingRules.NameOf(need) + Ui.Colored(", " + PointsText(StandingRules.PointsTo(points, need)), Ui.HexFaint), 15f, Ui.Dim, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight)
                .rectTransform.TopRight(10f, 24f, 150f, 20f);
        }
        if (offer.Rare) Ui.Label(row, "RARE FIND", 13f, Ui.Gold, UiWeight.Bold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(10f, 24f, 100f, 20f);
        return r;
    }

    static string PointsText(int n) => n + (n == 1 ? " point" : " points");

    static bool IsWanted(StockOffer o) => o.Tier == 1 && o.Part == FirstHourRunner.WantedBlueprint;

    /// <summary>What to show first: the First Hour's, else the target when it is sold here, else the dearest that can be bought now, else the cheapest open one, else the first locked one.</summary>
    static PartType? FirstPick(Player player, PlayerState state, StationTrade shop)
    {
        foreach (StockOffer o in shop.Offers) if (IsWanted(o)) return new PartType(o.Part, o.Tier);
        PartType? best = null, cheapest = null, locked = null;
        int bestPrice = 0, lowPrice = int.MaxValue;
        foreach (StockOffer o in shop.Offers)
        {
            var part = new PartType(o.Part, o.Tier);
            if (Owns(player, state, part)) continue;
            if (state.Stations.IsTarget(shop.Key, part)) return part;
            if (!shop.SellsBlueprint(o.Part, o.Tier)) { if (locked == null) locked = part; continue; }
            int cost = shop.BlueprintPrice(o.Part, o.Tier);
            if (cost <= state.Credits && cost > bestPrice) { bestPrice = cost; best = part; }
            if (cost < lowPrice) { lowPrice = cost; cheapest = part; }
        }
        return best ?? cheapest ?? locked ?? (shop.Offers.Count > 0 ? new PartType(shop.Offers[0].Part, shop.Offers[0].Tier) : (PartType?)null);
    }

    void Pick(PartType part)
    {
        picked = part;
        sureBuy.Disarm();
        nextRefresh = 0f;
    }

    // ------------------------------------------------------------------ the details

    void BuildDetailColumn(RectTransform column)
    {
        Ui.Section(column, null, null);
        RectTransform frame = Ui.Node("Picture", column).TopLeft(Inset, 12f, PictureSize, PictureSize);
        Ui.Frame(frame, Ui.FieldColor, Ui.CardEdge, false, 0.6f);
        RectTransform image = Ui.Node("Image", frame).Stretch(3f, 3f, 3f, 3f);
        pictureImage = image.gameObject.AddComponent<RawImage>();
        pictureImage.raycastTarget = false;
        pictureImage.enabled = false;

        const float right = Inset + PictureSize + 12f; // beside the picture: 174 wide
        partName = Ui.Para(column, "", 20f, Ui.Text, UiWeight.Bold);
        partName.overflowMode = TextOverflowModes.Ellipsis;
        partName.rectTransform.TopBand(right, Inset, 12f, 52f);
        makes = Ui.Label(column, "", 15f, Ui.Dim);
        makes.rectTransform.TopBand(right, Inset, 66f, 20f);
        rare = Ui.Label(column, "RARE FIND", 14f, Ui.Gold, UiWeight.Bold);
        rare.rectTransform.TopBand(right, Inset, 88f, 20f);
        price = Ui.Label(column, "", 23f, Ui.Gold, UiWeight.Bold);
        price.rectTransform.TopBand(right, Inset, 116f, 30f);
        wasPrice = Ui.Label(column, "", 15f, Ui.Dim);
        wasPrice.rectTransform.TopBand(right, Inset, 146f, 20f);

        aboutList = Ui.Scroll(Ui.Node("About", column).Stretch(Inset, TextTop, 6f, TextBottom), 0f);
        aboutRow = Ui.Row(aboutList, 40f, Clear, Clear);
        about = Ui.Para(aboutRow, "", 16f, Ui.Text);

        lockBar = new Ui.Bar(column, false, false, 8f);
        lockBar.Track.BottomBand(Inset, Inset, 78f, 8f);
        status = Ui.Label(column, "", 16f, Ui.Dim, UiWeight.SemiBold);
        status.rectTransform.BottomBand(Inset, Inset, 51f, 24f);
        buy = Act(column, "Buy", UiButton.Primary, ClickBuy, 18f);
        ((RectTransform)buy.transform).Anchors(Vector2.zero, Vector2.zero, new Vector2(Inset, 12f), new Vector2(Inset + 168f, 46f));
        sureBuy = new ConfirmClick(buy, "Buy", Buy, null, 0f);
        target = Act(column, "Set as target", UiButton.Normal, () => { if (picked is PartType part) QuestDesk.ToggleTarget(stationKey, part); }, 17f);
        ((RectTransform)target.transform).Anchors(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-Inset - 168f, 12f), new Vector2(-Inset, 46f));
    }

    void ClickBuy()
    {
        if (station == null || !(picked is PartType part)) return;
        if (station.BlueprintShop(QuestDesk.State).BlueprintPrice(part.Kind, part.Tier) >= SureOverPrice) sureBuy.Click();
        else Buy();
    }

    void Buy()
    {
        if (picked is PartType part) Player.Active.TryBuyBlueprint(part.Kind, part.Tier);
    }

    void HideDetails()
    {
        sureBuy.Disarm();
        pictureImage.enabled = false;
        pictureImage.texture = null;
        pictured = null;
        picture?.Free();
    }

    void RefreshDetails(Player player, PlayerState state, StationTrade shop)
    {
        if (shop == null || !(picked is PartType part)) return;
        StockOffer offer = shop.Offer(TradeRules.BlueprintKey(part.Kind, part.Tier)); // null: a job's prize, not sold here
        int full = Blueprints.Price(part.Kind, part.Tier), cost = offer != null ? shop.BlueprintPrice(part.Kind, part.Tier) : full;
        int sig = unchecked(part.Slot * 31 + cost) * 2 + (offer != null ? 1 : 0);
        if (sig != detailSig)
        {
            detailSig = sig;
            Describe(part, offer, cost, full);
            GuideTag.Set(buy, part.Tier == 1 ? FirstHourGuide.BlueprintBuyKey(part.Kind) : null); // it glows only while it buys the right one
        }
        if (pictured != part || !picture.Ready) TakePicture(player, part);

        bool owned = Owns(player, state, part), open = offer != null && shop.SellsBlueprint(part.Kind, part.Tier), afford = state.Credits >= cost;
        bool locked = offer != null && !open && !owned;
        price.color = owned || offer == null ? Ui.Dim : afford ? Ui.Gold : Ui.Bad;
        if (lockBar.Track.gameObject.activeSelf != locked) lockBar.Track.gameObject.SetActive(locked);
        if (locked)
        {
            int need = StandingRules.LevelForSlot(offer.Lock);
            lockBar.Show(StandingRules.FractionTo(shownPoints, need), 0f, 1f, 1f, Ui.Accent);
            Say("Opens at " + StandingRules.NameOf(need) + ": " + PointsText(StandingRules.PointsTo(shownPoints, need)) + " to go", Ui.Amber);
        }
        else if (owned) Say("Owned", Ui.Good);
        else if (offer == null) Say("A job's reward, not sold here", Ui.Dim);
        else if (!afford) Say(Cr(cost - state.Credits) + " short", Ui.Bad);
        else Say("", Ui.Dim);
        buy.interactable = open && !owned && afford;
        target.interactable = offer != null && !owned;
        Put(Ui.LabelOf(target), offer != null && state.Stations.IsTarget(stationKey, part) ? "Drop target" : "Set as target");
    }

    void Say(string text, Color color) { Put(status, text); status.color = color; }

    void TakePicture(Player player, PartType part)
    {
        pictured = part;
        picture ??= new PartPicture(transform);
        ShipAssembly assembly = player.Ship != null ? player.Ship.Assembly : null;
        Texture drawn = picture.Draw(assembly != null ? assembly.Prefab(part.Kind) : null, part.Tier);
        pictureImage.texture = drawn;
        pictureImage.enabled = drawn != null;
    }

    /// <summary>Writes the details' texts; what follows the credits and the standing is RefreshDetails'.</summary>
    void Describe(PartType part, StockOffer offer, int cost, int full)
    {
        partName.text = part.Name;
        makes.text = part.Tier > 1 ? "Makes T1 to T" + part.Tier : "Makes T1";
        rare.gameObject.SetActive(offer != null && offer.Rare);
        price.text = Cr(cost);
        wasPrice.text = cost < full ? "was " + Cr(full) : "";

        var sb = new StringBuilder(512);
        sb.Append(part.Def.Summary);
        Head(sb, "WHAT IT DOES");
        sb.Append(PartFacts.Lines(part.Kind, part.Tier, "<color=#" + Ui.HexDim + ">", "</color>", "Mass"));
        Head(sb, "TO MAKE ONE");
        IReadOnlyList<RecipePart> recipe = PartRecipes.For(part.Kind);
        if (recipe != null)
            for (int i = 0; i < recipe.Count; i++)
                sb.Append(i > 0 ? "\n" : "").Append(Ui.Num(part.Mass * recipe[i].Share)).Append(" Mass  ").Append(Coloured(recipe[i].Matter));
        Head(sb, "PAID OFF AFTER BUILDING");
        sb.Append(N(BlueprintFinder.BreakEvenMined(part, cost))).Append(Ui.Colored("  if you mine the materials", Ui.HexDim)).Append('\n')
          .Append(N(BlueprintFinder.BreakEven(part, cost))).Append(Ui.Colored("  if you buy them", Ui.HexDim));
        string text = sb.ToString();
        about.text = text;
        float tall = about.GetPreferredValues(text, TextWide, 0f).y + 8f;
        about.rectTransform.TopBand(0f, 0f, 0f, tall);
        aboutRow.Height(tall);
        aboutList.anchoredPosition = Vector2.zero; // back to the top
    }

    static void Head(StringBuilder sb, string text) =>
        sb.Append("\n<size=8>\n</size><size=14><color=#").Append(Ui.HexFaint).Append("><cspace=1>").Append(text).Append("</cspace></color></size>\n");
}
