using System.Collections.Generic;
using Artifice;
using UnityEngine;

/// <summary>
/// One piece's way between the drone and its place on the part. All of it is in the part's own frame, so it follows a ship that moves or turns, and is worked out
/// in metres, so a part scaled up for its tier doesn't stretch its pieces as they turn.
/// </summary>
public sealed class PieceFlight
{
    readonly Matrix4x4 before, after;
    readonly Vector3 scale, from, bendFrom, bendTo, seat, axis;
    readonly float turn;

    /// <summary>Where the piece was last drawn, in the part's local space.</summary>
    public Vector3 At { get; private set; }

    public PieceFlight(Matrix4x4 meshToPart, Vector3 partScale, Vector3 centre, Vector3 drone, float partRadius, int seed)
    {
        scale = partScale;
        seat = centre;
        from = drone;
        var random = new System.Random(seed * 7919 + 13);
        float Next() => (float)random.NextDouble() * 2f - 1f;
        Vector3 way = seat - from;
        // It leaves the drone to one side, swings round, and comes in on its place from outside the part.
        Vector3 side = Vector3.Cross(way.sqrMagnitude > 1e-4f ? way.normalized : Vector3.forward, new Vector3(Next(), Next(), Next())).normalized;
        Vector3 outward = seat.sqrMagnitude > 0.01f ? seat.normalized : -way.normalized;
        if (Vector3.Dot(outward, from.normalized) < -0.2f) outward = (outward + side * 1.5f).normalized; // the far side: round the part, not through it
        float bend = Mathf.Max(0.4f, partRadius);
        bendFrom = from + way * 0.25f + side * bend * 0.7f;
        bendTo = seat + outward * bend * 0.9f;
        axis = new Vector3(Next(), Next(), Next()).normalized;
        turn = 70f + 80f * (float)random.NextDouble();
        after = Matrix4x4.Translate(-seat) * Matrix4x4.Scale(scale) * meshToPart;
        before = meshToPart.inverse * Matrix4x4.Scale(new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z));
        At = Local(from);
    }

    Vector3 Local(Vector3 metres) => new Vector3(metres.x / scale.x, metres.y / scale.y, metres.z / scale.z);

    /// <summary>The move Artificer puts on the piece: 0 is at the drone (small), 1 in its place.</summary>
    public Matrix4x4 Pose(float t)
    {
        t = Mathf.Clamp01(t);
        float e = t * t * (3f - 2f * t), u = 1f - e;
        Vector3 p = u * u * u * from + 3f * u * u * e * bendFrom + 3f * u * e * e * bendTo + e * e * e * seat;
        At = Local(p);
        float settle = 1f - Mathf.Clamp01(t / 0.85f);
        float grown = Mathf.SmoothStep(0.1f, 1f, t / 0.55f);
        return before * Matrix4x4.TRS(p, Quaternion.AngleAxis(turn * settle * settle, axis), Vector3.one * grown) * after;
    }
}

/// <summary>Artificer's way in for our own flight: pieces come from the drone.</summary>
public class PartAssemblyPath : CustomBuild
{
    public List<PieceFlight> Flights;
    /// <summary>The piece sent out last.</summary>
    public PieceFlight Latest { get; private set; }

    public override void AddedToBuild(MeshElement me, int index) => Latest = Flights[me.matSortID];

    public override void Place(MeshElement me, float alpha, int index, out Matrix4x4 tm, out Color col)
    {
        col = Color.white;
        tm = Flights[me.matSortID].Pose(alpha);
    }
}

/// <summary>The same flight backwards: pieces of a part being taken off go to the drone.</summary>
public class PartDismantlePath : CustomDismantle
{
    public List<PieceFlight> Flights;
    public PieceFlight Latest { get; private set; }

    public override void AddedToDismantle(MeshElement me, int index) => Latest = Flights[me.matSortID];

    public override void Remove(MeshElement me, float alpha, int index, out Matrix4x4 tm, out Color col)
    {
        col = Color.white;
        tm = Flights[me.matSortID].Pose(alpha);
    }
}
