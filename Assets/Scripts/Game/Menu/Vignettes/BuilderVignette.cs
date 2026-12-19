using UnityEngine;

/// <summary>
/// Builder drones build a ship part by part. A core ship (a cockpit, two Builder bays and batteries) has parts placed on it as scaffolds, one after another
/// (ShipAssembly.Place, the same call as the player's build mode makes); its real Builder drones fly out of the bays, each to a scaffold, and fill it in.
/// </summary>
public class BuilderVignette : Vignette
{
    const float FirstJob = 0.8f, JobGap = 0.55f;

    ShowShip ship;
    int placed;
    (PartKind kind, Rot24 rot, Int3 cell)[] jobs;

    public override string Caption => "Builder drones build ships";

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(13f, 6f, -14f), new Vector3(0f, 0f, 0f), 48f),
        new ShotKey(8f, new Vector3(15f, 5f, -6f), new Vector3(0f, 0.5f, -0.5f), 48f),
        new ShotKey(15f, new Vector3(11f, 8f, 7f), new Vector3(0f, 0.5f, -1f), 48f),
    };

    protected override void OnPrepare()
    {
        ship = Kit.SpawnShip(ShowShips.BuilderCore(), "Builder core", W(-0.5f, -0.5f, 0f), Quaternion.identity);
        jobs = ShowShips.BuilderJobs();
        placed = 0;
    }

    public override void Tick(float t)
    {
        if (ship == null) return;
        ship.PlaceAt(W(-0.5f, -0.5f, 0.05f * t), Quaternion.Euler(0f, 4f * Mathf.Sin(t * 0.3f), 0f));
        while (placed < jobs.Length && t >= FirstJob + placed * JobGap)
        {
            (PartKind kind, Rot24 rot, Int3 cell) job = jobs[placed++];
            ship.Assembly.Place(job.kind, job.rot, job.cell, out string _); // a scaffold the drones then build
        }
    }
}
