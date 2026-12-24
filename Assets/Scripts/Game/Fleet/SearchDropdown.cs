using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// A dropdown with a search box: a button showing the choice; clicking it opens a list with a search field on top that filters as you type
/// (SearchFilter in Stardust.Core). Click an entry to choose it, click anywhere else to close. Reusable: give it labels and a callback.
/// The list is a nested canvas drawn above everything, so a scrolling panel's mask never clips it.
/// </summary>
public class SearchDropdown : MonoBehaviour
{
    const int ShownOptions = 8;
    const float OptionHeight = 34f;

    Button button;
    TMP_Text caption;
    RectTransform popup, content;
    TMP_InputField search;
    readonly List<Button> options = new List<Button>();
    readonly List<TMP_Text> optionLabels = new List<TMP_Text>();
    IReadOnlyList<string> labels = new string[0];
    Action<int> picked;
    float width;

    public bool IsOpen => popup != null && popup.gameObject.activeSelf;

    static readonly List<SearchDropdown> all = new List<SearchDropdown>();
    /// <summary>Some dropdown's list is open (Escape closes it).</summary>
    public static bool AnyOpen
    {
        get
        {
            for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].IsOpen) return true;
            return false;
        }
    }
    /// <summary>The popup's screen rectangle while open (so the menu knows the pointer is over it).</summary>
    public RectTransform Popup => popup;

    /// <summary>Makes a dropdown button of this size under a parent (top-left anchored at the position).</summary>
    public static SearchDropdown Create(string name, Transform parent, Vector2 position, Vector2 size, bool openUp = false)
    {
        Button b = FleetUi.MakeButton(name, parent, "", position, size, out TMP_Text caption);
        var d = b.gameObject.AddComponent<SearchDropdown>();
        d.button = b; d.caption = caption; d.width = size.x;
        d.BuildPopup(size, openUp);
        all.RemoveAll(x => x == null); // those of windows built again since
        all.Add(d);
        b.onClick.AddListener(d.Toggle);
        return d;
    }

    void BuildPopup(Vector2 size, bool openUp)
    {
        float listHeight = ShownOptions * OptionHeight;
        float popupHeight = listHeight + 44f;
        // Open down (the usual), or up for a dropdown at the bottom of a panel: the popup's bottom edge sits just above the button.
        popup = FleetUi.At("Popup", transform, new Vector2(0f, openUp ? popupHeight + 2f : -size.y - 2f), new Vector2(Mathf.Max(size.x, 300f), popupHeight));
        FleetUi.Box(popup, new Color(0.05f, 0.09f, 0.13f, 0.98f), true);
        var canvas = popup.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 40;
        popup.gameObject.AddComponent<GraphicRaycaster>();
        search = FleetUi.MakeInput("Search", popup, new Vector2(4f, -4f), new Vector2(popup.sizeDelta.x - 8f, 36f), "Search...");
        Ui.Clearable(search);
        search.onValueChanged.AddListener(_ => Refill());

        RectTransform view = FleetUi.At("List", popup, new Vector2(4f, -44f), new Vector2(popup.sizeDelta.x - 8f, listHeight));
        FleetUi.Box(view, new Color(0f, 0f, 0f, 0.25f), true);
        view.gameObject.AddComponent<RectMask2D>();
        content = FleetUi.Rect("Content", view, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childControlWidth = true; layout.childControlHeight = false; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view; scroll.content = content; scroll.horizontal = false; scroll.scrollSensitivity = 30f;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        popup.gameObject.SetActive(false);
    }

    /// <summary>The choices, which one is chosen (-1: none, Placeholder shows), and what to do when one is picked (it gets the index into Labels).</summary>
    public void Set(IReadOnlyList<string> newLabels, int selected, Action<int> onPicked, string placeholder = "(none)")
    {
        labels = newLabels;
        picked = onPicked;
        caption.text = selected >= 0 && selected < labels.Count ? labels[selected] : placeholder;
        if (IsOpen) Refill();
    }

    void Toggle()
    {
        if (IsOpen) { Close(); return; }
        popup.gameObject.SetActive(true);
        // A nested canvas made while its window was hidden loses Override Sorting when it first wakes, and the list then draws under the
        // window's own text (the Scan tab's). Set it again each time it opens.
        if (popup.TryGetComponent(out Canvas canvas)) { canvas.overrideSorting = true; canvas.sortingOrder = 40; }
        search.SetTextWithoutNotify("");
        Refill();
        EventSystem.current?.SetSelectedGameObject(search.gameObject);
        search.ActivateInputField();
    }

    public void Close()
    {
        if (popup != null) popup.gameObject.SetActive(false);
    }

    void Refill()
    {
        List<int> shown = SearchFilter.Filter(labels, search.text);
        for (int i = options.Count; i < shown.Count; i++)
        {
            Button b = FleetUi.MakeButton("Option", content, "", Vector2.zero, new Vector2(100f, OptionHeight), out TMP_Text l);
            b.gameObject.AddComponent<LayoutElement>().preferredHeight = OptionHeight;
            int slot = i;
            b.onClick.AddListener(() => Pick(slot));
            options.Add(b); optionLabels.Add(l);
        }
        shownIndexes = shown;
        for (int i = 0; i < options.Count; i++)
        {
            bool on = i < shown.Count;
            options[i].gameObject.SetActive(on);
            if (on) optionLabels[i].text = labels[shown[i]];
        }
    }

    List<int> shownIndexes = new List<int>();

    void Pick(int slot)
    {
        if (slot < 0 || slot >= shownIndexes.Count) return;
        int index = shownIndexes[slot];
        Close();
        if (index >= 0 && index < labels.Count) caption.text = labels[index]; // the choice shows at once, whether or not the owner rebuilds it
        picked?.Invoke(index);
    }

    void Update()
    {
        if (!IsOpen) return;
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            Vector2 p = mouse.position.ReadValue();
            bool inside = RectTransformUtility.RectangleContainsScreenPoint(popup, p, null) || RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, p, null);
            if (!inside) Close();
        }
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
    }
}
