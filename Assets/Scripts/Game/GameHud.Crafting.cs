using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The crafting panel (J): a scrolling list of every recipe by machine (Fabricator, Assembler, then the Refinery's and Electrolysis's
/// switches) with its stock, min and max targets (+ and - buttons), on/off switch, ingredients against what the cargo holds, and what it is
/// doing; what each machine is doing; and at a Trade station a scrolling shop list for Propellant and the elements. The scene builder makes
/// the rows and buttons once; this finds them by name, fills in the numbers, scrolls the lists (wheel, or drag the scrollbar) and reads the
/// mouse over them itself (the HUD has no event system). The cursor is never locked in this game (the right button steers), so the panel
/// works in flight as it is. In build mode a click on it doesn't place or remove a part.
/// </summary>
public partial class GameHud
{
    [Header("Crafting")]
    [Tooltip("The crafting panel: shown while ShipCrafting.PanelOpen (the Crafting key, J).")]
    [SerializeField] RectTransform craftingPanel;

    /// <summary>The pointer is over the crafting panel, so the wheel scrolls its lists and the orbit camera must not zoom.</summary>
    public static bool PointerOverCrafting { get; private set; }

    sealed class CraftButton
    {
        public RectTransform Rect;
        /// <summary>The list viewport the button is in, or null: a click only counts where the viewport shows it.</summary>
        public RectTransform Viewport;
        public Image Image;
        public TMP_Text Label;
        public Color Color;
        /// <summary>Takes the step the click asks for: 10, or 100 with Shift, or 1 for a right click (only if Fine).</summary>
        public Action<float> Click;
        public bool Fine;
    }

    /// <summary>A scrolling list: its viewport, the content that moves, the scrollbar, and the rows to show or hide as it scrolls.</summary>
    sealed class CraftList
    {
        public RectTransform Viewport, Content, Track, Handle;
        public readonly ListScroll Scroll = new ListScroll();
        public readonly List<RectTransform> Items = new List<RectTransform>();
        public readonly List<float> Tops = new List<float>();
        public bool Dragging, Dirty = true;
        public float Grab;
    }

    sealed class CraftRow
    {
        public Recipe Recipe;
        public RectTransform Root;
        public TMP_Text Stock, Min, Max, Ingredients, Status;
        public CraftButton Toggle;
        public int Key = int.MinValue;
    }

    sealed class CraftSwitchRow
    {
        public CraftMachine Machine;
        public RectTransform Root;
        public TMP_Text Ingredients, Status;
        public CraftButton Toggle;
        public int Key = int.MinValue;
    }

    sealed class ShopRow
    {
        public Matter Matter;
        public RectTransform Root;
        public TMP_Text Price, Held;
        public CraftButton Buy1, Buy10, Buy100;
        public int Key = int.MinValue;
    }

    const int MachineLines = 9;
    /// <summary>How far one notch of the mouse wheel scrolls a list, in canvas units.</summary>
    const float CraftWheelStep = 87f;

    readonly List<CraftButton> craftButtons = new List<CraftButton>();
    readonly List<CraftRow> craftRows = new List<CraftRow>();
    readonly List<CraftSwitchRow> craftSwitches = new List<CraftSwitchRow>();
    readonly List<ShopRow> shopRows = new List<ShopRow>();
    readonly CraftList recipeList = new CraftList();
    readonly CraftList shopList = new CraftList();
    readonly StringBuilder craftSb = new StringBuilder(512);
    ShipCrafting crafting;
    bool craftingBound;
    RectTransform shopSection;
    TMP_Text headerFabricator, headerAssembler, machinesText, tradeTitle;
    string hexGood, hexAlert, hexDim, hexAmber;
    float craftingStamp = -1f;

    static readonly Color CraftOff = new Color(0.16f, 0.25f, 0.32f, 0.95f);
    static readonly Color CraftOn = new Color(0.2f, 0.55f, 0.38f, 0.95f);
    static readonly Color CraftCannot = new Color(0.1f, 0.14f, 0.18f, 0.95f);
    static readonly Color CraftAmber = new Color(1f, 0.82f, 0.35f);

    partial void UpdateCrafting(PlayerState state)
    {
        PointerOverCrafting = false;
        if (craftingPanel == null) return;
        if (crafting == null && ship != null) crafting = ship.GetComponent<ShipCrafting>();
        bool open = crafting != null && crafting.PanelOpen;
        craftingPanel.gameObject.SetActive(open);
        if (!open) return;
        if (!craftingBound) BindCrafting(state);

        Vector2 pointer = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        bool over = PointerIn(craftingPanel, pointer);
        PointerOverCrafting = over && !HudArranger.Arranging;
        if (build != null && over) build.PointerOverUi = true; // a click on the panel places and removes nothing

        bool docked = player.CanBuyMatter;
        shopSection.gameObject.SetActive(docked);
        bool idle = HudArranger.Arranging || Mouse.current == null;
        bool left = !idle && Mouse.current.leftButton.wasPressedThisFrame;
        bool right = !idle && Mouse.current.rightButton.wasPressedThisFrame;
        bool held = !idle && Mouse.current.leftButton.isPressed;
        float wheel = idle ? 0f : Mouse.current.scroll.ReadValue().y;
        bool scrolled = TickList(recipeList, pointer, wheel, left, held);
        if (docked) scrolled |= TickList(shopList, pointer, wheel, left, held);
        if (scrolled) craftingStamp = -1f;

        bool big = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
        foreach (CraftButton button in craftButtons)
        {
            if (!button.Rect.gameObject.activeInHierarchy) continue;
            bool hover = PointerIn(button.Rect, pointer) && (button.Viewport == null || PointerIn(button.Viewport, pointer));
            if (hover && left) { button.Click(big ? CraftingSettings.BigStep : CraftingSettings.Step); craftingStamp = -1f; }
            else if (hover && right && button.Fine) { button.Click(CraftingSettings.FineStep); craftingStamp = -1f; }
            Color target = hover ? Color.Lerp(button.Color, Color.white, 0.25f) : button.Color;
            if (button.Image.color != target) button.Image.color = target;
        }

        if (Time.unscaledTime - craftingStamp < 0.1f) return;
        craftingStamp = Time.unscaledTime;
        RefreshCrafting(state, docked);
    }

    /// <summary>Finds the builder's rows, lists and buttons by name and says what each click does.</summary>
    void BindCrafting(PlayerState state)
    {
        craftingBound = true;
        CraftingSettings settings = ship.Record.Crafting;
        hexGood = Hex(good);
        hexAlert = Hex(alert);
        hexDim = Hex(dimColor);
        hexAmber = Hex(CraftAmber);

        BindList(recipeList, craftingPanel.Find("Recipe list"), craftingPanel.Find("Recipe scrollbar"));
        foreach (Recipe recipe in Recipes.Making)
        {
            Matter matter = recipe.Subject;
            Transform row = recipeList.Content.Find("Row " + matter);
            if (row == null) continue;
            var view = new CraftRow
            {
                Recipe = recipe,
                Root = (RectTransform)row,
                Stock = row.Find("Stock").GetComponent<TMP_Text>(),
                Min = row.Find("Min value").GetComponent<TMP_Text>(),
                Max = row.Find("Max value").GetComponent<TMP_Text>(),
                Ingredients = row.Find("Ingredients").GetComponent<TMP_Text>(),
                Status = row.Find("Status").GetComponent<TMP_Text>(),
                Toggle = AddCraftButton(row, recipeList.Viewport, "Toggle", false, step => settings.SetOn(matter, !settings.IsOn(matter))),
            };
            AddCraftButton(row, recipeList.Viewport, "Min down", true, step => settings.SetMin(matter, settings.Min(matter) - step));
            AddCraftButton(row, recipeList.Viewport, "Min up", true, step => settings.SetMin(matter, settings.Min(matter) + step));
            AddCraftButton(row, recipeList.Viewport, "Max down", true, step => settings.SetMax(matter, settings.Max(matter) - step));
            AddCraftButton(row, recipeList.Viewport, "Max up", true, step => settings.SetMax(matter, settings.Max(matter) + step));
            craftRows.Add(view);
        }
        BindSwitch(CraftMachine.Refinery);
        BindSwitch(CraftMachine.Electrolysis);
        headerFabricator = recipeList.Content.Find("Header Fabricator").GetComponent<TMP_Text>();
        headerAssembler = recipeList.Content.Find("Header Assembler").GetComponent<TMP_Text>();
        machinesText = craftingPanel.Find("Machines").GetComponent<TMP_Text>();
        tradeTitle = craftingPanel.Find("Trade title").GetComponent<TMP_Text>();

        shopSection = (RectTransform)craftingPanel.Find("Shop section");
        BindList(shopList, shopSection.Find("Shop list"), shopSection.Find("Shop scrollbar"));
        foreach (Matter matter in MatterShop.ForSale)
        {
            Transform row = shopList.Content.Find("Shop " + matter);
            if (row == null) continue;
            Matter bought = matter;
            shopRows.Add(new ShopRow
            {
                Matter = matter,
                Root = (RectTransform)row,
                Price = row.Find("Price").GetComponent<TMP_Text>(),
                Held = row.Find("Held").GetComponent<TMP_Text>(),
                Buy1 = AddCraftButton(row, shopList.Viewport, "Buy 1", false, step => player.TryBuyMatter(bought, 1f)),
                Buy10 = AddCraftButton(row, shopList.Viewport, "Buy 10", false, step => player.TryBuyMatter(bought, 10f)),
                Buy100 = AddCraftButton(row, shopList.Viewport, "Buy 100", false, step => player.TryBuyMatter(bought, 100f)),
            });
        }
    }

    void BindSwitch(CraftMachine machine)
    {
        Transform row = recipeList.Content.Find("Switch " + machine);
        craftSwitches.Add(new CraftSwitchRow
        {
            Machine = machine,
            Root = (RectTransform)row,
            Ingredients = row.Find("Ingredients").GetComponent<TMP_Text>(),
            Status = row.Find("Status").GetComponent<TMP_Text>(),
            Toggle = AddCraftButton(row, recipeList.Viewport, "Toggle", false, step => ship.Record.Crafting.SetMachineOn(machine, !ship.Record.Crafting.MachineOn(machine))),
        });
    }

    /// <summary>Finds a list's parts and the rows (and headers) in its content, so they can be shown only while the list scrolls them into view.</summary>
    static void BindList(CraftList list, Transform viewport, Transform track)
    {
        list.Viewport = (RectTransform)viewport;
        list.Content = (RectTransform)viewport.Find("Content");
        list.Track = (RectTransform)track;
        list.Handle = (RectTransform)track.Find("Handle");
        for (int i = 0; i < list.Content.childCount; i++)
        {
            var item = (RectTransform)list.Content.GetChild(i);
            list.Items.Add(item);
            list.Tops.Add(-item.anchoredPosition.y);
        }
    }

    CraftButton AddCraftButton(Transform parent, RectTransform viewport, string name, bool fine, Action<float> click)
    {
        Transform t = parent.Find(name);
        var image = t.GetComponent<Image>();
        var button = new CraftButton { Rect = (RectTransform)t, Viewport = viewport, Image = image, Label = t.Find("Label").GetComponent<TMP_Text>(), Color = image.color, Click = click, Fine = fine };
        craftButtons.Add(button);
        return button;
    }

    // ------------------------------------------------------------------ scrolling

    /// <summary>
    /// Scrolls a list with the wheel over it or by dragging its scrollbar handle (a click on the track beside the handle jumps there), and
    /// places the content, the handle and the visible rows. True if the list moved.
    /// </summary>
    bool TickList(CraftList list, Vector2 pointer, float wheel, bool pressed, bool held)
    {
        list.Scroll.Resize(list.Content.rect.height, list.Viewport.rect.height);
        bool moved = false;
        if (Mathf.Abs(wheel) > 0.01f && (PointerIn(list.Viewport, pointer) || PointerIn(list.Track, pointer)))
            moved |= list.Scroll.By(wheel > 0f ? -CraftWheelStep : CraftWheelStep);

        float track = list.Track.rect.height;
        if (pressed && list.Scroll.CanScroll && PointerIn(list.Track, pointer))
        {
            float at = TrackY(list, pointer);
            float start = list.Scroll.HandleStart(track), length = list.Scroll.HandleLength(track);
            list.Grab = at >= start && at <= start + length ? at - start : length * 0.5f; // on the handle: keep the grip; beside it: centre the handle there
            list.Dragging = true;
        }
        if (!held || !list.Scroll.CanScroll) list.Dragging = false;
        if (list.Dragging) moved |= list.Scroll.SetHandleStart(TrackY(list, pointer) - list.Grab, track);

        if (!moved && !list.Dirty) return false;
        list.Dirty = false;
        list.Content.anchoredPosition = new Vector2(0f, list.Scroll.Offset);
        list.Handle.gameObject.SetActive(list.Scroll.CanScroll);
        list.Handle.anchoredPosition = new Vector2(0f, -list.Scroll.HandleStart(track));
        list.Handle.sizeDelta = new Vector2(list.Handle.sizeDelta.x, list.Scroll.HandleLength(track));
        for (int i = 0; i < list.Items.Count; i++)
        {
            bool visible = list.Scroll.IsVisible(list.Tops[i], list.Items[i].sizeDelta.y);
            if (list.Items[i].gameObject.activeSelf != visible) list.Items[i].gameObject.SetActive(visible);
        }
        return true;
    }

    /// <summary>How far down its track the pointer is, in canvas units (the track's top-left is its pivot).</summary>
    static float TrackY(CraftList list, Vector2 pointer)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(list.Track, pointer, null, out Vector2 local);
        return -local.y;
    }

    // ------------------------------------------------------------------ the numbers

    void RefreshCrafting(PlayerState state, bool docked)
    {
        CraftingSettings settings = ship.Record.Crafting;
        IMatterStore storage = ship.Storage;
        CraftingBay bay = crafting.Bay;
        foreach (CraftRow row in craftRows) if (row.Root.gameObject.activeInHierarchy) RefreshRecipe(row, settings, storage, bay);
        foreach (CraftSwitchRow row in craftSwitches) if (row.Root.gameObject.activeInHierarchy) RefreshSwitch(row, settings, storage, bay);

        IReadOnlyList<CraftingMachine> machines = bay.Machines;
        SetCraftText(headerFabricator, MachineHeader("FABRICATOR", "step 1 materials", CraftMachine.Fabricator, machines));
        SetCraftText(headerAssembler, MachineHeader("ASSEMBLER", "step 2 materials and Builder drones", CraftMachine.Assembler, machines));
        RefreshMachines(machines);
        RefreshShop(state, docked);
    }

    /// <summary>One recipe's row: stock, targets, switch, the ingredients against the cargo, and what it is doing. Text is rebuilt only when a number changes.</summary>
    void RefreshRecipe(CraftRow row, CraftingSettings settings, IMatterStore storage, CraftingBay bay)
    {
        Recipe recipe = row.Recipe;
        Matter matter = recipe.Subject;
        SetSwitch(row.Toggle, settings.IsOn(matter));
        RecipeState status = bay.StateOf(recipe, settings, storage);
        int stock = Mathf.FloorToInt(storage.Amount(matter));
        int min = Mathf.RoundToInt(settings.Min(matter)), max = Mathf.RoundToInt(settings.Max(matter));
        int key = (int)status * 8 + (settings.IsMaking(matter) ? 4 : 0) + (settings.IsOn(matter) ? 2 : 0);
        key = key * 31 + stock;
        key = key * 31 + min;
        key = key * 31 + max;
        foreach (RecipePart part in recipe.Parts) key = key * 31 + Mathf.RoundToInt(storage.Amount(part.Matter) * 10f);
        if (key == row.Key) return;
        row.Key = key;

        SetCraftText(row.Stock, "<color=#" + (settings.IsMaking(matter) ? hexGood : stock > 0 ? "FFFFFF" : hexDim) + ">" + stock.ToString(Culture) + "</color>");
        SetCraftText(row.Min, min.ToString(Culture));
        SetCraftText(row.Max, max.ToString(Culture));

        craftSb.Clear();
        for (int i = 0; i < recipe.Parts.Count; i++)
        {
            RecipePart part = recipe.Parts[i];
            float held = storage.Amount(part.Matter);
            if (i > 0) craftSb.Append("<color=#").Append(hexDim).Append("> · </color>");
            craftSb.Append("<color=#").Append(held >= part.Share ? hexGood : hexAlert).Append('>').Append(MatterInfo.DisplayName(part.Matter)).Append(' ');
            AppendAmount(craftSb, held);
            craftSb.Append('/').Append(part.Share.ToString("0.##", Culture)).Append("</color>");
        }
        SetCraftText(row.Ingredients, craftSb.ToString());
        SetStatus(row.Status, status, false);
    }

    /// <summary>The Refinery's or Electrolysis's row: its switch, what it takes down that the cargo holds, and what it is doing.</summary>
    void RefreshSwitch(CraftSwitchRow row, CraftingSettings settings, IMatterStore storage, CraftingBay bay)
    {
        SetSwitch(row.Toggle, settings.MachineOn(row.Machine));
        RecipeState status = bay.StateOfBreaking(row.Machine, settings, storage);
        int key = (int)status;
        IReadOnlyList<Recipe> recipes = Recipes.ForMachine(row.Machine);
        foreach (Recipe recipe in recipes) key = key * 31 + Mathf.RoundToInt(storage.Amount(recipe.Subject) * 10f);
        if (key == row.Key) return;
        row.Key = key;

        craftSb.Clear();
        for (int i = 0; i < recipes.Count; i++)
        {
            float held = storage.Amount(recipes[i].Subject);
            if (i > 0) craftSb.Append("<color=#").Append(hexDim).Append("> · </color>");
            craftSb.Append("<color=#").Append(held > 0f ? "FFFFFF" : hexDim).Append('>').Append(MatterInfo.DisplayName(recipes[i].Subject)).Append(' ');
            AppendAmount(craftSb, held);
            craftSb.Append("</color>");
        }
        SetCraftText(row.Ingredients, craftSb.ToString());
        SetStatus(row.Status, status, true);
    }

    /// <summary>An amount to one decimal below 100, whole above.</summary>
    static void AppendAmount(StringBuilder sb, float amount) => sb.Append(amount.ToString(amount < 100f ? "0.#" : "0", Culture));

    void SetStatus(TMP_Text text, RecipeState status, bool breaking)
    {
        string hex;
        string name;
        switch (status)
        {
            case RecipeState.Crafting: hex = hexGood; name = breaking ? "working" : "crafting now"; break;
            case RecipeState.Waiting: hex = "FFFFFF"; name = "waiting for a free machine"; break;
            case RecipeState.NoIngredients: hex = hexAmber; name = breaking ? "nothing to break down" : "waiting for ingredients"; break;
            case RecipeState.Stalled: hex = hexAlert; name = "stalled: see machines"; break;
            case RecipeState.NoMachine: hex = hexAlert; name = "no machine on the ship"; break;
            case RecipeState.AtMax: hex = hexDim; name = "at max"; break;
            case RecipeState.Idle: hex = hexDim; name = "idle, above min"; break;
            default: hex = hexDim; name = "off"; break;
        }
        craftSb.Clear();
        craftSb.Append("<color=#").Append(hex).Append('>').Append(name).Append("</color>");
        SetCraftText(text, craftSb.ToString());
    }

    static void SetCraftText(TMP_Text text, string value)
    {
        if (text.text != value) text.text = value;
    }

    void SetSwitch(CraftButton button, bool on)
    {
        button.Color = on ? CraftOn : CraftOff;
        SetCraftText(button.Label, on ? "ON" : "OFF");
    }

    /// <summary>"FABRICATOR x2  step 1 materials", or in red that the ship has none.</summary>
    string MachineHeader(string title, string what, CraftMachine kind, IReadOnlyList<CraftingMachine> machines)
    {
        int count = 0;
        foreach (CraftingMachine m in machines) if (m.Kind == kind) count++;
        return count > 0
            ? "<b>" + title + "</b> x" + count + "  <size=70%><color=#7B8794>" + what + "</color></size>"
            : "<b>" + title + "</b>  <size=70%><color=#" + hexAlert + ">none on the ship: build one</color></size>";
    }

    /// <summary>One line per machine: what it is making or breaking down, and how it is doing.</summary>
    void RefreshMachines(IReadOnlyList<CraftingMachine> machines)
    {
        craftSb.Clear();
        craftSb.Append("<size=70%><color=#7B8794>MACHINES</color></size>\n");
        if (machines.Count == 0) craftSb.Append("<color=#").Append(hexDim).Append(">No refinery, electrolysis, fabricator or assembler on the ship.</color>");
        for (int i = 0; i < machines.Count && i < MachineLines; i++)
        {
            CraftingMachine m = machines[i];
            craftSb.Append(m.Kind).Append("<pos=28%>");
            if (m.Job != null) craftSb.Append(m.Job.Breaks ? "breaking down " : "making ").Append(MatterInfo.DisplayName(m.Job.Subject).ToLowerInvariant());
            craftSb.Append("<pos=76%><color=#").Append(Hex(StatusColor(m.Status))).Append('>').Append(StatusName(m.Status)).Append("</color>\n");
        }
        if (machines.Count > MachineLines) craftSb.Append("<size=70%>... and ").Append(machines.Count - MachineLines).Append(" more</size>");
        SetCraftText(machinesText, craftSb.ToString());
    }

    Color StatusColor(MachineStatus status)
    {
        switch (status)
        {
            case MachineStatus.Working: return good;
            case MachineStatus.Idle: return dimColor;
            case MachineStatus.NoInputs: return CraftAmber;
            default: return alert;
        }
    }

    static string StatusName(MachineStatus status)
    {
        switch (status)
        {
            case MachineStatus.Working: return "working";
            case MachineStatus.NoPower: return "no power";
            case MachineStatus.TooHot: return "too hot";
            case MachineStatus.NoInputs: return "no inputs";
            case MachineStatus.StorageFull: return "storage full";
            default: return "idle";
        }
    }

    /// <summary>
    /// The matter shop: at a Trade station, the list of what it sells, each with its price, what the cargo holds and the Buy buttons
    /// (dimmed when the credits or the cargo room can't cover even 1 Mass). Away from one, why it is closed.
    /// </summary>
    void RefreshShop(PlayerState state, bool docked)
    {
        if (!docked)
        {
            SetCraftText(tradeTitle, "<size=70%><color=#7B8794>MATTER SHOP</color></size>   <color=#" + hexDim + ">" + player.MatterShopClosedReason + "</color>");
            return;
        }
        var trade = (TradeStation)player.Station;
        craftSb.Clear();
        craftSb.Append("<size=70%><color=#7B8794>MATTER SHOP  ").Append(trade.StationName).Append("</color></size>   you have <b>").Append(state.Credits.ToString("N0", Culture)).Append("</b> cr");
        SetCraftText(tradeTitle, craftSb.ToString());

        foreach (ShopRow row in shopRows)
        {
            if (!row.Root.gameObject.activeInHierarchy) continue;
            float held = ship.Storage.Amount(row.Matter);
            bool canBuy = state.Credits >= MatterShop.Cost(row.Matter, 1f, trade.MatterMarkup) && ship.Storage.Free >= 1f;
            int key = Mathf.RoundToInt(held * 10f) * 2 + (canBuy ? 1 : 0);
            key = key * 31 + Mathf.RoundToInt(trade.MatterMarkup * 100f);
            if (key == row.Key) continue;
            row.Key = key;
            SetCraftText(row.Price, MatterShop.UnitPrice(row.Matter, trade.MatterMarkup).ToString("0.0#", Culture));
            craftSb.Clear();
            AppendAmount(craftSb, held);
            SetCraftText(row.Held, craftSb.ToString());
            Color tint = canBuy ? CraftOff : CraftCannot;
            row.Buy1.Color = tint;
            row.Buy10.Color = tint;
            row.Buy100.Color = tint;
        }
    }
}
