using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The ship's refining and crafting (IDEAS.md Crafting screen). Runs Stardust.Core's CraftingBay each physics step: every built Refinery,
/// Electrolysis, Fabricator and Assembler works on one job at a time from the player's cargo at 1 Mass a second per block, drawing
/// electricity (PowerUser.Machines) and making heat while it works. The auto-production switches and stock targets are in the player's
/// state (PlayerState.Crafting). It also owns the Crafting key (J), which opens and closes the crafting panel the HUD draws.
/// Put it on the ship root, next to PlayerShip.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipCrafting : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Hud map's Crafting action (J) opens the crafting panel.")]
    [SerializeField] InputActionAsset controls;

    readonly CraftingBay bay = new CraftingBay();
    ShipAssembly assembly;
    PlayerShip player;
    ShipControls hudActions;
    InputAction toggle;

    /// <summary>The ship's crafting machines and what each is doing.</summary>
    public CraftingBay Bay => bay;
    /// <summary>The crafting panel is open.</summary>
    public bool PanelOpen { get; set; }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        player = GetComponent<PlayerShip>();
    }

    void OnEnable()
    {
        assembly.Changed += OnPartsChanged;
        OnPartsChanged();
        if (controls == null) return;
        hudActions = new ShipControls(controls, "Hud");
        toggle = hudActions["Crafting"];
        hudActions.Enable();
    }

    void OnDisable()
    {
        assembly.Changed -= OnPartsChanged;
        hudActions?.Dispose();
        hudActions = null;
        toggle = null;
    }

    void OnPartsChanged()
    {
        if (assembly.Design != null) bay.Sync(assembly.Design.Parts);
    }

    void Update()
    {
        if (toggle != null && toggle.WasPressedThisFrame()) PanelOpen = !PanelOpen;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Crafting.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (player == null || player.State == null) return;
        bay.Step(Time.fixedDeltaTime, player.State.Crafting, player.State.Storage, assembly.Power, assembly.Heat);
    }
}
