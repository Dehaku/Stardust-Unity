using UnityEngine;

/// <summary>
/// The build stats panel's preview: what the part on the cursor would change if placed there. The ship's design is copied (through its
/// save data, so the real one is never touched), the ghost's part is put in the copy, and the two copies' stats give the change, which is
/// added to the real stats (so loads the ship carries still count). Worked out again only when the ghost or the ship changes.
/// </summary>
public partial class GameHud
{
    ShipStats previewBefore, previewAfter;
    int previewKey;

    /// <summary>The ghost's part would change the ship: before and after, from the copies.</summary>
    bool Previewing => previewBefore != null && previewAfter != null;

    /// <summary>The ship the build stats are for: the one being built on (the flown ship, or one docked to it), else the flown ship.</summary>
    ShipAssembly BuiltOn => build != null && build.Active ? build.EditedAssembly : ship != null ? ship.Assembly : null;

    void UpdatePreview()
    {
        ShipAssembly assembly = BuiltOn;
        if (build == null || !build.Active || !build.GhostShown || build.Pasting || assembly == null || assembly.Design == null || assembly.Stats == null)
        {
            previewBefore = previewAfter = null;
            previewKey = 0;
            return;
        }
        int key;
        unchecked
        {
            key = (int)build.Selected * 7919 + build.Tier * 131 + build.Rotation.GetHashCode() * 31 + build.GhostOriginCell.GetHashCode() * 17
                + assembly.Design.Count * 3 + assembly.Stats.PartCount * 101 + build.EditedId * 50021 + 1;
        }
        if (key == previewKey) return;
        previewKey = key;
        previewBefore = previewAfter = null;
        ShipDesign copy = ShipDesign.FromData(assembly.Design.ToData(), out _);
        if (copy == null) return;
        ShipStats before = ShipStats.Compute(copy);
        if (copy.Place(build.Selected, build.Tier, build.Rotation, build.GhostOriginCell, out _) == null) return;
        previewBefore = before;
        previewAfter = ShipStats.Compute(copy);
    }

    /// <summary>Acceleration in a direction with the ghost's part: the real thrust and Mass plus the part's change.</summary>
    float PreviewAcceleration(ShipStats real, int dir)
    {
        float mass = real.Mass + previewAfter.Mass - previewBefore.Mass;
        float thrust = real.ThrustCapacity[dir] + previewAfter.ThrustCapacity[dir] - previewBefore.ThrustCapacity[dir];
        return mass > 0f ? thrust / mass : 0f;
    }

    /// <summary>Turning about an axis with the ghost's part: the real figure scaled as the copy's changed.</summary>
    float PreviewTurning(ShipStats real, int axis)
    {
        float b = previewBefore.MaxAngularAcceleration(axis), a = previewAfter.MaxAngularAcceleration(axis);
        return b > 0f ? real.MaxAngularAcceleration(axis) * a / b : a;
    }

    /// <summary>" → 2.6" in the preview colour when the value would change, else nothing.</summary>
    string Changed(float now, float then, string format)
    {
        if (!Previewing || now.ToString(format, Culture) == then.ToString(format, Culture)) return "";
        return " <color=#FFB340>→ " + then.ToString(format, Culture) + "</color>";
    }
}
