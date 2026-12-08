using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// What the hyperdrive needs of the streamer. While it is on (LoadsHeld) no new live body is made: the ship passes asteroids too fast to
/// load them, so the stand-ins are all that is drawn. Bodies that fall behind unload as usual, and loading starts again when the drive has
/// stopped. And the mass lock's data: RockLook, the asteroids the generator puts along a path (AsteroidScan) whether or not they are
/// loaded, and LockZones, the moons and planets and the parked home bodies, as zones in galactic doubles.
/// </summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>Set by the hyperdrive while it runs: the streamer makes no new live bodies.</summary>
    public static bool LoadsHeld;

    /// <summary>Sectors the mass lock generates at once (a web build has no threads and does one a call).</summary>
    const int ScanTasks = 3;
    /// <summary>The scan holds this many sectors before it drops those far from the ship (it keeps those within ScanKeepSectors).</summary>
    const int ScanKeep = 300, ScanKeepSectors = 12;

    readonly List<LockZone> lockZones = new List<LockZone>();
    Long3 lockCell;
    bool lockCellKnown;
    int lockRecordsVersion = -1;

    AsteroidScan scan;
    WorldRecords scanRecords;
    readonly Dictionary<Long3, Task<GeneratedAsteroid[]>> scanTasks = new Dictionary<Long3, Task<GeneratedAsteroid[]>>();
    readonly List<Long3> scanMissing = new List<Long3>();
    readonly List<Long3> scanDone = new List<Long3>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHyperStatics() => LoadsHeld = false;

    /// <summary>
    /// The nearest asteroid on a path from a place, within the look-ahead: the generator's asteroids (the unused ones, and the records' where
    /// they were changed), from the sectors the path crosses. Sectors it doesn't have yet are generated in the background, out to scanAhead,
    /// and until the ones within the look-ahead are in, the verdict is Scanning (the way isn't known to be clear).
    /// </summary>
    public LockVerdict RockLook(GalacticPosition at, Double3 direction, double lookahead, double scanAhead)
    {
        if (generator == null || records == null) return LockVerdict.Clear;
        if (scan == null || scanRecords != records)
        {
            scan = new AsteroidScan(seed, records);
            scanRecords = records;
            scanTasks.Clear();
        }
        Harvest();
        scanMissing.Clear();
        LockVerdict verdict = scan.Look(at, direction, lookahead, scanAhead, scanMissing, out double missingAt);
        if (scanMissing.Count > 0)
        {
            // Open space is known at once and the rest is started; look again with what that settled.
            StartScans();
            verdict = scan.Look(at, direction, lookahead, scanAhead, scanMissing, out missingAt);
            scanMissing.Clear();
        }
        if (scan.Count > ScanKeep) scan.Trim(at.Sector, ScanKeepSectors, ScanKeep);
        // Anything still being generated within the look-ahead means the way isn't known to be clear.
        if (missingAt <= lookahead) return new LockVerdict(Math.Max(0.0, missingAt), Math.Max(0.0, missingAt), LockKind.Scanning);
        return verdict;
    }

    void Harvest()
    {
        if (scanTasks.Count == 0) return;
        scanDone.Clear();
        foreach (KeyValuePair<Long3, Task<GeneratedAsteroid[]>> pair in scanTasks)
        {
            if (!pair.Value.IsCompleted) continue;
            if (pair.Value.IsFaulted)
            {
                Debug.LogError($"[Stardust] Scanning sector {pair.Key} for the mass lock failed: {pair.Value.Exception.GetBaseException().Message}");
                scan.Supply(pair.Key, Array.Empty<GeneratedAsteroid>());
            }
            else scan.Supply(pair.Key, pair.Value.Result);
            scanDone.Add(pair.Key);
        }
        foreach (Long3 key in scanDone) scanTasks.Remove(key);
    }

    /// <summary>Starts generating the sectors the scan lacks, nearest first (open space needs none).</summary>
    void StartScans()
    {
        foreach (Long3 key in scanMissing)
        {
            if (scanTasks.Count >= ScanTasks) break;
            if (scanTasks.ContainsKey(key) || scan.MarkVoid(key)) continue;
            AsteroidGenerator g = generator;
            Long3 sector = key;
            scanTasks[key] = Background.Run(() => g.Generate(sector));
            if (!Background.HasThreads) { Harvest(); break; } // done already: one a call, about 10 ms
        }
        scanMissing.Clear();
    }

    /// <summary>
    /// The mass lock's zones near a place: the moons and planets the generator's data gives (below), and the hand-placed bodies parked while
    /// the ship is far from them (HomeParking): a parked body is out of the scene's physics, and the drive holds loads (so it isn't brought
    /// back), so without this the drive would fly through where the home moon or planet stands and drop out inside it.
    /// </summary>
    public IReadOnlyList<LockZone> LockZones(GalacticPosition at)
    {
        IReadOnlyList<LockZone> generated = GeneratedLockZones(at);
        HomeParking parking = HomeParking.Active;
        if (parking == null || parking.ParkedCount == 0) return generated;
        lockAll.Clear();
        lockAll.AddRange(lockZones);
        foreach (HomeParking.ParkedBody p in parking.Parked)
        {
            if (p.Body == null) continue;
            LockKind kind = p.Planet ? LockKind.Planet : p.Radius >= HomeParking.StandInMinRadius ? LockKind.Moon : LockKind.Asteroid;
            lockAll.Add(new LockZone(p.At, p.Radius, MassLock.SafeFor(kind), kind));
        }
        return lockAll;
    }

    readonly List<LockZone> lockAll = new List<LockZone>();

    /// <summary>
    /// The generator's moons and planets in the field cells around a place's cell (the 14 km cell it is in and the 26 around it, which reach
    /// further than any look-ahead). Rebuilt when the place moves to another cell.
    /// </summary>
    IReadOnlyList<LockZone> GeneratedLockZones(GalacticPosition at)
    {
        Long3 cell = GalaxyLayout.CellOf(at.Sector);
        int version = records != null ? records.ConsumedCount : 0;
        if (lockCellKnown && cell == lockCell && version == lockRecordsVersion) return lockZones;
        lockCell = cell;
        lockCellKnown = true;
        lockRecordsVersion = version;
        lockZones.Clear();
        if (bigLayout == null) return lockZones;
        for (long x = -1; x <= 1; x++)
            for (long y = -1; y <= 1; y++)
                for (long z = -1; z <= 1; z++)
                {
                    Long3 key = cell + new Long3(x, y, z);
                    foreach (GeneratedAsteroid body in bigLayout.BodiesOfCell(key))
                        if (!records.IsConsumed(body.Id)) lockZones.Add(MassLock.OfBigBody(body));
                }
        return lockZones;
    }
}
