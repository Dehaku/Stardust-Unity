using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A button that swells a little under the pointer, sinks when pressed and springs back (Juice.Rest). Every Ui.Button has one, and the tools bar's.</summary>
public sealed class JuiceButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    /// <summary>How far its edges move, in canvas units, so a wide button doesn't leap and a small one still answers.</summary>
    const float Grow = 7f, Sink = 6f, MostGrow = 0.06f, MostSink = 0.08f;

    Selectable button;
    bool over, down;

    void Awake() => TryGetComponent(out button);

    public void OnPointerEnter(PointerEventData e) { over = true; Settle(); }
    public void OnPointerExit(PointerEventData e) { over = down = false; Settle(); }
    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { down = true; Settle(); } }
    public void OnPointerUp(PointerEventData e) { down = false; Settle(); }

    void OnDisable() => over = down = false; // JuiceRig lets go of what is hidden

    void Settle()
    {
        bool usable = button == null || button.IsInteractable();
        float width = Mathf.Max(24f, ((RectTransform)transform).rect.width);
        float scale = !usable ? 1f : down ? 1f - Mathf.Min(MostSink, Sink / width) : over ? 1f + Mathf.Min(MostGrow, Grow / width) : 1f;
        Juice.Rest(transform, scale);
    }
}
