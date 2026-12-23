using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>The engine window's Array page: the tractor array's switch, what it looks for, what it is doing, and what each beam holds.</summary>
public sealed partial class EnginePanel
{
    LineList haulLines;
    SearchDropdown wantsPick;
    TMP_Text arrayNote, arrayStatus, arrayBrought;
    UnityEngine.UI.Button arraySwitch, largestFirst, smallestFirst;
    readonly List<string> wantNames = new List<string>();
    readonly List<Matter> wants = new List<Matter>();

    void BuildArray(RectTransform into)
    {
        RectTransform left = Ui.Node("Switch", into).Anchors(new Vector2(0f, 0f), new Vector2(0.42f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform body = Ui.Section(left, "TRACTOR ARRAY", "");
        arraySwitch = Ui.Button(body, "Off", UiButton.Chip, () =>
        {
            EngineProject p = EngineRunner.Project;
            if (p == null) return;
            p.ArrayOn = !p.ArrayOn;
            if (Player.Active != null) Player.Active.Save();
            nextRefresh = 0f;
        }, 18f);
        arraySwitch.GetComponent<RectTransform>().TopLeft(12f, 6f, 120f, 38f);
        largestFirst = Ui.Button(body, "Largest first", UiButton.Chip, () => PickOrder(false), 16f);
        largestFirst.GetComponent<RectTransform>().TopLeft(12f, 52f, 140f, 32f);
        smallestFirst = Ui.Button(body, "Smallest first", UiButton.Chip, () => PickOrder(true), 16f);
        smallestFirst.GetComponent<RectTransform>().TopLeft(158f, 52f, 140f, 32f);
        TMP_Text label = Ui.Label(body, "Bring in asteroids and comets with", 16f, Ui.Dim);
        label.rectTransform.TopBand(12f, 12f, 92f, 26f);
        wantsPick = SearchDropdown.Create("Wanted", body, new Vector2(12f, -120f), new Vector2(300f, 34f));
        foreach (Matter m in Enum.GetValues(typeof(Matter))) if (m != Matter.OrganicGoo && Recipes.For(m) == null || m == Matter.WaterIce || m == Matter.Ammonia) wants.Add(m);
        wants.Sort((a, b) => string.CompareOrdinal(MatterInfo.DisplayName(a), MatterInfo.DisplayName(b)));
        wantNames.Add("Anything");
        foreach (Matter m in wants) wantNames.Add(MatterInfo.DisplayName(m));
        arrayStatus = Ui.Para(body, "", 17f, Ui.Amber, UiWeight.SemiBold);
        arrayStatus.rectTransform.TopBand(12f, 12f, 166f, 46f);
        arrayBrought = Ui.Label(body, "", 16f, Ui.Text);
        arrayBrought.rectTransform.TopBand(12f, 12f, 214f, 26f);
        Ui.Flat(Ui.Node("Divider", body).TopBand(12f, 12f, 248f, 1f), new Color(1f, 1f, 1f, 0.25f));
        arrayNote = Ui.Para(body, "", 16f, Ui.Dim);
        arrayNote.rectTransform.TopBand(12f, 12f, 260f, 260f);

        RectTransform right = Ui.Node("Beams", into).Anchors(new Vector2(0.42f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        body = Ui.Section(right, "BEAMS", "");
        haulLines = new LineList(Ui.Node("List", body).Stretch(10f, 6f, 6f, 10f), 66f, 0, 0f);
    }

    void PickOrder(bool smallest)
    {
        EngineProject p = EngineRunner.Project;
        if (p == null || p.ArraySmallestFirst == smallest) return;
        p.ArraySmallestFirst = smallest;
        if (Player.Active != null) Player.Active.Save();
        nextRefresh = 0f;
    }

    void RefreshArray(EngineProject p)
    {
        bool built = p.Done(EngineSection.TractorArray);
        arraySwitch.interactable = built;
        Ui.LabelOf(arraySwitch).text = p.ArrayOn ? "On" : "Off";
        Ui.Style(arraySwitch, p.ArrayOn && built ? UiButton.ChipOn : UiButton.Chip);
        Ui.Style(largestFirst, p.ArraySmallestFirst ? UiButton.Chip : UiButton.ChipOn);
        Ui.Style(smallestFirst, p.ArraySmallestFirst ? UiButton.ChipOn : UiButton.Chip);
        int picked = p.ArrayWants.HasValue ? wants.IndexOf(p.ArrayWants.Value) + 1 : 0;
        wantsPick.Set(wantNames, picked, i =>
        {
            p.ArrayWants = i <= 0 ? (Matter?)null : wants[i - 1];
            if (Player.Active != null) Player.Active.Save();
            nextRefresh = 0f;
        });
        Put(arrayStatus, !built ? "Not built yet: it is a project of the Thrust frame" : EngineRunner.Active != null ? EngineRunner.Active.ArrayStatus : "");
        Put(arrayBrought, built ? $"Brought in so far: {N(p.ArrayMass)} Mass" : "");
        string reach = $"{p.ArrayReach / 1000.0:0} km";
        Put(arrayNote, $"{p.ArrayBeams} beams reel in asteroids within {reach} and feed them to the ground grinder, wherever you are. Nothing blocks them: what is behind the planet is brought round it.\n\n"
            + "A comet that passes in reach is taken first, before it is gone. Comets only pass where you are, so none come while you are far from home.\n\n"
            + "Left alone: what a ship is near, what a job names, and what you have mined or moved.");
        haulLines.Begin();
        GalacticPosition site = EngineRunner.Active != null ? EngineRunner.Active.SiteAt : default;
        for (int i = 0; i < Math.Max(p.ArrayBeams, p.Hauls.Count); i++)
        {
            Line l = haulLines.Next();
            if (i >= p.Hauls.Count) { l.Set("Beam " + (i + 1), !built ? "" : p.ArrayOn ? "Free" : "Free, switched off", ""); continue; }
            EngineHaul h = p.Hauls[i];
            double far = GalacticPosition.Distance(h.Position, site);
            l.Set($"Beam {i + 1}  <color=#{Ui.HexAccent}>{h.Name}</color>", h.Waiting ? $"<color=#{Ui.HexAmber}>Waiting: the vault has no room</color>" : h.Sunk > 0f ? "Going into the grinder" : "Reeling in, " + (far >= 1000.0 ? $"{far / 1000.0:0.0} km away" : $"{far:0} m away"), N(h.Mass) + " Mass");
        }
        if (built && !p.AllDone)
            haulLines.Next().Set($"<color=#{Ui.HexFaint}>Beam {p.ArrayBeams + 1}</color>", $"<color=#{Ui.HexFaint}>Unlocks with your next project: 1 more beam, +{EngineRules.ReachPerProject / 1000.0:0} km reach</color>", "");
        haulLines.End();
        Put(status, $"Vault {N(p.Vault.Total)} / {N(p.Vault.Room)} Mass");
    }
}
