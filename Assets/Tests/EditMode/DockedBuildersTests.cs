using NUnit.Framework;

/// <summary>Docked ships lend each other their Builder drones (DronePool): a ship with no bay is built by the drones of the ship it is docked to.</summary>
public class DockedBuildersTests
{
    static readonly Rot24 Id = Rot24.Identity;
    const int A = 4, B = 7;

    /// <summary>Ship A: a hull and a Builder bay. Ship B: no bay at all, a built hull and a scaffold beside it.</summary>
    static void Ships(out ShipDesign a, out ShipPart bay, out ShipDesign b, out ShipPart scaffold)
    {
        a = new ShipDesign();
        a.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        bay = a.Place(PartKind.BuilderBay, Id, new Int3(1, 0, 0));
        b = new ShipDesign();
        b.Place(PartKind.Hull, Id, new Int3(0, 0, 0));
        scaffold = b.Place(PartKind.Hull, Id, new Int3(1, 0, 0));
        scaffold.Built = false;
    }

    static DronePool Dock(BuilderQueue qa, BuilderQueue qb)
    {
        var pool = new DronePool();
        pool.Begin();
        pool.Add(A, qa, DockPose.Identity);
        pool.Add(B, qb, new DockPose(Id, new Vec3(5f, 0f, 0f))); // B sits 5 m along x from A
        return pool;
    }

    static void Step(BuilderQueue qa, BuilderQueue qb, float seconds)
    {
        for (float t = 0f; t < seconds; t += 0.05f) { qa.Update(0.05f, true); qb.Update(0.05f, true); }
    }

    [Test]
    public void AShipWithNoBayIsBuiltByTheDronesOfTheShipItIsDockedTo()
    {
        Ships(out ShipDesign a, out ShipPart bay, out ShipDesign b, out ShipPart scaffold);
        var qa = new BuilderQueue(a);
        var qb = new BuilderQueue(b);
        Assert.IsFalse(qb.HasBay, "undocked, B has nothing to build with");
        Dock(qa, qb);
        Assert.IsTrue(qb.HasBay);
        Assert.AreEqual(bay.Drones, qb.DroneCount, "docked, B counts A's drones");

        qb.QueueBuild(scaffold);
        qb.Update(0.01f, true);
        BuildJob job = qb.Jobs[0];
        Assert.AreEqual(BuildJobPhase.Outbound, job.Phase);
        Assert.AreEqual(A, job.BayShipId, "the drone is A's");
        Assert.AreEqual(bay.Center.X - 5f, job.Launch.X, 1e-4f, "it leaves A's bay, seen from B's frame");
        Assert.AreEqual(1, qa.OutFrom(bay), "A's bay counts the drone it lent");

        Step(qa, qb, 60f);
        Assert.IsTrue(scaffold.Built);
        Assert.AreEqual(0, qb.Jobs.Count, "the drone flew home");
        Assert.AreEqual(0, qa.OutFrom(bay));
    }

    [Test]
    public void ALentDroneIsOutForItsOwnShipToo()
    {
        Ships(out ShipDesign a, out ShipPart bay, out ShipDesign b, out _);
        var qa = new BuilderQueue(a);
        var qb = new BuilderQueue(b);
        DronePool pool = Dock(qa, qb);
        for (int i = 0; i < bay.Drones; i++)
        {
            ShipPart s = b.Place(PartKind.Hull, Id, new Int3(0, 1 + i, 0));
            s.Built = false;
            qb.QueueBuild(s);
        }
        ShipPart own = a.Place(PartKind.Hull, Id, new Int3(0, 1, 0));
        own.Built = false;
        qb.Update(0.01f, true);
        qa.QueueBuild(own);
        qa.Update(0.01f, true);
        Assert.AreEqual(bay.Drones, pool.OutFrom(A, bay.Id), "every drone is out on B");
        Assert.AreEqual(BuildJobPhase.Waiting, qa.Jobs[0].Phase, "A's own job waits for one to come home");
    }

    [Test]
    public void UndockingSendsALentDronesWorkBackToTheQueue()
    {
        Ships(out ShipDesign a, out ShipPart bay, out ShipDesign b, out ShipPart scaffold);
        var qa = new BuilderQueue(a);
        var qb = new BuilderQueue(b);
        Dock(qa, qb);
        qb.QueueBuild(scaffold);
        qb.Update(0.01f, true);
        Assert.AreEqual(BuildJobPhase.Outbound, qb.Jobs[0].Phase);

        qa.LeavePool();
        qb.LeavePool();
        qb.Update(0.05f, true);
        Assert.AreEqual(BuildJobPhase.Waiting, qb.Jobs[0].Phase, "A undocked: the scaffold waits again");
        Assert.AreEqual(0, qb.DronesBusy);
        Assert.IsFalse(scaffold.Built);
        Assert.AreEqual(0, qa.OutFrom(bay), "A's drone is home");
    }

    [Test]
    public void BaysWithTheSameIdOnTwoShipsAreKeptApart()
    {
        Ships(out ShipDesign a, out ShipPart bay, out ShipDesign b, out ShipPart scaffold);
        ShipPart bBay = b.Place(PartKind.BuilderBay, Id, new Int3(0, 1, 0)); // B has a bay of its own now
        var qa = new BuilderQueue(a);
        var qb = new BuilderQueue(b);
        DronePool pool = Dock(qa, qb);
        qb.QueueBuild(scaffold);
        qb.Update(0.01f, true);
        BuildJob job = qb.Jobs[0];
        int lender = job.BayShipId;
        int other = lender == A ? B : A;
        ShipPart used = lender == A ? bay : bBay;
        Assert.AreEqual(1, pool.OutFrom(lender, used.Id));
        Assert.AreEqual(0, pool.OutFrom(other, used.Id), "the other ship's part with the same id has no drone out");
    }
}
