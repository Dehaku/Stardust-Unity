using System;

/// <summary>The saved game, as JSON (JsonUtility): credits, the amount of each kind of matter in storage, the part inventory and creative mode.</summary>
[Serializable]
public sealed class PlayerSaveData
{
    public int credits;
    /// <summary>Mass per Matter, in enum order.</summary>
    public float[] cargo;
    /// <summary>Count per PartKind, in enum order.</summary>
    public int[] parts;
    /// <summary>Creative mode is on. Saves from before it was added don't have it, so they load as off.</summary>
    public bool creative;
}
