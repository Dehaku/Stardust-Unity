using UnityEngine;

/// <summary>
/// A Sensor array scan reveals the gold in a field of rocks. The Scanner sits among four rocks (two with gold); at about 3 seconds its pulse goes out
/// (ScanPulses, the real wave) and the rocks that hold gold answer with their own green pulses, a moment later by distance. A second scan follows at 9.
/// </summary>
public class ScanVignette : Vignette
{
    static readonly Vector3[] RockAt = { new Vector3(22f, 3f, 18f), new Vector3(12f, -4f, 32f), new Vector3(32f, 6f, 4f), new Vector3(5f, 6f, 18f) };
    static readonly bool[] HasGold = { true, false, true, false, true };
    static readonly float[] Mass = { 1300f, 900f, 1000f, 1600f, 2600f };
    /// <summary>The fly-by body (the last rock): a larger, gold-bearing rock that drifts across the frame in front of the others, well clear of the ship and the rest.</summary>
    const int Flyby = 4;
    static readonly Vector3 FlybyFrom = new Vector3(-46f, 13f, 8f), FlybyVelocity = new Vector3(6.6f, -0.35f, 0.15f), FlybySpin = new Vector3(9f, 14f, -6f);
    const float FirstScan = 3f, SecondScan = 9f;

    ShowShip ship;
    readonly AsteroidBody[] rocks = new AsteroidBody[5];
    bool first, second;
    Quaternion flybyTurn;

    public override string Caption => "Scan for ore";

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(6f, 7f, -24f), new Vector3(10f, 0f, 10f), 56f),
        new ShotKey(8f, new Vector3(0f, 9f, -27f), new Vector3(10f, 0f, 10f), 56f),
        new ShotKey(15f, new Vector3(-6f, 11f, -25f), new Vector3(10f, 0f, 12f), 58f),
    };

    protected override void OnPrepare()
    {
        ship = Kit.SpawnShip(ShowShips.Scanner(), "Scanner", W(-0.5f, -0.5f, -2f), Quaternion.identity);
        for (int i = 0; i < rocks.Length; i++)
        {
            BodySpec spec = HasGold[i] ? ShowBodies.Rock(Mass[i], "scan" + i) : ShowBodies.PlainRock(Mass[i], "scan" + i);
            if (i == Flyby) continue;
            rocks[i] = Kit.SpawnBody(spec, "Rock " + i, W(RockAt[i]), Random.rotation, Vector3.zero, Random.onUnitSphere * 5f, false);
        }
        // The fly-by is kinematic and moved by Tick (so it is where the script says whatever the preparation took, and cannot hit anything).
        flybyTurn = Random.rotation;
        rocks[Flyby] = Kit.SpawnBody(ShowBodies.Rock(Mass[Flyby], "scanfly"), "Fly-by rock", W(FlybyFrom), flybyTurn, Vector3.zero, Vector3.zero, true);
    }

    public override void Begin() { first = second = false; }

    public override void Tick(float t)
    {
        if (ship == null) return;
        ship.PlaceAt(W(-0.5f, -0.5f, -2f + 0.1f * t), Quaternion.identity);
        MoveFlyby(t);
        if (!first && t >= FirstScan) { first = true; Scan(); }
        if (!second && t >= SecondScan) { second = true; Scan(); }
    }

    void MoveFlyby(float t)
    {
        AsteroidBody b = rocks[Flyby];
        if (b == null) return;
        Vector3 position = W(FlybyFrom + FlybyVelocity * t);
        Quaternion rotation = Quaternion.Euler(FlybySpin * t) * flybyTurn;
        b.transform.SetPositionAndRotation(position, rotation);
        if (b.TryGetComponent(out Rigidbody rb) && rb.isKinematic) { rb.position = position; rb.rotation = rotation; }
    }

    /// <summary>The ship's wave, and an answer from each rock that holds gold.</summary>
    void Scan()
    {
        Vector3 from = ship.Centre;
        ScanPulses.ShipPulse(WorldOrigin.ToGalactic(from), ship.transform.rotation, 4f);
        for (int i = 0; i < rocks.Length; i++)
        {
            AsteroidBody b = rocks[i];
            if (b == null || !HasGold[i]) continue;
            Vector3 centre = b.TryGetComponent(out Rigidbody rb) ? rb.worldCenterOfMass : b.transform.position;
            float radius = Mathf.Pow(Mass[i] * 3f / (40f * Mathf.PI), 1f / 3f);
            float distance = Vector3.Distance(from, centre);
            ScanPulses.BodyPulse(WorldOrigin.ToGalactic(centre), b.transform, b.transform.InverseTransformPoint(centre), radius, (float)ScanRules.Delay(distance, radius));
        }
    }
}
