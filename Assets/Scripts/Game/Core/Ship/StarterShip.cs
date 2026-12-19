/// <summary>
/// The ship you start with, made by code: the 5 x 5 x 5 grinder at the front (cells 0 to 4 on each axis, its zone in front along +Z),
/// behind it a compact cluster on the centre line (a storage bay against the grinder, then a gyroscope flanked by hull, then two
/// batteries (one under the other), a solar generator as a roof over the three and the tractor beam on top of it), and twelve thrusters: two main thrusters
/// pushing forward at the back, and a pair for every other direction on the grinder's flanks beside the centre of mass, so each pair
/// pushes through it and the ship flies straight. A Builder bay under the gyroscope builds and removes parts, and the cockpit, the ship's
/// anchor and a second dock for one drone, stands on top of the tractor beam looking forward along the grinder's top. Two radiators,
/// two photon thrusters, a Fabricator and an Electrolysis came with milestone 7. About 4 m/s² every way on 1,600 Mass.
/// </summary>
public static class StarterShip
{
    public static ShipDesign Create()
    {
        var d = new ShipDesign();
        void Add(PartKind kind, Rot24 rot, int x, int y, int z)
        {
            ShipPart p = d.Place(kind, rot, new Int3(x, y, z), out string why);
            if (p == null) throw new System.InvalidOperationException($"Starter ship: {kind} at ({x}, {y}, {z}): {why}");
        }
        Rot24 face(int x, int y, int z) => Rot24.Facing(new Int3(x, y, z));
        Rot24 id = Rot24.Identity;

        Add(PartKind.Grinder, id, 0, 0, 0);

        // The cluster behind the grinder, on its centre line (x 2, y 2).
        Add(PartKind.StorageBay, id, 2, 2, -1);
        Add(PartKind.Gyroscope, id, 2, 2, -2);
        Add(PartKind.Hull, id, 1, 2, -2);
        Add(PartKind.Hull, id, 3, 2, -2);
        Add(PartKind.Battery, id, 2, 2, -3);
        Add(PartKind.Battery, id, 2, 1, -3);   // a second one under it, beside the Builder bay
        // A 3 x 3 panel lying flat as a roof over the cluster, its face up.
        Add(PartKind.SolarGenerator, Rot24.About(Int3.Right, -1), 1, 3, -3);
        Add(PartKind.TowingTether, id, 2, 4, -2);
        Add(PartKind.BuilderBay, id, 2, 1, -2);
        Add(PartKind.Cockpit, id, 2, 5, -2);
        Add(PartKind.SensorArray, id, 2, 5, -1);   // reads bodies under the reticle (the Towing Tether no longer does)

        // Two main thrusters at the back, pushing forward.
        Add(PartKind.Thruster, face(0, 0, 1), 1, 2, -3);
        Add(PartKind.Thruster, face(0, 0, 1), 3, 2, -3);

        // A pair for each other direction, on the grinder's flanks next to the centre of mass (about z 2). A thruster pushes along its
        // facing and breathes out behind it, so the one that pushes up hangs under the grinder and so on.
        for (int z = 1; z <= 2; z++)
        {
            Add(PartKind.Thruster, face(0, 1, 0), 2, -1, z);   // up, under the grinder
            Add(PartKind.Thruster, face(0, -1, 0), 2, 5, z);   // down, on top of it
            Add(PartKind.Thruster, face(1, 0, 0), -1, 2, z);   // right, on its left side
            Add(PartKind.Thruster, face(-1, 0, 0), 5, 2, z);   // left, on its right side
        }
        // Back: one on top and one underneath, forward of the centre of mass, so their pitch cancels.
        Add(PartKind.Thruster, face(0, 0, -1), 2, 5, 3);
        Add(PartKind.Thruster, face(0, 0, -1), 2, -1, 3);

        // Milestone 7 kit: a radiator on the outside of each hull block, facing out, and two photon thrusters beside the main ones
        // (forward, on electricity, for when the propellant runs out), and a Fabricator and an Electrolysis either side of the Builder bay.
        Add(PartKind.Radiator, face(-1, 0, 0), 0, 2, -2);
        Add(PartKind.Radiator, face(1, 0, 0), 4, 2, -2);
        Add(PartKind.PhotonThruster, face(0, 0, 1), 0, 2, -3);
        Add(PartKind.PhotonThruster, face(0, 0, 1), 4, 2, -3);
        Add(PartKind.Fabricator, id, 1, 1, -2);
        Add(PartKind.Electrolysis, id, 3, 1, -2);
        return d;
    }

    /// <summary>
    /// Gives a ship that has no Builder bay (or cockpit: anything that holds drones) one (an older save): on the first free cell that touches
    /// it and isn't a thruster's exhaust cell, so that parts can be built on it at all. Does nothing if it already has a drone dock.
    /// </summary>
    public static void EnsureBay(ShipDesign design)
    {
        foreach (ShipPart p in design.Parts) if (p.Def.HoldsDrones) return;
        var exhaust = new System.Collections.Generic.HashSet<Int3>();
        foreach (ShipPart p in design.Parts) if (p.Kind == PartKind.Thruster) exhaust.Add(p.Origin - p.Facing);
        Int3 min = new Int3(int.MaxValue, int.MaxValue, int.MaxValue), max = new Int3(int.MinValue, int.MinValue, int.MinValue);
        foreach (ShipPart p in design.Parts) { min = Int3.Min(min, p.Origin); max = Int3.Max(max, p.End); }
        for (int z = min.Z - 1; z <= max.Z; z++)
        for (int y = min.Y - 1; y <= max.Y; y++)
        for (int x = min.X - 1; x <= max.X; x++)
        {
            var cell = new Int3(x, y, z);
            if (exhaust.Contains(cell) || !design.CanPlace(PartKind.BuilderBay, Rot24.Identity, cell, out _)) continue;
            design.Place(PartKind.BuilderBay, Rot24.Identity, cell);
            return;
        }
    }
}
