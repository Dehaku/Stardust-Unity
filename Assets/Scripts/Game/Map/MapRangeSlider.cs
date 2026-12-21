using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A two-knob (min and max) slider in the look of the UI kit's slider, for the map's mass filter. Dragging moves whichever knob is nearer.</summary>
public sealed class MapRangeSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    RectTransform track, fill, knobLo, knobHi;
    float min, max, step, lo, hi;
    int held; // 0 none, 1 low knob, 2 high knob
    Action<float, float> changed;

    public bool Dragging => held != 0;
    public float Low => lo;
    public float High => hi;

    /// <summary>Builds a slider 28 tall in Parent (place the returned slider's rect with the Ui helpers).</summary>
    public static MapRangeSlider Create(Transform parent, float min, float max, float step, float low, float high, Action<float, float> changed)
    {
        RectTransform root = Ui.Node("Range slider", parent);
        Ui.Flat(root, new Color(0f, 0f, 0f, 0f), true);
        RectTransform track = Ui.Node("Track", root);
        track.anchorMin = new Vector2(0f, 0.5f); track.anchorMax = new Vector2(1f, 0.5f);
        track.offsetMin = new Vector2(10f, -4f); track.offsetMax = new Vector2(-10f, 4f);
        Ui.Flat(track, Ui.Track);
        RectTransform fill = Ui.Node("Fill", track);
        fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(1f, 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
        Ui.Flat(fill, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.7f));
        var s = root.gameObject.AddComponent<MapRangeSlider>();
        s.track = track; s.fill = fill;
        s.knobLo = Knob(track, "Low"); s.knobHi = Knob(track, "High");
        s.min = min; s.max = Mathf.Max(max, min + 0.0001f); s.step = step; s.changed = changed;
        s.lo = SettingsMath.Snap(low, s.min, s.max, step);
        s.hi = Mathf.Max(s.lo, SettingsMath.Snap(high, s.min, s.max, step));
        s.Show();
        return s;
    }

    static RectTransform Knob(RectTransform parent, string name)
    {
        RectTransform k = Ui.Node(name, parent);
        k.anchorMin = k.anchorMax = new Vector2(0f, 0.5f);
        k.pivot = new Vector2(0.5f, 0.5f);
        k.sizeDelta = new Vector2(16f, 20f);
        Ui.Flat(k, Color.white);
        return k;
    }

    /// <summary>Shows a range without telling anyone.</summary>
    public void SetWithoutNotify(float low, float high)
    {
        lo = SettingsMath.Snap(low, min, max, step);
        hi = Mathf.Max(lo, SettingsMath.Snap(high, min, max, step));
        Show();
    }

    void Show()
    {
        float a = Mathf.InverseLerp(min, max, lo), b = Mathf.InverseLerp(min, max, hi);
        fill.anchorMin = new Vector2(a, 0f);
        fill.anchorMax = new Vector2(b, 1f);
        knobLo.anchorMin = knobLo.anchorMax = new Vector2(a, 0.5f);
        knobHi.anchorMin = knobHi.anchorMax = new Vector2(b, 0.5f);
        knobLo.anchoredPosition = knobHi.anchoredPosition = Vector2.zero;
    }

    float ValueAt(PointerEventData e)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out Vector2 local)) return float.NaN;
        float t = Mathf.InverseLerp(track.rect.xMin, track.rect.xMax, local.x);
        return SettingsMath.Snap(Mathf.Lerp(min, max, t), min, max, step);
    }

    void Move(PointerEventData e)
    {
        float v = ValueAt(e);
        if (float.IsNaN(v)) return;
        float newLo = lo, newHi = hi;
        if (held == 1) newLo = Mathf.Min(v, hi);
        else newHi = Mathf.Max(v, lo);
        if (Mathf.Approximately(newLo, lo) && Mathf.Approximately(newHi, hi)) return;
        lo = newLo; hi = newHi;
        Show();
        changed?.Invoke(lo, hi);
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left) return;
        float v = ValueAt(e);
        if (float.IsNaN(v)) return;
        // The nearer knob; when both sit together, the one the pointer is on the outer side of.
        float dLo = Mathf.Abs(v - lo), dHi = Mathf.Abs(v - hi);
        held = dLo < dHi ? 1 : dHi < dLo ? 2 : (v <= lo ? 1 : 2);
        Move(e);
    }

    public void OnDrag(PointerEventData e) { if (held != 0) Move(e); }

    public void OnPointerUp(PointerEventData e)
    {
        if (held == 0) return;
        held = 0;
        UiSkin.Click();
    }

    void OnDisable() => held = 0;
}
