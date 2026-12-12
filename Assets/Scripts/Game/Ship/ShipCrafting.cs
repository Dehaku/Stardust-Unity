using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The ship's refining and crafting (IDEAS.md Crafting screen). Runs Stardust.Core's CraftingBay each physics step: every built Refinery,
/// Electrolysis, Fabricator and Assembler works on one job at a time from the player's cargo at 1 Mass a second per block, drawing
/// electricity (PowerUser.Machines) and making heat while it works. The auto-production switches and stock targets are in the player's
/// state (PlayerState.Crafting). It also owns the Crafting key (J), which opens and closes the crafting panel the HUD draws.
/// Put it on the ship root, next to Ship.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipCrafting : MonoBehaviour, IPartPanelSource
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Hud map's Crafting action (J) opens the crafting panel.")]
    [SerializeField] InputActionAsset controls;

    readonly CraftingBay bay = new CraftingBay();
    ShipAssembly assembly;
    Ship player;
    ShipControls hudActions;
    InputAction toggle;

    /// <summary>The ship's crafting machines and what each is doing.</summary>
    public CraftingBay Bay => bay;
    /// <summary>The crafting panel is open.</summary>
    public bool PanelOpen { get; set; }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        player = GetComponent<Ship>();
        if (player != null) bay.Off = player.IsOff; // an Off machine does nothing
    }

    void OnEnable()
    {
        assembly.Changed += OnPartsChanged;
        OnPartsChanged();
        if (controls == null) return;
        hudActions = ShipControls.Shared(controls, "Hud");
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
        if (toggle != null && player != null && player.IsPiloted && toggle.WasPressedThisFrame()) PanelOpen = !PanelOpen;
    }

    /// <summary>A crafting machine's panel: what it is doing now (the On/Off switch is the Switch section's).</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (!Recipes.TryMachine(part.Kind, out CraftMachine kind)) return;
        panel.Section("Machine");
        panel.Readout("Status", () => MachineText(part));
        panel.Readout("Job", () =>
        {
            CraftingMachine m = MachineOf(part);
            if (m == null || m.Job == null) return "-";
            return (m.Job.Breaks ? "Breaking down " : "Making ") + MatterInfo.DisplayName(m.Job.Subject);
        });
        panel.Readout("Rate", () => (MachineOf(part) is CraftingMachine m ? m.Rate : 0f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mass/s");
    }

    CraftingMachine MachineOf(ShipPart part)
    {
        foreach (CraftingMachine m in bay.Machines) if (m.Part == part) return m;
        return null;
    }

    string MachineText(ShipPart part)
    {
        if (!part.Built) return "Not built yet";
        if (player != null && player.IsOff(part)) return "Off";
        CraftingMachine m = MachineOf(part);
        if (m == null) return "-";
        switch (m.Status)
        {
            case MachineStatus.Working: return "Working";
            case MachineStatus.NoPower: return "<color=#FFB45A>No power</color>";
            case MachineStatus.TooHot: return "<color=#FF6B6B>Shut down: too hot</color>";
            case MachineStatus.NoInputs: return "Waiting for inputs";
            case MachineStatus.StorageFull: return "<color=#FFB45A>Storage full</color>";
            default: return "Idle";
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Crafting.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (player == null || player.Record == null) return;
        bay.Step(Time.fixedDeltaTime, player.Record.Crafting, player.Storage, assembly.Power, assembly.Heat);
    }
}
