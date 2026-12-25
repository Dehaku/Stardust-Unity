using UnityEngine;

/// <summary>
/// Which set of part models ships are drawn with: the open-works industrial ones (PARTSTYLE.md), or each part's original look (Settings > General). Every
/// ShipAssembly remakes its looks when it changes, and the engine site's buildings swap theirs (EngineSite.ShowLook); only looks change, never colliders' sizes, Mass or anything saved.
/// </summary>
public static class PartLooks
{
    static bool original;

    /// <summary>Draw every part with its original look.</summary>
    public static bool Original
    {
        get => original;
        set
        {
            if (original == value) return;
            original = value;
            Changed?.Invoke();
        }
    }

    /// <summary>Raised when the set changes: anything keeping a copy of a part's look makes it again.</summary>
    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { original = false; Changed = null; }
}
