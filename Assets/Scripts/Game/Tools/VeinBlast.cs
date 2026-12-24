using UnityEngine;

/// <summary>
/// What a Vein or Seam charge does when its fuse runs out (ChargeBlast hands them here; they never chain with other charges).
///
/// A Vein charge follows the vein of the element it sits on (ChargeRules.VeinReach at most), blasts out a sphere just big enough to hold that
/// vein, and leaves the vein floating free as a body of that one element. A Seam charge blows its whole body apart: the cover rock (regolith,
/// basalt, water ice, ammonia) is destroyed, and every cluster of one element becomes a body of its own. Both throw one chip per destroyed
/// voxel (up to ChargeRules.MaxBlastChips), in the destroyed voxel's element. The cuts are BodyRefill.ExtractVein and ExtractSeams.
///
/// Floating origin: everything is worked out from this frame's transforms and used the same frame.
/// </summary>
public static class VeinBlast
{
    /// <summary>Sets the charge off. False when its body can't be cut this frame (nothing has happened; ask again next frame).</summary>
    public static bool TryDetonate(Charge charge)
    {
        if (charge == null || charge.State != Charge.Stage.Stuck) return true;
        AsteroidBody host = charge.HostBody;
        Vector3 point = charge.transform.position, normal = charge.Normal;
        if (host == null)
        {
            // On a station or a loose piece: a plain bang, nothing cut.
            ChargeBlast.Explode(point, normal, charge.NominalRadius, Grey);
            ChargeBlast.HurtSphere(point, charge.NominalRadius);
            charge.Spend();
            return true;
        }

        float chipSpeed = ChargeBlast.Tuning.chipSpeed * 1.6f;
        ExtractResult result = charge.Kind == ChargeKind.Seam
            ? BodyRefill.ExtractSeams(host, point, normal, chipSpeed)
            : BodyRefill.ExtractVein(host, point, normal, ChargeRules.VeinReach(charge.Blocks), chipSpeed);
        if (result.Outcome == RefillOutcome.Busy) return false;
        if (result.Outcome != RefillOutcome.Done)
        {
            if (charge.Kind == ChargeKind.Seam && !ChargeRules.SeamWorksOn(host.VisibleMass))
                Debug.Log($"[Charge] A Seam charge can't split {host.name}: it is a planet.");
            ChargeBlast.Fizzle(charge);
            return true;
        }

        Color rock = AsteroidOres.UiColor(result.Dust);
        Color dust = Color.Lerp(new Color(rock.r, rock.g, rock.b), Grey, 0.45f);
        // The flash and boom are sized to the blast, but no smaller than the charge's own.
        float radius = Mathf.Max(result.Radius, charge.NominalRadius);
        try
        {
            ChargeBlast.Explode(result.Centre, normal, radius, dust);
            ChargeBlast.HurtSphere(result.Centre, result.Radius);
        }
        finally { charge.Spend(); } // the rock is cut: it must not go off again next frame
        Debug.Log($"[Charge] {charge.Kind} charge on {host.name}: {result.Bodies.Count} bodies ({result.BodyMass:0} Mass, {result.Matter}), " +
                  $"{result.Destroyed} voxels destroyed, {result.Chips} chips, blast {result.Radius:0.0} m.");
        return true;
    }

    static readonly Color Grey = new Color(0.6f, 0.58f, 0.55f);
}
