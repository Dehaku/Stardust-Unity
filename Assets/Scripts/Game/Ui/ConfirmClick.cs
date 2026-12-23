using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A button that needs a second click within 3 seconds: the first turns it to a "Sure?" line (wider if asked, hiding the label
/// beside it), the second acts. The owner calls Tick every frame while the button shows. For things that are easy to click by accident and matter
/// (selling everything, abandoning a job, deleting a design).</summary>
public sealed class ConfirmClick
{
    const float Seconds = 3f;
    readonly Button button;
    readonly string idle;
    readonly Action act;
    readonly Func<TMP_Text> beside;
    readonly float armedWidth;
    float until;
    float idleWidth;

    /// <summary>What the button says while it waits for the second click.</summary>
    public string SureText = "Sure?";

    /// <param name="beside">A label to hide while the button is wide (null: none).</param>
    /// <param name="armedWidth">The width while it asks; 0 keeps the button's own.</param>
    public ConfirmClick(Button button, string idle, Action act, Func<TMP_Text> beside = null, float armedWidth = 300f)
    {
        this.button = button; this.idle = idle; this.act = act; this.beside = beside; this.armedWidth = armedWidth;
    }

    /// <summary>A click: the first arms the button, a second inside the window acts.</summary>
    public void Click()
    {
        if (Armed) { Disarm(); act(); return; }
        Disarm(); // an old question that ran out unseen
        until = Time.unscaledTime + Seconds;
        var rt = (RectTransform)button.transform;
        idleWidth = rt.sizeDelta.x;
        if (armedWidth > 0f) rt.sizeDelta = new Vector2(armedWidth, rt.sizeDelta.y);
        Ui.LabelOf(button).text = SureText;
        TMP_Text other = beside?.Invoke();
        if (other != null) other.gameObject.SetActive(false);
    }

    /// <summary>Keeps the "Sure?" line up to date, and puts the button back when the time is up.</summary>
    public void Tick()
    {
        if (until <= 0f) return;
        if (Time.unscaledTime >= until || !button.interactable) { Disarm(); return; }
        Ui.LabelOf(button).text = SureText;
    }

    /// <summary>The first click is in and the button waits for the second.</summary>
    public bool Armed => until > 0f && Time.unscaledTime < until;

    /// <summary>Puts the button back (the time is up, or what it would act on has changed).</summary>
    public void Disarm()
    {
        if (until <= 0f) return;
        until = 0f;
        var rt = (RectTransform)button.transform;
        if (armedWidth > 0f) rt.sizeDelta = new Vector2(idleWidth > 0f ? idleWidth : 96f, rt.sizeDelta.y);
        Ui.LabelOf(button).text = idle;
        TMP_Text other = beside?.Invoke();
        if (other != null) other.gameObject.SetActive(true);
    }
}
