using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Blows up a ship the player scuttled (FleetManager.Scuttle): every part still on it is destroyed through the same path damage uses
/// (ShipAssembly.DestroyPart: the part's matter spills, a battery's charge is lost), in a random order spread over a second or so, each with the
/// burst and a crunch. A part whose loss cuts the ship in two would break off as a loose body; here that piece blows up too instead of
/// drifting away. The last part is destroyed by the ship's removal (FleetManager.RemoveShip). Made by FleetManager and removes itself when done.
/// </summary>
public sealed class ShipScuttler : MonoBehaviour
{
    const float SecondsPerPart = 0.04f, MinSeconds = 0.6f, MaxSeconds = 1.8f;

    FleetManager fleet;
    Ship ship;
    int id;
    BurstEffect burst;
    readonly List<ShipPart> order = new List<ShipPart>();
    readonly List<LooseBody> made = new List<LooseBody>();
    float total, elapsed;
    int done;
    float nextSound;

    public static void Begin(FleetManager fleet, Ship ship)
    {
        var go = new GameObject("Scuttle " + ship.Id);
        var s = go.AddComponent<ShipScuttler>();
        s.fleet = fleet;
        s.ship = ship;
        s.id = ship.Id;
        s.Setup();
    }

    void Setup()
    {
        ShipDamage damage = ship.GetComponent<ShipDamage>();
        if (damage != null) burst = typeof(ShipDamage).GetField("burstPrefab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(damage) as BurstEffect;
        if (ship.Clamps != null) ship.Clamps.ReleaseEveryClamp(); // what it holds goes free before it comes apart
        order.AddRange(ship.Assembly.Design.Parts);
        for (int i = order.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (order[i], order[j]) = (order[j], order[i]); }
        total = Mathf.Clamp(order.Count * SecondsPerPart, MinSeconds, MaxSeconds);
    }

    void Update()
    {
        if (ship == null) { Finish(); return; }
        elapsed += Time.deltaTime;
        int due = elapsed >= total ? order.Count : Mathf.Min(order.Count, Mathf.CeilToInt(order.Count * elapsed / total));
        ShipAssembly assembly = ship.Assembly;
        bool sounded = false;
        while (done < due)
        {
            ShipPart part = order[done++];
            if (assembly.Design.PartAt(part.Origin) != part) continue; // went with a piece that broke off
            Vector3 where = assembly.transform.TransformPoint(part.Center.ToVector3());
            Blast(part, where);
            if (!sounded && Time.time >= nextSound)
            {
                sounded = true;
                nextSound = Time.time + 0.12f;
                WorldSound.Play(SoundBank.CrashMetal, where, Random.Range(0.6f, 1f), Random.Range(0.8f, 1.1f), 40f, 600f);
            }
            if (assembly.Design.Count <= 1) { done = order.Count; break; } // the last part goes with the ship
            made.Clear();
            if (!assembly.DestroyPart(part, made)) continue;
            foreach (LooseBody piece in made)
            {
                if (piece == null) continue;
                foreach (ShipPart p in piece.Design.Parts) Blast(p, assembly.transform.TransformPoint(p.Center.ToVector3())); // loose pieces start on the ship's grid
                Destroy(piece.gameObject);
            }
            made.Clear();
        }
        if (done >= order.Count) Finish();
    }

    void Blast(ShipPart part, Vector3 where)
    {
        if (burst == null) return;
        Vector3 size = part.Footprint.ToVector3();
        BurstEffect.Spawn(burst, where, Mathf.Max(size.x, Mathf.Max(size.y, size.z)), ship != null ? ship.Body.linearVelocity : Vector3.zero);
    }

    void Finish()
    {
        if (fleet != null) fleet.RemoveShip(id);
        Destroy(gameObject);
        enabled = false;
    }
}
