using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// The build mode keys that take back and change how you build: Ctrl+Z undoes the last placement, paste or removal, Ctrl+Y redoes it (the
/// "Build" action map, only while build mode is on). Also the Creative key (End, the "Hud" map), which turns creative mode (free parts,
/// built at once) on and off anywhere in a game: in flight, in build mode and with windows open, but not while typing or behind a card.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class BuildShortcuts : MonoBehaviour
{
    [Tooltip("Input Actions asset (StardustControls): the Build map's Undo and Redo actions and the Hud map's Creative.")]
    [SerializeField] InputActionAsset controls;
    [SerializeField] string buildMap = "Build";

    ShipAssembly assembly;
    ShipBuildMode build;
    Ship player;
    ShipControls actions;
    ShipControls hudKeys; // exempt: Creative works with windows and their fields open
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
        actions.Enable();
        hudKeys = ShipControls.Shared(controls, "Hud", true);
        aCreative = hudKeys.FindAction("Creative");
    }

    void OnDisable()
    {
        actions?.Dispose();
        actions = null;
        hudKeys?.Dispose();
        hudKeys = null;
        aUndo = aRedo = aCreative = null;
    }

    void Update()
    {
        if (aCreative != null && aCreative.WasPressedThisFrame() && player != null && player.IsPiloted && Player.Active != null && CreativeAllowed())
            Player.Active.ToggleCreative();
        if (actions == null || build == null || !build.Active) return;
        if (aUndo.WasPressedThisFrame()) assembly.Undo();
        if (aRedo.WasPressedThisFrame()) assembly.Redo();
    }

    /// <summary>Not on the main menu, behind a story card or a confirm, or while a text field has the keys (End moves its caret there).</summary>
    static bool CreativeAllowed()
    {
        if (StoryCard.IsOpen || ConfirmDialog.IsOpen || SceneFlow.InMenu) return false;
        GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected == null || !selected.TryGetComponent(out TMP_InputField field) || !field.isFocused;
    }
}
