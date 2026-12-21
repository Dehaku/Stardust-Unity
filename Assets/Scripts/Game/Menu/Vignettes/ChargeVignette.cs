using Fraktalia.VoxelGen;
using UnityEngine;

/// <summary>
/// A ship blasts a gold vein loose with a Vein charge. The Charge launcher (the real one: it throws the real charge, which flies, sticks to the rock,
/// beeps down its ten second fuse and goes off through VeinBlast) fires at a gold vein painted into the rock's near face (the ore layers of its voxels, written once the body has
/// generated), and the ship is placed so its launcher points straight at it. When the fuse is out the vein is cut free as a body of its own and drifts off, spinning a little.
/// </summary>
public class ChargeVignette : Vignette
{
    const float RockMass = 12000f; // ~13 m across: the Vein charge's 6 m reach cuts a vein out of it instead of taking most of the rock
    /// <summary>When the charge is thrown, and how far from its target the launcher's middle is (metres).</summary>
    const float FireAt = 0.3f, StandOff = 10f;
    /// <summary>The ship backs away from this time at this speed (m/s), so the vein has room to drift out.</summary>
    const float BackAt = 2.5f, BackSpeed = 0.6f;
    /// <summary>The painted vein: half its length, how far across the face it sits (m), and how far under the surface its middle line runs.</summary>
    const float VeinHalf = 2.2f, VeinSide = 1f, VeinDepth = 0.3f;
    /// <summary>The launcher's middle in the ship's own space: its cell (0, 0, 2) is centred at (0.5, 0.5, 2.5).</summary>
    static readonly Vector3 LauncherMiddle = new Vector3(0.5f, 0.5f, 2.5f);
    /// <summary>The way the charge flies, from the ship's side of the rock.</summary>
    static readonly Vector3 Aim = new Vector3(0.4f, 0.1f, 0.9f).normalized;

    ShowShip ship;
    AsteroidBody rock;
    Quaternion facing;
    Vector3 aimPos; // the ship's origin before it backs off, in the scene
    bool fired, stocked, wasArmed, blasted, painted, haveAim;
    int paintTries, paintFrame;
    float paintTime;
    Vector3 aimLocal; // the spot the shot goes at, in the rock's own space (survives a floating origin shift)
    float blastedAt;

    public override string Caption => "Blast gold veins loose with charges";
    protected override bool NeedsCounted => true;

    public override ShotKey[] Shots => new[]
    {
        new ShotKey(0f, new Vector3(27f, 8f, -30f), new Vector3(0f, 0f, -9f), 46f),
        new ShotKey(8f, new Vector3(24f, 6f, -27f), new Vector3(0f, 0f, -8f), 46f),
        new ShotKey(15f, new Vector3(22f, 8f, -25f), new Vector3(0f, 0f, -7f), 48f),
    };

    protected override void OnPrepare()
    {
        facing = Quaternion.LookRotation(Aim, Vector3.up);
        aimPos = ShipOrigin(W(0f, 0f, -3f)); // until the vein is painted: the rock's near face
        painted = haveAim = false;
        paintTries = 0;
        ship = Kit.SpawnShip(Charger(), "Charger", aimPos, facing);
        Stock();
        rock = Kit.SpawnBody(ShowBodies.Make(RockMass, "charge", Matter.Basalt, new[] { Matter.Gold }, new[] { 1f }),
            "Rock", W(0f, 0f, 0f), Quaternion.Euler(10f, 30f, 0f), Vector3.zero, Vector3.zero, true);
    }

    public override void Begin()
    {
        fired = blasted = wasArmed = false;
        if (!painted) { painted = TryPaint(); if (!painted) Debug.LogWarning("[Stardust] Charge vignette: the vein could not be painted in time."); }
        aimPos = ShipOrigin(AimWorld());
        if (ship != null) ship.PlaceAt(aimPos, facing);
    }

    /// <summary>Where the ship's origin goes so its launcher's middle is StandOff metres from a target, on the line of the shot.</summary>
    Vector3 ShipOrigin(Vector3 target) => target - Aim * StandOff - facing * LauncherMiddle;

    /// <summary>A small craft with a Charge launcher on its nose and a storage bay for the Explosive charge.</summary>
    static ShipDesign Charger()
    {
        var d = new ShipDesign();
        Rot24 id = Rot24.Identity;
        Place(d, PartKind.ChargeLauncher, id, 0, 0, 2);
        Place(d, PartKind.Hull, id, 0, 0, 1);
        Place(d, PartKind.Cockpit, id, 0, 1, 1);
        Place(d, PartKind.Battery, id, 0, 0, 0);
        Place(d, PartKind.Battery, id, 0, 1, 0);
        Place(d, PartKind.StorageBay, id, 0, 0, -1);
        Place(d, PartKind.Gyroscope, id, 0, 0, -2);
        Place(d, PartKind.Thruster, Rot24.Facing(new Int3(0, 0, 1)), 0, 0, -3);
        Place(d, PartKind.Thruster, Rot24.Facing(new Int3(0, 0, 1)), 1, 0, -2);
        Place(d, PartKind.Thruster, Rot24.Facing(new Int3(0, 0, 1)), -1, 0, -2);
        Place(d, PartKind.Thruster, Rot24.Facing(new Int3(0, 0, -1)), 0, 1, 2);
        Place(d, PartKind.Radiator, Rot24.Facing(new Int3(1, 0, 0)), 1, 0, 1);
        Place(d, PartKind.Radiator, Rot24.Facing(new Int3(-1, 0, 0)), -1, 0, 1);
        return d;
    }

    static void Place(ShipDesign d, PartKind kind, Rot24 rot, int x, int y, int z)
    {
        if (d.Place(kind, rot, new Int3(x, y, z), out string why) == null) Debug.LogError($"[Stardust] Charge vignette ship: {kind} at ({x}, {y}, {z}): {why}");
    }

    /// <summary>Loads the Explosive charge a Vein charge costs.</summary>
    void Stock()
    {
        if (ship == null || ship.Ship == null || ship.Ship.Storage == null) return;
        ship.Ship.Storage.Deposit(Matter.ExplosiveCharge, 60f, default);
        stocked = true;
    }

    /// <summary>
    /// Paints the gold vein into the rock's voxels (the game's own ore layers: the gold slot's share set to full, every other slot's to none, on
    /// the rock voxels of a lumpy tube that follows the rock's near face a little under its surface). The tube's middle line is found with rays
    /// along the shot, so it hugs the face and shows as a gold stripe. False when the voxels can't be written yet (try again next frame). When
    /// there is no way to paint, it gives up (true) and the shot goes at the rock's middle.
    /// </summary>
    bool TryPaint()
    {
        if (rock == null) return true;
        Physics.SyncTransforms();
        if (!BodyRefill.GridOf(rock, out BodyGrid grid)) return false;
        foreach (VoxelGenerator g in rock.Chunks) if (!BodyRaycast.Readable(g)) return false;
        int gold = -1;
        for (int s = 0; s < grid.Slots; s++) if (rock.SlotMatter(s) == Matter.Gold) gold = s;
        if (gold < 0) { Debug.LogError("[Stardust] Charge vignette: the rock has no gold slot."); return true; }

        Vector3 right = facing * Vector3.right, up = facing * Vector3.up;
        Vector3 dir = (right + up * 0.35f).normalized;
        Vector3 centre = rock.transform.position;
        var points = new System.Collections.Generic.List<Vector3>();
        var radii = new System.Collections.Generic.List<float>();
        float nearest = float.MaxValue;
        for (float s = -VeinHalf; s <= VeinHalf + 0.01f; s += 0.55f)
        {
            Vector3 origin = centre + right * VeinSide + dir * s - Aim * 20f;
            if (!BodyRaycast.Raycast(new Ray(origin, Aim), 40f, null, out BodyHit hit) || hit.body != rock) continue;
            float t = 1f - (s / (VeinHalf + 0.3f)) * (s / (VeinHalf + 0.3f));
            float r = (1.15f + 0.2f * Mathf.Sin(s * 2.3f + 0.7f) + 0.1f * Mathf.Sin(s * 5.1f)) * (0.55f + 0.45f * t);
            points.Add(rock.transform.InverseTransformPoint(hit.point + Aim * VeinDepth));
            radii.Add(r);
            if (Mathf.Abs(s) < nearest) { nearest = Mathf.Abs(s); aimLocal = rock.transform.InverseTransformPoint(hit.point); haveAim = true; }
        }
        if (points.Count < 3) { Debug.LogWarning("[Stardust] Charge vignette: the rock's face wasn't found; the shot goes at the middle."); haveAim = false; return true; }

        Vector3 lo = points[0], hi = points[0];
        float maxR = 0f;
        for (int i = 0; i < points.Count; i++) { lo = Vector3.Min(lo, points[i]); hi = Vector3.Max(hi, points[i]); maxR = Mathf.Max(maxR, radii[i]); }
        lo -= Vector3.one * maxR; hi += Vector3.one * maxR;
        int total = grid.Total;
        Vector3Int c0 = new Vector3Int(Mathf.Max(0, Mathf.FloorToInt((lo.x + grid.Half) / grid.Voxel)), Mathf.Max(0, Mathf.FloorToInt((lo.y + grid.Half) / grid.Voxel)), Mathf.Max(0, Mathf.FloorToInt((lo.z + grid.Half) / grid.Voxel)));
        Vector3Int c1 = new Vector3Int(Mathf.Min(total - 1, Mathf.CeilToInt((hi.x + grid.Half) / grid.Voxel)), Mathf.Min(total - 1, Mathf.CeilToInt((hi.y + grid.Half) / grid.Voxel)), Mathf.Min(total - 1, Mathf.CeilToInt((hi.z + grid.Half) / grid.Voxel)));

        var touched = new System.Collections.Generic.HashSet<VoxelGenerator>();
        int painted = 0;
        for (int gz = c0.z; gz <= c1.z; gz++)
        for (int gy = c0.y; gy <= c1.y; gy++)
        for (int gx = c0.x; gx <= c1.x; gx++)
        {
            var p = new Vector3(-grid.Half + (gx + 0.5f) * grid.Voxel, -grid.Half + (gy + 0.5f) * grid.Voxel, -grid.Half + (gz + 0.5f) * grid.Voxel);
            bool inside = false;
            for (int i = 0; i + 1 < points.Count && !inside; i++)
            {
                Vector3 ab = points[i + 1] - points[i];
                float t = Mathf.Clamp01(Vector3.Dot(p - points[i], ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                inside = (points[i] + ab * t - p).magnitude <= Mathf.Lerp(radii[i], radii[i + 1], t);
            }
            if (!inside) continue;
            var cell = new Vector3Int(gx, gy, gz);
            if (BodyRefill.PeekDensity(rock, grid, cell) <= AsteroidBody.SurfaceLevel) continue; // only rock turns to gold
            int hx = gx / grid.Width, hy = gy / grid.Width, hz = gz / grid.Width;
            VoxelGenerator chunk = rock.ChunkAt(new Vector3Int(hx, hy, hz));
            if (chunk == null) continue;
            var local = new Vector3(gx - hx * grid.Width + 0.5f, gy - hy * grid.Width + 0.5f, gz - hz * grid.Width + 0.5f) * grid.Voxel;
            for (int slot = 0; slot < grid.Slots; slot++) chunk._SetVoxel(local, (byte)grid.Depth, (byte)(slot == gold ? 255 : 0), AsteroidOres.Dimension(slot));
            touched.Add(chunk);
            painted++;
        }
        foreach (VoxelGenerator g in touched) g.SetAllRegionsDirty();
        rock.NoteEdited();
        rock.MarkForRecount();
        Debug.Log($"[Stardust] Charge vignette: painted a gold vein of {painted} voxels ({grid.Voxel:0.00} m each, {points.Count} points along it) into the rock's face.");
        return true;
    }

    /// <summary>Waits for the painted rock to be remeshed and counted before the scene starts.</summary>
    public override bool Ready
    {
        get
        {
            if (!base.Ready) return false;
            if (!painted)
            {
                if (++paintTries < 600 && !TryPaint()) return false;
                painted = true;
                paintFrame = Time.frameCount;
                paintTime = Time.unscaledTime;
                return false;
            }
            return Time.frameCount - paintFrame > 20 && Time.unscaledTime - paintTime > 0.5f;
        }
    }

    /// <summary>Sanity check: logs how much gold the launcher's own reading finds under the spot the shot goes at.</summary>
    Vector3 AimWorld()
    {
        if (!haveAim) return W(0f, 0f, 0f);
        Vector3 at = rock.transform.TransformPoint(aimLocal);
        Physics.SyncTransforms();
        Vector3 normal = -Aim;
        if (BodyRaycast.Raycast(new Ray(at - Aim * 2f, Aim), 4f, null, out BodyHit hit) && hit.body == rock && hit.normal.sqrMagnitude > 1e-6f)
        {
            normal = hit.normal.normalized;
            if (Vector3.Dot(normal, Aim) > 0f) normal = -normal;
        }
        CannonMakeup makeup = CannonSampling.Makeup(rock, at - normal * 0.3f, 0.35f);
        float share = 0f;
        for (int i = 0; i < makeup.Count; i++) if (makeup.Kind(i) == Matter.Gold) share = makeup.Share(i);
        Debug.Log($"[Stardust] Charge vignette: gold share under the aim point {share:0.00}" + (share > 0f ? "." : " (none: the charge may hit plain rock)."));
        return at;
    }

    public override void Tick(float t)
    {
        if (ship == null) return;
        float back = Mathf.Max(0f, t - BackAt) * BackSpeed;
        ship.PlaceAt(aimPos - Aim * back, facing);
        ship.Thrust(-Aim, back > 0f && !blasted ? 0.25f : 0f);

        if (!fired && t >= FireAt)
        {
            ChargeLauncher launcher = ship.Ship.GetComponent<ChargeLauncher>();
            ShipPart part = ship.PartOf(PartKind.ChargeLauncher);
            if (launcher == null || part == null) { fired = true; return; }
            if (!stocked) Stock();
            string why = launcher.FireRefusal(part, ChargeKind.Vein);
            if (why == null) fired = launcher.FireFromPanel(part, ChargeKind.Vein);
            else if (why == "Not enough Explosive charge") Stock();
        }

        // The charge has gone off (it was armed, now it is not): the vein drifts free, and a small spin shows it turning.
        bool armed = Charge.Armed.Count > 0;
        if (armed) wasArmed = true;
        else if (wasArmed && !blasted) { blasted = true; blastedAt = t; }
        if (blasted && t > blastedAt + 0.3f && blastedAt >= 0f)
        {
            blastedAt = -1f;
            foreach (AsteroidBody b in AsteroidBody.All)
            {
                if (b == null || b == rock || (b.transform.position - Stage).sqrMagnitude > 40f * 40f) continue;
                if (b.TryGetComponent(out Rigidbody rb) && !rb.isKinematic) rb.angularVelocity += Random.onUnitSphere * 0.5f;
            }
        }
    }
}
