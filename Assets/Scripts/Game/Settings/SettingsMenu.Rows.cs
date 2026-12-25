using System;
using System.Collections.Generic;
using Kamgam.SettingsGenerator;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The row builders of the settings menu: each makes one row (a label with a note, and a control on the right) in a page's list, and adds an action to the page's
// refreshers that shows the setting as it is now (the game, a reset or another setting may have changed it) without telling the setting.
public sealed partial class SettingsMenu
{
    static readonly Color RowFill = new Color(0.045f, 0.08f, 0.11f, 0.95f);
    static readonly Color RowEdge = new Color(1f, 1f, 1f, 0.05f);

    /// <summary>A row's frame and its label (with Hint under it, when there is one); the control goes in the rect it returns through Area.</summary>
    static RectTransform MakeRow(RectTransform list, string label, string hint, out RectTransform area, float height = 60f)
    {
        RectTransform row = Ui.Row(list, hint != null ? height : Mathf.Min(height, 52f), RowFill, RowEdge);
        TMP_Text text = Ui.Label(row, label, 19f, Ui.Text, UiWeight.SemiBold);
        if (hint != null)
        {
            text.rectTransform.Anchors(new Vector2(0f, 0.5f), new Vector2(0.46f, 1f), new Vector2(18f, 0f), new Vector2(0f, -5f));
            text.alignment = TextAlignmentOptions.BottomLeft;
            TMP_Text note = Ui.Label(row, hint, 14f, Ui.Dim, UiWeight.Medium, TextAlignmentOptions.TopLeft);
            note.rectTransform.Anchors(new Vector2(0f, 0f), new Vector2(0.46f, 0.5f), new Vector2(18f, 5f), new Vector2(0f, 0f));
        }
        else text.rectTransform.Anchors(new Vector2(0f, 0f), new Vector2(0.46f, 1f), new Vector2(18f, 0f), Vector2.zero);
        area = Ui.Node("Control", row).Anchors(new Vector2(0.48f, 0f), new Vector2(1f, 1f), new Vector2(0f, 7f), new Vector2(-18f, -7f));
        return row;
    }

    static void ShowIf(RectTransform row, Func<bool> visible)
    {
        if (visible != null && row.gameObject.activeSelf != visible()) row.gameObject.SetActive(visible());
    }

    /// <summary>A section's title between rows.</summary>
    static void Header(RectTransform list, string text)
    {
        RectTransform row = Ui.Row(list, 44f, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f));
        TMP_Text t = Ui.Label(row, text, 17f, Ui.Accent, UiWeight.Bold, TextAlignmentOptions.BottomLeft);
        t.characterSpacing = 6f;
        t.rectTransform.Stretch(8f, 6f, 0f, 6f);
    }

    static void SliderRow(RectTransform list, List<Action> refresh, string label, string hint, SettingFloat s, float min, float max, float step,
                          Func<float, string> format, Func<bool> visible = null)
    {
        if (s == null) return;
        RectTransform row = MakeRow(list, label, hint, out RectTransform area);
        Ui.SliderControl slider = Ui.Slider(area, min, max, step, s.GetValue(), v => s.SetValue(v));
        slider.GetComponent<RectTransform>().Anchors(new Vector2(0f, 0f), new Vector2(0.8f, 1f));
        TMP_Text value = Ui.Label(area, format(s.GetValue()), 19f, Ui.Accent, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        value.rectTransform.Anchors(new Vector2(0.82f, 0f), new Vector2(1f, 1f));
        refresh.Add(() =>
        {
            ShowIf(row, visible);
            slider.SetWithoutNotify(s.GetValue());
            value.text = format(slider.Dragging ? slider.Value : s.GetValue());
        });
        // The text follows the knob while it is dragged, between refreshes.
        slider.GetComponent<RectTransform>().gameObject.AddComponent<SliderText>().Init(slider, value, format);
    }

    /// <summary>A slider with a switch at the end of the line that turns the whole thing off (the slider then greys out).</summary>
    static void SliderSwitchRow(RectTransform list, List<Action> refresh, string label, string hint, SettingFloat s, SettingBool on, float min, float max, float step,
                                Func<float, string> format)
    {
        if (s == null || on == null) return;
        MakeRow(list, label, hint, out RectTransform area);
        RectTransform left = Ui.Node("Amount", area).Anchors(new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-62f, 0f));
        var dim = left.gameObject.AddComponent<CanvasGroup>();
        Ui.SliderControl slider = Ui.Slider(left, min, max, step, s.GetValue(), v => s.SetValue(v));
        slider.GetComponent<RectTransform>().Anchors(new Vector2(0f, 0f), new Vector2(0.78f, 1f));
        TMP_Text value = Ui.Label(left, format(s.GetValue()), 19f, Ui.Accent, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        value.rectTransform.Anchors(new Vector2(0.8f, 0f), new Vector2(1f, 1f));
        Toggle t = Ui.Switch(area, on.GetValue(), v => on.SetValue(v));
        var rt = (RectTransform)t.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(44f, 22f);
        rt.anchoredPosition = Vector2.zero;
        refresh.Add(() =>
        {
            Ui.SetSwitch(t, on.GetValue());
            dim.alpha = on.GetValue() ? 1f : 0.35f;
            dim.interactable = dim.blocksRaycasts = on.GetValue();
            slider.SetWithoutNotify(s.GetValue());
            value.text = on.GetValue() ? format(slider.Dragging ? slider.Value : s.GetValue()) : "Off";
        });
        slider.GetComponent<RectTransform>().gameObject.AddComponent<SliderText>().Init(slider, value, format);
    }

    /// <summary>Keeps a slider's number in step with its knob every frame (the page refreshes only a few times a second).</summary>
    sealed class SliderText : MonoBehaviour
    {
        Ui.SliderControl slider; TMP_Text text; Func<float, string> format; float shown = float.NaN;
        public void Init(Ui.SliderControl s, TMP_Text t, Func<float, string> f) { slider = s; text = t; format = f; }
        void Update()
        {
            if (slider == null || !slider.Dragging || Mathf.Approximately(shown, slider.Value)) return;
            shown = slider.Value;
            text.text = format(shown);
        }
    }

    static void SwitchRow(RectTransform list, List<Action> refresh, string label, string hint, SettingBool s, Func<bool> visible = null)
    {
        if (s == null) return;
        RectTransform row = MakeRow(list, label, hint, out RectTransform area);
        Toggle t = Ui.Switch(area, s.GetValue(), v => s.SetValue(v));
        var rt = (RectTransform)t.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(44f, 22f);
        rt.anchoredPosition = Vector2.zero;
        refresh.Add(() => { ShowIf(row, visible); Ui.SetSwitch(t, s.GetValue()); });
    }

    /// <summary>Up to four choices as joined chips; more as a stepper with arrows.</summary>
    static void OptionRow(RectTransform list, List<Action> refresh, string label, string hint, SettingOption s, Func<bool> visible = null)
    {
        if (s == null) return;
        List<string> labels = s.GetOptionLabels() ?? new List<string>();
        if (labels.Count == 0) return;
        RectTransform row = MakeRow(list, label, hint, out RectTransform area);
        Action show;
        if (labels.Count <= 4)
        {
            RectTransform seg = Ui.Node("Options", area);
            Ui.Frame(seg, Ui.FieldColor, Ui.FieldEdge, false, 0.6f);
            var buttons = new Button[labels.Count];
            for (int i = 0; i < labels.Count; i++)
            {
                int index = i;
                buttons[i] = Ui.Button(seg, labels[i], UiButton.Ghost, () => s.SetValue(index), 16f);
                ((RectTransform)buttons[i].transform).Anchors(new Vector2((float)i / labels.Count, 0f), new Vector2((float)(i + 1) / labels.Count, 1f),
                                                              new Vector2(2f, 2f), new Vector2(-2f, -2f));
            }
            show = () =>
            {
                for (int i = 0; i < buttons.Length; i++) Ui.Style(buttons[i], i == s.GetValue() ? UiButton.ChipOn : UiButton.Ghost);
            };
        }
        else
        {
            RectTransform seg = Ui.Node("Stepper", area);
            Ui.Frame(seg, Ui.FieldColor, Ui.FieldEdge, false, 0.6f);
            Button left = Ui.Button(seg, "<", UiButton.Ghost, () => s.SetValue(Mathf.Max(0, s.GetValue() - 1)), 20f);
            Button right = Ui.Button(seg, ">", UiButton.Ghost, () => s.SetValue(Mathf.Min(labels.Count - 1, s.GetValue() + 1)), 20f);
            ((RectTransform)left.transform).Anchors(new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(2f, 2f), new Vector2(48f, -2f));
            ((RectTransform)right.transform).Anchors(new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-48f, 2f), new Vector2(-2f, -2f));
            TMP_Text value = Ui.Label(seg, "", 19f, Ui.Text, UiWeight.SemiBold, TextAlignmentOptions.Midline);
            value.rectTransform.Stretch(52f, 0f, 52f, 0f);
            show = () =>
            {
                int v = Mathf.Clamp(s.GetValue(), 0, labels.Count - 1);
                value.text = labels[v];
                left.interactable = v > 0;
                right.interactable = v < labels.Count - 1;
            };
        }
        refresh.Add(() => { ShowIf(row, visible); show(); });
    }

    /// <summary>A button that does something (the web build's full screen) with a label that follows the game.</summary>
    static void ButtonRow(RectTransform list, List<Action> refresh, string label, string hint, Func<string> text, Action click, Func<bool> visible = null)
    {
        RectTransform row = MakeRow(list, label, hint, out RectTransform area);
        Button b = Ui.Button(area, text(), UiButton.Normal, click, 18f);
        var rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
        rt.pivot = new Vector2(1f, 0.5f);
        rt.sizeDelta = new Vector2(260f, 38f);
        rt.anchoredPosition = Vector2.zero;
        refresh.Add(() => { ShowIf(row, visible); Ui.LabelOf(b).text = text(); });
    }

    /// <summary>A key row: the key, a button to change it (click, then press a key), the default, and a warning when another action is on the same key.</summary>
    static void KeyRowUi(RectTransform list, List<Action> refresh, KeyRow key)
    {
        RectTransform row = MakeRow(list, key.Label, null, out RectTransform area);
        Button change = Ui.Button(area, key.Display, UiButton.Normal, () => KeyBindings.Begin(key), 18f);
        var cr = (RectTransform)change.transform;
        cr.Anchors(new Vector2(0f, 0f), new Vector2(0.4f, 1f));
        TMP_Text conflict = Ui.Label(area, "", 15f, Ui.Amber, UiWeight.Medium);
        conflict.rectTransform.Anchors(new Vector2(0.42f, 0f), new Vector2(0.8f, 1f));
        Button reset = Ui.Button(area, "Default", UiButton.Ghost, () => { key.ResetToDefault(); KeyBindings.Sync(); }, 16f);
        ((RectTransform)reset.transform).Anchors(new Vector2(0.82f, 0f), new Vector2(1f, 1f));
        change.interactable = !key.Fixed;
        refresh.Add(() =>
        {
            bool waiting = KeyBindings.Capturing == key;
            Ui.LabelOf(change).text = waiting ? (key.ModifierIndex >= 0 ? key.Modifier + " + ... (Esc cancels)" : "Press a key... (Esc cancels)")
                                      : key.Fixed ? key.Display + " (fixed)" : key.Display;
            Ui.Style(change, waiting ? UiButton.Primary : UiButton.Normal);
            List<KeyRow> same = KeyBindings.ConflictsOf(key);
            conflict.text = same.Count == 0 ? "" : "Also: " + string.Join(", ", same.ConvertAll(r => r.Label));
            reset.gameObject.SetActive(!key.IsDefault);
        });
    }
}
