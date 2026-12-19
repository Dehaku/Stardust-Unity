using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>The slider of the UI kit (the settings menu's): a track, a fill and a knob in the same look as the switches and bars.</summary>
public static partial class Ui
{
    /// <summary>
    /// A horizontal slider, 28 tall by whatever width you give it (place it with the rect helpers). Drag or click anywhere on it; Changed gets each new value
    /// (on its Step, between Min and Max). SetWithoutNotify shows a value the game changed, and leaves it alone while it is being dragged.
    /// </summary>
    public static SliderControl Slider(Transform parent, float min, float max, float step, float value, Action<float> changed)
    {
        RectTransform root = Node("Slider", parent);
        Flat(root, new Color(0f, 0f, 0f, 0f), true); // takes the pointer
        UiSkin s = UiSkin.Active;
        RectTransform track = Node("Track", root);
        track.anchorMin = new Vector2(0f, 0.5f); track.anchorMax = new Vector2(1f, 0.5f);
        track.offsetMin = new Vector2(10f, -4f); track.offsetMax = new Vector2(-10f, 4f); // the knob's radius in from each end
        Image back = Image(track, Track, s != null ? s.pillFill : null, false, 0.2f);
        RectTransform fillRect = Node("Fill", track);
        fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = new Vector2(0f, 1f); fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
        Image fill = Image(fillRect, new Color(Accent.r, Accent.g, Accent.b, 0.7f), s != null ? s.pillFill : null, false, 0.2f);
        RectTransform knob = Node("Knob", track);
        knob.anchorMin = knob.anchorMax = new Vector2(0f, 0.5f);
        knob.pivot = new Vector2(0.5f, 0.5f);
        knob.sizeDelta = new Vector2(20f, 20f);
        Image k = Image(knob, Color.white, s != null ? s.circle : null, false);
        k.type = UnityEngine.UI.Image.Type.Simple;
        var c = root.gameObject.AddComponent<SliderControl>();
        c.track = track; c.fill = fillRect; c.knob = knob; c.knobImage = k; c.back = back; c.fillImage = fill;
        c.min = min; c.max = Mathf.Max(max, min + 0.0001f); c.step = step; c.changed = changed;
        c.value = SettingsMath.Snap(value, c.min, c.max, step);
        c.Show();
        return c;
    }

    /// <summary>The behaviour of a Slider.</summary>
    public sealed class SliderControl : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        internal RectTransform track, fill, knob;
        internal Image back, fillImage, knobImage;
        internal float min, max, step, value;
        internal Action<float> changed;

        /// <summary>The player is holding the knob.</summary>
        public bool Dragging { get; private set; }
        public float Value => value;

        /// <summary>Shows a value without telling anyone (not while the knob is held).</summary>
        public void SetWithoutNotify(float v)
        {
            if (Dragging) return;
            v = SettingsMath.Snap(v, min, max, step);
            if (Mathf.Approximately(v, value)) return;
            value = v;
            Show();
        }

        /// <summary>Changes the range (the value is kept inside it).</summary>
        public void SetRange(float newMin, float newMax)
        {
            min = newMin; max = Mathf.Max(newMax, newMin + 0.0001f);
            value = SettingsMath.Snap(value, min, max, step);
            Show();
        }

        internal void Show()
        {
            float t = Mathf.InverseLerp(min, max, value);
            fill.anchorMax = new Vector2(t, 1f);
            knob.anchorMin = knob.anchorMax = new Vector2(t, 0.5f);
            knob.anchoredPosition = Vector2.zero;
        }

        void Pick(PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out Vector2 local)) return;
            float t = Mathf.InverseLerp(track.rect.xMin, track.rect.xMax, local.x);
            float v = SettingsMath.Snap(Mathf.Lerp(min, max, t), min, max, step);
            if (Mathf.Approximately(v, value)) return;
            value = v;
            Show();
            changed?.Invoke(v);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            Dragging = true;
            Pick(e);
        }

        public void OnDrag(PointerEventData e) { if (Dragging) Pick(e); }

        public void OnPointerUp(PointerEventData e)
        {
            if (!Dragging) return;
            Dragging = false;
            UiSkin.Click();
        }

        void OnDisable() => Dragging = false;
    }
}
