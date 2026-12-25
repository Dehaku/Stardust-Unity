using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

// What each page of the settings menu holds. What a setting does is in GameSettings (its KAMGAM connection); this lists them with a range and a note.
// Left out because nothing here would use them: music and effects volumes (no mixer groups or separate buses), and in a web build VSync, the frame cap and the window mode (the browser's).
public sealed partial class SettingsMenu
{
    static string Whole(float v) => SettingsMath.Percent(v);

    void BuildGraphics(RectTransform list, List<Action> r)
    {
        bool web = GameSettings.Web;
        Header(list, "PICTURE");
        if (QualitySettings.names.Length > 1)
            OptionRow(list, r, "Quality level", "A set of graphics defaults; changing it re-reads the settings below.", GameSettings.Quality);
        SliderRow(list, r, "Render scale", web ? "Lower is faster, sharper is slower." : "Below 100% is faster; above it is sharper but slower.", GameSettings.RenderScale,
                  SettingsMath.RenderScaleMin, SettingsMath.RenderScaleMax(web), SettingsMath.RenderScaleStep, Whole);
        OptionRow(list, r, "Anti-aliasing", "Smooths the edges of ships and parts (MSAA). Costs speed.", GameSettings.Msaa);
        Header(list, "SHADOWS");
        SwitchRow(list, r, "Shadows", "Off is faster.", GameSettings.Shadows);
        OptionRow(list, r, "Shadow distance", "How far from the camera things cast shadows.", GameSettings.ShadowDistance, () => GameSettings.Shadows == null || GameSettings.Shadows.GetValue());
        SwitchRow(list, r, "Fine shadows", web ? "Small shadows between beams and pipes. Costs speed." : "Softer edges, and small shadows between beams and pipes.", GameSettings.FineShadows,
                  () => GameSettings.Shadows == null || GameSettings.Shadows.GetValue());
        Header(list, "EFFECTS");
        SliderSwitchRow(list, r, "Glow", "Suns, engines and beams glow, with richer colour.", GameSettings.GlowStrength, GameSettings.Glow,
                        SettingsMath.GlowMin, SettingsMath.GlowMax, SettingsMath.GlowStep, Whole);
        SwitchRow(list, r, "Bounced light", web ? "Lit surfaces light what is near them. Costs the most speed." : "Lit surfaces light what is near them. Costs speed.", GameSettings.BouncedLight);
        Header(list, "GAME FEEL");
        SliderRow(list, r, "Bounces and bursts", "Springy buttons and windows, screen glows, sparks and confetti.", GameSettings.GameFeel, 0f, 1.5f, 0.05f, Whole);
        SliderRow(list, r, "Camera shake", "How hard hits, blasts, shots and jumps move the view. 0% keeps it still.", GameSettings.CameraShakes, 0f, 1.5f, 0.05f, Whole);
        SwitchRow(list, r, "Screen flashes", "The whole screen lights up for a moment: lightning, blasts, jumps and solar flares.", GameSettings.ScreenFlashes);
        Header(list, "ROCK AND ICE");
        SwitchRow(list, r, "Rock surface detail", "Grain, cracks and pits on asteroids and moons.", GameSettings.BodyBumps);
        SwitchRow(list, r, "Rock colour variation", "Weathered patches that break up repeating textures.", GameSettings.BodyMacro);
        SwitchRow(list, r, "Crevice shading", "Darkens dents, cracks and mining holes.", GameSettings.BodyCavity);
        SwitchRow(list, r, "Space lighting", "A soft rim from the sky and fill light from nearby gas giants.", GameSettings.BodySpaceLight);
        SwitchRow(list, r, "Ore glints", "Metal veins glint and rare matter glows faintly.", GameSettings.BodyGlints);
        SwitchRow(list, r, "Ice sheen", "A cool sheen on ice at grazing angles.", GameSettings.BodyIceSheen);
        SwitchRow(list, r, "Fresh cuts", "Cut rock shows clean, bright matter; untouched rock is weathered.", GameSettings.BodyFreshCuts);
        Header(list, web ? "WINDOW" : "DISPLAY");
        if (web)
        {
            ButtonRow(list, r, "Full screen", "The browser leaves it with Esc (hold it in a browser that lets the game take the key).",
                      () => Screen.fullScreen ? "Leave full screen" : "Enter full screen", () => Screen.fullScreen = !Screen.fullScreen);
        }
        else
        {
            SwitchRow(list, r, "Full screen", null, GameSettings.FullScreen);
            SwitchRow(list, r, "VSync", "Matches the screen's refresh; stops tearing.", GameSettings.VSync);
            OptionRow(list, r, "Frame-rate cap", "Without VSync, the most frames a second.", GameSettings.FrameCap);
        }
    }

    static FirstHour CurrentFirstHour => Player.Active != null && Player.Active.State != null ? Player.Active.State.FirstHour : null;

    /// <summary>The First Hour's two controls: a switch for its goals on the HUD and a button that skips the current goal. They show only in a game that has a First Hour.</summary>
    static void FirstHourRows(RectTransform list, List<Action> r)
    {
        Func<bool> has = () => CurrentFirstHour != null;
        RectTransform row = MakeRow(list, "First Hour goals", "Shows the current goal on the HUD. Off hides it; the goals still count.", out RectTransform area);
        Toggle t = Ui.Switch(area, CurrentFirstHour == null || !CurrentFirstHour.Hidden, v =>
        {
            FirstHour fh = CurrentFirstHour;
            if (fh == null) return;
            fh.Hidden = !v;
            Player.Active.Save();
        });
        var rt = (RectTransform)t.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(44f, 22f);
        rt.anchoredPosition = Vector2.zero;
        r.Add(() => { ShowIf(row, has); FirstHour fh = CurrentFirstHour; if (fh != null) Ui.SetSwitch(t, !fh.Hidden); });

        RectTransform skipRow = MakeRow(list, "Skip goal", "Moves on to the next First Hour goal without its reward.", out RectTransform skipArea);
        Button b = Ui.Button(skipArea, "Skip goal", UiButton.Normal, () =>
        {
            FirstHour fh = CurrentFirstHour;
            if (fh == null || fh.Done) return;
            fh.Skip();
            Player.Active.Save();
        }, 18f);
        var br = (RectTransform)b.transform;
        br.anchorMin = br.anchorMax = new Vector2(1f, 0.5f);
        br.pivot = new Vector2(1f, 0.5f);
        br.sizeDelta = new Vector2(260f, 38f);
        br.anchoredPosition = Vector2.zero;
        r.Add(() => { ShowIf(skipRow, () => CurrentFirstHour != null && !CurrentFirstHour.Done); });
    }

    void BuildGeneral(RectTransform list, List<Action> r)
    {
        Header(list, "SAVES");
        SaveRows(list, r);
        SliderSwitchRow(list, r, "Autosave every", "The last 5 are under Continue. F5 makes a quicksave.", GameSettings.AutosaveEvery, GameSettings.Autosave,
                        Autosaver.MinMinutes, 30f, 1f, v => Mathf.RoundToInt(v) + " min");
        Header(list, "INTERFACE");
        SwitchRow(list, r, "HUD bar at the bottom", "Credits, hold, power, fuel, heat and speed in one bar: on puts it along the bottom of the screen, off along the top.", GameSettings.HudBottom);
        FirstHourRows(list, r);
        Header(list, "SHIPS");
        SwitchRow(list, r, "Original part models", "Ship parts and the Celestial Engine's buildings keep their oldest, simplest look. Changes at once.", GameSettings.OriginalParts);
        Header(list, "MUSIC");
        SliderRow(list, r, "Music every", "How often a music track plays in a game, in minutes (the ambient beds always play).", GameSettings.MusicEvery,
                  2f, 30f, 1f, v => Mathf.RoundToInt(v) + " min");
        SunRows(list, r);
        Header(list, "MEMORY");
        SwitchRow(list, r, "Collect garbage early", "Web version: frees unused memory now and then at a calm moment (a short pause), so the game doesn't run out of memory in a long session.", GameSettings.PacedGc);
    }

    void BuildAudio(RectTransform list, List<Action> r)
    {
        Header(list, "VOLUME");
        SliderRow(list, r, "Master volume", "Everything you hear: the engines, tools, the interface.", GameSettings.MasterVolume,
                  SettingsMath.VolumeMin, SettingsMath.VolumeMax, SettingsMath.VolumeStep, v => SettingsMath.Percent(v, true));
        SliderRow(list, r, "Ambience volume", "The quiet background beds that always play, fading into each other.", GameSettings.AmbienceVolume,
                  0f, 1f, 0.01f, Whole);
        SliderRow(list, r, "Music volume", "The music that plays now and then.", GameSettings.MusicVolume,
                  0f, 1f, 0.01f, Whole);
        Header(list, "AUDIO HISTORY");
        RectTransform box = Ui.Row(list, 60f, RowFill, RowEdge);
        TMP_Text status = Ui.Label(box, "", 17f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.TopLeft);
        status.rectTransform.Stretch(18f, 8f, 18f, 8f);
        TMP_Text log = Ui.Label(box, "", 15f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.TopLeft);
        log.rectTransform.Stretch(18f, 62f, 18f, 8f);
        r.Add(() =>
        {
            string ambient = BackgroundAudio.NowPlayingAmbient != null
                ? "Ambient: " + BackgroundAudio.NowPlayingAmbient + " \u00b7 " + BackgroundAudio.NowPlayingAmbientPack
                : BackgroundAudio.Running ? "Ambient: starting" : "Ambient: plays while you are in a game";
            string music;
            if (BackgroundAudio.NowPlayingMusic != null) music = "Music: " + BackgroundAudio.NowPlayingMusic + " \u00b7 " + BackgroundAudio.NowPlayingMusicPack;
            else if (BackgroundAudio.Running)
            {
                int left = Mathf.CeilToInt(BackgroundAudio.MusicIn);
                music = "Music: next in " + (left / 60) + ":" + (left % 60).ToString("00");
            }
            else music = "Music: plays while you are in a game";
            status.text = ambient + "\n" + music;
            var sb = new System.Text.StringBuilder();
            IReadOnlyList<BackgroundEntry> h = BackgroundAudio.History;
            if (h.Count == 0) sb.Append("Nothing has played yet");
            for (int i = 0; i < h.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(h[i].Started.ToString("HH:mm")).Append("  ").Append(h[i].Kind == BackgroundKind.Music ? "Music  " : "Ambient  ")
                  .Append(h[i].Title).Append(" \u00b7 ").Append(h[i].Pack).Append(" (").Append(h[i].File).Append(')');
            }
            log.text = sb.ToString();
            box.Height(68f + 22f * Mathf.Max(1, h.Count));
        });
    }

    void BuildControls(RectTransform list, List<Action> r)
    {
        Header(list, "MOUSE");
        SliderRow(list, r, "Steering", "How fast the ship turns with the mouse (hold the look button).", GameSettings.Steer,
                  SettingsMath.SensitivityMin, SettingsMath.SensitivityMax, SettingsMath.SensitivityStep, Whole);
        SliderRow(list, r, "Chase camera", "How fast the camera looks around the ship.", GameSettings.Orbit,
                  SettingsMath.SensitivityMin, SettingsMath.SensitivityMax, SettingsMath.SensitivityStep, Whole);
        SliderRow(list, r, "Map camera", "How fast the region map turns when dragged.", GameSettings.MapOrbit,
                  SettingsMath.SensitivityMin, SettingsMath.SensitivityMax, SettingsMath.SensitivityStep, Whole);
        SwitchRow(list, r, "Invert mouse Y", "Mouse up looks down, for the ship, the camera and the map.", GameSettings.InvertY);

        if (KeyBindings.Rows.Count == 0)
        {
            Header(list, "KEYS");
            Ui.Note(list, "Key rebinding is unavailable: the settings provider (Resources/Settings/StardustSettings) names no Input Actions asset.");
            return;
        }
        foreach (string map in KeyBindings.Maps)
        {
            Header(list, KeyBindings.MapTitle(map).ToUpperInvariant() + " KEYS");
            foreach (KeyRow key in KeyBindings.Rows)
                if (key.Map == map) KeyRowUi(list, r, key);
        }
    }
}
