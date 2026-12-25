using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A copy of the ship's Input Actions asset (StardustControls) for the scripts that read input. Every ship has every component, so a copy per
/// script per ship would be dozens: Shared hands out ONE copy per asset and map (the pilot layer's Pilot.Controls is the Ship map one), reference
/// counted so it goes when the last user lets go. Components read the actions only while their ship is the piloted one (Ship.IsPiloted).
/// </summary>
public sealed class ShipControls : System.IDisposable
{
    public const string DefaultMap = "Ship";

    static readonly System.Collections.Generic.List<ShipControls> live = new System.Collections.Generic.List<ShipControls>();
    static readonly System.Collections.Generic.Dictionary<(InputActionAsset, string, bool), ShipControls> shared = new System.Collections.Generic.Dictionary<(InputActionAsset, string, bool), ShipControls>();
    static bool blocked, panelsBlock, craftingBlock, catalogBlock, overlayBlock, mapBlock, menuBlock, rebindBlock, dialogBlock, storyBlock, loadBlock;
    static bool hasOverrides;

    /// <summary>
    /// True while the Fleet menu has a text field focused (or the pointer is over it): every game action is switched off, in every
    /// ShipControls except the ones made Exempt, so typing "w" or "b" in a name doesn't fly the ship or open build mode.
    /// </summary>
    public static bool Blocked
    {
        get => blocked;
        set
        {
            if (blocked == value) return;
            blocked = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>
    /// True while a text or number field in a part panel has focus: like Blocked, but set by the part panels (PartPanels), so the Fleet menu closing doesn't
    /// let go of it.
    /// </summary>
    public static bool PanelsBlock
    {
        get => panelsBlock;
        set
        {
            if (panelsBlock == value) return;
            panelsBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while a number field or a recipe list in the crafting window has focus: like PanelsBlock, set by the crafting window.</summary>
    public static bool CraftingBlock
    {
        get => craftingBlock;
        set
        {
            if (craftingBlock == value) return;
            craftingBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while the build catalog's search box has focus (BuildCatalog), so typing doesn't pick parts, leave build mode or toggle Creative.</summary>
    public static bool CatalogBlock
    {
        get => catalogBlock;
        set
        {
            if (catalogBlock == value) return;
            catalogBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while the pointer is over the changelog window (F1, ChangelogPanel), so the wheel scrolls it instead of zooming.</summary>
    public static bool OverlayBlock
    {
        get => overlayBlock;
        set
        {
            if (overlayBlock == value) return;
            overlayBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while the region map is open (MapScreen): the ship gets no key input (flight assist holds it); the map reads its own exempt copy of the Map action map.</summary>
    public static bool MapBlock
    {
        get => mapBlock;
        set
        {
            if (mapBlock == value) return;
            mapBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while the settings menu is open (SettingsMenu): like the other blocks, the ship's keys are off; the exempt copies (Fleet, map, HUD arranging) stay on.</summary>
    public static bool MenuBlock
    {
        get => menuBlock;
        set
        {
            if (menuBlock == value) return;
            menuBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while the loading screen covers a game being entered or left (LoadingScreen): every key is off.</summary>
    public static bool LoadBlock
    {
        get => loadBlock;
        set
        {
            if (loadBlock == value) return;
            loadBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while a confirm or a name prompt is up (ConfirmDialog): typing a name doesn't fly the ship.</summary>
    public static bool DialogBlock
    {
        get => dialogBlock;
        set
        {
            if (dialogBlock == value) return;
            dialogBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while a story card is up (StoryCard): the ship behind it gets no keys.</summary>
    public static bool StoryBlock
    {
        get => storyBlock;
        set
        {
            if (storyBlock == value) return;
            storyBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>True while the settings menu waits for a key to bind (KeyBindings): every copy is off, the exempt ones too, so the key pressed does nothing else.</summary>
    public static bool RebindBlock
    {
        get => rebindBlock;
        set
        {
            if (rebindBlock == value) return;
            rebindBlock = value;
            foreach (ShipControls c in live) c.Apply();
        }
    }

    /// <summary>
    /// Hands the key overrides of an Input Actions asset (the settings menu's rebinds, which land on the asset itself) to every copy made from it, and to the copies made
    /// from now on. Each copy is its own asset, so an override on the source would otherwise never reach a script that already holds one.
    /// </summary>
    public static void SyncBindingOverrides(InputActionAsset source)
    {
        if (source == null) return;
        hasOverrides = true;
        string json = source.SaveBindingOverridesAsJson();
        foreach (ShipControls c in live) if (c.source == source && c.copy != null) c.copy.LoadBindingOverridesFromJson(json);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); shared.Clear(); blocked = false; panelsBlock = false; craftingBlock = false; catalogBlock = false; overlayBlock = false; mapBlock = false; menuBlock = false; rebindBlock = false; dialogBlock = false; storyBlock = false; loadBlock = false; hasOverrides = false; }

    readonly InputActionAsset copy;
    readonly InputActionAsset source;
    readonly InputActionMap map;
    readonly bool exempt;
    bool wantsEnabled;
    (InputActionAsset, string, bool) sharedKey;
    bool isShared;
    int users;

    /// <summary>A private copy for one script. Exempt: this copy keeps working while Blocked (the Fleet menu's own key).</summary>
    public ShipControls(InputActionAsset source, string mapName = DefaultMap, bool exempt = false)
    {
        this.source = source;
        copy = Object.Instantiate(source);
        if (hasOverrides) copy.LoadBindingOverridesFromJson(source.SaveBindingOverridesAsJson()); // a copy made after a rebind starts with it
        map = copy.FindActionMap(string.IsNullOrEmpty(mapName) ? DefaultMap : mapName, true);
        this.exempt = exempt;
        live.Add(this);
    }

    /// <summary>
    /// The one shared copy of an asset's map (made on first use, enabled while anyone holds it). Dispose lets go of it; the last holder destroys it.
    /// Enable and Disable on it are ignored: it stays on. Null for a null asset.
    /// </summary>
    public static ShipControls Shared(InputActionAsset source, string mapName = DefaultMap, bool exempt = false)
    {
        if (source == null) return null;
        string name = string.IsNullOrEmpty(mapName) ? DefaultMap : mapName;
        var key = (source, name, exempt);
        if (!shared.TryGetValue(key, out ShipControls c) || c == null)
        {
            c = new ShipControls(source, name, exempt) { isShared = true, sharedKey = key };
            c.Enable();
            shared[key] = c;
        }
        c.users++;
        return c;
    }

    void Apply()
    {
        bool off = rebindBlock || loadBlock || (!exempt && (blocked || panelsBlock || craftingBlock || catalogBlock || overlayBlock || mapBlock || menuBlock || dialogBlock || storyBlock));
        if (wantsEnabled && !off) map.Enable(); else map.Disable();
    }

    /// <summary>The Input Actions asset this was made from (for a script that finds its own maps, such as the region map).</summary>
    public InputActionAsset Source => source;

    /// <summary>The named action; throws if the asset doesn't have it.</summary>
    public InputAction this[string name] => map.FindAction(name, true);
    /// <summary>The named action, or null if the asset doesn't have it.</summary>
    public InputAction FindAction(string name) => map.FindAction(name, false);

    public void Enable() { wantsEnabled = true; Apply(); }
    public void Disable() { if (isShared) return; wantsEnabled = false; Apply(); }

    public void Dispose()
    {
        if (isShared)
        {
            if (--users > 0) return;
            if (shared.TryGetValue(sharedKey, out ShipControls c) && c == this) shared.Remove(sharedKey);
        }
        live.Remove(this);
        map.Disable();
        if (copy != null) Object.Destroy(copy);
    }
}
