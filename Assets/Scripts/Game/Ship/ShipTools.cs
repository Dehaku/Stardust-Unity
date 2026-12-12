using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Which mining tool the player has in hand (None: holstered).</summary>
public enum ToolKind
{
    None,
    MassCannon,
    LaserCutter,
    ChargeLauncher,
}

/// <summary>
/// The player's mining tool selector, on the ship. Keys 1, 2 and 3 pick the Mass cannon, Laser cutter or Charge launcher; pressing the same key
/// again puts it away. The left mouse button uses the tool in hand. Each tool's own component reads Selected and the fire state here, works
/// every one of its parts on the ship (they all fire along their facing, so the ship aims), and sets Status: a line or two for the HUD's tool
/// panel (ammo, charge, cut progress, what is wrong).
///
/// Fire is ignored in build mode, while the HUD is being arranged, while the crafting panel is open, and while the mouse is over the palette or
/// the crafting panel, so a click there never fires. Picking a tool works even when the ship has none of it; the panel then says so.
/// </summary>
public class ShipTools : MonoBehaviour
{
    [SerializeField] InputActionAsset controls;
    [SerializeField] string actionMap = ShipControls.DefaultMap;

    /// <summary>The tool in hand.</summary>
    public ToolKind Selected { get; private set; }
    /// <summary>The fire button is held and firing is allowed (see the summary).</summary>
    public bool FireHeld { get; private set; }
    /// <summary>The fire button went down this frame and firing is allowed.</summary>
    public bool FirePressed { get; private set; }
    /// <summary>The fire button came up this frame (also when firing stops being allowed while it is held).</summary>
    public bool FireReleased { get; private set; }

    /// <summary>
    /// What the selected tool's component wants the HUD's tool panel to show under its name (rich text, one or two short lines). The tool
    /// sets it every frame while it is selected; it is cleared when the selection changes.
    /// </summary>
    public string Status { get; set; } = "";
    /// <summary>Debug, for tests driven from a script in Play: holds fire as if the button were down (still blocked in build mode and the like).</summary>
    [System.NonSerialized] public bool FireOverride;

    /// <summary>Raised when the selection changes, with the old and new tool.</summary>
    public event System.Action<ToolKind, ToolKind> SelectionChanged;

    ShipControls actions;
    InputAction aTool1, aTool2, aTool3, aFire;
    ShipAssembly assembly;
    Ship ship;
    ShipBuildMode build;
    ShipCrafting crafting;
    bool wasHeld;

    /// <summary>The part kind each tool is made of.</summary>
    public static PartKind PartOf(ToolKind tool) =>
        tool == ToolKind.LaserCutter ? PartKind.LaserCutter : tool == ToolKind.ChargeLauncher ? PartKind.ChargeLauncher : PartKind.MassCannon;

    public static string NameOf(ToolKind tool) => tool == ToolKind.None ? "" : PartDef.Of(PartOf(tool)).Name;

    /// <summary>How many built parts of the tool the ship has.</summary>
    public int Count(ToolKind tool)
    {
        if (tool == ToolKind.None || assembly == null || assembly.Design == null) return 0;
        PartKind kind = PartOf(tool);
        int n = 0;
        foreach (ShipPart p in assembly.Design.Parts) if (p.Built && p.Kind == kind) n++;
        return n;
    }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        build = GetComponent<ShipBuildMode>();
        crafting = GetComponent<ShipCrafting>();
        ship = GetComponent<Ship>();
    }

    void OnEnable()
    {
        if (controls == null) return;
        actions = ShipControls.Shared(controls, actionMap);
        aTool1 = actions.FindAction("Tool1");
        aTool2 = actions.FindAction("Tool2");
        aTool3 = actions.FindAction("Tool3");
        aFire = actions.FindAction("Fire");
        actions.Enable();
    }

    void OnDisable()
    {
        actions?.Dispose();
        actions = null;
        aTool1 = aTool2 = aTool3 = aFire = null;
        FireHeld = FirePressed = false;
        FireReleased = wasHeld;
        wasHeld = false;
    }

    /// <summary>Picks a tool (None puts it away).</summary>
    public void Select(ToolKind tool)
    {
        if (tool == Selected) return;
        ToolKind old = Selected;
        Selected = tool;
        Status = "";
        SelectionChanged?.Invoke(old, tool);
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.ShipTools.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        bool piloted = ship == null || ship.IsPiloted; // only the ship the player flies reads the keys
        bool building = build != null && build.Active;
        if (!building && piloted)
        {
            if (Pressed(aTool1)) Select(Selected == ToolKind.MassCannon ? ToolKind.None : ToolKind.MassCannon);
            if (Pressed(aTool2)) Select(Selected == ToolKind.LaserCutter ? ToolKind.None : ToolKind.LaserCutter);
            if (Pressed(aTool3)) Select(Selected == ToolKind.ChargeLauncher ? ToolKind.None : ToolKind.ChargeLauncher);
        }

        bool blocked = building || HudArranger.Arranging || (crafting != null && crafting.PanelOpen) || GameHud.PointerOverPalette ||
                       GameHud.PointerOverCrafting || PartPanels.PointerOver || Selected == ToolKind.None;
        bool held = piloted && !blocked && (FireOverride || (aFire != null && aFire.IsPressed()));
        FirePressed = held && !wasHeld;
        FireReleased = !held && wasHeld;
        FireHeld = held;
        wasHeld = held;
    }

    static bool Pressed(InputAction action) => action != null && action.WasPressedThisFrame();
}
