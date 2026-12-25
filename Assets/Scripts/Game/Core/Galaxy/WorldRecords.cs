using System;
using System.Collections.Generic;

/// <summary>
/// What the player has changed in the generated galaxy. An asteroid nobody touched needs no record: it is generated again from the seed. A
/// body that was changed (ground, split, moved or towed) has a BodyRecord, which is used instead of generating it. A body used up for good
/// (sold, delivered, ground to nothing) is listed as consumed and is never generated again. Plain data and logic: the game saves it to a file.
/// </summary>
public sealed class WorldRecords
{
    readonly HashSet<BodyId> consumed = new HashSet<BodyId>();
    readonly Dictionary<BodyId, BodyRecord> records = new Dictionary<BodyId, BodyRecord>();
    readonly Dictionary<Long3, List<BodyId>> bySector = new Dictionary<Long3, List<BodyId>>();

    public long GalaxySeed { get; private set; }
    /// <summary>How many bodies have been made while playing (pieces split off others). Their ids count down from -1.</summary>
    public int CreatedCount { get; private set; }
    /// <summary>Something changed since the last time the records were saved.</summary>
    public bool Dirty { get; set; }
    /// <summary>Counts every change to the records (a body put, used up or forgotten), so a cache built from them knows when it is out of date.</summary>
    public int Version { get; private set; }

    public int ConsumedCount => consumed.Count;
    public int RecordCount => records.Count;
    public IEnumerable<BodyRecord> Records => records.Values;

    public WorldRecords(long galaxySeed) { GalaxySeed = galaxySeed; }

    public bool IsConsumed(BodyId id) => consumed.Contains(id);
    public bool HasRecord(BodyId id) => records.ContainsKey(id);
    /// <summary>The generator must not make this body: it was used up, or a record stands in for it.</summary>
    public bool Replaced(BodyId id) => consumed.Contains(id) || records.ContainsKey(id);

    public BodyRecord Get(BodyId id) => records.TryGetValue(id, out BodyRecord record) ? record : null;

    /// <summary>The records of bodies that are in this sector now (a body towed away has moved sectors).</summary>
    public IReadOnlyList<BodyId> InSector(Long3 sector) => bySector.TryGetValue(sector, out List<BodyId> list) ? list : (IReadOnlyList<BodyId>)Array.Empty<BodyId>();

    /// <summary>Keeps (or replaces) a body's record.</summary>
    public void Put(BodyRecord record)
    {
        if (record == null) return;
        BodyId id = record.Id;
        Unindex(id);
        records[id] = record;
        Index(id, record.Position.Sector);
        Dirty = true;
        Version++;
    }

    /// <summary>The body is used up for good: its record goes, and a generated one is never made again.</summary>
    public void Consume(BodyId id)
    {
        Unindex(id);
        records.Remove(id);
        if (id.IsGenerated) consumed.Add(id);
        Dirty = true;
        Version++;
    }

    /// <summary>Drops a body's record without consuming it (it is loaded again as it is: its changes live in the body now).</summary>
    public void Forget(BodyId id)
    {
        if (!records.ContainsKey(id)) return;
        Unindex(id);
        records.Remove(id);
        Dirty = true;
        Version++;
    }

    /// <summary>A new id for a body made while playing, in the sector it was made in.</summary>
    public BodyId NewId(Long3 sector)
    {
        CreatedCount++;
        Dirty = true;
        return new BodyId(sector, -CreatedCount);
    }

    void Index(BodyId id, Long3 sector)
    {
        if (!bySector.TryGetValue(sector, out List<BodyId> list)) bySector[sector] = list = new List<BodyId>();
        list.Add(id);
    }

    void Unindex(BodyId id)
    {
        if (!records.TryGetValue(id, out BodyRecord old)) return;
        if (bySector.TryGetValue(old.Position.Sector, out List<BodyId> list))
        {
            list.Remove(id);
            if (list.Count == 0) bySector.Remove(old.Position.Sector);
        }
    }

    public WorldSaveData ToData()
    {
        var data = new WorldSaveData { galaxySeed = GalaxySeed, createdCount = CreatedCount };
        data.consumed = new string[consumed.Count];
        int i = 0;
        foreach (BodyId id in consumed) data.consumed[i++] = id.Key;
        Array.Sort(data.consumed, StringComparer.Ordinal);
        data.bodies = new BodyRecordData[records.Count];
        i = 0;
        foreach (BodyRecord record in records.Values) data.bodies[i++] = record.ToData();
        return data;
    }

    /// <summary>The records a save held; null or a save of another galaxy gives an empty set for this seed.</summary>
    public static WorldRecords FromData(WorldSaveData data, long galaxySeed)
    {
        var world = new WorldRecords(galaxySeed);
        if (data == null || data.galaxySeed != galaxySeed) return world;
        world.CreatedCount = Math.Max(0, data.createdCount);
        if (data.consumed != null)
            foreach (string key in data.consumed)
                if (BodyId.TryParse(key, out BodyId id)) world.consumed.Add(id);
        if (data.bodies != null)
            foreach (BodyRecordData d in data.bodies)
            {
                BodyRecord record = BodyRecord.FromData(d);
                if (record == null) continue;
                world.records[record.Id] = record;
                world.Index(record.Id, record.Position.Sector);
            }
        return world;
    }
}

/// <summary>A changed body, as saved: where it is and how it moves, what it was built from and whether its voxels were saved with it.</summary>
public sealed class BodyRecord
{
    public BodyId Id;
    public GalacticPosition Position;
    public Quat4 Rotation = Quat4.Identity;
    /// <summary>Metres a second, and radians a second about each axis.</summary>
    public Double3 Velocity, AngularVelocity;
    /// <summary>The body was ground or cut, so its voxels are in a file (named by VoxelFile) instead of being generated.</summary>
    public bool HasVoxels;
    public BodySpec Spec;
    /// <summary>
    /// Laser cuts the body holds part-way (LaserCut, in the body's own space), so a cut resumes when the body comes back. Null or empty for
    /// none: a world file from before the Laser cutter has no such list, and reads as none.
    /// </summary>
    public LaserCut[] Cuts;

    /// <summary>The name of the file that holds the voxels, without a folder.</summary>
    public string VoxelFile => Id.Key + ".bytes";

    public BodyRecordData ToData() => new BodyRecordData
    {
        id = Id.Key, position = Position.ToData(),
        rx = Rotation.X, ry = Rotation.Y, rz = Rotation.Z, rw = Rotation.W,
        vx = (float)Velocity.X, vy = (float)Velocity.Y, vz = (float)Velocity.Z,
        ax = (float)AngularVelocity.X, ay = (float)AngularVelocity.Y, az = (float)AngularVelocity.Z,
        hasVoxels = HasVoxels, spec = Spec, cuts = CopyCuts(Cuts),
    };

    public static BodyRecord FromData(BodyRecordData d)
    {
        if (d == null || !BodyId.TryParse(d.id, out BodyId id)) return null;
        return new BodyRecord
        {
            Id = id, Position = d.position.ToPosition(),
            Rotation = new Quat4(d.rx, d.ry, d.rz, d.rw),
            Velocity = new Double3(d.vx, d.vy, d.vz), AngularVelocity = new Double3(d.ax, d.ay, d.az),
            HasVoxels = d.hasVoxels, Spec = d.spec, Cuts = CopyCuts(d.cuts),
        };
    }

    /// <summary>A copy of the cuts, or null when there are none (so a record never shares its list with a live body).</summary>
    static LaserCut[] CopyCuts(LaserCut[] cuts)
    {
        if (cuts == null || cuts.Length == 0) return null;
        var copy = new LaserCut[cuts.Length];
        for (int i = 0; i < cuts.Length; i++) copy[i] = cuts[i].Clone();
        return copy;
    }
}

/// <summary>A BodyRecord in a save file (JsonUtility friendly).</summary>
[Serializable]
public sealed class BodyRecordData
{
    public string id;
    public GalacticPositionData position;
    public float rx, ry, rz, rw;
    public float vx, vy, vz, ax, ay, az;
    public bool hasVoxels;
    public BodySpec spec;
    /// <summary>Laser cuts held part-way (absent in older files).</summary>
    public LaserCut[] cuts;
}

/// <summary>The world file: the galaxy seed it belongs to, the bodies used up and the bodies changed.</summary>
[Serializable]
public sealed class WorldSaveData
{
    /// <summary>Raise it when an older game could no longer read the file; one from a newer game isn't opened. (A file from before it had one reads as 1.)</summary>
    public const int CurrentVersion = 1;
    public int version = CurrentVersion;
    public long galaxySeed;
    public int createdCount;
    public string[] consumed;
    public BodyRecordData[] bodies;
}
