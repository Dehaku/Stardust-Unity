using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A private copy of the ship's Input Actions asset (StardustControls) for one script. Each script that reads input
/// makes its own, so enabling and disabling one never switches off another's actions.
/// </summary>
public sealed class ShipControls : System.IDisposable
{
    public const string DefaultMap = "Ship";

    static readonly System.Collections.Generic.List<ShipControls> live = new System.Collections.Generic.List<ShipControls>();
    static bool blocked;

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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { live.Clear(); blocked = false; }

    readonly InputActionAsset copy;
    readonly InputActionMap map;
    readonly bool exempt;
    bool wantsEnabled;

    /// <summary>Exempt: this copy keeps working while Blocked (the Fleet menu's own key).</summary>
    public ShipControls(InputActionAsset source, string mapName = DefaultMap, bool exempt = false)
    {
        copy = Object.Instantiate(source);
        map = copy.FindActionMap(string.IsNullOrEmpty(mapName) ? DefaultMap : mapName, true);
        this.exempt = exempt;
        live.Add(this);
    }

    void Apply()
    {
        if (wantsEnabled && (exempt || !blocked)) map.Enable(); else map.Disable();
    }

    /// <summary>The named action; throws if the asset doesn't have it.</summary>
    public InputAction this[string name] => map.FindAction(name, true);
    /// <summary>The named action, or null if the asset doesn't have it.</summary>
    public InputAction FindAction(string name) => map.FindAction(name, false);

    public void Enable() { wantsEnabled = true; Apply(); }
    public void Disable() { wantsEnabled = false; Apply(); }

    public void Dispose()
    {
        live.Remove(this);
        map.Disable();
        if (copy != null) Object.Destroy(copy);
    }
}
