using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Settings > General's debug controls for the dying sun (SunClock): shown only in a game with Creative mode on. They change the game being played, and are saved with it.</summary>
public sealed partial class SettingsMenu
{
    static void SunRows(RectTransform list, List<Action> r)
    {
        int first = list.childCount;
        Header(list, "DYING SUN (DEBUG)");
        SunButtons(list, r, "Sun's stage", () => SunRunner.Clock == null ? "" : (SunRunner.Look.Name ?? "Star") + ", " + SunText.Stage(SunRunner.Clock),
            ("Back", c => c.SkipTo(c.Stage - 1)), ("Next stage", c => c.SkipTo(c.Stage + 1)), ("Start over", c => c.SkipTo(0)));
        SunButtons(list, r, "Sun's clock", () => SunRunner.Clock == null ? "" : SunRunner.Clock.Paused ? "Held still: flares still come." : SunRunner.AgeRate > 1f ? "60 times faster: a stage a minute." : "Normal: a stage an hour of play.",
            ("Normal", c => { c.Paused = false; SunRunner.AgeRate = 1f; }), ("60x", c => { c.Paused = false; SunRunner.AgeRate = 60f; }), ("Hold", c => { c.Paused = true; SunRunner.AgeRate = 1f; }));
        SunButtons(list, r, "Send now", () => SunRunner.Clock == null ? "" : SunRunner.Clock.Striking ? "A flare is blowing." : SunRunner.Clock.Warning ? "A flare arrives in " + Mathf.CeilToInt((float)SunRunner.Clock.FlareIn) + " s."
                : "A flare in 15 seconds, or the collapse in a few.",
            ("Flare", c => c.SendFlare(15.0)), ("Collapse", c => { c.Paused = false; SunRunner.AgeRate = 1f; c.SkipTo(DyingSun.CollapseStage); }));
        var rows = new List<GameObject>();
        for (int i = first; i < list.childCount; i++) rows.Add(list.GetChild(i).gameObject);
        r.Add(() => { bool on = SunRunner.Known && SunRunner.Clock != null && Player.Active != null && Player.Active.Creative; foreach (GameObject g in rows) if (g.activeSelf != on) g.SetActive(on); });
    }

    /// <summary>A row of buttons that act on the sun's clock, with a note that follows it.</summary>
    static void SunButtons(RectTransform list, List<Action> r, string label, Func<string> note, params (string Text, Action<SunClock> Do)[] buttons)
    {
        RectTransform row = MakeRow(list, label, " ", out RectTransform area);
        TMPro.TMP_Text hint = null;
        foreach (TMPro.TMP_Text t in row.GetComponentsInChildren<TMPro.TMP_Text>(true)) hint = t; // the label, then its note
        for (int i = 0; i < buttons.Length; i++)
        {
            Action<SunClock> act = buttons[i].Do;
            Button b = Ui.Button(area, buttons[i].Text, UiButton.Normal, () =>
            {
                SunClock clock = SunRunner.Clock;
                if (clock == null) return;
                act(clock);
                Player.Active.Save();
            }, 17f);
            ((RectTransform)b.transform).Anchors(new Vector2((float)i / buttons.Length, 0f), new Vector2((float)(i + 1) / buttons.Length, 1f), new Vector2(4f, 2f), new Vector2(-4f, -2f));
        }
        r.Add(() => { if (hint != null) hint.text = note(); });
    }
}
