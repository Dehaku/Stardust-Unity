using System;
using System.Diagnostics;
using Fraktalia.VoxelGen;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// The persistence half of the streamer. An asteroid nobody touched needs nothing saved: it is generated again from the seed. A body the
/// player changed (ground, cut, split, moved, towed) is saved when it is removed: its place, rotation and speed in the world file
/// (WorldRecords), and, if its voxels changed, its voxels in a file of their own (BodySaves). Loading it again uses those instead of the
/// generator. A body used up for good is told to us when it is destroyed (StreamedBody.Gone) and is never made again. A piece split off a
/// streamed body is a copy of it: it gets a new id the first frame it is seen.
/// </summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>Seconds after the world's records change that the world file is written (changes made together are written once).</summary>
    const float SaveDelay = 3f;
    /// <summary>A body that can't be saved this long after it is due to go is removed anyway, with what could be saved.</summary>
    const float GiveUpSeconds = 20f;

    float saveAt = -1f;

    /// <summary>Each live body's EditCount when its voxels were last written: one that hasn't changed since isn't written again.</summary>
    readonly System.Collections.Generic.Dictionary<AsteroidBody, int> savedEdits = new System.Collections.Generic.Dictionary<AsteroidBody, int>();

    /// <summary>Gives every streamed body the streamer doesn't know yet (a piece a split made) its own id.</summary>
    void RegisterPieces()
    {
        for (int i = 0; i < StreamedBody.All.Count; i++)
        {
            StreamedBody piece = StreamedBody.All[i];
            if (piece.Registered || !piece.TryGetComponent(out AsteroidBody body)) continue;
            Long3 sector = WorldOrigin.ToGalactic(piece.transform.position).Sector;
            var id = records.NewId(sector);
            piece.Rename(id);
            body.NoteEdited(); // it is cut from another body's voxels: it can only be saved with them
            var rock = new Rock
            {
                Id = id, Position = WorldOrigin.ToGalactic(piece.transform.position), Radius = piece.Spec.BoundingRadius,
                Family = GalaxyLayout.FieldOfSector(seed, sector)?.Family, Variant = VariantOf(id),
                IsLive = true, Live = piece, Body = body, Ready = true, SpawnFrame = Time.frameCount,
            };
            live.Add(rock);
            if (sectors.TryGetValue(sector, out Sector home))
            {
                AddRock(home, rock);
                home.LiveCount++;
            }
            else rocks[id] = rock;
            MarkWorldChanged();
        }
    }

    /// <summary>
    /// The Laser cuts a body was saved holding part-way, or null for none. The Laser cutter asks for them once a streamed body is in the
    /// world (LaserCutter.RestoreSavedCuts), because the body is made from its record by code that knows nothing about cuts.
    /// </summary>
    public static LaserCut[] SavedCuts(BodyId id)
    {
        AsteroidStreamer streamer = Active;
        BodyRecord record = streamer != null && streamer.initialised && streamer.records != null ? streamer.records.Get(id) : null;
        return record?.Cuts;
    }

    /// <summary>A streamed body was destroyed for good: it is used up, and so is its record and its saved voxels.</summary>
    void OnBodyGone(StreamedBody gone)
    {
        if (!initialised || !gone.Registered) return;
        BodyId id = gone.Id;
        records.Consume(id);
        store.DeleteVoxels(id);
        if (rocks.TryGetValue(id, out Rock rock) && rock.Live == gone) RemoveRock(rock);
        consumedTotal++;
        MarkWorldChanged();
    }

    // ------------------------------------------------------------------ removing bodies

    /// <summary>
    /// Removes the bodies that are due, within a small time budget. An edited body's voxels are saved a chunk a frame first (a big body
    /// is a few million voxels): while that goes on it stays at the front of the queue and is the frame's only work.
    /// </summary>
    // Bodies switched off by Retire, destroyed later one at a time: switching off (the hulls letting go) and destroying (the voxels freed)
    // were each a long part of one frame.
    const int DestroyAfterFrames = 2;
    readonly System.Collections.Generic.List<(GameObject go, int due)> retired = new System.Collections.Generic.List<(GameObject, int)>();

    /// <summary>Destroys the oldest switched-off body once it is due, at most one a frame and not on a frame a body was made or removed (see SpawnGapFrames).</summary>
    void DestroyRetired()
    {
        if (retired.Count == 0) return;
        int frame = Time.frameCount;
        bool bulk = retired.Count >= BulkRemoval;
        if (SpaceBodyWork && !bulk && (frame == lastRemoveFrame || frame - lastSpawnFrame < RemoveAfterSpawnFrames)) return;
        (GameObject go, int due) = retired[0];
        if (frame < due && !bulk) return;
        retired.RemoveAt(0);
        HitchLog.Tag("destroy body");
        if (go != null) Destroy(go);
        lastRemoveFrame = frame;
    }

    /// <summary>Destroys every switched-off body now (the world is closing or being reset).</summary>
    void DestroyAllRetired()
    {
        foreach ((GameObject go, int _) in retired) if (go != null) Destroy(go);
        retired.Clear();
    }

    void Unload()
    {
        if (unloadQueue.Count == 0) return;
        bool bulk = unloadQueue.Count >= BulkRemoval;
        int frame = Time.frameCount;
        if (SpaceBodyWork && !bulk && (frame - lastSpawnFrame < RemoveAfterSpawnFrames || frame == lastRemoveFrame)) return; // spaced from making (see SpawnGapFrames)
        using var marker = UnloadMarker.Auto();
        var clock = Stopwatch.StartNew();
        int done = 0;
        bool worked = false;
        while (unloadQueue.Count > 0)
        {
            if (worked && clock.Elapsed.TotalMilliseconds >= 2.0) break;
            Rock rock = unloadQueue[0];
            unloadQueue.RemoveAt(0);
            if (!rock.IsLive || rock.Body == null) continue;
            if (Retire(rock, true))
            {
                done++;
                worked = true;
                lastRemoveFrame = frame;
                if (SpaceBodyWork && !bulk) break; // one a frame
            }
            else if (rock.Saver != null)
            {
                unloadQueue.Insert(0, rock); // carry on next frame
                worked = true;
                break;
            }
        }
        if (!worked) return;
        unloadMs = (float)clock.Elapsed.TotalMilliseconds;
        workThisFrame += unloadMs;
        unloadMsMax = Mathf.Max(unloadMsMax, unloadMs);
        unloadedTotal += done;
        removedThisFrame += done;
    }

    /// <summary>Whether a body's voxels can be written out right now: every chunk generated and nothing waiting on it.</summary>
    static bool CanSave(AsteroidBody body)
    {
        foreach (VoxelGenerator g in body.Chunks)
            if (g == null || !g.IsInitialized || g.Data == null || g.VoxelTreeDirty || g.Locked || AsteroidBody.WorldPending(g)) return false;
        return body.Chunks.Count > 0;
    }

    /// <summary>
    /// Keeps what the player changed about a body: a record (and its voxels when they changed) in the world records, replacing the body's
    /// last one. Then, if remove is true, takes the body out of the world and leaves its stand-in. Returns false when the body can't be
    /// saved yet (its voxels are still changing): try again later. When the world is closing, nothing waits: what can be saved is.
    /// </summary>
    bool Retire(Rock rock, bool remove, bool closing = false)
    {
        AsteroidBody body = rock.Body;
        StreamedBody streamed = rock.Live;
        Rigidbody rb = body.GetComponent<Rigidbody>();
        Transform t = body.transform;

        GalacticPosition at = WorldOrigin.ToGalactic(rb != null ? rb.position : t.position);
        Vector3 velocity = rb != null && !rb.isKinematic ? rb.linearVelocity : Vector3.zero;
        Vector3 spin = rb != null && !rb.isKinematic ? rb.angularVelocity : Vector3.zero;
        bool moved = (at - streamed.GeneratedAt).Length > MovedMetres || velocity.sqrMagnitude > MovingSpeed * MovingSpeed;
        LaserCut[] cuts = LaserCutMemory.Snapshot(body); // Laser cuts held part-way: kept with the body, so a cut resumes when it comes back
        bool changed = streamed.FromRecord || body.Edited || moved || cuts != null || BodyWeld.IsHeld(body); // a body welded in a ship's hold is kept: the fleet save welds it back

        if (changed)
        {
            bool hadVoxels = rock.Record != null && rock.Record.HasVoxels;
            bool voxels = hadVoxels;
            bool loading = rock.Load != null && !rock.Load.IsDone;
            if (body.Edited && !(hadVoxels && savedEdits.TryGetValue(body, out int last) && last == body.EditCount))
            {
                if (loading || !CanSave(body))
                {
                    rock.Saver = null;
                    if (!closing && !(remove && WaitedLongEnough(rock))) return false;
                    Debug.LogWarning($"[Stardust] {rock.Id.Key} couldn't be saved: its voxels were still changing. Its last saved state is kept.");
                    if (!hadVoxels) changed = false; // nothing of its edits can be kept: it comes back as generated (or, for a piece, not at all)
                }
                else
                {
                    try
                    {
                        // One that something keeps changing is never done a chunk a frame: once it has waited long enough it is written in one go.
                        if (closing || (remove && rock.WaitingSince >= 0f && WaitedLongEnough(rock)))
                        {
                            rock.Saver = null;
                            BodySaves.Save(body, store.VoxelPath(rock.Id), BodySaves.Checked);
                        }
                        else
                        {
                            // A chunk a frame: false until the file is written (the caller comes back next frame).
                            rock.Saver ??= new BodySaves.Saver(body, store.VoxelPath(rock.Id), BodySaves.Checked);
                            HitchLog.Tag("save body voxels");
                            if (!rock.Saver.Step()) return false;
                            rock.Saver = null;
                        }
                        voxels = true;
                        savedTotal++;
                        savedEdits[body] = body.EditCount;
                        SaveHealth.Fine("asteroids");
                    }
                    catch (Exception e)
                    {
                        rock.Saver = null;
                        bool disk = !(e is System.IO.IOException) || (e.HResult & 0xFFFF) == 0x70 || (e.HResult & 0xFFFF) == 0x27; // not only "edited since"
                        if (disk) SaveHealth.Failed("asteroids", e);
                        if (!closing && !(remove && WaitedLongEnough(rock))) return false; // edited mid-save, say: start again later
                        Debug.LogWarning($"[Stardust] Couldn't save {rock.Id.Key}'s voxels: {e.Message}");
                        if (!hadVoxels) changed = false;
                    }
                }
            }

            if (changed)
            {
                var record = new BodyRecord
                {
                    Id = rock.Id, Position = at, Rotation = new Quat4(t.rotation.x, t.rotation.y, t.rotation.z, t.rotation.w),
                    Velocity = WorldOrigin.ToDouble3(velocity), AngularVelocity = WorldOrigin.ToDouble3(spin),
                    HasVoxels = voxels, Spec = streamed.Spec, Cuts = cuts,
                };
                records.Put(record);
                rock.Record = record;
                rock.Position = at;
                rock.Rotation = record.Rotation;
                rock.Velocity = record.Velocity;
                rock.AngularVelocity = record.AngularVelocity;
                MarkWorldChanged();
            }
        }

        if (!remove) return true;
        rock.WaitingSince = -1f;
        savedEdits.Remove(body);
        streamed.Unloading = true;
        var destroyClock = Stopwatch.StartNew();
        if (closing || !SpaceBodyWork) body.Unload();
        else
        {
            body.SwitchOffForUnload(); // destroyed a few frames from now (DestroyRetired), so its teardown isn't in this frame too
            HitchLog.Tag("switch off body");
            retired.Add((body.gameObject, Time.frameCount + DestroyAfterFrames));
        }
        destroyMsMax = Mathf.Max(destroyMsMax, (float)destroyClock.Elapsed.TotalMilliseconds);
        live.Remove(rock);
        if (rock.Sector != null) { rock.Sector.LiveCount--; rock.Sector.Dirty = true; }
        rock.IsLive = false;
        rock.Live = null; rock.Body = null; rock.Load = null; rock.Ready = false;
        if (!rock.HasSource && rock.Record == null) RemoveRock(rock); // a piece that couldn't be kept
        else Rehome(rock);
        return true;
    }

    /// <summary>Starts the clock on a body that can't be saved yet; true once it has waited GiveUpSeconds.</summary>
    static bool WaitedLongEnough(Rock rock)
    {
        if (rock.WaitingSince < 0f) rock.WaitingSince = Time.unscaledTime;
        return Time.unscaledTime - rock.WaitingSince >= GiveUpSeconds;
    }

    // ------------------------------------------------------------------ the world file

    void MarkWorldChanged()
    {
        if (saveAt < 0f) saveAt = Time.unscaledTime + SaveDelay;
    }

    /// <summary>How often bodies held in a ship (welded in a cargo bay, clamped, towed) are written to the world, so a crash or a closed web tab keeps them.</summary>
    const float HeldCheckpointSeconds = 30f;
    float nextHeldCheckpoint;

    readonly System.Collections.Generic.List<Rock> checkpointing = new System.Collections.Generic.List<Rock>();

    /// <summary>
    /// Records every held body's current state (without unloading it). The fleet save welds them back by id, so each must be in the world.
    /// One body a frame, its voxels a chunk a frame, so a checkpoint never stalls a frame.
    /// </summary>
    void CheckpointHeld()
    {
        if (checkpointing.Count == 0)
        {
            if (Time.unscaledTime < nextHeldCheckpoint) return;
            nextHeldCheckpoint = Time.unscaledTime + HeldCheckpointSeconds;
            foreach (Rock rock in live)
                if (rock.IsLive && rock.Body != null && !rock.Big && BodyWeld.IsHeld(rock.Body)) checkpointing.Add(rock);
            if (checkpointing.Count == 0) return;
        }
        Rock next = checkpointing[0];
        bool ready = next.IsLive && next.Body != null && BodyWeld.IsHeld(next.Body) && (next.Load == null || next.Load.IsDone) &&
                     (!next.Body.Edited || CanSave(next.Body));
        // A body whose voxels are mid-change (or that changed mid-save) waits for the next checkpoint.
        if (!ready || Retire(next, false) || next.Saver == null) checkpointing.RemoveAt(0);
    }

    void SaveWorldWhenDue()
    {
        CheckpointHeld();
        if (saveAt < 0f || Time.unscaledTime < saveAt) return;
        saveAt = -1f;
        if (records.Dirty) store.Save(records);
    }

    // ------------------------------------------------------------------ autosaves (Autosaver)

    readonly System.Collections.Generic.List<Rock> snapshot = new System.Collections.Generic.List<Rock>();
    float snapshotBodySince;
    /// <summary>A body still being changed after this long is written in one go on the first frame its voxels are still, when it is small enough.</summary>
    const float SnapshotWaitSeconds = 3f;
    /// <summary>A body with no such frame by now is left as it was last saved.</summary>
    const float SnapshotGiveUpSeconds = 10f;
    /// <summary>The most chunks a body may have to be written in one go while playing.</summary>
    const int SnapshotChunks = 27;

    /// <summary>Starts writing every live body the player changed, as SaveAll does, but over many frames: call SnapshotStep until it returns true.</summary>
    public void BeginSnapshot()
    {
        snapshot.Clear();
        if (!initialised || records == null) return;
        foreach (Rock rock in live) if (rock.IsLive && rock.Body != null) snapshot.Add(rock);
        snapshotBodySince = -1f;
    }

    /// <summary>Works for this many milliseconds; true once every body is written.</summary>
    public bool SnapshotStep(double milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (snapshot.Count > 0)
        {
            if (clock.Elapsed.TotalMilliseconds >= milliseconds) return false;
            Rock next = snapshot[0];
            bool gone = !next.IsLive || next.Body == null || (next.Load != null && !next.Load.IsDone); // still loading: it is as it was saved
            if (!gone)
            {
                if (snapshotBodySince < 0f) snapshotBodySince = Time.unscaledTime;
                float waited = Time.unscaledTime - snapshotBodySince;
                bool oneGo = waited >= SnapshotWaitSeconds && next.Body.Chunks.Count <= SnapshotChunks;
                if (oneGo && (CanSave(next.Body) || waited >= SnapshotGiveUpSeconds)) Retire(next, false, true);
                else if (!Retire(next, false))
                {
                    if (next.Saver != null) continue; // another chunk done
                    if (oneGo || waited < SnapshotWaitSeconds) return false; // its voxels are changing: next frame
                }
            }
            snapshot.RemoveAt(0);
            snapshotBodySince = -1f;
        }
        return true;
    }

    /// <summary>Writes the world file now, if anything in it changed. False when it couldn't be.</summary>
    public bool SaveWorldNow()
    {
        if (!initialised || records == null) return true;
        saveAt = -1f;
        return !records.Dirty || store.Save(records);
    }

    /// <summary>While on, the files of bodies that are used up stay: an autosave is copying them.</summary>
    public void KeepVoxels(bool on) { if (store != null) store.KeepVoxels = on; }

    /// <summary>Keeps every live body that changed, then writes the world file. Run when the game closes.</summary>
    public void SaveAll()
    {
        if (!initialised || records == null) return;
        foreach (Rock rock in live.ToArray())
        {
            if (!rock.IsLive || rock.Body == null) continue;
            try { Retire(rock, false, true); }
            catch (Exception e) { Debug.LogException(e); } // the others are still saved
        }
        if (records.Dirty) store.Save(records);
    }

    void OnApplicationQuit() => SaveAll();
}
