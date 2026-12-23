using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>The engine window's Works page: the Refinery and Electrolysis switches, the vault factories' orders, and the home shipyard.</summary>
public sealed partial class EnginePanel
{
    LineList breakLines, orderLines;
    SearchDropdown productPick, designPick;
    TMP_InputField countField;
    TMP_Text tierText, factoryNote, yardNote, refineryNote;
    UnityEngine.UI.Button startOrder, buildShip, tierDown, tierUp;
    readonly List<(bool part, Matter matter, PartKind kind)> products = new List<(bool, Matter, PartKind)>();
    readonly List<string> productNames = new List<string>(), designNames = new List<string>();
    int product = -1, productTier = 1, design = -1, blueprintsSeen = -1;
    float orderAmount = 1000f;
    double yardChecked = -1.0;
    int yardVersion = -1, yardDesign = -2;
    string yardWhy;

    static bool CanBuild(PartType part)
    {
        Player player = Player.Active;
        return player != null && (player.Creative || player.State.Blueprints.Has(part));
    }

    partial void BuildWorks(RectTransform into)
    {
        RectTransform left = Ui.Node("Refinery", into).Anchors(new Vector2(0f, 0.42f), new Vector2(0.47f, 1f), new Vector2(0f, 8f), new Vector2(-8f, 0f));
        RectTransform body = Ui.Section(left, "REFINERY AND ELECTROLYSIS", "");
        refineryNote = Ui.Label(body, "", 14f, Ui.Dim);
        refineryNote.rectTransform.TopBand(12f, 12f, 0f, 24f);
        breakLines = new LineList(Ui.Node("List", body).Stretch(10f, 28f, 6f, 8f), 70f, 1, 84f);

        RectTransform yard = Ui.Node("Shipyard", into).Anchors(new Vector2(0f, 0f), new Vector2(0.47f, 0.42f), Vector2.zero, new Vector2(-8f, -8f));
        body = Ui.Section(yard, "HOME SHIPYARD", "a Ship catalog design, from the vault");
        designPick = SearchDropdown.Create("Design", body, new Vector2(12f, -4f), new Vector2(330f, 34f), true);
        buildShip = Ui.Button(body, "Build", UiButton.Primary, BuildDesign, 17f);
        buildShip.GetComponent<RectTransform>().TopRight(12f, 4f, 130f, 34f);
        yardNote = Ui.Para(body, "", 15f, Ui.Dim);
        yardNote.rectTransform.TopBand(12f, 12f, 48f, 130f);

        RectTransform right = Ui.Node("Factories", into).Anchors(new Vector2(0.47f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        body = Ui.Section(right, "VAULT FACTORIES", "materials and parts, straight from the vault");
        productPick = SearchDropdown.Create("Product", body, new Vector2(12f, -4f), new Vector2(236f, 34f));
        tierDown = Ui.Button(body, "-", UiButton.Normal, () => StepTier(-1), 18f);
        tierDown.GetComponent<RectTransform>().TopLeft(256f, 4f, 30f, 34f);
        tierText = Ui.Label(body, "", 16f, Ui.Text, UiWeight.Medium, TextAlignmentOptions.Midline);
        tierText.rectTransform.TopLeft(286f, 4f, 40f, 34f);
        tierUp = Ui.Button(body, "+", UiButton.Normal, () => StepTier(1), 18f);
        tierUp.GetComponent<RectTransform>().TopLeft(326f, 4f, 30f, 34f);
        countField = Ui.Number(body, v => orderAmount = v, 100000000f, 17f);
        countField.GetComponent<RectTransform>().TopLeft(364f, 4f, 112f, 34f);
        startOrder = Ui.Button(body, "Make", UiButton.Primary, StartOrder, 17f);
        startOrder.GetComponent<RectTransform>().TopRight(12f, 4f, 96f, 34f);
        factoryNote = Ui.Para(body, "", 15f, Ui.Dim);
        factoryNote.rectTransform.TopBand(12f, 12f, 46f, 62f);
        orderLines = new LineList(Ui.Node("List", body).Stretch(10f, 114f, 6f, 10f), 78f, 1, 96f);
    }

    void CloseDropdowns() { productPick?.Close(); designPick?.Close(); wantsPick?.Close(); }
    bool DropdownOpen => (productPick != null && productPick.IsOpen) || (designPick != null && designPick.IsOpen) || (wantsPick != null && wantsPick.IsOpen);

    /// <summary>What can be ordered: every material, then every part with a blueprint. Made again when the blueprints change.</summary>
    void FillProducts(Player player)
    {
        int seen = player.Creative ? 1 : 0;
        foreach (PartKind kind in Enum.GetValues(typeof(PartKind))) seen = seen * 31 + player.State.Blueprints.Top(kind);
        if (seen == blueprintsSeen) return;
        blueprintsSeen = seen;
        products.Clear(); productNames.Clear();
        foreach (Recipe r in Recipes.Making) products.Add((false, r.Subject, default));
        foreach (PartKind kind in Enum.GetValues(typeof(PartKind))) if (PartRecipes.CanMake(kind) && CanBuild(new PartType(kind, 1))) products.Add((true, default, kind));
        products.Sort((a, b) => a.part != b.part ? a.part.CompareTo(b.part) : string.CompareOrdinal(NameOf(a), NameOf(b)));
        foreach (var p in products) productNames.Add(p.part ? NameOf(p) + "  (part)" : NameOf(p));
        product = -1;
        productPick.Set(productNames, product, PickProduct, "What to make...");
    }

    static string NameOf((bool part, Matter matter, PartKind kind) p) => p.part ? PartDef.Of(p.kind).Name : MatterInfo.DisplayName(p.matter);

    void PickProduct(int i)
    {
        bool wasPart = product >= 0 && products[product].part;
        product = i;
        productTier = 1;
        if (product >= 0 && (products[product].part != wasPart)) orderAmount = products[product].part ? 1f : 1000f;
        nextRefresh = 0f;
    }

    void StepTier(int by)
    {
        if (product < 0 || !products[product].part) return;
        PartKind kind = products[product].kind;
        int t = Mathf.Clamp(productTier + by, 1, PartDef.Of(kind).MaxTier);
        if (CanBuild(new PartType(kind, t))) productTier = t;
        nextRefresh = 0f;
    }

    void StartOrder()
    {
        EngineProject p = EngineRunner.Project;
        Player player = Player.Active;
        if (p == null || player == null || product < 0 || !(orderAmount > 0f)) return;
        bool ok = products[product].part ? p.Order(new PartType(products[product].kind, productTier), Mathf.Max(1, Mathf.RoundToInt(orderAmount))) : p.Order(products[product].matter, orderAmount);
        if (ok) player.Save();
        nextRefresh = 0f;
    }

    void BuildDesign()
    {
        EngineProject p = EngineRunner.Project;
        FleetManager fleet = FleetManager.Active;
        Player player = Player.Active;
        if (p == null || fleet == null || player == null || !Docked || design < 0 || design >= ShipCatalogStore.Ships.Count) return;
        CatalogShipData entry = ShipCatalogStore.Ships[design];
        List<(PartKind kind, int tier, int count)> bill = ShipCatalog.Bill(entry);
        string why = p.Yard(bill, CanBuild, false);
        if (why == null)
        {
            VesselRecord made = fleet.SpawnFromCatalog(entry, out why); // the ship first: if it can't be made, nothing is taken
            if (made != null) { p.Yard(bill, CanBuild, true); player.Say($"The home shipyard built {made.Name}: it is beside you"); player.Save(); }
        }
        if (why != null) player.Say(why);
        yardVersion = -1;
        nextRefresh = 0f;
    }

    partial void RefreshWorks(Player player, EngineProject p)
    {
        FillProducts(player);
        // Refinery and Electrolysis.
        bool refinery = p.Done(EngineSection.Refinery);
        Put(refineryNote, refinery ? $"Each works through {N(EngineProject.BreakRate)} Mass a second of the vault's matter" : "A section of the Works: build it on the Project page");
        breakLines.Begin();
        for (int i = 0; i < Recipes.Breaking.Count; i++)
        {
            Recipe r = Recipes.Breaking[i];
            int at = i;
            sb.Clear();
            foreach (RecipePart part in r.Parts) sb.Append(sb.Length > 0 ? ", " : "Into ").Append(MatterInfo.DisplayName(part.Matter)).Append(' ').Append(Mathf.RoundToInt(part.Share * 100f)).Append('%');
            Line l = breakLines.Next();
            l.Set(MatterInfo.DisplayName(r.Subject), sb.ToString(), N(p.Vault.Held(r.Subject)) + " in the vault");
            bool on = p.Breaking(i);
            l.Button(0, on ? "On" : "Off", () => { p.SetBreaking(at, !p.Breaking(at)); player.Save(); }, refinery, on && refinery ? UiButton.ChipOn : UiButton.Chip);
        }
        breakLines.End();

        // The factories.
        bool factories = p.Done(EngineSection.VaultFactories);
        bool isPart = product >= 0 && products[product].part;
        tierDown.gameObject.SetActive(isPart); tierUp.gameObject.SetActive(isPart);
        Put(tierText, isPart ? "T" + productTier : "");
        Ui.SetNumber(countField, isPart ? Mathf.Max(1f, Mathf.Round(orderAmount)) : orderAmount);
        startOrder.interactable = factories && product >= 0 && p.Orders.Count < EngineProject.FactoryCount;
        Put(factoryNote, !factories ? "A section of the Works: build it on the Project page"
            : p.Orders.Count >= EngineProject.FactoryCount ? "All three factories are busy"
            : product < 0 ? $"Three factories, {N(EngineProject.FactoryRate)} Mass a second each. What goes into a product is made on the way when the vault has none"
            : isPart ? $"{N(new PartType(products[product].kind, productTier).Mass)} Mass each: {Inputs(PartRecipes.For(products[product].kind))}" : "From " + Inputs(Recipes.For(products[product].matter).Parts));
        orderLines.Begin();
        foreach (EngineOrder o in p.Orders)
        {
            Line l = orderLines.Next();
            EngineOrder order = o;
            l.Set(o.Name, o.Stuck != null ? "<color=#FFB74D>" + o.Stuck + "</color>" : "Working", $"{N(Math.Floor(o.Made))} / {N(o.Want)}", (float)(o.Made / o.Want));
            l.Button(0, "Cancel", () => { p.CancelOrder(order); player.Save(); }, true, UiButton.Ghost);
        }
        orderLines.End();

        // The shipyard.
        bool yard = p.Done(EngineSection.HomeShipyard);
        IReadOnlyList<CatalogShipData> ships = ShipCatalogStore.Ships;
        bool changed = ships.Count != designNames.Count;
        for (int i = 0; !changed && i < ships.Count; i++) changed = ships[i].name != designNames[i];
        if (changed || yardDesign == -2)
        {
            designNames.Clear();
            foreach (CatalogShipData s in ships) designNames.Add(s.name);
            design = Mathf.Min(design, ships.Count - 1);
            designPick.Set(designNames, design, i => { design = i; nextRefresh = 0f; }, ships.Count == 0 ? "The catalog is empty" : "Which design...");
            yardDesign = -1; yardVersion = -1;
        }
        if (yardDesign != design || yardVersion != p.Vault.Version)
        {
            yardDesign = design; yardVersion = p.Vault.Version;
            yardWhy = !yard ? "A section of the Works: build it on the Project page" : design < 0 ? "Pick a design. Save ships to the catalog in the Fleet menu" : p.Yard(ShipCatalog.Bill(ships[design]), CanBuild, false);
        }
        if (yard && design >= 0 && yardWhy == null && !here) Put(yardNote, $"{DockFirstAmber}: the ship is made beside yours. The vault has all it takes");
        else Put(yardNote, yardWhy ?? $"{ShipCatalog.PartCount(ships[design])} parts. Finished parts in the vault are used first, the rest are made. The ship appears beside yours");
        buildShip.interactable = yard && design >= 0 && yardWhy == null && here;
        double have = p.Vault.Total;
        Put(status, $"Vault {N(have)} / {N(p.Vault.Room)} Mass");
    }

    string Inputs(IReadOnlyList<RecipePart> parts)
    {
        sb.Clear();
        foreach (RecipePart part in parts) sb.Append(sb.Length > 0 ? ", " : "").Append(MatterInfo.DisplayName(part.Matter)).Append(' ').Append(Mathf.RoundToInt(part.Share * 100f)).Append('%');
        return sb.ToString();
    }
}
