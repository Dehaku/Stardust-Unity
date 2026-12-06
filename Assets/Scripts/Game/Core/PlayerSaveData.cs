using System;

/// <summary>The saved game, as JSON (JsonUtility): credits, the amount of each kind of matter in storage and the part inventory.</summary>
[Serializable]
public sealed class PlayerSaveData
{
    public int credits;
    /// <summary>Mass per Matter, in enum order.</summary>
    public float[] cargo;
    /// <summary>Count per PartKind, in enum order.</summary>
    public int[] parts;
}
