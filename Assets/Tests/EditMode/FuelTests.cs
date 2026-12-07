using NUnit.Framework;

/// <summary>Propellant burn, photon thrusters and which thrusters the allocator may use (milestone 7, FUEL).</summary>
public class FuelTests
{
    static readonly Rot24 Id = Rot24.Identity;

    static ShipStats Starter() => ShipStats.Compute(StarterShip.Create());

    static void Fire(ShipStats s, Vec3 wanted, float[] throttles, bool hasPropellant = true, bool photonsPowered = true, bool[] shutdown = null)
    {
        var available = new bool[s.Thrusters.Count];
        ShipFuel.Availability(available, s, hasPropellant, photonsPowered, shutdown);
        ThrustAllocator.Allocate(s, wanted, throttles, available);
    }

    static int ForwardCount(ShipStats s, bool photon)
    {
        int n = 0;
        foreach (ThrusterSpec t in s.Thrusters) if (t.Direction == Int3.Forward && t.Photon == photon) n++;
        return n;
    }

    // ------------------------------------------------------------------ the starter ship's kit

    [Test]
    public void TheStarterShipHasTwelveChemicalAndTwoPhotonThrusters()
    {
        ShipStats s = Starter();
        Assert.AreEqual(12, s.ChemicalCount);
        Assert.AreEqual(2, s.PhotonCount);
        int photons = 0;
        foreach (ThrusterSpec t in s.Thrusters) if (t.Photon) { photons++; Assert.AreEqual(PartDef.PhotonThrust, t.MaxForce, 1e-3f); }
        Assert.AreEqual(2, photons);
        int forward = ShipDirs.Index(Int3.Forward);
        Assert.AreEqual(2 * PartDef.PhotonThrust, s.PhotonCapacity[forward], 1e-3f);
        Assert.AreEqual(6000f + 2 * PartDef.PhotonThrust, s.ThrustCapacity[forward], 1e-3f);
        for (int dir = 0; dir < ShipDirs.Count; dir++)
            if (dir != forward) Assert.AreEqual(0f, s.PhotonCapacity[dir], 0f, ShipDirs.Name(dir));
        Assert.AreEqual(2 * PartDef.PhotonThrust / s.Mass, s.MaxPhotonAcceleration(forward), 1e-5f);
    }

    // ------------------------------------------------------------------ the burn rate

    [Test]
    public void EveryThrusterFlatOutEmptiesTheStartingPropellantInAboutTwoAndAHalfMinutes()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        for (int i = 0; i < throttles.Length; i++) throttles[i] = 1f;
        float burn = ShipFuel.BurnPerSecond(s, throttles);
        Assert.AreEqual(12f / 18f, burn, 1e-4f); // twelve chemical thrusters; the photon thrusters burn nothing
        Assert.AreEqual(150f, ShipFuel.SecondsLeft(100f, burn), 0.1f);
    }

    [Test]
    public void TheBurnFollowsTheThrottleAndOnlyChemicalThrustersBurn()
    {
        ShipStats s = Starter();
        for (int i = 0; i < s.Thrusters.Count; i++)
        {
            ThrusterSpec t = s.Thrusters[i];
            if (t.Photon) Assert.AreEqual(0f, ShipFuel.BurnPerSecond(t, 1f), "photon thruster " + i);
            else
            {
                Assert.AreEqual(ShipFuel.FullBurnPerSecond, ShipFuel.BurnPerSecond(t, 1f), 1e-6f);
                Assert.AreEqual(ShipFuel.FullBurnPerSecond * 0.25f, ShipFuel.BurnPerSecond(t, 0.25f), 1e-6f);
                Assert.AreEqual(0f, ShipFuel.BurnPerSecond(t, 0f));
            }
        }
    }

    [Test]
    public void NothingBurningLastsForever()
    {
        Assert.IsTrue(float.IsPositiveInfinity(ShipFuel.SecondsLeft(100f, 0f)));
        Assert.AreEqual(0f, ShipFuel.SecondsLeft(0f, 0.5f));
    }

    [Test]
    public void SpendingTakesPropellantFromTheStorage()
    {
        ShipStats s = Starter();
        var storage = new ShipStorage();
        storage.Add(Matter.Propellant, 100f);
        var throttles = new float[s.Thrusters.Count];
        for (int i = 0; i < throttles.Length; i++) throttles[i] = 1f;
        float burned = ShipFuel.Spend(storage, s, throttles, 1f);
        Assert.AreEqual(12f / 18f, burned, 1e-4f);
        Assert.AreEqual(100f - 12f / 18f, storage.Amount(Matter.Propellant), 1e-3f);
        foreach (float t in throttles) Assert.AreEqual(1f, t); // paid in full: nothing is cut
    }

    [Test]
    public void ATankThatRunsShortCutsTheChemicalThrottlesToWhatWasPaidFor()
    {
        ShipStats s = Starter();
        var storage = new ShipStorage();
        storage.Add(Matter.Propellant, 0.25f);
        var throttles = new float[s.Thrusters.Count];
        for (int i = 0; i < throttles.Length; i++) throttles[i] = 1f;
        float burned = ShipFuel.Spend(storage, s, throttles, 1f); // wanted 0.667, held 0.25
        Assert.AreEqual(0.25f, burned, 1e-5f);
        Assert.AreEqual(0f, storage.Amount(Matter.Propellant));
        for (int i = 0; i < throttles.Length; i++)
            Assert.AreEqual(s.Thrusters[i].Photon ? 1f : 0.25f / (12f / 18f), throttles[i], 1e-4f, "thruster " + i);
    }

    [Test]
    public void AnEmptyTankGivesNoChemicalThrust()
    {
        ShipStats s = Starter();
        var storage = new ShipStorage();
        var throttles = new float[s.Thrusters.Count];
        for (int i = 0; i < throttles.Length; i++) throttles[i] = 1f;
        Assert.AreEqual(0f, ShipFuel.Spend(storage, s, throttles, 1f));
        for (int i = 0; i < throttles.Length; i++)
            Assert.AreEqual(s.Thrusters[i].Photon ? 1f : 0f, throttles[i], "thruster " + i);
    }

    // ------------------------------------------------------------------ no propellant

    [Test]
    public void WithoutPropellantTheChemicalThrustersAreUnavailable()
    {
        ShipStats s = Starter();
        var available = new bool[s.Thrusters.Count];
        ShipFuel.Availability(available, s, hasPropellant: false, photonsPowered: true, shutdown: null);
        for (int i = 0; i < available.Length; i++) Assert.AreEqual(s.Thrusters[i].Photon, available[i], "thruster " + i);
        ShipFuel.Availability(available, s, hasPropellant: true, photonsPowered: true, shutdown: null);
        foreach (bool a in available) Assert.IsTrue(a);
    }

    [Test]
    public void WithoutPropellantOnlyPhotonThrustGoesOut()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        Fire(s, new Vec3(0, 0, 3000f), throttles, hasPropellant: false); // asks for far more than the photon thrusters can give
        for (int i = 0; i < throttles.Length; i++)
            Assert.AreEqual(s.Thrusters[i].Photon ? 1f : 0f, throttles[i], 1e-5f, "thruster " + i);
        Vec3 force = ThrustAllocator.Force(s, throttles);
        Assert.AreEqual(2 * PartDef.PhotonThrust, force.Z, 1e-2f);
        Assert.AreEqual(0f, force.X, 1e-3f);
        Assert.AreEqual(0f, force.Y, 1e-3f);
    }

    [Test]
    public void WithoutPropellantAWantNothingPhotonFacesGivesNoThrust()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        Fire(s, new Vec3(0, 3000f, 0), throttles, hasPropellant: false); // up: only chemical thrusters push up
        foreach (float t in throttles) Assert.AreEqual(0f, t);
        Fire(s, new Vec3(0, 0, -3000f), throttles, hasPropellant: false); // back: the same
        foreach (float t in throttles) Assert.AreEqual(0f, t);
    }

    // ------------------------------------------------------------------ photon thrusters beside chemical ones

    [Test]
    public void PhotonThrustersTakeTheFirstShareOfAPush()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        float photon = 2 * PartDef.PhotonThrust;
        Fire(s, new Vec3(0, 0, photon * 0.5f), throttles); // within what the photon thrusters can give: no propellant at all
        for (int i = 0; i < throttles.Length; i++)
            Assert.AreEqual(s.Thrusters[i].Photon ? 0.5f : 0f, throttles[i], 1e-5f, "thruster " + i);
        Assert.AreEqual(0f, ShipFuel.BurnPerSecond(s, throttles));

        Fire(s, new Vec3(0, 0, photon + 1500f), throttles); // photons flat out, a quarter of the chemical thrusters' 6,000 N on top
        for (int i = 0; i < throttles.Length; i++)
        {
            ThrusterSpec t = s.Thrusters[i];
            float expected = t.Photon ? 1f : t.Direction == Int3.Forward ? 0.25f : 0f;
            Assert.AreEqual(expected, throttles[i], 1e-5f, "thruster " + i);
        }
        Assert.AreEqual(photon + 1500f, ThrustAllocator.Force(s, throttles).Z, 1e-2f);
    }

    [Test]
    public void ThePhotonThrustersDrawOneHundredKilowattsTimesThrottleEach()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        Assert.AreEqual(0f, ShipFuel.PhotonDraw(s, throttles));
        for (int i = 0; i < throttles.Length; i++) throttles[i] = s.Thrusters[i].Photon ? 0.5f : 1f; // the chemical ones draw no power
        Assert.AreEqual(100f, ShipFuel.PhotonDraw(s, throttles), 1e-3f);
        for (int i = 0; i < throttles.Length; i++) if (s.Thrusters[i].Photon) throttles[i] = 1f;
        Assert.AreEqual(200f, ShipFuel.PhotonDraw(s, throttles), 1e-3f);
    }

    [Test]
    public void WithoutPowerThePhotonThrustersAreOutAndTheChemicalOnesCoverThePush()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        float want = 2 * PartDef.PhotonThrust;
        Fire(s, new Vec3(0, 0, want), throttles, photonsPowered: false);
        for (int i = 0; i < throttles.Length; i++)
        {
            ThrusterSpec t = s.Thrusters[i];
            Assert.AreEqual(t.Photon ? 0f : t.Direction == Int3.Forward ? want / 6000f : 0f, throttles[i], 1e-5f, "thruster " + i);
        }
        Assert.AreEqual(want, ThrustAllocator.Force(s, throttles).Z, 1e-2f);
        Assert.AreEqual(0f, ShipFuel.PhotonDraw(s, throttles));
    }

    [Test]
    public void WithNeitherPropellantNorPowerNothingFires()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        Fire(s, new Vec3(0, 0, 9000f), throttles, hasPropellant: false, photonsPowered: false);
        foreach (float t in throttles) Assert.AreEqual(0f, t);
    }

    // ------------------------------------------------------------------ heat shutdown

    [Test]
    public void AShutDownThrusterGetsNoThrottleAndTheOthersShareItsLoad()
    {
        ShipStats s = Starter();
        var shutdown = new bool[s.Thrusters.Count];
        int off = -1;
        for (int i = 0; i < s.Thrusters.Count; i++)
            if (s.Thrusters[i].Direction == Int3.Forward && !s.Thrusters[i].Photon) { off = i; break; }
        shutdown[off] = true;
        var throttles = new float[s.Thrusters.Count];
        Fire(s, new Vec3(0, 0, 2 * PartDef.PhotonThrust + 1500f), throttles, shutdown: shutdown); // photons, then 1,500 N from the one chemical thruster left (3,000 N)
        int firing = 0;
        for (int i = 0; i < throttles.Length; i++)
        {
            ThrusterSpec t = s.Thrusters[i];
            if (i == off) Assert.AreEqual(0f, throttles[i]);
            else if (t.Direction == Int3.Forward && !t.Photon) { Assert.AreEqual(0.5f, throttles[i], 1e-5f); firing++; }
        }
        Assert.AreEqual(1, firing);
    }

    [Test]
    public void ShutDownPhotonThrustersAreLeftOutOfTheShare()
    {
        ShipStats s = Starter();
        var shutdown = new bool[s.Thrusters.Count];
        int photonOff = -1;
        for (int i = 0; i < s.Thrusters.Count; i++) if (s.Thrusters[i].Photon) { photonOff = i; break; }
        shutdown[photonOff] = true;
        var throttles = new float[s.Thrusters.Count];
        Fire(s, new Vec3(0, 0, PartDef.PhotonThrust), throttles, shutdown: shutdown); // exactly what the one working photon thruster gives
        for (int i = 0; i < throttles.Length; i++)
        {
            ThrusterSpec t = s.Thrusters[i];
            float expected = i == photonOff ? 0f : t.Photon ? 1f : 0f;
            Assert.AreEqual(expected, throttles[i], 1e-5f, "thruster " + i);
        }
        Assert.AreEqual(PartDef.PhotonThrust, ThrustAllocator.Force(s, throttles).Z, 1e-2f);
    }

    [Test]
    public void EveryForwardThrusterHotMeansNoForwardThrust()
    {
        ShipStats s = Starter();
        var shutdown = new bool[s.Thrusters.Count];
        for (int i = 0; i < s.Thrusters.Count; i++) shutdown[i] = s.Thrusters[i].Direction == Int3.Forward;
        Assert.AreEqual(2, ForwardCount(s, photon: true));
        Assert.AreEqual(2, ForwardCount(s, photon: false));
        var throttles = new float[s.Thrusters.Count];
        Fire(s, new Vec3(0, 0, 5000f), throttles, shutdown: shutdown);
        Assert.AreEqual(0f, ThrustAllocator.Force(s, throttles).Z, 1e-3f);
        foreach (float t in throttles) Assert.AreEqual(0f, t);
    }

    [Test]
    public void ABlockedThrusterStaysOutWhateverIsAvailable()
    {
        var d = new ShipDesign();
        d.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        d.Place(PartKind.PhotonThruster, Rot24.Facing(Int3.Forward), new Int3(0, 0, -1));
        d.Place(PartKind.Hull, Id, new Int3(0, 0, -2)); // fills the cell behind the photon thruster: its beam is blocked
        ShipStats s = ShipStats.Compute(d);
        Assert.AreEqual(1, s.BlockedThrusters);
        var throttles = new float[] { 1f };
        Fire(s, new Vec3(0, 0, 100f), throttles);
        Assert.AreEqual(0f, throttles[0]);
    }

    [Test]
    public void AllocatingWithNoAvailabilityListUsesEveryThruster()
    {
        ShipStats s = Starter();
        var throttles = new float[s.Thrusters.Count];
        float want = 2 * PartDef.PhotonThrust + 3000f;
        ThrustAllocator.Allocate(s, new Vec3(0, 0, want), throttles);
        Assert.AreEqual(want, ThrustAllocator.Force(s, throttles).Z, 1e-2f);
    }
}
