using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A name on a control, so the First Hour's guiding can find it and light it up (the keys are in FirstHourGuide). A window tags its own controls when
/// it makes them; nothing else knows or cares. Only controls that are switched on are listed.
/// </summary>
public sealed class GuideTag : MonoBehaviour
{
    static readonly List<GuideTag> all = new List<GuideTag>();

    string key;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    /// <summary>Names a control (again, when what it is for has changed).</summary>
    public static void Set(Component control, string key)
    {
        if (control == null) return;
        if (!control.TryGetComponent(out GuideTag tag)) tag = control.gameObject.AddComponent<GuideTag>();
        tag.key = key;
    }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    /// <summary>The first of these keys whose control can be seen and used now, or null. Null keys are skipped.</summary>
    public static RectTransform Find(string[] keys) => Find(keys, out _);

    /// <summary>The same, saying which of the keys it was.</summary>
    public static RectTransform Find(string[] keys, out string key)
    {
        key = null;
        if (keys == null) return null;
        foreach (string k in keys)
        {
            if (k == null) continue;
            for (int i = 0; i < all.Count; i++)
                if (all[i].key == k && all[i].Usable()) { key = k; return (RectTransform)all[i].transform; }
        }
        return null;
    }

    /// <summary>On screen, not scrolled out of its list, not hidden with its canvas, and not greyed out.</summary>
    bool Usable()
    {
        if (TryGetComponent(out Selectable s) && !s.IsInteractable()) return false;
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null || !canvas.enabled || !canvas.rootCanvas.enabled) return false;
        var rect = (RectTransform)transform;
        Vector2 at = Centre(rect);
        if (at.x < 0f || at.y < 0f || at.x > Screen.width || at.y > Screen.height) return false;
        RectMask2D mask = GetComponentInParent<RectMask2D>();
        return mask == null || RectTransformUtility.RectangleContainsScreenPoint(mask.rectTransform, at, null);
    }

    /// <summary>The middle of a control in screen pixels (every canvas of the game is an overlay).</summary>
    public static Vector2 Centre(RectTransform rect) => rect.TransformPoint(rect.rect.center);
}
