/// <summary>
/// The test vessel a game with no fleet save starts with: the smallest ship that flies in all six directions, turns on all three axes and
/// runs on its own power forever with no propellant. A cockpit with a photon thruster on each of its six faces (each on the side away from where it
/// pushes, so its exhaust is clear), a gyroscope, a battery and a storage bay on the corners, and a solar generator on the gyroscope.
/// Part C adds the drill to a copy of this.
/// </summary>
public static class StarterFleet
{
    public const string Name = "Tender";

    /// <summary>The drill ship's name (the first one; later ones are named by the roster).</summary>
    public const string DrillName = "Drill 1";

    /// <summary>
    /// The drill ship a game starts with: the player's own Drill 1, as designed on 2026-12-09 (the default driller). A Mining Drill leads the ship
    /// with a Transport bay and a battery behind it, two solar panels at the back, a radiator, and photon thrusters for all six directions.
    /// Parts: kind, tier, rotation index (Rot24), cell.
    /// </summary>
    public static ShipDesign DrillVessel()
    {
        var d = new ShipDesign();
        void Add(PartKind kind, int tier, int rot, int x, int y, int z)
        {
            if (d.Place(kind, tier, Rot24.FromIndex(rot), new Int3(x, y, z), out string why) == null) throw new System.InvalidOperationException($"Drill vessel: {kind} at ({x}, {y}, {z}): {why}");
        }
        Add(PartKind.Cockpit, 1, 0, 0, 0, 0);
        Add(PartKind.PhotonThruster, 1, 4, -1, 0, 0);
        Add(PartKind.PhotonThruster, 1, 5, 1, 0, 0);
        Add(PartKind.PhotonThruster, 1, 8, 0, -1, 0);
        Add(PartKind.PhotonThruster, 1, 9, 0, 1, 0);
        Add(PartKind.Gyroscope, 1, 0, 1, 0, 1);
        Add(PartKind.Battery, 1, 0, -1, 0, 1);
        Add(PartKind.StorageBay, 1, 0, 1, 0, -1);
        Add(PartKind.Radiator, 1, 0, -1, 1, 0);
        Add(PartKind.SolarGenerator, 1, 14, -1, 1, -3);
        Add(PartKind.SolarGenerator, 1, 12, -1, -1, -3);
        Add(PartKind.PhotonThruster, 1, 23, -1, 0, 2);
        Add(PartKind.PhotonThruster, 1, 23, 1, 0, 2);
        Add(PartKind.TransportBay, 1, 23, 0, 0, 1);
        Add(PartKind.Battery, 1, 22, 0, 0, 2);
        Add(PartKind.Drill, 1, 22, 0, 0, 3);
        Add(PartKind.PhotonThruster, 1, 22, 0, 0, -1);
        return d;
    }

    /// <summary>Where the drill sits, in cells.</summary>
    public static readonly Int3 DrillCell = new Int3(0, 0, 3);

    public static ShipDesign TestVessel()
    {
        var d = new ShipDesign();
        void Add(PartKind kind, Rot24 rot, int x, int y, int z)
        {
            if (d.Place(kind, rot, new Int3(x, y, z), out string why) == null) throw new System.InvalidOperationException($"Test vessel: {kind} at ({x}, {y}, {z}): {why}");
        }
        Rot24 face(int x, int y, int z) => Rot24.Facing(new Int3(x, y, z));
        Add(PartKind.Cockpit, Rot24.Identity, 0, 0, 0);
        Add(PartKind.PhotonThruster, face(0, 0, 1), 0, 0, -1);
        Add(PartKind.PhotonThruster, face(0, 0, -1), 0, 0, 1);
        Add(PartKind.PhotonThruster, face(1, 0, 0), -1, 0, 0);
        Add(PartKind.PhotonThruster, face(-1, 0, 0), 1, 0, 0);
        Add(PartKind.PhotonThruster, face(0, 1, 0), 0, -1, 0);
        Add(PartKind.PhotonThruster, face(0, -1, 0), 0, 1, 0);
        Add(PartKind.Gyroscope, Rot24.Identity, 1, 0, 1);
        Add(PartKind.Battery, Rot24.Identity, -1, 0, 1);
        Add(PartKind.StorageBay, Rot24.Identity, 1, 0, -1);
        // A 3 x 3 panel lying flat above the gyroscope, its face up (clear of every thruster's exhaust line).
        Add(PartKind.SolarGenerator, Rot24.About(Int3.Right, -1), 1, 1, 1);
        // One radiator on top of the left thruster: the ship sheds the heat of its thrusters and (on the drill ship) the drill. A drill at full makes 20 kW a block, which passes the 150 C shutdown of the thrusters within minutes without one.
        Add(PartKind.Radiator, Rot24.Identity, -1, 1, 0);
        return d;
    }
}
