using UnityEngine;

/// <summary>Conversions between Stardust.Core's plain vectors (Int3, Vec3, Rot24) and Unity's.</summary>
public static class ShipConvert
{
    public static Vector3 ToVector3(this Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    public static Vector3 ToVector3(this Int3 v) => new Vector3(v.X, v.Y, v.Z);
    public static Vec3 ToVec3(this Vector3 v) => new Vec3(v.x, v.y, v.z);

    /// <summary>The turn as a rotation: the part's +Z goes where the turn says, and so does its +Y.</summary>
    public static Quaternion ToQuaternion(this Rot24 r) => Quaternion.LookRotation(r.ColumnZ.ToVector3(), r.ColumnY.ToVector3());

    /// <summary>The nearest axis direction to a vector (a unit axis), for snapping a surface normal to the grid.</summary>
    public static Int3 SnapToAxis(Vector3 v)
    {
        Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        if (a.x >= a.y && a.x >= a.z) return new Int3(v.x >= 0f ? 1 : -1, 0, 0);
        if (a.y >= a.z) return new Int3(0, v.y >= 0f ? 1 : -1, 0);
        return new Int3(0, 0, v.z >= 0f ? 1 : -1);
    }
}
