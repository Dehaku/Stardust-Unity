using System.Text;
using TMPro;
using UnityEngine;

/// <summary>The part economy's HUD: owned count and price on the build palette, and the shop panel at a Trade station.</summary>
public partial class GameHud
{
    [Header("Part shop")]
    [Tooltip("The shop panel: shown in build mode while docked at a Trade station.")]
    [SerializeField] RectTransform shopPanel;
    [SerializeField] TMP_Text shopText;
    [SerializeField] Color dimColor = new Color(0.43f, 0.47f, 0.52f);

    readonly StringBuilder shopSb = new StringBuilder(128);

    partial void UpdateEconomy(PlayerState state)
    {
        bool open = build != null && build.Active && player.CanTradeParts;
        if (shopPanel != null) shopPanel.gameObject.SetActive(open);
        if (!open || shopText == null) return;
        PartKind kind = build.Selected;
        int tier = build.Tier;
        PartDef def = PartDef.Of(kind);
        float rate = ((TradeStation)player.Station).BuyRate;
        int price = PartShop.BuyPrice(kind, tier);
        shopSb.Clear();
        shopSb.Append("<size=70%><color=#7B8794>PART SHOP  ").Append(player.Station.StationName).Append("</color></size>   <color=#").Append(Hex(accent)).Append("><b>[P] buy  [O] sell</b></color>\n")
              .Append("<b>").Append(def.NameAt(tier)).Append("</b>  buy <color=#").Append(Hex(state.Credits >= price ? good : alert)).Append("><b>").Append(price.ToString("N0", Culture))
              .Append("</b></color>  sell <b>").Append(PartShop.SellValue(kind, rate, tier).ToString("N0", Culture)).Append("</b>  owned <b>").Append(state.Parts.Count(kind, tier)).Append("</b>");
        Put(shopText, shopSb);
    }

    /// <summary>Owned count and price after a palette line, for the tier that kind is set to: "x3  28 cr", dim when none are owned. Creative mode: "free".</summary>
    partial void PaletteSuffix(PartKind kind, ref string suffix)
    {
        if (ship == null || player.State == null) return;
        if (player.Creative) { suffix = "<pos=80%>free"; return; }
        int tier = build != null ? build.TierOf(kind) : 1;
        int owned = player.State.Parts.Count(kind, tier);
        string text = "<pos=80%>x" + owned + "  " + PartShop.BuyPrice(kind, tier).ToString("N0", Culture) + " cr";
        suffix = owned > 0 ? text : "<color=#" + Hex(dimColor) + ">" + text + "</color>";
    }
}
