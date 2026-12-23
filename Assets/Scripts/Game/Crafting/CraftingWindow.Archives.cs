using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Archives tab: every matter and every part, searchable, and for the one picked how to get it and what it is for (Archive, in
/// Stardust.Core, works the lines out from the game's own tables).
/// </summary>
public partial class CraftingWindow
{
    const int ArchivePartBase = 1000;   // archivePick: a Matter index, or this plus a PartKind index
    int archiveGroup;                   // 0 all, 1 natural, 2 elements, 3 materials, 4 parts
    int archivePick = (int)Matter.Nitrogen;
    string archiveFilter = "";
    TMP_InputField archiveSearch;

    /// <summary>Opens the Archives tab on an entry (a Matter index, or ArchivePartBase plus a PartKind index), with the list showing everything.</summary>
    void OpenArchive(int pick)
    {
        archivePick = pick;
        archiveGroup = 0;
        archiveFilter = "";
        if (archiveSearch != null) archiveSearch.SetTextWithoutNotify("");
        ShowTab(Tab.Archives);
    }

    /// <summary>A quiet link to an entry's page at the right end of a caption's line (Y down), which also tells of the Alt+click shortcut.</summary>
    void ArchiveLink(RectTransform box, float y, int pick)
    {
        Button b = Ui.Button(box, "Archives (Alt+click)", UiButton.Ghost, () => OpenArchive(pick), 14f);
        ((RectTransform)b.transform).TopRight(0f, y - 2f, 150f, 26f);
    }

    void BuildArchives(RectTransform page)
    {
        RectTransform listBox = Ui.Node("Entries", page).Anchors(new Vector2(0f, 0f), new Vector2(0.4f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform list = Ui.Section(listBox, "", "");
        TMP_InputField search = Ui.Search(list, "search matter and parts...");
        search.GetComponent<RectTransform>().TopBand(14f, 14f, 8f, 38f);
        search.onValueChanged.AddListener(s => archiveFilter = s ?? "");
        fields.Add(search);
        archiveSearch = search;
        string[] groups = { "All", "Natural", "Elements", "Materials", "Parts" };
        var buttons = new Button[groups.Length];
        float gx = 14f;
        for (int i = 0; i < groups.Length; i++)
        {
            int index = i;
            buttons[i] = Ui.Button(list, groups[i], UiButton.Chip, () => archiveGroup = index, 16f);
            float w = 30f + groups[i].Length * 9f;
            ((RectTransform)buttons[i].transform).TopLeft(gx, 54f, w, 30f);
            gx += w + 6f;
        }
        tabRefresh[(int)Tab.Archives].Add(() => { for (int i = 0; i < buttons.Length; i++) Ui.Style(buttons[i], archiveGroup == i ? UiButton.ChipOn : UiButton.Chip); });
        Ui.Label(list, "Alt+click a part on a ship, or a matter in the cargo, to open its page", 15f, Ui.Faint).rectTransform.TopBand(16f, 14f, 88f, 22f);
        RectTransform rows = Ui.Scroll(Ui.Node("Rows", list).Stretch(10f, 116f, 6f, 10f), 3f);
        AddRegion(Tab.Archives, rows, () => unchecked(archiveGroup * 31 + archivePick * 7 + archiveFilter.ToLowerInvariant().GetHashCode() * 17), r => BuildArchiveRows(r));

        RectTransform detailBox = Ui.Node("Entry", page).Anchors(new Vector2(0.4f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        RectTransform detail = Ui.Section(detailBox, "", "");
        RectTransform body = Ui.Scroll(Ui.Node("Body", detail).Stretch(22f, 8f, 8f, 14f));
        AddRegion(Tab.Archives, body, () => archivePick, r => BuildArchiveDetail(r));
        TopChip(Tab.Archives, () => MatterInfo.Count + " matters  ·  " + System.Enum.GetValues(typeof(PartKind)).Length + " parts");
    }

    bool ArchiveShows(string name, string kind)
    {
        string f = archiveFilter.Trim();
        if (f.Length == 0) return true;
        return name.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0 || kind.IndexOf(f, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    void BuildArchiveRows(Region region)
    {
        int shown = 0;
        if (archiveGroup != 4)
            for (int i = 0; i < MatterInfo.Count; i++)
            {
                var m = (Matter)i;
                MatterGroup g = MatterInfo.Group(m);
                if (archiveGroup == 1 && g != MatterGroup.Natural || archiveGroup == 2 && g != MatterGroup.Element || archiveGroup == 3 && g != MatterGroup.Material) continue;
                string name = MatterInfo.DisplayName(m), kind = Archive.KindOf(m);
                if (!ArchiveShows(name, kind)) continue;
                ArchiveRow(region, i, name, kind, MatterColor(m), false);
                shown++;
            }
        if (archiveGroup == 0 || archiveGroup == 4)
            foreach (PartKind k in (PartKind[])System.Enum.GetValues(typeof(PartKind)))
            {
                string name = PartDef.Of(k).Name;
                if (!ArchiveShows(name, "Part")) continue;
                ArchiveRow(region, ArchivePartBase + (int)k, name, "Part", PartColor(k), true);
                shown++;
            }
        if (shown == 0) Ui.Note(region.Root, "Nothing matches.");
    }

    void ArchiveRow(Region region, int pick, string name, string kind, Color color, bool part)
    {
        bool picked = pick == archivePick;
        RectTransform row = Ui.Row(region.Root, 34f, picked ? Ui.Selected : new Color(1f, 1f, 1f, 0.025f), picked ? new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.5f) : new Color(0f, 0f, 0f, 0f));
        Clickable(row, () => archivePick = pick);
        if (part) Ui.Cube(row, color).rectTransform.TopLeft(8f, 5f, 22f, 24f);
        else { Image s = Ui.Swatch(row, color, 14f); s.rectTransform.TopLeft(12f, 10f, 14f, 14f); }
        Ui.Label(row, name, 19f, Ui.Text, UiWeight.SemiBold).rectTransform.Stretch(40f, 0f, 150f, 0f);
        Ui.Label(row, kind, 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(12f, 0f, 150f, 34f);
    }

    void BuildArchiveDetail(Region region)
    {
        RectTransform box = Ui.Node("Detail", region.Root);
        var height = box.gameObject.AddComponent<LayoutElement>();
        float width = Mathf.Max(240f, region.Root.rect.width - 10f);
        float y = 6f;
        bool part = archivePick >= ArchivePartBase;
        string title, kind, about = null;
        List<string> sources, uses;
        List<Archive.Link> usedIn, madeFrom;
        if (part)
        {
            var k = (PartKind)(archivePick - ArchivePartBase);
            PartDef def = PartDef.Of(k);
            Ui.Cube(box, PartColor(k)).rectTransform.TopLeft(0f, y + 8f, 22f, 24f);
            title = def.Name;
            kind = "Part" + (def.MaxTier > 1 ? $"  ·  tiers 1 to {def.MaxTier}" : "") + $"  ·  {Num(def.MassAt(1))} Mass at tier 1";
            about = def.Summary;
            sources = Archive.Sources(k);
            uses = null;
            usedIn = null;
            madeFrom = Archive.MadeFrom(k);
        }
        else
        {
            var m = (Matter)Mathf.Clamp(archivePick, 0, MatterInfo.Count - 1);
            Swatch(box, m, 0f, y + 12f, 16f);
            title = MatterInfo.DisplayName(m);
            kind = Archive.KindOf(m) + (AsteroidFamily.InBodies(m) ? "  ·  " + Archive.Rarity(m) + " in bodies" : "");
            sources = Archive.Sources(m);
            uses = Archive.Uses(m);
            usedIn = Archive.UsedIn(m);
            madeFrom = Archive.MadeFrom(m);
        }
        Ui.Label(box, title, 28f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(30f, 0f, y, 40f);
        y += 40f;
        Ui.Label(box, kind, 17f, Ui.Dim).rectTransform.TopBand(0f, 0f, y, 24f);
        y += 36f;
        if (!string.IsNullOrEmpty(about)) y = Block(box, null, about, y, width, Ui.Text);
        if (part) y = Block(box, "HOW ITS NUMBERS GROW", Formulas((PartKind)(archivePick - ArchivePartBase)), y, width, Ui.Text);
        y = Block(box, "HOW TO GET IT", Bullets(sources), y, width, Ui.Text);
        if (madeFrom.Count > 0) y = LinkChips(box, "MADE FROM", madeFrom, y, width);
        if (usedIn != null)
            y = usedIn.Count > 0 ? LinkChips(box, "USED IN", usedIn, y, width)
                                 : Block(box, "USED IN", Ui.Colored("Nothing is made from it.", Ui.HexDim), y, width, Ui.Text);
        if (uses != null && uses.Count > 0) y = Block(box, "WHAT IT IS FOR", Bullets(uses), y, width, Ui.Text);
        height.preferredHeight = y + 10f;
    }

    /// <summary>A caption and a wrapping row of chips at Y, one per linked matter or part; clicking one opens its entry. Returns the Y below.</summary>
    float LinkChips(RectTransform box, string caption, List<Archive.Link> links, float y, float width)
    {
        Caption(box, caption).rectTransform.TopBand(0f, 0f, y, 22f);
        y += 28f;
        float x = 0f;
        const float h = 34f;
        foreach (Archive.Link link in links)
        {
            Archive.Link l = link;
            string text = l.Name + "  " + Ui.Colored(l.How, Ui.HexDim);
            Button b = Ui.Button(box, text, UiButton.Chip, () => archivePick = l.IsPart ? ArchivePartBase + (int)l.Part : (int)l.Matter, 16f);
            TMP_Text label = Ui.LabelOf(b);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.rectTransform.offsetMin = new Vector2(30f, label.rectTransform.offsetMin.y);
            float w = Mathf.Min(width, label.GetPreferredValues(text, 2000f, h).x + 44f);
            if (x > 0f && x + w > width) { x = 0f; y += h + 6f; }
            ((RectTransform)b.transform).TopLeft(x, y, w, h);
            if (l.IsPart) Ui.Cube(b.transform, PartColor(l.Part)).rectTransform.TopLeft(8f, 7f, 18f, 20f);
            else Ui.Swatch(b.transform, MatterColor(l.Matter), 12f).rectTransform.TopLeft(11f, 11f, 12f, 12f);
            x += w + 6f;
        }
        return y + h + 20f;
    }

    /// <summary>
    /// Each of the part's numbers as the rule it follows across tiers, with its tier 1 value: "Thrust  3 kN × blocks × size bonus (T1: 3 kN)".
    /// Blocks and the size bonus are explained once under them.
    /// </summary>
    static string Formulas(PartKind kind)
    {
        var sb = new System.Text.StringBuilder();
        bool blocks = false, bonus = false;
        foreach (PartFact f in PartFacts.At(kind, 1))
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(Ui.Colored("•  ", Ui.HexAccent)).Append(Ui.Colored(f.Label, Ui.HexDim)).Append("  ").Append(f.Formula)
              .Append(Ui.Colored("   (T1: " + f.Value + ")", Ui.HexFaint));
            blocks |= f.Formula.Contains("blocks");
            bonus |= f.Formula.Contains("size bonus");
        }
        PartDef def = PartDef.Of(kind);
        if (def.MaxTier > 1 && (blocks || bonus))
            sb.Append('\n').Append(Ui.Colored((blocks ? "Blocks: how many tier 1 parts it is as big as (1 at tier 1, " + PartFacts.Num(def.ScaleAt(2)) + " at tier 2, " + PartFacts.Num(def.ScaleAt(def.MaxTier)) + " at tier " + def.MaxTier + "). " : "")
                + (bonus ? "Size bonus: +" + PartFacts.Num(PartDef.OutputBonusPerTier * 100f) + "% for each tier above 1." : ""), Ui.HexDim));
        return sb.ToString();
    }

    static string Bullets(List<string> lines)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(Ui.Colored("•  ", Ui.HexAccent)).Append(lines[i]);
        }
        return sb.ToString();
    }

    /// <summary>A caption (if any) and a wrapped paragraph under it at Y, as tall as its text. Returns the Y below it.</summary>
    static float Block(RectTransform box, string caption, string text, float y, float width, Color color)
    {
        if (caption != null)
        {
            Caption(box, caption).rectTransform.TopBand(0f, 0f, y, 22f);
            y += 26f;
        }
        TMP_Text t = Ui.Para(box, text, 18f, color);
        t.lineSpacing = 6f;
        float h = Mathf.Max(24f, t.GetPreferredValues(text, width, 0f).y) + 6f;
        t.rectTransform.TopBand(0f, 0f, y, h);
        return y + h + 18f;
    }
}
