using System.Collections.Generic;

/// <summary>
/// One cargo bay on the ship at run time: its door machine, the bodies welded inside it and its look. CargoBays makes and drives
/// these, one for each built bay part.
/// </summary>
public sealed class CargoBay
{
    public ShipPart Part { get; }
    public CargoDoor Door { get; } = new CargoDoor();
    /// <summary>The bodies frozen inside (the bay can hold more than one small body).</summary>
    public List<BodyWeld> Welds { get; } = new List<BodyWeld>();
    /// <summary>The door's look, once the part's view exists.</summary>
    public CargoDoorView View { get; set; }
    /// <summary>When the doors last turned back because a body was in the way (Time.time), for the HUD.</summary>
    public float BlockedAt { get; set; } = -100f;

    /// <summary>A body inside had no counted Mass yet when the doors shut: look again until it has.</summary>
    public bool Scanning { get; set; }

    public CargoBay(ShipPart part) { Part = part; }

    /// <summary>The Mass of the bodies welded inside.</summary>
    public float WeldedMass
    {
        get
        {
            float mass = 0f;
            foreach (BodyWeld w in Welds) if (w.Alive) mass += w.Mass;
            return mass;
        }
    }
}
