using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>The engine window's Array page: the tractor array's switch, what it looks for, and what each beam holds.</summary>
public sealed partial class EnginePanel
{
    LineList haulLines;
    SearchDropdown wantsPick;
    TMP_Text arrayNote;
    UnityEngine.UI.Button arraySwitch;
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
        TMP_Text label = Ui.Label(body, "Bring in asteroids with", 16f, Ui.Dim);
        label.rectTransform.TopBand(12f, 12f, 56f, 26f);
        wantsPick = SearchDropdown.Create("Wanted", body, new Vector2(12f, -84f), new Vector2(300f, 34f));
        foreach (Matter m in Enum.GetValues(typeof(Matter))) if (m != Matter.OrganicGoo && Recipes.For(m) == null || m == Matter.WaterIce || m == Matter.Ammonia) wants.Add(m);
        wants.Sort((a, b) => string.CompareOrdinal(MatterInfo.DisplayName(a), MatterInfo.DisplayName(b)));
        wantNames.Add("Anything");
        foreach (Matter m in wants) wantNames.Add(MatterInfo.DisplayName(m));
        arrayNote = Ui.Para(body, "", 16f, Ui.Text);
        arrayNote.rectTransform.TopBand(12f, 12f, 132f, 330f);

        RectTransform right = Ui.Node("Beams", into).Anchors(new Vector2(0.42f, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
        body = Ui.Section(right, "BEAMS", "");
        haulLines = new LineList(Ui.Node("List", body).Stretch(10f, 6f, 6f, 10f), 66f, 0, 0f);
    }

    void RefreshArray(EngineProject p)
    {
        bool built = p.Done(EngineSection.TractorArray);
        arraySwitch.interactable = built;
        Ui.LabelOf(arraySwitch).text = p.ArrayOn ? "On" : "Off";
        Ui.Style(arraySwitch, p.ArrayOn && built ? UiButton.ChipOn : UiButton.Chip);
        int picked = p.ArrayWants.HasValue ? wants.IndexOf(p.ArrayWants.Value) + 1 : 0;
        wantsPick.Set(wantNames, picked, i =>
        {
            p.ArrayWants = i <= 0 ? (Matter?)null : wants[i - 1];
            if (Player.Active != null) Player.Active.Save();
            nextRefresh = 0f;
        });
        Put(arrayNote, !built ? "A section of the Thrust frame: build it on the Project page"
            : (EngineRunner.Active != null ? EngineRunner.Active.ArrayStatus : "") + $"\n\nFour beams reel asteroids within {ArraySearch.Reach / 1000.0:0} km in to the ground grinder, the big ones first, wherever you are. "
              + "Bodies that a ship is near, that a job names, or that you have mined or moved are left alone.\n\n" + $"Brought in so far: {N(p.ArrayMass)} Mass");
        haulLines.Begin();
        GalacticPosition site = EngineRunner.Active != null ? EngineRunner.Active.SiteAt : default;
        for (int i = 0; i < EngineProject.ArrayBeams; i++)
        {
            Line l = haulLines.Next();
            if (i >= p.Hauls.Count) { l.Set("Beam " + (i + 1), built && p.ArrayOn ? "Free" : "", ""); continue; }
            EngineHaul h = p.Hauls[i];
            double far = GalacticPosition.Distance(h.Position, site);
            l.Set(h.Name, h.Waiting ? "<color=#FFB74D>Waiting: the vault has no room</color>" : h.Sunk > 0f ? "Going into the grinder" : far >= 1000.0 ? $"{far / 1000.0:0.0} km away" : $"{far:0} m away", N(h.Mass) + " Mass");
        }
        haulLines.End();
        Put(status, $"Vault {N(p.Vault.Total)} / {N(p.Vault.Room)} Mass");
    }
}
