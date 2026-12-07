using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A private copy of the ship's Input Actions asset (StardustControls) for one script. Each script that reads input
/// makes its own, so enabling and disabling one never switches off another's actions.
/// </summary>
public sealed class ShipControls : System.IDisposable
{
    public const string DefaultMap = "Ship";

    readonly InputActionAsset copy;
    readonly InputActionMap map;

    public ShipControls(InputActionAsset source, string mapName = DefaultMap)
    {
        copy = Object.Instantiate(source);
        map = copy.FindActionMap(string.IsNullOrEmpty(mapName) ? DefaultMap : mapName, true);
    }

    /// <summary>The named action; throws if the asset doesn't have it.</summary>
    public InputAction this[string name] => map.FindAction(name, true);
    /// <summary>The named action, or null if the asset doesn't have it.</summary>
    public InputAction FindAction(string name) => map.FindAction(name, false);

    public void Enable() => map.Enable();
    public void Disable() => map.Disable();

    public void Dispose()
    {
        map.Disable();
        if (copy != null) Object.Destroy(copy);
    }
}
