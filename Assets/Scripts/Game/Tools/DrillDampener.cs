using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The drill dampener (DampenerRules): a short field ahead of every built drill that eases a body's velocity and spin through space toward zero
/// (not toward the ship's: a ship flying at a still rock leaves it still, and a drifting rock is brought to rest where it is).
/// Runs in FixedUpdate on the ship root (player's or a vessel's). Only Rigidbody velocities are read (CLAUDE.md rule 3); nothing world-positional is kept,
/// so an origin shift changes nothing. The equal and opposite force and torque go to the ship. The field is drawn by the drill's DrillView.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class DrillDampener : MonoBehaviour, IPartPanelSource
{
    Rigidbody shipBody;
    ShipAssembly assembly;
    readonly Collider[] hits = new Collider[48];
    readonly HashSet<Rigidbody> seen = new HashSet<Rigidbody>();

    Ship ship;
    void Awake() { shipBody = GetComponent<Rigidbody>(); assembly = GetComponent<ShipAssembly>(); ship = GetComponent<Ship>(); }

    /// <summary>The dampener field of a drill is on: the drill is switched on and so is its dampener (PartState.DampenerOn).</summary>
    public bool FieldOn(ShipPart drill) => ship == null || ship.Record == null || !ship.Record.Parts.TryGet(PartKey.Of(drill), out PartState s) || (s.On && s.DampenerOn);

    public int PanelOrder => 1; // after the drill's own rows

    /// <summary>A drill's panel gets the dampener's own switch.</summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.Drill || ship == null || ship.Record == null) return;
        panel.Section("Dampener");
        panel.Toggle("Dampener field", () => ship.Record.Parts.Get(part).DampenerOn, on => { ship.Record.Parts.Get(part).DampenerOn = on; ship.Fleet?.NoteChanged(); });
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.DrillDampener.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart part in assembly.Design.Parts)
        {
            if (part.Kind != PartKind.Drill || !part.Built) continue;
            DrillView view = assembly.ViewOf(part) != null ? assembly.ViewOf(part).GetComponent<DrillView>() : null;
            bool ok = (assembly.Heat == null || !assembly.Heat.IsShutdown(part)) && FieldOn(part); // an Off drill or an Off dampener does nothing
            float acted = ok ? Act(part) : 0f;
            if (view != null) view.SetField(acted);
        }
    }

    /// <summary>Applies one drill's field. Returns 0..1, how much it did (for the glow); 0 when nothing was in it.</summary>
    float Act(ShipPart part)
    {
        Vector3 size = part.Def.SizeAt(part.Tier).ToVector3();
        float width = Mathf.Max(size.x, size.y);
        float reach = DampenerRules.Reach(width);
        float scale = DampenerRules.StrengthScale(width, part.Tier);
        float kw = DampenerRules.ExtraKwPerBlock * part.Def.ScaleAt(part.Tier);

        // The box in the ship's PHYSICS pose, like DrillWork.Overlaps: from the drill's front face (its +Z) out to the reach.
        Matrix4x4 shipToPhysics = Matrix4x4.TRS(shipBody.position, shipBody.rotation, transform.lossyScale);
        ShipAssembly.PoseOf(part.Kind, part.Tier, part.Rotation, part.Origin, out Vector3 local, out Quaternion localRot);
        Quaternion rot = shipBody.rotation * localRot;
        Vector3 centre = shipToPhysics.MultiplyPoint3x4(local);
        Vector3 faceCentre = centre + rot * new Vector3(0f, 0f, size.z * 0.5f);
        Vector3 boxCentre = faceCentre + rot * new Vector3(0f, 0f, reach * 0.5f);
        Vector3 boxHalf = new Vector3(width * DampenerRules.HalfWidthPerCell, width * DampenerRules.HalfWidthPerCell, reach * 0.5f);
        int n = Physics.OverlapBoxNonAlloc(boxCentre, boxHalf, hits, rot, ~0, QueryTriggerInteraction.Ignore);

        seen.Clear();
        float acted = 0f;
        for (int i = 0; i < n; i++)
        {
            Rigidbody rb = hits[i].attachedRigidbody;
            if (rb == null || rb == shipBody || rb.isKinematic || !seen.Add(rb)) continue;
            if (rb.GetComponent<AsteroidBody>() == null && rb.GetComponent<ChipBody>() == null) continue;
            AsteroidBody ab = rb.GetComponent<AsteroidBody>();
            if (ab != null && BodyWeld.IsHeld(ab)) continue;                       // held bodies move with the ship already
            if (!assembly.DrawPower(PowerUser.Drill, ShipPower.DampenerId, kw)) return 0f; // its own requester: a drill on the same ship asks separately

            float depth = Mathf.Max(0f, Vector3.Dot(rb.worldCenterOfMass - faceCentre, rot * Vector3.forward) - DampenerRules.BodyRadius(rb.mass)); // from the body's near side
            float weight = DampenerRules.Falloff(Mathf.Min(depth, reach * 0.99f), reach);   // a body already touching the face gets the full pull
            Vector3 relV = rb.linearVelocity;   // through space (an origin shift moves positions, never velocities)
            Vector3 relW = rb.angularVelocity;
            Vec3 f = DampenerRules.Pull(new Vec3(relV.x, relV.y, relV.z), rb.mass, DampenerRules.ForceN * scale, weight);
            Vector3 inertia = rb.inertiaTensor;
            Vec3 t = DampenerRules.Twist(new Vec3(relW.x, relW.y, relW.z), (inertia.x + inertia.y + inertia.z) / 3f, DampenerRules.TorqueNm * scale, weight);
            if (f == Vec3.Zero && t == Vec3.Zero) continue;
            Vector3 force = new Vector3(f.X, f.Y, f.Z), torque = new Vector3(t.X, t.Y, t.Z);
            rb.AddForce(force);
            rb.AddTorque(torque);
            shipBody.AddForceAtPosition(-force, rb.worldCenterOfMass);            // no free thrust
            shipBody.AddTorque(-torque);
            acted = Mathf.Max(acted, weight);
        }
        return acted;
    }
}
