using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Save now and Export save, at the top of Settings > General (the user, 2026-12-24: something to click before stopping for the night). They show only in a game.
/// </summary>
public sealed partial class SettingsMenu
{
    const float SavedSeconds = 2.5f;
    RectTransform savedNote;
    TMP_Text savedText;
    CanvasGroup savedGroup;
    float savedUntil;

    static bool CanSave => Player.Active != null && FleetManager.Active != null && FleetManager.Active.Started;

    void SaveRows(RectTransform list, List<Action> r)
    {
        Func<bool> inGame = () => CanSave;
        ButtonRow(list, r, "Save now", "Writes your whole game to its save.", () => "Save now", SaveNow, inGame);
        ButtonRow(list, r, "Export save", "Saves, then gives you a copy of this game as a file.", () => "Export save", ExportNow, inGame);
    }

    void SaveNow()
    {
        bool saved = Autosaver.SaveGameNow();
        ShowSaved(saved ? "Game Saved!" : "Couldn't save everything", saved);
    }

    void ExportNow()
    {
        if (!Autosaver.SaveGameNow()) { ShowSaved("Couldn't save everything, so nothing was exported", false); return; }
        SaveTransfer.Export(Profiles.CurrentId, (text, ok) => { if (this != null) ShowSaved(text, ok); });
    }

    /// <summary>A small popup in the middle of the window that fades by itself.</summary>
    void ShowSaved(string text, bool good)
    {
        if (savedNote == null)
        {
            savedNote = Ui.Node("Saved note", panel);
            savedNote.anchorMin = savedNote.anchorMax = savedNote.pivot = new Vector2(0.5f, 0.5f);
            Ui.Frame(savedNote, new Color(0.02f, 0.035f, 0.055f, 1f), Ui.Accent, false, 0.5f);
            savedText = Ui.Label(savedNote, "", 24f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.Midline);
            savedText.rectTransform.Stretch();
            savedGroup = savedNote.gameObject.AddComponent<CanvasGroup>();
            savedGroup.blocksRaycasts = false;
        }
        savedText.text = text;
        savedText.color = good ? Ui.Good : Ui.Bad;
        savedNote.sizeDelta = new Vector2(Mathf.Min(900f, savedText.GetPreferredValues(text).x + 60f), 64f);
        savedNote.gameObject.SetActive(true);
        savedNote.SetAsLastSibling();
        savedGroup.alpha = 1f;
        savedUntil = Time.unscaledTime + (text.Length > 30 ? 2f * SavedSeconds : SavedSeconds);
    }

    void TickSaved()
    {
        if (savedNote == null || !savedNote.gameObject.activeSelf) return;
        float left = savedUntil - Time.unscaledTime;
        if (left <= 0f || !open) savedNote.gameObject.SetActive(false);
        else savedGroup.alpha = Mathf.Clamp01(left / 0.5f);
    }
}
