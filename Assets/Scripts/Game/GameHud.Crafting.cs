using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The crafting panel (J): every recipe by machine with its stock, min and max targets (+ and - buttons) and on/off switch, the Refinery's and
/// Electrolysis's switches, what each machine is doing, and at a Trade station a shop for Propellant and elements. The scene builder makes the
/// rows and buttons; this finds them by name, fills in the numbers and reads the left mouse button over them itself (the HUD has no event system).
/// The cursor is never locked in this game (the right button steers), so the panel works in flight as it is. In build mode a click on it
/// doesn't place or remove a part.
/// </summary>
public partial class GameHud
{
    [Header("Crafting")]
    [Tooltip("The crafting panel: shown while ShipCrafting.PanelOpen (the Crafting key, J).")]
    [SerializeField] RectTransform craftingPanel;

    sealed class CraftButton
    {
        public RectTransform Rect;
        public Image Image;
        public TMP_Text Label;
        public Color Color;
        public Action<bool> Click;
    }

    sealed class CraftRow
    {
        public Matter Matter;
        public TMP_Text Stock, Min, Max;
        public CraftButton Toggle;
    }

    const int MachineLines = 9;

    readonly List<CraftButton> craftButtons = new List<CraftButton>();
    readonly List<CraftRow> craftRows = new List<CraftRow>();
    readonly StringBuilder craftSb = new StringBuilder(512);
    ShipCrafting crafting;
    bool craftingBound;
    TMP_Text headerFabricator, headerAssembler, machinesText, tradeTitle, tradeName, tradeInfo;
    CraftButton refineryToggle, electrolysisToggle, tradeBuy10, tradeBuy100;
    float craftingStamp = -1f;
    int tradeIndex;

    static readonly Color CraftOff = new Color(0.16f, 0.25f, 0.32f, 0.95f);
    static readonly Color CraftOn = new Color(0.2f, 0.55f, 0.38f, 0.95f);

    partial void UpdateCrafting(PlayerState state)
    {
        if (craftingPanel == null) return;
        if (crafting == null && ship != null) crafting = ship.GetComponent<ShipCrafting>();
        bool open = crafting != null && crafting.PanelOpen;
        craftingPanel.gameObject.SetActive(open);
        if (!open) return;
        if (!craftingBound) BindCrafting(state);

        Vector2 pointer = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
        if (build != null && PointerIn(craftingPanel, pointer)) build.PointerOverUi = true; // a click on the panel places and removes nothing
        bool clicked = !HudArranger.Arranging && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        bool big = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
        foreach (CraftButton button in craftButtons)
        {
            if (!button.Rect.gameObject.activeInHierarchy) continue;
            bool over = PointerIn(button.Rect, pointer);
            if (over && clicked) { button.Click(big); craftingStamp = -1f; }
            Color target = over ? Color.Lerp(button.Color, Color.white, 0.25f) : button.Color;
            if (button.Image.color != target) button.Image.color = target;
        }

        if (Time.unscaledTime - craftingStamp < 0.1f) return;
        craftingStamp = Time.unscaledTime;
        RefreshCrafting(state);
    }

    /// <summary>Finds the builder's rows and buttons by name and says what each click does.</summary>
    void BindCrafting(PlayerState state)
    {
        craftingBound = true;
        CraftingSettings settings = state.Crafting;
        foreach (Recipe recipe in Recipes.Making)
        {
            Matter matter = recipe.Subject;
            Transform row = craftingPanel.Find("Row " + matter);
            if (row == null) continue;
            var view = new CraftRow
            {
                Matter = matter,
                Stock = row.Find("Stock").GetComponent<TMP_Text>(),
                Min = row.Find("Min value").GetComponent<TMP_Text>(),
                Max = row.Find("Max value").GetComponent<TMP_Text>(),
                Toggle = AddCraftButton(row, "Toggle", big => settings.SetOn(matter, !settings.IsOn(matter))),
            };
            AddCraftButton(row, "Min down", big => settings.SetMin(matter, settings.Min(matter) - CraftStep(big)));
            AddCraftButton(row, "Min up", big => settings.SetMin(matter, settings.Min(matter) + CraftStep(big)));
            AddCraftButton(row, "Max down", big => settings.SetMax(matter, settings.Max(matter) - CraftStep(big)));
            AddCraftButton(row, "Max up", big => settings.SetMax(matter, settings.Max(matter) + CraftStep(big)));
            craftRows.Add(view);
        }
        refineryToggle = AddCraftButton(craftingPanel.Find("Switch Refinery"), "Toggle", big => settings.SetMachineOn(CraftMachine.Refinery, !settings.MachineOn(CraftMachine.Refinery)));
        electrolysisToggle = AddCraftButton(craftingPanel.Find("Switch Electrolysis"), "Toggle", big => settings.SetMachineOn(CraftMachine.Electrolysis, !settings.MachineOn(CraftMachine.Electrolysis)));
        headerFabricator = craftingPanel.Find("Header Fabricator").GetComponent<TMP_Text>();
        headerAssembler = craftingPanel.Find("Header Assembler").GetComponent<TMP_Text>();
        machinesText = craftingPanel.Find("Machines").GetComponent<TMP_Text>();
        tradeTitle = craftingPanel.Find("Trade title").GetComponent<TMP_Text>();
        tradeName = craftingPanel.Find("Trade name").GetComponent<TMP_Text>();
        tradeInfo = craftingPanel.Find("Trade info").GetComponent<TMP_Text>();
        AddCraftButton(craftingPanel, "Trade previous", big => tradeIndex = (tradeIndex + MatterShop.ForSale.Count - 1) % MatterShop.ForSale.Count);
        AddCraftButton(craftingPanel, "Trade next", big => tradeIndex = (tradeIndex + 1) % MatterShop.ForSale.Count);
        tradeBuy10 = AddCraftButton(craftingPanel, "Trade buy 10", big => ship.TryBuyMatter(MatterShop.ForSale[tradeIndex], 10f));
        tradeBuy100 = AddCraftButton(craftingPanel, "Trade buy 100", big => ship.TryBuyMatter(MatterShop.ForSale[tradeIndex], 100f));
    }

    static float CraftStep(bool big) => big ? CraftingSettings.BigStep : CraftingSettings.Step;

    CraftButton AddCraftButton(Transform parent, string name, Action<bool> click)
    {
        Transform t = parent.Find(name);
        var image = t.GetComponent<Image>();
        var button = new CraftButton { Rect = (RectTransform)t, Image = image, Label = t.Find("Label").GetComponent<TMP_Text>(), Color = image.color, Click = click };
        craftButtons.Add(button);
        return button;
    }

    void RefreshCrafting(PlayerState state)
    {
        CraftingSettings settings = state.Crafting;
        ShipStorage storage = state.Storage;
        foreach (CraftRow row in craftRows)
        {
            bool on = settings.IsOn(row.Matter);
            float stock = storage.Amount(row.Matter);
            SetCraftText(row.Stock, "<color=#" + Hex(settings.IsMaking(row.Matter) ? good : stock > 0f ? Color.white : dimColor) + ">" + Mathf.FloorToInt(stock).ToString(Culture) + "</color>");
            SetCraftText(row.Min, Mathf.RoundToInt(settings.Min(row.Matter)).ToString(Culture));
            SetCraftText(row.Max, Mathf.RoundToInt(settings.Max(row.Matter)).ToString(Culture));
            SetSwitch(row.Toggle, on);
        }
        SetSwitch(refineryToggle, settings.MachineOn(CraftMachine.Refinery));
        SetSwitch(electrolysisToggle, settings.MachineOn(CraftMachine.Electrolysis));

        IReadOnlyList<CraftingMachine> machines = crafting.Bay.Machines;
        SetCraftText(headerFabricator, MachineHeader("FABRICATOR", "step 1 materials", CraftMachine.Fabricator, machines));
        SetCraftText(headerAssembler, MachineHeader("ASSEMBLER", "step 2 materials and Builder drones", CraftMachine.Assembler, machines));
        RefreshMachines(machines);
        RefreshTrade(state);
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
            : "<b>" + title + "</b>  <size=70%><color=#" + Hex(alert) + ">none on the ship: build one</color></size>";
    }

    /// <summary>One line per machine: what it is making or breaking down, and how it is doing.</summary>
    void RefreshMachines(IReadOnlyList<CraftingMachine> machines)
    {
        craftSb.Clear();
        craftSb.Append("<size=70%><color=#7B8794>MACHINES</color></size>\n");
        if (machines.Count == 0) craftSb.Append("<color=#").Append(Hex(dimColor)).Append(">No refinery, electrolysis, fabricator or assembler on the ship.</color>");
        for (int i = 0; i < machines.Count && i < MachineLines; i++)
        {
            CraftingMachine m = machines[i];
            craftSb.Append(m.Kind).Append("<pos=26%>");
            if (m.Job != null) craftSb.Append(m.Job.Breaks ? "breaking down " : "making ").Append(MatterInfo.DisplayName(m.Job.Subject).ToLowerInvariant());
            craftSb.Append("<pos=68%><color=#").Append(Hex(StatusColor(m.Status))).Append('>').Append(StatusName(m.Status)).Append("</color>\n");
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
            case MachineStatus.NoInputs: return new Color(1f, 0.82f, 0.35f);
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

    /// <summary>The matter shop: the picked Propellant or element, its price and the two buy buttons; at a Trade station only.</summary>
    void RefreshTrade(PlayerState state)
    {
        bool docked = ship.CanBuyMatter;
        tradeBuy10.Rect.gameObject.SetActive(docked);
        tradeBuy100.Rect.gameObject.SetActive(docked);
        craftingPanel.Find("Trade previous").gameObject.SetActive(docked);
        craftingPanel.Find("Trade next").gameObject.SetActive(docked);
        if (!docked)
        {
            SetCraftText(tradeTitle, "<size=70%><color=#7B8794>MATTER SHOP</color></size>   <color=#" + Hex(dimColor) + ">" + ship.MatterShopClosedReason + "</color>");
            SetCraftText(tradeName, "");
            SetCraftText(tradeInfo, "");
            return;
        }
        var trade = (TradeStation)ship.Station;
        Matter matter = MatterShop.ForSale[tradeIndex];
        SetCraftText(tradeTitle, "<size=70%><color=#7B8794>MATTER SHOP  " + trade.StationName + "</color></size>");
        SetCraftText(tradeName, "<b>" + MatterInfo.DisplayName(matter) + "</b>");
        SetCraftText(tradeInfo, MatterShop.UnitPrice(matter, trade.MatterMarkup).ToString("0.0#", Culture) + " cr per Mass   in cargo <b>" + state.Storage.Amount(matter).ToString("0", Culture) + "</b>"
            + "   you have <b>" + state.Credits.ToString("N0", Culture) + "</b> cr");
        SetCraftText(tradeBuy10.Label, "Buy 10   " + MatterShop.Cost(matter, 10f, trade.MatterMarkup).ToString("N0", Culture) + " cr");
        SetCraftText(tradeBuy100.Label, "Buy 100   " + MatterShop.Cost(matter, 100f, trade.MatterMarkup).ToString("N0", Culture) + " cr");
    }
}
