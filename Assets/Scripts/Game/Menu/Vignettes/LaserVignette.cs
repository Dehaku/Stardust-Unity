using UnityEngine;

/// <summary>
/// A ship slices an asteroid in two with its Laser cutter. The Cutter sits a few metres from a small rock and burns the real beam (LaserCutter's
/// panel burst, which draws the ship's power and makes its heat as in the game); the cut grows across the rock's cross-section and at about 5 to 6
/// seconds the real splitter (AsteroidSplitter, through LaserCutMemory) parts it into two bodies. A small nudge then helps the halves drift apart.
/// </summary>
public class LaserVignette : Vignette
{
    const float FireFrom = 0.9f;
    /// <summary>The rock's Mass: its middle cross-section is about 20 square metres, which one block of laser (5 m2 a second) cuts in about 4 seconds.</summary>
    const float RockMass = 780f;
    /// <summary>Metres from the ship's origin to its nose plane along Z, and the gap from the nose to the rock's middle.</summary>
    const float NoseZ = 3f, NoseToRock = 9f;

    ShowShip ship;
    AsteroidBody rock;
    bool split, nudged;
    float splitAt;

    public override string Caption => "Slice asteroids with a laser";
    protected override bool NeedsCounted => true;

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(25f, 5f, -4f), new Vector3(0f, 0f, -4f), 46f),
        new ShotKey(15f, new Vector3(24f, 8f, -6f), new Vector3(0f, 0f, -4f), 46f),
    };

    protected override void OnPrepare()
    {
        float z = -NoseToRock - NoseZ;
        ship = Kit.SpawnShip(ShowShips.Cutter(), "Cutter", W(-0.5f, -0.5f, z), Quaternion.identity);
        rock = Kit.SpawnBody(ShowBodies.Rock(RockMass, "laser"), "Rock", W(0f, 0f, 0f), Quaternion.Euler(20f, 40f, 0f), Vector3.zero, new Vector3(0f, 4f, 0f), false);
    }

    public override void Tick(float t)
    {
        if (ship == null) return;
        ship.PlaceAt(W(-0.5f, -0.5f, -NoseToRock - NoseZ), Quaternion.identity); // held still
        LaserCutter cutter = ship.Ship.GetComponent<LaserCutter>();
        ShipPart part = ship.PartOf(PartKind.LaserCutter);

        if (!split)
        {
            if (cutter != null && part != null && t >= FireFrom && cutter.FireRefusal(part) == null) cutter.FireFromPanel(part);
            int near = 0;
            foreach (AsteroidBody b in AsteroidBody.All) if (b != null && (b.transform.position - Stage).sqrMagnitude < 30f * 30f) near++;
            if (near > 1) { split = true; splitAt = t; }
        }
        else if (!nudged && t > splitAt + 0.4f)
        {
            // The halves part on their own, slowly; a small push makes it plain from the camera.
            nudged = true;
            var halves = new System.Collections.Generic.List<Rigidbody>();
            Vector3 mean = Vector3.zero;
            foreach (AsteroidBody b in AsteroidBody.All)
            {
                if (b == null || (b.transform.position - Stage).sqrMagnitude > 30f * 30f || !b.TryGetComponent(out Rigidbody rb) || rb.isKinematic) continue;
                halves.Add(rb);
                mean += rb.worldCenterOfMass;
            }
            if (halves.Count > 0) mean /= halves.Count;
            foreach (Rigidbody rb in halves)
            {
                Vector3 away = rb.worldCenterOfMass - mean;
                if (away.sqrMagnitude > 1e-4f) rb.AddForce(away.normalized * 0.3f, ForceMode.VelocityChange);
            }
        }
    }
}
