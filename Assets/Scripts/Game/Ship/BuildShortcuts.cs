using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The build mode keys that take back and change how you build: Ctrl+Z undoes the last placement, paste or removal, Ctrl+Y redoes it, and
/// I turns creative mode (free parts, built at once) on and off. They work only while build mode is on. Uses the "Build" action map
/// of the controls asset.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class BuildShortcuts : MonoBehaviour
{
    [Tooltip("Input Actions asset (StardustControls): the Build map's Undo, Redo and Creative actions.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string buildMap = "Build";

    ShipAssembly assembly;
    ShipBuildMode build;
    Ship player;
    ShipControls actions;
    InputAction aUndo, aRedo, aCreative;

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        build = GetComponent<ShipBuildMode>();
        player = GetComponent<Ship>();
    }

    void OnEnable()
    {
        if (controls == null) return;
        actions = ShipControls.Shared(controls, buildMap);
        aUndo = actions["Undo"];
        aRedo = actions["Redo"];
        aCreative = actions["Creative"];
        actions.Enable();
    }

    void OnDisable()
    {
        actions?.Dispose();
        actions = null;
        aUndo = aRedo = aCreative = null;
    }

    void Update()
    {
        if (actions == null || build == null || !build.Active) return;
        if (aUndo.WasPressedThisFrame()) assembly.Undo();
        if (aRedo.WasPressedThisFrame()) assembly.Redo();
        if (aCreative.WasPressedThisFrame() && player != null && player.IsPiloted && Player.Active != null) Player.Active.ToggleCreative();
    }
}
