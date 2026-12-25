using TMPro;
using UnityEngine;

/// <summary>
/// The First Hour on the map: a banner with the goal and its hint (the HUD's own tracker is hidden under the map), and, while the goal is to visit the home
/// planet, the map opens on that planet with it selected, so Align is one press away.
/// </summary>
public sealed partial class MapScreen
{
    const float GoalWidth = 800f, GoalPad = 16f;

    RectTransform goalBox;
    TMP_Text goalTitle, goalHint;
    string goalTitleShown, goalHintShown;

    /// <summary>The banner, for the guiding's line to start from; null before the map was first opened.</summary>
    public static RectTransform GuideRect => Active != null ? Active.goalBox : null;

    void BuildGoal()
    {
        goalBox = Ui.Node("First Hour goal", uiRoot.transform).TopLeft(940f, 24f, GoalWidth, 90f);
        Ui.Frame(goalBox, new Color(0.03f, 0.055f, 0.08f, 0.96f), new Color(1f, 0.78f, 0.3f, 0.7f), false, 0.8f);
        WindowFrame.Movable(goalBox, "Map First Hour goal", 40f);
        goalTitle = Ui.Label(goalBox, "", 19f, Ui.Text, UiWeight.Bold);
        goalTitle.rectTransform.TopBand(GoalPad, GoalPad, 8f, 28f);
        goalHint = Ui.Para(goalBox, "", 17f, Ui.Text, UiWeight.Medium);
        goalHint.rectTransform.TopBand(GoalPad, GoalPad, 38f, 46f);
        goalBox.gameObject.SetActive(false);
    }

    void RefreshGoal()
    {
        bool on = FirstHourRunner.MapLines(out string title, out string hint);
        if (goalBox.gameObject.activeSelf != on) goalBox.gameObject.SetActive(on);
        if (!on || (title == goalTitleShown && hint == goalHintShown)) return;
        goalTitleShown = title; goalHintShown = hint;
        goalTitle.text = Ui.Colored("FIRST HOUR  ", Ui.HexAmber) + title;
        string text = FirstHourTracker.ExpandKeys(hint);
        goalHint.text = text;
        float tall = goalHint.GetPreferredValues(text, GoalWidth - 2f * GoalPad, 0f).y + 4f;
        goalHint.rectTransform.TopBand(GoalPad, GoalPad, 38f, tall);
        goalBox.sizeDelta = new Vector2(GoalWidth, 38f + tall + 10f);
    }

    /// <summary>The map has just opened: on what the goal is about, when that is a place to find on it.</summary>
    void ShowGoal()
    {
        goalTitleShown = goalHintShown = null;
        if (!FirstHourRunner.MapHome(out GeneratedAsteroid home)) return;
        checkSelection = false; // the selection is this one, not the one kept from the last time
        selected = asked = PickOfBody(home);
        cam.GlideTo(home.Position);
    }
}
