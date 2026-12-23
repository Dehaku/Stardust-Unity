using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Which mining tool the player has in hand (None: holstered).</summary>
public enum ToolKind
{
    None,
    MassCannon,
    LaserCutter,
    ChargeLauncher,
    OozeBeam,
    /// <summary>The Charge launcher with Vein charges (key 5).</summary>
    VeinCharge,
    /// <summary>The Charge launcher with Seam charges (key 6).</summary>
    SeamCharge,
}

/// <summary>
/// The player's mining tool selector, on the ship. Keys 1 to 6 pick the Mass cannon, Laser cutter, Charge launcher, Ooze beam, and the Charge
/// launcher with Vein or Seam charges; pressing the same key again puts it away. The left mouse button uses the tool in hand. Each tool's own component reads Selected and the fire state here, works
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
    InputAction aTool1, aTool2, aTool3, aTool4, aTool5, aTool6, aFire;
    ShipAssembly assembly;
    Ship ship;
    ShipBuildMode build;
    ShipCrafting crafting;
    LaserCutter laser;
    bool wasHeld;

    /// <summary>The part kind each tool is made of.</summary>
    public static PartKind PartOf(ToolKind tool) =>
        tool == ToolKind.LaserCutter ? PartKind.LaserCutter : IsCharge(tool) ? PartKind.ChargeLauncher : tool == ToolKind.OozeBeam ? PartKind.OozeBeam : PartKind.MassCannon;

    /// <summary>The tool is the Charge launcher, with any kind of charge.</summary>
    public static bool IsCharge(ToolKind tool) => tool == ToolKind.ChargeLauncher || tool == ToolKind.VeinCharge || tool == ToolKind.SeamCharge;

    /// <summary>The kind of charge a Charge launcher tool throws.</summary>
    public static ChargeKind ChargeOf(ToolKind tool) => tool == ToolKind.VeinCharge ? ChargeKind.Vein : tool == ToolKind.SeamCharge ? ChargeKind.Seam : ChargeKind.Blast;

    public static string NameOf(ToolKind tool) =>
        tool == ToolKind.None ? "" : tool == ToolKind.VeinCharge ? "Vein charge" : tool == ToolKind.SeamCharge ? "Seam charge" : PartDef.Of(PartOf(tool)).Name;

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
        laser = GetComponent<LaserCutter>();
    }

    void OnEnable()
    {
        if (controls == null) return;
        actions = ShipControls.Shared(controls, actionMap);
        aTool1 = actions.FindAction("Tool1");
        aTool2 = actions.FindAction("Tool2");
        aTool3 = actions.FindAction("Tool3");
        aTool4 = actions.FindAction("Tool4");
        aTool5 = actions.FindAction("Tool5");
        aTool6 = actions.FindAction("Tool6");
        aFire = actions.FindAction("Fire");
        actions.Enable();
    }

    void OnDisable()
    {
        actions?.Dispose();
        actions = null;
        aTool1 = aTool2 = aTool3 = aTool4 = aTool5 = aTool6 = aFire = null;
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
            if (Pressed(aTool2) && !(Selected == ToolKind.LaserCutter && laser != null && laser.NextMode())) Select(Selected == ToolKind.LaserCutter ? ToolKind.None : ToolKind.LaserCutter); // the cutter has more to do once the planet's laser is built
            if (Pressed(aTool3)) Select(Selected == ToolKind.ChargeLauncher ? ToolKind.None : ToolKind.ChargeLauncher);
            if (Pressed(aTool4)) Select(Selected == ToolKind.OozeBeam ? ToolKind.None : ToolKind.OozeBeam);
            if (Pressed(aTool5)) Select(Selected == ToolKind.VeinCharge ? ToolKind.None : ToolKind.VeinCharge);
            if (Pressed(aTool6)) Select(Selected == ToolKind.SeamCharge ? ToolKind.None : ToolKind.SeamCharge);
        }

        bool blocked = building || HudArranger.Arranging || (crafting != null && crafting.PanelOpen) || GameHud.PointerOverPalette ||
                       CraftingWindow.PointerOver || PartPanels.PointerOver || PointerOverAnyHud() || Selected == ToolKind.None;
        bool held = piloted && !blocked && (FireOverride || (aFire != null && aFire.IsPressed()));
        FirePressed = held && !wasHeld;
        FireReleased = !held && wasHeld;
        FireHeld = held;
        wasHeld = held;
    }

    /// <summary>The mouse is over a HUD panel or window (the hold drawer, strip, shop, Fleet menu and so on): clicks there don't fire.</summary>
    static bool PointerOverAnyHud() => UnityEngine.InputSystem.Mouse.current != null && GameHud.PointerOverHud(UnityEngine.InputSystem.Mouse.current.position.ReadValue());

    static bool Pressed(InputAction action) => action != null && action.WasPressedThisFrame();
}
