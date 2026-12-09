using System;
using System.Collections.Generic;

/// <summary>
/// A body welded in a ship's cargo bay, as data (milestone 16): which streamed body (its BodyId key; its voxels are saved by the asteroid streamer as
/// for any changed body), which bay, and where it sits in the ship's own frame. Kept on the ship's VesselRecord, so it survives a Pilot swap and a
/// restart. On load the body is found when the streamer makes it and welded back at this pose (WeldRestorer).
/// </summary>
public sealed class WeldRecord
{
    public string BodyKey = "";
    /// <summary>The cargo bay part that held it (ShipPart.Id); a bay that is gone: the first bay.</summary>
    public int BayPartId;
    public Vec3 LocalPosition;
    public Quat4 LocalRotation = Quat4.Identity;
}

[Serializable]
public sealed class WeldSaveData
{
    public string body;
    public int bay;
    public float[] position;   // x, y, z in ship metres
    public float[] rotation;   // x, y, z, w
}

public static class WeldSave
{
    public static WeldSaveData ToData(WeldRecord w) => new WeldSaveData
    {
        body = w.BodyKey, bay = w.BayPartId,
        position = new[] { w.LocalPosition.X, w.LocalPosition.Y, w.LocalPosition.Z },
        rotation = new[] { w.LocalRotation.X, w.LocalRotation.Y, w.LocalRotation.Z, w.LocalRotation.W },
    };

    /// <summary>Null for an entry with no body key or broken numbers.</summary>
    public static WeldRecord FromData(WeldSaveData d)
    {
        if (d == null || string.IsNullOrEmpty(d.body) || d.position == null || d.position.Length < 3) return null;
        var q = d.rotation != null && d.rotation.Length >= 4 ? new Quat4(d.rotation[0], d.rotation[1], d.rotation[2], d.rotation[3]).Normalized() : Quat4.Identity;
        return new WeldRecord { BodyKey = d.body, BayPartId = d.bay, LocalPosition = new Vec3(d.position[0], d.position[1], d.position[2]), LocalRotation = q };
    }
}
