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

    /// <summary>
    /// The small drill ship of the "Start from (Almost) Nothing" start: Drill 1 without its Transport bay (a battery in its place keeps the drill on the
    /// ship): a cockpit, photon thrusters for all six directions, a gyroscope, two batteries, a storage bay, a radiator, two solar panels and a tier 1 drill.
    /// </summary>
    public static ShipDesign SmallDrillVessel()
    {
        var d = new ShipDesign();
        void Add(PartKind kind, int rot, int x, int y, int z)
        {
            if (d.Place(kind, 1, Rot24.FromIndex(rot), new Int3(x, y, z), out string why) == null) throw new System.InvalidOperationException($"Small drill vessel: {kind} at ({x}, {y}, {z}): {why}");
        }
        Add(PartKind.Cockpit, 0, 0, 0, 0);
        Add(PartKind.PhotonThruster, 4, -1, 0, 0);
        Add(PartKind.PhotonThruster, 5, 1, 0, 0);
        Add(PartKind.PhotonThruster, 8, 0, -1, 0);
        Add(PartKind.PhotonThruster, 9, 0, 1, 0);
        Add(PartKind.Gyroscope, 0, 1, 0, 1);
        Add(PartKind.Battery, 0, -1, 0, 1);
        Add(PartKind.StorageBay, 0, 1, 0, -1);
        Add(PartKind.Radiator, 0, -1, 1, 0);
        Add(PartKind.SolarGenerator, 14, -1, 1, -3);
        Add(PartKind.SolarGenerator, 12, -1, -1, -3);
        Add(PartKind.PhotonThruster, 23, -1, 0, 2);
        Add(PartKind.PhotonThruster, 23, 1, 0, 2);
        Add(PartKind.Battery, 22, 0, 0, 1);
        Add(PartKind.Drill, 22, 0, 0, 2);
        Add(PartKind.PhotonThruster, 22, 0, 0, -1);
        return d;
    }

    /// <summary>Where the small drill ship's drill sits, in cells.</summary>
    public static readonly Int3 SmallDrillCell = new Int3(0, 0, 2);

    /// <summary>Where the drill sits, in cells.</summary>
    public static readonly Int3 DrillCell = new Int3(0, 0, 3);

    // ---------------------------------------------------------------- milestone 17: the three docking ships
    // Their roles (the user, 2026-12-22): Clamp 1 moves bodies (it goes out, takes small ones and brings them to the grinder). Tug 1 moves ships: it is
    // the big engine of the docked group (thrust for the heavy grinder and its processed mass, and the Hyperdrive). The Tug does not move bodies.

    public const string GrinderName = "Grinder 1", ClampName = "Clamp 1", ClampTwoName = "Clamp 2", TugName = "Tug 1";

    /// <summary>Where each ship's docking arms are, in cells. The Grinder's rear arm takes the Tug, its right-hand flank arm Clamp 1 and its left one Clamp 2.</summary>
    public static readonly Int3 GrinderRearArm = new Int3(2, 2, -4), GrinderFlankArm = new Int3(5, 2, 3), GrinderLeftArm = new Int3(-1, 2, 3);
    public static readonly Int3 ClampArmCell = new Int3(0, 1, 2), ClampTwoArmCell = new Int3(2, 1, 2), TugArmCell = new Int3(2, 2, 0);

    static ShipDesign Build(string label, System.Action<System.Action<PartKind, int, int, int, int>> fill)
    {
        var d = new ShipDesign();
        // rot: 0 identity, otherwise the Rot24 index
        fill((kind, rot, x, y, z) =>
        {
            if (d.Place(kind, 1, Rot24.FromIndex(rot), new Int3(x, y, z), out string why) == null) throw new System.InvalidOperationException($"{label}: {kind} at ({x}, {y}, {z}): {why}");
        });
        return d;
    }

    static int Face(int x, int y, int z) => Rot24.Facing(new Int3(x, y, z)).Index;
    static int Flat => Rot24.About(Int3.Right, -1).Index;

    /// <summary>
    /// Grinder 1: the 5 x 5 x 5 Grinder at the front (its zone along +Z), a cluster behind on the centre line (two storage bays, a gyroscope, three batteries,
    /// a solar roof and two radiators), a Transport bay under the gyroscope (it can send its ore to a station), the cockpit on top, photon thrusters for all six directions on its flanks (every exhaust runs clear of the grinder and of
    /// the docked ships) and three docking arms: rear (the Tug), right flank near the front (Clamp 1) and left flank (Clamp 2).
    /// </summary>
    public static ShipDesign GrinderVessel() => Build("Grinder 1", add =>
    {
        add(PartKind.Grinder, 0, 0, 0, 0);
        add(PartKind.StorageBay, 0, 2, 2, -1);
        add(PartKind.StorageBay, 0, 2, 1, -1);
        add(PartKind.Gyroscope, 0, 2, 2, -2);
        add(PartKind.Battery, 0, 2, 2, -3);
        add(PartKind.Battery, 0, 1, 2, -3);
        add(PartKind.Battery, 0, 3, 2, -3);
        add(PartKind.SolarGenerator, Flat, 1, 3, -3);
        add(PartKind.Radiator, Face(-1, 0, 0), 1, 2, -2);
        add(PartKind.Radiator, Face(1, 0, 0), 3, 2, -2);
        add(PartKind.Cockpit, 0, 2, 5, 2);
        add(PartKind.TransportBay, 0, 2, 1, -2);                 // under the gyroscope, against a storage bay: sends the ore to a station
        add(PartKind.DockingArm, Face(0, 0, -1), 2, 2, -4);
        add(PartKind.DockingArm, Face(1, 0, 0), 5, 2, 3);
        add(PartKind.DockingArm, Face(-1, 0, 0), -1, 2, 3);
        add(PartKind.PhotonThruster, Face(0, 0, 1), -1, 4, 0);   // forward, out the back along the flanks (the Tug sits behind the rear arm)
        add(PartKind.PhotonThruster, Face(0, 0, 1), 5, 4, 0);
        add(PartKind.PhotonThruster, Face(0, 0, -1), 1, 5, 4);   // back, over and under the grinder
        add(PartKind.PhotonThruster, Face(0, 0, -1), 3, 5, 4);
        add(PartKind.PhotonThruster, Face(0, 0, -1), 1, -1, 4);
        add(PartKind.PhotonThruster, Face(0, 0, -1), 3, -1, 4);
        add(PartKind.PhotonThruster, Face(0, 1, 0), 1, -1, 2);   // up, under the grinder
        add(PartKind.PhotonThruster, Face(0, 1, 0), 3, -1, 2);
        add(PartKind.PhotonThruster, Face(0, -1, 0), 1, 5, 1);   // down, on top
        add(PartKind.PhotonThruster, Face(0, -1, 0), 3, 5, 1);
        add(PartKind.PhotonThruster, Face(1, 0, 0), -1, 0, 2);   // right, on the left flank, off Clamp 2's rows
        add(PartKind.PhotonThruster, Face(1, 0, 0), -1, 4, 2);
        add(PartKind.PhotonThruster, Face(-1, 0, 0), 5, 0, 2);   // left, on the right flank, off the Clamp ship's rows
        add(PartKind.PhotonThruster, Face(-1, 0, 0), 5, 4, 2);
    });

    /// <summary>
    /// Clamp 1, the ship that moves bodies: it goes out for small rocks and brings them to the grinder. Two Mooring clamps and a docking arm on its left
    /// side (so docked on the Grinder's right flank, the clamps sit ahead of the grinder's face and hold a rock there), a tractor beam at its nose (the
    /// Fetch order tows with it), a cockpit, gyroscope, two batteries, a solar roof and a radiator on its right side.
    /// It flies on chemical thrusters in all six directions (a bay under the battery holds their propellant), with a photon thruster ahead and back for when
    /// that runs out. On photon thrusters alone the Fetch order could only take rocks up to 40 Mass (FetchRules.TowLimit; now over 800), and they and the
    /// tractor beam together drained the battery on the first trip: the beam alone draws less than the solar roof makes.
    /// </summary>
    public static ShipDesign ClampVessel() => ClampVessel(false);

    /// <summary>Clamp 2: Clamp 1 mirrored (its clamps and docking arm on its right side), for the grinder's left flank.</summary>
    public static ShipDesign SecondClampVessel() => ClampVessel(true);

    static ShipDesign ClampVessel(bool mirrored) => Build(mirrored ? ClampTwoName : ClampName, place =>
    {
        // Mirrored: every cell across the centre line (x = 1), and what faces left faces right.
        void add(PartKind kind, int rot, int x, int y, int z) => place(kind, rot, mirrored && kind != PartKind.SolarGenerator ? 2 - x : x, y, z);
        int left = Face(mirrored ? 1 : -1, 0, 0), right = Face(mirrored ? -1 : 1, 0, 0);
        add(PartKind.Cockpit, 0, 1, 1, 4);
        add(PartKind.Hull, 0, 1, 1, 5);
        add(PartKind.Gyroscope, 0, 1, 1, 3);
        add(PartKind.Battery, 0, 1, 1, 2);
        add(PartKind.MooringClamp, left, 0, 1, 5);
        add(PartKind.Hull, 0, 1, 1, 6);
        add(PartKind.MooringClamp, left, 0, 1, 6);
        add(PartKind.TowingTether, Face(0, 0, 1), 1, 1, 7);       // at the nose, aimed ahead: what the Fetch order tows with
        add(PartKind.DockingArm, left, 0, 1, 2);
        add(PartKind.SolarGenerator, Flat, 0, 2, 1);
        add(PartKind.Radiator, right, 2, 1, 2);          // on the right side, away from the Grinder it docks to
        add(PartKind.StorageBay, 0, 1, 0, 2);                    // the propellant for its chemical thrusters
        add(PartKind.Thruster, Face(0, 0, 1), 1, 1, 1);          // forward, on the centre line
        add(PartKind.Thruster, Face(0, 0, -1), 1, 2, 6);         // back, over and under the nose so they don't turn the ship
        add(PartKind.Thruster, Face(0, 0, -1), 1, 0, 6);
        add(PartKind.PhotonThruster, Face(0, 0, 1), 1, 0, 1);    // forward
        add(PartKind.PhotonThruster, Face(0, 0, -1), 2, 1, 5);   // back
        add(PartKind.Thruster, Face(0, 1, 0), 1, 0, 3);          // up
        add(PartKind.Thruster, Face(0, -1, 0), 1, 2, 5);         // down
        add(PartKind.Thruster, right, 0, 1, 4);          // right
        add(PartKind.Thruster, left, 2, 1, 3);         // left
        add(PartKind.Battery, 0, 1, 0, 4);                       // a second one, under the cockpit
    });

    /// <summary>The propellant Tug 1 and Clamp 1 start with in their storage bays (500 fit).</summary>
    public const float TugPropellant = 400f, ClampPropellant = 400f;

    /// <summary>Tug 1, the docked group's big engine (it tugs ships, not bodies): nine forward chemical thrusters (their propellant in a storage bay), a tractor beam over its docking arm, a Hyperdrive, three batteries, a solar roof, four radiators and two gyroscopes, the cockpit, and a docking arm at the front. Reverse thrusters hang below so their exhaust clears the Grinder ship it pushes.</summary>
    public static ShipDesign TugVessel() => Build("Tug 1", add =>
    {
        add(PartKind.DockingArm, Face(0, 0, 1), 2, 2, 0);
        add(PartKind.TowingTether, Face(0, 0, 1), 2, 3, 0); // a spare tractor beam over the arm, aimed ahead (fetching bodies is Clamp 1's job)
        add(PartKind.Cockpit, 0, 2, 2, -1);
        add(PartKind.Gyroscope, 0, 2, 3, -1);
        add(PartKind.Gyroscope, 0, 2, 1, -1);
        add(PartKind.Hyperdrive, 0, 2, 2, -2);
        add(PartKind.Battery, 0, 1, 2, -2);
        add(PartKind.Battery, 0, 3, 2, -2);
        add(PartKind.Battery, 0, 2, 2, -3);
        add(PartKind.StorageBay, 0, 2, 1, -2);                  // the propellant for its chemical thrusters
        add(PartKind.SolarGenerator, Flat, 1, 4, -3);
        add(PartKind.Radiator, Face(-1, 0, 0), 1, 2, -1);
        add(PartKind.Radiator, Face(1, 0, 0), 3, 2, -1);
        add(PartKind.Radiator, Face(-1, 0, 0), 1, 2, -3);
        add(PartKind.Radiator, Face(1, 0, 0), 3, 2, -3);
        foreach (int y in new[] { 2, 1, 3 }) foreach (int x in new[] { 2, 1, 3 }) add(PartKind.Thruster, Face(0, 0, 1), x, y, -4); // forward, out the back
        add(PartKind.Thruster, Face(0, 1, 0), 0, 2, -4);   // up
        add(PartKind.Thruster, Face(0, 1, 0), 4, 2, -4);
        add(PartKind.Thruster, Face(0, -1, 0), 0, 3, -4);  // down
        add(PartKind.Thruster, Face(0, -1, 0), 4, 3, -4);
        add(PartKind.Thruster, Face(1, 0, 0), -1, 2, -4);  // right
        add(PartKind.Thruster, Face(-1, 0, 0), 5, 2, -4);  // left
        add(PartKind.Hull, 0, 2, 0, -1);                          // a column down to the reverse thrusters
        add(PartKind.Hull, 0, 2, -1, -1);
        add(PartKind.Hull, 0, 2, -2, -1);
        add(PartKind.Thruster, Face(0, 0, -1), 1, -2, -1); // back
        add(PartKind.Thruster, Face(0, 0, -1), 3, -2, -1);
    });

    /// <summary>
    /// The three ships docked, in the Grinder's frame: the Tug behind it on its rear arm, the Clamp ship on its right flank arm (parallel, noses level, so the Clamp ship's
    /// jaws are ahead of the grinder's face). Fills both links' poses (ship B in ship A's frame) and the arm part ids.
    /// </summary>
    public static void DockedArrangement(ShipDesign grinder, ShipDesign clamp, ShipDesign tug, out DockLinkData tugLink, out DockLinkData clampLink)
    {
        tugLink = LinkOf(grinder, GrinderRearArm, tug, TugArmCell);
        clampLink = LinkOf(grinder, GrinderFlankArm, clamp, ClampArmCell);
    }

    /// <summary>Clamp 2 on the Grinder's left flank arm, the mirror of Clamp 1.</summary>
    public static DockLinkData SecondClampLink(ShipDesign grinder, ShipDesign clampTwo) => LinkOf(grinder, GrinderLeftArm, clampTwo, ClampTwoArmCell);

    static DockLinkData LinkOf(ShipDesign a, Int3 cellA, ShipDesign b, Int3 cellB)
    {
        ShipPart armA = a.PartAt(cellA), armB = b.PartAt(cellB);
        Rot24 r = DockRules.Candidates(armA.Facing, armB.Facing)[0];
        // the first candidate is the turn about the arm axis that keeps the ships parallel (index order: identity comes first when it is one)
        foreach (Rot24 c in DockRules.Candidates(armA.Facing, armB.Facing)) if (c == Rot24.Identity) r = c;
        Vec3 t = DockRules.Offset(armA, armB, r);
        return new DockLinkData { ax = cellA.X, ay = cellA.Y, az = cellA.Z, bx = cellB.X, by = cellB.Y, bz = cellB.Z, rot = r.Index, tx = t.X, ty = t.Y, tz = t.Z };
    }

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

    public const string PathfinderName = "Pathfinder";

    /// <summary>
    /// The Fleet start's big ship, Pathfinder: the Tender with a tier 3 Warp Drive (9 x 9 x 9) hung below its gyroscope. A tier 3 drive draws 3 MW while it
    /// charges, so it brings a tier 2 battery (3 x 3 x 3, about 280 MJ) beside the Tender's own, a tier 2 solar panel (5 x 5) over it to refill that, and a
    /// second radiator. The drive reaches 625 km a warp; the photon thrusters are the Tender's, so the ship flies but slowly (it is for warping).
    /// </summary>
    public static ShipDesign PathfinderVessel()
    {
        ShipDesign d = TestVessel();
        void Add(PartKind kind, int tier, Rot24 rot, int x, int y, int z)
        {
            if (d.Place(kind, tier, rot, new Int3(x, y, z), out string why) == null) throw new System.InvalidOperationException($"Pathfinder: {kind} at ({x}, {y}, {z}): {why}");
        }
        Add(PartKind.WarpDrive, 3, Rot24.Identity, 1, -9, 1);        // below the gyroscope, clear of every thruster's exhaust line
        Add(PartKind.Battery, 2, Rot24.Identity, -4, 0, 1);          // against the Tender's battery
        Add(PartKind.SolarGenerator, 2, Rot24.About(Int3.Right, -1), -4, 3, 1); // flat on top of it, face up
        Add(PartKind.Radiator, 1, Rot24.Identity, 0, 1, -1);         // over the rear photon thruster
        return d;
    }
}
