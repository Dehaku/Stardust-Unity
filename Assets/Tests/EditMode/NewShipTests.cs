using NUnit.Framework;

/// <summary>"Build a new ship here" on a docking arm: the new ship is one Docking arm, face to face with the arm, in the cell in front of it.</summary>
public class NewShipTests
{
    static ShipPart ArmFacing(Rot24 rotation, out ShipDesign d)
    {
        d = new ShipDesign();
        d.Place(PartKind.Hull, Rot24.Identity, new Int3(0, 0, 0));
        ShipPart arm = d.Place(PartKind.DockingArm, rotation, new Int3(0, 1, 0));
        Assert.IsNotNull(arm);
        return arm;
    }

    [Test]
    public void TheNewShipIsOneArmFaceToFaceWithTheArmInTheCellInFrontOfIt()
    {
        for (int i = 0; i < Rot24.Count; i++)
        {
            ShipPart arm = ArmFacing(Rot24.FromIndex(i), out _);
            DockPose pose = DockRules.NewShipPose(arm, out ShipDesign design);
            Assert.AreEqual(1, design.Parts.Count);
            ShipPart own = design.Parts[0];
            Assert.AreEqual(PartKind.DockingArm, own.Kind);
            Vec3 face = pose.Apply(DockRules.FaceCentre(own));
            Assert.Less((face - DockRules.FaceCentre(arm)).Magnitude, 1e-4f, "the two faces touch");
            Vec3 facing = pose.Rotation.Rotate(new Vec3(own.Facing));
            Assert.AreEqual(-1f, facing.Dot(new Vec3(arm.Facing)), 1e-4f, "the faces look at each other");
            Vec3 centre = pose.Apply(own.Center);
            Vec3 front = arm.Center + new Vec3(arm.Facing);
            Assert.Less((centre - front).Magnitude, 1e-4f, "the new arm fills the cell in front of the arm");
        }
    }

    [Test]
    public void TheNewShipStaysUprightWhenItCan()
    {
        ShipPart arm = ArmFacing(Rot24.Identity, out _); // facing forward: any roll is allowed, so up stays up
        DockPose pose = DockRules.NewShipPose(arm, out _);
        Assert.AreEqual(1f, pose.Rotation.Rotate(new Vec3(0f, 1f, 0f)).Y, 1e-4f);
    }
}
