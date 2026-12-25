using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The moons and planets half of the streamer (see BigBodyLayout for where they are). They are made and saved exactly like asteroids: a
/// Rock with a GeneratedAsteroid as its source, a real body through SpawnBody, edits kept by Retire, used up for good through OnBodyGone. They
/// differ in how they are found and shown:
///  - They are known by field cell, not by sector: every cell within Big Search Cells of the focus's cell has its bodies worked out (a few
///    cells a scan, within a small time budget), and a cell goes when it is out of that range and nothing in it is live.
///  - A body is loaded when the focus is within Big Load Radius of its surface and removed past Big Unload Radius, so nothing physical is
///    more than about 3 km from the focus (CLAUDE.md rule 7).
///  - Until it is a real body it is a stand-in, drawn from its galactic position every frame: a smooth sphere for a planet, a rock for a
///    moon, at the size of a sphere of its Mass. A body too far for the camera's far clip is drawn pulled in along the line to it and shrunk
///    by the same ratio, so it keeps its angular size and never reaches the far plane (see BigBodyLayout.StandInDistance).
/// </summary>
public sealed partial class AsteroidStreamer
{
    sealed class BigCell
    {
        public Long3 Key;
        public readonly List<Rock> Rocks = new List<Rock>();
    }

    BigBodyLayout bigLayout;
    readonly Dictionary<Long3, BigCell> bigCells = new Dictionary<Long3, BigCell>();
    /// <summary>Every moon and planet in the known cells (and any live one), nearest cells first as they were found.</summary>
    readonly List<Rock> bigRocks = new List<Rock>();
    readonly List<Long3> bigDrop = new List<Long3>();
    static Long3[] bigOffsets;
    static int bigOffsetsFor = -1;
    int bigDrawn;
    float bigMs, bigMsMax;

    /// <summary>Time the cell search may take in one scan, in milliseconds (the rest is done at the next scan).</summary>
    const double BigCellBudgetMs = 2.0;
    /// <summary>The stand-ins are drawn true out to this fraction of the camera's far clip, then pulled in to the next.</summary>
    const double TrueDrawFraction = 0.5, MostDrawFraction = 0.8;

    /// <summary>Where the moons and planets are (null before the streamer has started).</summary>
    public BigBodyLayout BigBodies => bigLayout;
    /// <summary>Moons and planets in the known cells.</summary>
    public int KnownBigBodies => bigRocks.Count;
    /// <summary>Moons and planets that are real bodies now (loading, generating or ready).</summary>
    public int LiveBigBodies { get { int n = 0; foreach (Rock r in bigRocks) if (r.IsLive) n++; return n; } }
    public float BigLoadRadius => bigLoadRadius;
    public float BigUnloadRadius => bigUnloadRadius;

    void ClearBigBodies()
    {
        bigCells.Clear();
        bigRocks.Clear();
        bigLayout = null;
    }

    /// <summary>The cell offsets within bigSearchCells, nearest first, so the cell the ship is in is worked out before the far ones.</summary>
    Long3[] BigOffsets()
    {
        if (bigOffsets != null && bigOffsetsFor == bigSearchCells) return bigOffsets;
        int n = bigSearchCells;
        var list = new List<Long3>();
        for (int z = -n; z <= n; z++)
            for (int y = -n; y <= n; y++)
                for (int x = -n; x <= n; x++) list.Add(new Long3(x, y, z));
        list.Sort((a, b) => (a.X * a.X + a.Y * a.Y + a.Z * a.Z).CompareTo(b.X * b.X + b.Y * b.Y + b.Z * b.Z));
        bigOffsetsFor = n;
        return bigOffsets = list.ToArray();
    }

    /// <summary>Keeps the known cells right: works out the ones that came into range, forgets the ones that left it.</summary>
    void ScanBigBodies()
    {
        if (bigLayout == null) return;
        if (bigLayout.HasSystems) { ScanSystems(); return; }
        var clock = Stopwatch.StartNew();
        Long3 centre = GalaxyLayout.CellOf(focusAt.Sector);
        foreach (Long3 offset in BigOffsets())
        {
            Long3 key = centre + offset;
            if (bigCells.ContainsKey(key)) continue;
            if (clock.Elapsed.TotalMilliseconds >= BigCellBudgetMs && bigCells.Count > 0) break;
            AddBigCell(key);
        }

        bigDrop.Clear();
        int keep = bigSearchCells + 1;
        foreach (KeyValuePair<Long3, BigCell> pair in bigCells)
        {
            Long3 d = pair.Key - centre;
            if (Math.Max(Math.Abs(d.X), Math.Max(Math.Abs(d.Y), Math.Abs(d.Z))) <= keep) continue;
            bool anyLive = false;
            foreach (Rock rock in pair.Value.Rocks) if (rock.IsLive) anyLive = true;
            if (!anyLive) bigDrop.Add(pair.Key);
        }
        DropBigCells();
        if (bigLayout.CachedCells > 4000) bigLayout.Trim(); // the rocks keep their own copies; only the working-out is forgotten

        bigMs = (float)clock.Elapsed.TotalMilliseconds;
        bigMsMax = Mathf.Max(bigMsMax, bigMs);
    }

    /// <summary>With solar systems: a system's bodies are known while its cell is within the first of these of the focus, and forgotten past the second, in metres.</summary>
    const double SystemKnownWithin = 40000.0, SystemKeptWithin = 60000.0;
    readonly List<SolarSystem> nearSystems = new List<SolarSystem>();

    /// <summary>The same with solar systems (SolarSystems): a BigCell is a whole system then, so every planet of the one the ship is in is seen and drawn.</summary>
    void ScanSystems()
    {
        var clock = Stopwatch.StartNew();
        nearSystems.Clear();
        SolarSystems.Near(seed, focusAt, SystemKnownWithin, nearSystems);
        foreach (SolarSystem system in nearSystems)
        {
            if (bigCells.ContainsKey(system.Cell)) continue;
            var cell = new BigCell { Key = system.Cell };
            bigCells[system.Cell] = cell;
            AddBigRocks(cell, system.Bodies);
            break; // one a scan
        }

        bigDrop.Clear();
        foreach (KeyValuePair<Long3, BigCell> pair in bigCells)
        {
            if ((focusAt - SolarSystems.CentreOf(pair.Key)).MaxAbs <= SolarSystems.CellSize * 0.5 + SystemKeptWithin) continue;
            bool anyLive = false;
            foreach (Rock rock in pair.Value.Rocks) if (rock.IsLive) anyLive = true;
            if (!anyLive) bigDrop.Add(pair.Key);
        }
        DropBigCells();
        bigMs = (float)clock.Elapsed.TotalMilliseconds;
        bigMsMax = Mathf.Max(bigMsMax, bigMs);
    }

    void DropBigCells()
    {
        foreach (Long3 key in bigDrop)
        {
            foreach (Rock rock in bigCells[key].Rocks) { rocks.Remove(rock.Id); bigRocks.Remove(rock); }
            bigCells.Remove(key);
        }
    }

    void AddBigCell(Long3 key)
    {
        var cell = new BigCell { Key = key };
        bigCells[key] = cell;
        AddBigRocks(cell, bigLayout.BodiesOfCell(key));
    }

    void AddBigRocks(BigCell cell, GeneratedAsteroid[] bodies)
    {
        foreach (GeneratedAsteroid body in bodies)
        {
            if (records.IsConsumed(body.Id) || rocks.ContainsKey(body.Id)) continue;
            Rock rock = MakeRock(body);
            rock.Big = true;
            rock.MeanRadius = (float)BodyResolution.RadiusOfMass(body.Mass);
            BodyRecord record = records.Get(body.Id);
            if (record?.Spec != null)
            {
                // Changed before: it comes back as it was left (where it was left, and built from what it was built from).
                rock.Record = record;
                rock.Position = record.Position;
                rock.Rotation = record.Rotation;
                rock.Velocity = record.Velocity;
                rock.AngularVelocity = record.AngularVelocity;
                rock.Radius = record.Spec.BoundingRadius;
                rock.MeanRadius = (float)BodyResolution.RadiusOfMass(record.Spec.mass);
            }
            rocks[rock.Id] = rock;
            bigRocks.Add(rock);
            cell.Rocks.Add(rock);
        }
    }

    /// <summary>Adds the moons and planets whose surface is within Big Load Radius of the focus to the bodies due to load.</summary>
    void CollectBigDue()
    {
        foreach (Rock rock in bigRocks)
        {
            if (rock.IsLive || records.IsConsumed(rock.Id)) continue;
            double gap = (rock.Position - focusAt).Length - rock.Radius;
            if (gap < bigLoadRadius) due.Add((rock, gap));
        }
    }

    // ------------------------------------------------------------------ stand-ins

    /// <summary>Every known moon and planet: where it is and its mean radius (SunShadow).</summary>
    public void BigBodiesInto(List<(GalacticPosition At, double Radius)> into)
    {
        foreach (Rock rock in bigRocks)
            if (!records.IsConsumed(rock.Id)) into.Add((rock.IsLive && rock.Body != null ? WorldOrigin.ToGalactic(rock.Body.transform.position) : rock.Position, rock.MeanRadius));
    }

    /// <summary>The colour the home planet turns to as it freezes (SunRunner.Frost), the same as the body shader's from far away.</summary>
    static readonly Vector4 FrozenColour = new Vector4(0.5f, 0.57f, 0.65f, 1f);

    void DrawBigStandIns(Camera cam)
    {
        bigDrawn = 0;
        HomeParking parking = HomeParking.Active;
        bool anyParked = parking != null && parking.StandIns.Count > 0;
        if (bigRocks.Count == 0 && !anyParked) return;
        standIns ??= new StandInSet(standInMaterial);
        Transform eye = cam.transform;
        GalacticPosition eyeAt = WorldOrigin.ToGalactic(eye.position);
        double near = cam.farClipPlane * TrueDrawFraction, most = cam.farClipPlane * MostDrawFraction;
        float fadeStep = Time.unscaledDeltaTime / StandInFadeSeconds;
        foreach (Rock rock in bigRocks)
        {
            if (records.IsConsumed(rock.Id)) continue;
            float alpha = BigStandAlpha(rock, fadeStep); // 0 once the real body is showing (after its stand-in dithers out)
            if (alpha <= 0f) continue;
            int budget = 1;
            Vector4 colour = StandColourOf(rock, ref budget);
            if (SunRunner.Frost > 0f && SunRunner.IsHomePlanet(rock.Id)) colour = Vector4.Lerp(colour, FrozenColour, 0.85f * SunRunner.Frost);
            colour.w = alpha;
            var rotation = new Quaternion(rock.Rotation.X, rock.Rotation.Y, rock.Rotation.Z, rock.Rotation.W);
            DrawBigStandIn(eye, eyeAt, near, most, rock.Position, rotation, rock.MeanRadius, rock.Source.Mass >= BigBodyLayout.PlanetMinMass, rock.Variant, colour);
        }
        // The hand-placed moon and planet while they are parked far away (see HomeParking): the same stand-ins, from their galactic positions.
        if (anyParked)
            foreach (HomeParking.ParkedBody parked in parking.StandIns)
                DrawBigStandIn(eye, eyeAt, near, most, parked.At, parked.Rotation, parked.Radius, parked.Planet, 0, StandInSet.NeutralColour);
    }

    /// <summary>A stand-in smaller than this in the sky (its radius over its distance: well under a pixel) isn't drawn: a system's moons from its far side.</summary>
    const double LeastDrawnSize = 0.0002;

    void DrawBigStandIn(Transform eye, GalacticPosition eyeAt, double near, double most, GalacticPosition position, Quaternion rotation, float meanRadius, bool planet, int variant, Vector4 colour)
    {
        Double3 toRock = position - eyeAt; // exact: both are galactic, never a difference of big Unity floats
        double distance = toRock.Length;
        if (distance < 1e-3 || meanRadius < distance * LeastDrawnSize) return;
        double ratio = BigBodyLayout.StandInDistance(distance, near, most) / distance;
        Vector3 at = eye.position + WorldOrigin.ToVector3(toRock * ratio);
        float size = (float)(meanRadius * ratio);
        Mesh mesh = planet ? standIns.Sphere : standIns.MeshOf(variant);
        float scale = planet ? size : size / 0.92f; // the rock meshes' average radius is a little under 1
        MaterialPropertyBlock block = standIns.BigBlock;
        block.SetVector(StandInSet.ColourId, colour);
        var parameters = new RenderParams(standIns.Rock) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0, matProps = block };
        Graphics.RenderMesh(parameters, mesh, 0, Matrix4x4.TRS(at, rotation, Vector3.one * scale));
        bigDrawn++;
    }
}
