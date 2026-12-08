using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the hyperdrive needs of the streamer. While it is on (LoadsHeld) no new live body is made: the ship passes asteroids too fast to
/// load them and the drive's mass lock stops it at a field's edge anyway, so the stand-ins are all that is drawn. Bodies that fall behind
/// unload as usual, and loading starts again when the drive has stopped. And LockZones: where the solid things are that the generator's data
/// knows about (asteroid fields, moons and planets), as zones the mass lock keeps clear of, worked out in galactic doubles from the layout
/// alone, so they are known whether or not a sector has been generated or a body loaded yet.
/// </summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>Set by the hyperdrive while it runs: the streamer makes no new live bodies.</summary>
    public static bool LoadsHeld;

    readonly List<LockZone> lockZones = new List<LockZone>();
    readonly Dictionary<Long3, GalaxyField> lockFields = new Dictionary<Long3, GalaxyField>();
    Long3 lockCell;
    bool lockCellKnown;
    int lockRecordsVersion = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHyperStatics() => LoadsHeld = false;

    /// <summary>
    /// The mass lock's zones near a place: those the generator's data gives (below), and the hand-placed bodies parked while the ship is
    /// far from them (HomeParking): a parked body is out of the scene's physics, and the drive holds loads (so it isn't brought back), so
    /// without this the drive would fly through where the home moon or planet stands and drop out inside it.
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
    /// The generator's zones near a place: the lobes of the asteroid fields and the moons and planets in the field cells around its cell
    /// (the 14 km cell it is in and the 26 around it, which reach further than any look-ahead). Rebuilt when the place moves to another cell.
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
        if (lockFields.Count > 200) lockFields.Clear();
        for (long x = -1; x <= 1; x++)
            for (long y = -1; y <= 1; y++)
                for (long z = -1; z <= 1; z++)
                {
                    Long3 key = cell + new Long3(x, y, z);
                    if (!lockFields.TryGetValue(key, out GalaxyField field)) lockFields[key] = field = GalaxyLayout.FieldOfCell(seed, key);
                    if (field != null) MassLock.AddField(field, lockZones);
                    if (bigLayout == null) continue;
                    foreach (GeneratedAsteroid body in bigLayout.BodiesOfCell(key))
                        if (!records.IsConsumed(body.Id)) lockZones.Add(MassLock.OfBigBody(body));
                }
        return lockZones;
    }
}
