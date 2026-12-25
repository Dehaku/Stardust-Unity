using System;
using System.IO;
using UnityEngine;

/// <summary>
/// The world file: what the player changed in the generated galaxy (WorldRecords), as JSON next to the player's save, and the voxels of the
/// bodies that were ground or split, one file each in a folder beside it. The galaxy seed is in the player's save; this file repeats it, so a
/// file left over from another game is recognised and ignored.
/// </summary>
public sealed class WorldStore
{
    readonly string folder;

    public WorldStore(string folder = null) { this.folder = folder ?? Profiles.Folder; }

    bool brokenKept;

    public string FilePath => Path.Combine(folder, "world_state.json");
    public string VoxelFolder => Path.Combine(folder, "world_bodies");

    /// <summary>Where a saved body's voxels go.</summary>
    public string VoxelPath(BodyRecord record) => Path.Combine(VoxelFolder, record.VoxelFile);
    public string VoxelPath(BodyId id) => Path.Combine(VoxelFolder, id.Key + ".bytes");

    /// <summary>The seed the world file belongs to, or 0 when there is no (readable) file.</summary>
    public long PeekSeed()
    {
        WorldSaveData data = Read();
        return data != null ? data.galaxySeed : 0;
    }

    WorldSaveData Read()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            WorldSaveData data = JsonUtility.FromJson<WorldSaveData>(File.ReadAllText(FilePath)) ?? throw new InvalidDataException("it is empty");
            if (data.version > WorldSaveData.CurrentVersion) throw new InvalidDataException("it is from a newer version of the game");
            return data;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Stardust] Couldn't read the world file ({FilePath}): {e.Message}");
            // Keep it (once) before the first world save writes over it.
            if (!brokenKept) { brokenKept = true; Profiles.KeepBroken(FilePath, e.Message); }
            return null;
        }
    }

    /// <summary>The records for this galaxy seed: those saved, or empty ones when the file is missing or belongs to another seed.</summary>
    public WorldRecords Load(long galaxySeed)
    {
        WorldRecords records = WorldRecords.FromData(Read(), galaxySeed);
        ForgetUsedUp(records);
        return records;
    }

    /// <summary>Deletes the voxels of bodies that are used up (the game ended before it could: see DeleteVoxels).</summary>
    void ForgetUsedUp(WorldRecords records)
    {
        try
        {
            if (records.ConsumedCount == 0 || !Directory.Exists(VoxelFolder)) return;
            foreach (string path in Directory.GetFiles(VoxelFolder, "*.bytes"))
                if (BodyId.TryParse(Path.GetFileNameWithoutExtension(path), out BodyId id) && records.IsConsumed(id)) DeleteNow(id);
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't clear used-up bodies' files: {e.Message}"); }
    }

    /// <summary>Writes the records (through a temporary file, so a crash never leaves half of one).</summary>
    public bool Save(WorldRecords records)
    {
        try
        {
            Directory.CreateDirectory(folder);
            HitchLog.Tag("save world");
            SaveProfiles.SafeWrite(FilePath, JsonUtility.ToJson(records.ToData(), false));
            records.Dirty = false;
            SaveHealth.Fine("world");
            if (!KeepVoxels) DeletePending();
            return true;
        }
        catch (Exception e)
        {
            SaveHealth.Failed("world", e);
            return false;
        }
    }

    readonly System.Collections.Generic.List<BodyId> pendingDeletes = new System.Collections.Generic.List<BodyId>();

    /// <summary>While on, no voxel file is deleted: an autosave is copying them.</summary>
    public bool KeepVoxels;

    /// <summary>
    /// A body is used up: its voxel file goes too, but only once the world file that says so is written. Deleted at once, a crash in the seconds between
    /// left a world that still had the body, with its voxels gone.
    /// </summary>
    public void DeleteVoxels(BodyId id) => pendingDeletes.Add(id);

    void DeletePending()
    {
        foreach (BodyId id in pendingDeletes) DeleteNow(id);
        pendingDeletes.Clear();
    }

    void DeleteNow(BodyId id)
    {
        string path = VoxelPath(id);
        SafeFile.TryDelete(path);
        SafeFile.TryDelete(path + ".bak");
    }

    /// <summary>A new game: the world file and every saved body are moved aside (world_state.json.before-new-game-..., world_bodies.before-new-game-...), never deleted.</summary>
    public void DeleteAll()
    {
        try
        {
            DateTime now = DateTime.UtcNow;
            SaveProfiles.MoveAside(FilePath, "before-new-game", now);
            SaveProfiles.MoveAside(FilePath + ".bak", "before-new-game", now);
            pendingDeletes.Clear();
            SaveProfiles.MoveAside(VoxelFolder, "before-new-game", now);
        }
        catch (Exception e) { Debug.LogWarning($"[Stardust] Couldn't clear the old world: {e.Message}"); }
    }
}
