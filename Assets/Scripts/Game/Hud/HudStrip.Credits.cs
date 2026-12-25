using TMPro;
using UnityEngine;

/// <summary>The strip's credits: the number rolls to its new value, bounces, and what came in or went out floats off it.</summary>
public sealed partial class HudStrip
{
    const float RollSeconds = 0.7f, FloatSeconds = 1.4f, FloatRise = 46f;
    const int Floats = 4;

    struct Floater { public RectTransform Pill; public CanvasGroup Group; public TMP_Text Text; public float Age; }
    readonly Floater[] floaters = new Floater[Floats];
    int nextFloater;

    PlayerState creditsOf;
    int creditsTo;
    long creditsWritten = long.MinValue;
    double creditsFrom, creditsShown;
    float creditsAge = RollSeconds;
    string creditsHex;

    /// <summary>What the player has. The first look at a game's credits just shows them.</summary>
    public void SetCredits(int credits, PlayerState owner, Color accent)
    {
        creditsHex ??= ColorUtility.ToHtmlStringRGB(accent);
        if (creditsOf != owner)
        {
            creditsOf = owner;
            creditsTo = credits;
            creditsShown = creditsFrom = credits;
            creditsAge = RollSeconds;
            WriteCredits();
            return;
        }
        if (credits == creditsTo) return;
        int change = credits - creditsTo;
        creditsFrom = creditsShown;
        creditsTo = credits;
        creditsAge = Juice.Bounce > 0f ? 0f : RollSeconds;
        if (creditsAge > 0f) { creditsShown = credits; WriteCredits(); return; }
        Juice.Punch(Credits.transform, change > 0 ? 0.22f : -0.12f);
        FloatOff(change);
    }

    void TickCredits()
    {
        if (creditsAge < RollSeconds)
        {
            creditsAge += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(creditsAge / RollSeconds);
            creditsShown = t >= 1f ? creditsTo : creditsFrom + (creditsTo - creditsFrom) * (1f - Mathf.Pow(1f - t, 3f));
            WriteCredits();
        }
        for (int i = 0; i < Floats; i++)
        {
            RectTransform pill = floaters[i].Pill;
            if (pill == null || !pill.gameObject.activeSelf) continue;
            float t = floaters[i].Age += Time.unscaledDeltaTime / FloatSeconds;
            if (t >= 1f) { pill.gameObject.SetActive(false); continue; }
            float rise = (1f - (1f - t) * (1f - t)) * FloatRise + BarHeight + 6f;
            pill.anchoredPosition = new Vector2(10f, placedAtBottom ? rise : -rise);
            floaters[i].Group.alpha = Mathf.Clamp01((1f - t) * 3f);
        }
    }

    void WriteCredits()
    {
        long now = (long)System.Math.Round(creditsShown);
        if (now == creditsWritten) return;
        creditsWritten = now;
        Credits.text = "<b>" + now.ToString("N0", Ui.Culture) + "</b> <size=70%><color=#" + creditsHex + ">CR</color></size>";
    }

    void FloatOff(int change)
    {
        ref Floater f = ref floaters[nextFloater];
        nextFloater = (nextFloater + 1) % Floats;
        if (f.Pill == null)
        {
            // On a dark plate: it passes over the goals, and two lines of text through each other can't be read.
            f.Pill = Ui.Node("Credits change", canvas.transform);
            f.Group = f.Pill.gameObject.AddComponent<CanvasGroup>();
            f.Group.blocksRaycasts = f.Group.interactable = false;
            Ui.Frame(f.Pill, new Color(0.03f, 0.055f, 0.075f, 0.96f), Ui.CardEdge);
            f.Text = Ui.Label(f.Pill, "", 22f, Ui.Good, UiWeight.Bold, TextAlignmentOptions.Midline);
            f.Text.overflowMode = TextOverflowModes.Overflow;
        }
        f.Pill.anchorMin = f.Pill.anchorMax = f.Pill.pivot = new Vector2(0f, placedAtBottom ? 0f : 1f);
        f.Pill.SetAsLastSibling();
        f.Age = 0f;
        f.Text.color = change > 0 ? Ui.Good : Ui.Amber;
        f.Text.text = (change > 0 ? "+" : "") + change.ToString("N0", Ui.Culture);
        f.Pill.sizeDelta = new Vector2(f.Text.GetPreferredValues().x + 24f, 34f);
        f.Pill.gameObject.SetActive(true);
        Juice.PopIn(f.Pill, 0.6f);
    }
}
