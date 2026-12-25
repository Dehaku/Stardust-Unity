using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws the region map every frame in map space (km from the map centre) with the map's own camera: grids, rulers, links, the hover cube, the trail,
/// stars and markers into two dynamic batches (lines, sprites), and the planets and moons from their own batch (re-used between sweeps, drawn with a
/// translation). Nothing here is kept as a Unity world position: it is all recomputed from galactic positions, so an origin shift can't move it.
/// </summary>
public sealed partial class MapScreen
{
    static readonly Color GridPlaneXZ = new Color(0.3f, 0.85f, 0.45f), GridPlaneXY = new Color(0.35f, 0.55f, 1f), GridPlaneZY = new Color(1f, 0.4f, 0.35f);
    static readonly Color[] AxisColours = { new Color(1f, 0.45f, 0.4f), new Color(0.4f, 0.9f, 0.5f), new Color(0.45f, 0.62f, 1f) };
    static readonly Color LinkColour = new Color(0.55f, 0.66f, 0.88f);
    static readonly Color TrailColour = new Color(0.4f, 0.95f, 1f);
    static readonly Color ShipColour = new Color(0.4f, 0.95f, 1f);
    static readonly Color VesselColour = new Color(1f, 0.62f, 0.25f);
    static readonly Color CubeColour = new Color(0.45f, 0.85f, 1f);
    static readonly Color SelectColour = new Color(1f, 0.9f, 0.5f);

    const int GridSegments = 10, RulerSegments = 24, MaxTrailDots = 900;
    const float GridPeak = 0.17f, RulerPeak = 0.4f;

    MapBatch lines, sprites;
    readonly double[] centreKm = new double[3];

    /// <summary>An axis ruler's tick with its number, for the UI to label (map space).</summary>
    public struct TickLabel { public Vector3 Rel; public string Text; public Color Colour; }
    readonly List<TickLabel> ticks = new List<TickLabel>();
    readonly Dictionary<int, string> tickText = new Dictionary<int, string>();

    static Color32 Px(Color c, float alpha) => MapBatch.Pack(c, alpha);

    void DrawMap()
    {
        lines ??= new MapBatch("Map lines", false);
        sprites ??= new MapBatch("Map sprites", true);
        lines.Clear(); sprites.Clear(); ticks.Clear();

        GalacticPosition c = cam.Centre;
        centreKm[0] = c.Sector.X * 2.0 + c.Offset.X * 0.001;
        centreKm[1] = c.Sector.Y * 2.0 + c.Offset.Y * 0.001;
        centreKm[2] = c.Sector.Z * 2.0 + c.Offset.Z * 0.001;
        float half = scanRangeKm;

        float spacing = MapScanRules.GridKm(scanRangeKm);
        if (showGrid[0]) AddGrid(0, 2, half, spacing, GridPlaneXZ);
        if (showGrid[1]) AddGrid(0, 1, half, spacing, GridPlaneXY);
        if (showGrid[2]) AddGrid(2, 1, half, spacing, GridPlaneZY);
        AddRulers(half);
        if (showLinks && showStars) AddLinks();
        if (showOrbits) AddOrbits();
        AddHoverCube();
        AddFields();
        AddTrail();
        if (showStars) AddStars();
        if (showGiants) AddGiants();
        AddMarkers();

        lines.Upload();
        sprites.Upload();
        renderer.Draw(lines, false, Matrix4x4.identity);
        BodySet set = DrawnBodies;
        if (set != null) renderer.Draw(set.Batch, true, Matrix4x4.Translate(ToKm(set.Centre - c)));
        renderer.Draw(sprites, true, Matrix4x4.identity);
    }

    // ------------------------------------------------------------------ grids and rulers

    static Vector3 At2(int u, float uv, int v, float vv)
    {
        Vector3 r = default;
        r[u] = uv; r[v] = vv;
        return r;
    }

    /// <summary>A grid in the plane of two axes through the map centre: lines every Spacing km (on whole multiples of it, so they stay put as the centre moves), fading with distance.</summary>
    void AddGrid(int a, int b, float half, float spacing, Color colour)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            int u = pass == 0 ? a : b, v = pass == 0 ? b : a; // lines run along u at a fixed v
            double vc = centreKm[v];
            long k0 = (long)System.Math.Ceiling((vc - half) / spacing), k1 = (long)System.Math.Floor((vc + half) / spacing);
            for (long k = k0; k <= k1; k++)
            {
                float vRel = (float)(k * (double)spacing - vc);
                float u0 = -half, a0 = MapStyle.GridFade(Mathf.Sqrt(u0 * u0 + vRel * vRel), half, GridPeak);
                for (int s = 1; s <= GridSegments; s++)
                {
                    float u1 = -half + 2f * half * s / GridSegments;
                    float a1 = MapStyle.GridFade(Mathf.Sqrt(u1 * u1 + vRel * vRel), half, GridPeak);
                    if (a0 > 0.002f || a1 > 0.002f) lines.Line(At2(u, u0, v, vRel), At2(u, u1, v, vRel), Px(colour, a0), Px(colour, a1));
                    u0 = u1; a0 = a1;
                }
            }
        }
    }

    void AddRulers(float half)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            Color colour = AxisColours[axis];
            int across = axis == 1 ? 0 : 1; // ticks stand on the ruler in y (x and z rulers) or x (the y ruler)
            Vector3 along = default; along[axis] = 1f;
            float t0 = -half, f0 = MapStyle.GridFade(Mathf.Abs(t0), half, RulerPeak);
            for (int s = 1; s <= RulerSegments; s++)
            {
                float t1 = -half + 2f * half * s / RulerSegments, f1 = MapStyle.GridFade(Mathf.Abs(t1), half, RulerPeak);
                lines.Line(along * t0, along * t1, Px(colour, f0), Px(colour, f1));
                t0 = t1; f0 = f1;
            }
            double cc = centreKm[axis], every = MapScanRules.TickKm(scanRangeKm);
            long k0 = (long)System.Math.Ceiling((cc - half) / every), k1 = (long)System.Math.Floor((cc + half) / every);
            float tick = Mathf.Max(1.5f, half * 0.01f);
            for (long k = k0; k <= k1; k++)
            {
                float rel = (float)(k * every - cc);
                float fade = MapStyle.GridFade(Mathf.Abs(rel), half, 0.8f);
                if (fade < 0.02f) continue;
                Vector3 at = along * rel;
                Vector3 off = default; off[across] = tick;
                lines.Line(at - off, at + off, Px(colour, fade));
                int value = (int)(k * (long)every);
                if (!tickText.TryGetValue(value, out string text)) tickText[value] = text = value.ToString();
                ticks.Add(new TickLabel { Rel = at + off, Text = text, Colour = new Color(colour.r, colour.g, colour.b, Mathf.Clamp01(fade * 1.6f)) });
            }
        }
    }

    // ------------------------------------------------------------------ links, cube, trail

    void AddLinks()
    {
        double range = scanRangeKm * 1000.0;
        for (int i = 0; i < links.Count; i++)
        {
            Star a = stars[links[i].a], b = stars[links[i].b];
            double da = GalacticPosition.Distance(a.Centre, cam.Centre), db = GalacticPosition.Distance(b.Centre, cam.Centre);
            if (!InRange(a.Centre) || !InRange(b.Centre)) continue;
            lines.Line(Rel(a.Centre), Rel(b.Centre), Px(LinkColour, 0.2f * MapStyle.StarDim(da, range)), Px(LinkColour, 0.2f * MapStyle.StarDim(db, range)));
        }
    }

    static readonly Color OrbitColour = new Color(0.55f, 0.72f, 1f), BeltColour = new Color(0.86f, 0.74f, 0.56f);
    /// <summary>Systems whose star is within this of the map's centre show their belts clump by clump; further ones as a plain ring. The orbits of none past OrbitKm. The system the centre is in always shows both.</summary>
    const double BeltDetailKm = 260.0, OrbitKm = 420.0;
    const int OrbitSegments = 72;

    /// <summary>The solar systems' orbits, as thin circles, and their belts. (Galaxies made before 2026-12-24 have neither.)</summary>
    void AddOrbits()
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (streamer == null || starLayout == null || !starLayout.HasSystems) return;
        double range = scanRangeKm * 1000.0;
        for (int i = 0; i < stars.Count; i++)
        {
            double d = GalacticPosition.Distance(stars[i].Centre, cam.Centre);
            if (d > OrbitKm * 1000.0) break; // nearest first
            SolarSystem system = SolarSystems.At(streamer.Seed, stars[i].Centre);
            Vector3 middle = Rel(system.Centre);
            bool own = system.Cell == SolarSystems.CellOf(cam.Centre);
            float dim = d > range && !own ? 0.35f : MapStyle.StarDim(d, range);
            foreach (SystemLane lane in system.Lanes)
            {
                bool clumps = lane.Belt != null && (own || d <= BeltDetailKm * 1000.0);
                if (clumps)
                {
                    Color32 rock = Px(BeltColour, 0.42f * dim);
                    foreach (FieldLobe lobe in lane.Belt.Lobes)
                        sprites.Sprite(middle + ToKm(lobe.Offset), 1.6f, MapBatch.SpriteDot, 0.4f, 0f, rock);
                    continue;
                }
                Color32 colour = lane.Belt != null ? Px(BeltColour, 0.4f * dim) : Px(OrbitColour, 0.2f * dim);
                Vector3 last = middle + ToKm(lane.At(0.0));
                for (int s = 1; s <= OrbitSegments; s++)
                {
                    Vector3 at = middle + ToKm(lane.At(s * 2.0 * System.Math.PI / OrbitSegments));
                    lines.Line(last, at, colour);
                    last = at;
                }
            }
        }
    }

    /// <summary>The glowing outline of the 130 km star cell the hovered thing is in.</summary>
    void AddHoverCube()
    {
        if (!showCube || !hovered.Valid || !PickAt(hovered, out GalacticPosition at)) return;
        MapQuery.StarCellBounds(MapQuery.StarCellOf(at), out GalacticPosition min, out GalacticPosition max);
        Vector3 lo = Rel(min), hi = Rel(max);
        for (int pass = 0; pass < 2; pass++)
        {
            float grow = pass == 0 ? 0f : 0.5f; // a second, fainter, slightly larger outline reads as a glow
            Vector3 l = lo - Vector3.one * grow, h = hi + Vector3.one * grow;
            Color32 col = Px(CubeColour, pass == 0 ? 0.9f : 0.28f);
            for (int i = 0; i < 4; i++)
            {
                // Twelve edges: four along each axis; i picks which of the other two coordinates are low or high.
                Vector3 a = new Vector3((i & 1) == 0 ? l.x : h.x, (i & 1) == 0 ? l.y : h.y, (i & 1) == 0 ? l.z : h.z);
                Vector3 b = new Vector3((i & 2) == 0 ? l.x : h.x, (i & 2) == 0 ? l.y : h.y, (i & 2) == 0 ? l.z : h.z);
                lines.Line(new Vector3(l.x, a.y, b.z), new Vector3(h.x, a.y, b.z), col);
                lines.Line(new Vector3(a.x, l.y, b.z), new Vector3(a.x, h.y, b.z), col);
                lines.Line(new Vector3(a.x, b.y, l.z), new Vector3(a.x, b.y, h.z), col);
            }
        }
    }

    /// <summary>Where the ship has been, as small dots a few pixels apart (so they thin out as you zoom out).</summary>
    void AddTrail()
    {
        var segments = ShipTrail.Segments;
        if (segments == null || segments.Count == 0) return;
        float step = Mathf.Max(0.05f, (float)(cam.Distance * 0.001) * 0.012f);
        float carried = 0f;
        int dots = 0;
        Vector3 previous = default;
        for (int s = 0; s < segments.Count && dots < MaxTrailDots; s++)
        {
            var points = segments[s];
            bool have = false;
            for (int i = 0; i < points.Count && dots < MaxTrailDots; i++)
            {
                Vector3 p = Rel(points[i]);
                if (have) TrailDots(previous, p, step, ref carried, ref dots);
                else carried = step; // a dot at the start of each stretch
                previous = p; have = true;
                if (i == 0 && dots < MaxTrailDots) { sprites.Sprite(p, 2.1f, MapBatch.SpriteDot, 0.52f, 0f, Px(TrailColour, 0.8f)); dots++; }
            }
            if (s == segments.Count - 1 && have && haveShip) TrailDots(previous, Rel(shipAt), step, ref carried, ref dots);
        }
    }

    void TrailDots(Vector3 from, Vector3 to, float step, ref float carried, ref int dots)
    {
        float length = (to - from).magnitude;
        if (length < 1e-5f) return;
        carried += length;
        while (carried >= step && dots < MaxTrailDots)
        {
            carried -= step;
            Vector3 at = Vector3.Lerp(from, to, 1f - carried / length);
            sprites.Sprite(at, 2.1f, MapBatch.SpriteDot, 0.52f, 0f, Px(TrailColour, 0.8f));
            dots++;
        }
    }

    // ------------------------------------------------------------------ stars and markers

    void AddStars()
    {
        double range = scanRangeKm * 1000.0;
        for (int i = 0; i < stars.Count; i++)
        {
            Star s = stars[i];
            if (!InRange(s.Centre)) continue;
            double d = GalacticPosition.Distance(s.Centre, cam.Centre);
            float core = MapStyle.StarCorePixels(s.Radius), glow = MapStyle.StarGlowPixels(s.Radius);
            StarKindDef def = s.Def;
            sprites.Sprite(Rel(s.Centre), glow + 1f, MapBatch.SpriteStar, core / (glow + 1f), 0.9f, Px(new Color(def.R, def.G, def.B), MapStyle.StarDim(d, range)));
        }
    }

    void AddGiants()
    {
        double range = scanRangeKm * 1000.0;
        for (int i = 0; i < giants.Count; i++)
        {
            GasGiant g = giants[i];
            if (!InRange(g.Centre)) continue;
            double d = GalacticPosition.Distance(g.Centre, cam.Centre);
            DotStyle(MapBodyKind.GasGiant, out float radius, out Color _, out float alpha);
            sprites.Sprite(Rel(g.Centre), radius + 1.5f, MapBatch.SpriteDot, radius / (radius + 1.5f), 0f, Px(GiantColour(g), alpha * MapStyle.StarDim(d, range)));
        }
    }

    void AddMarkers()
    {
        // The map centre.
        sprites.Sprite(Vector3.zero, 6f, MapBatch.SpriteRing, 0f, 0f, Px(Color.white, 0.2f));

        for (int i = 0; i < stations.Count; i++)
            sprites.Sprite(Rel(stationAt[i]), 7f, MapBatch.SpriteDiamond, 0f, 0f, Px(stations[i].MarkerColor, 0.95f));
        if (EngineMark(out GalacticPosition engineAt)) sprites.Sprite(Rel(engineAt), 8f, MapBatch.SpriteDiamond, 0f, 0f, Px(EngineSite.Marker, 0.95f));
        for (int i = 0; i < genShown.Count; i++)
            sprites.Sprite(Rel(genShown[i].Position), 7f, MapBatch.SpriteDiamond, 0f, 0f, Px(RoleColour(genShown[i].Role), 0.95f));
        for (int i = 0; i < derelictShown.Count; i++)
            sprites.Sprite(Rel(derelictShown[i].Position), 4.5f, MapBatch.SpriteSquare, 0f, 0f, Px(Derelict.MarkerColour, DerelictLooted(derelictShown[i]) ? 0.4f : 0.9f));
        for (int i = 0; i < vessels.Count; i++)
            sprites.Sprite(Rel(vessels[i].At), 4f, MapBatch.SpriteSquare, 0f, 0f, Px(VesselColour, 0.95f));
        AddWaypointMarks();
        if (haveShip)
        {
            Vector3 ship = Rel(shipAt);
            sprites.Sprite(ship, 11f, MapBatch.SpriteRing, 0f, 0f, Px(ShipColour, 1f));
            sprites.Sprite(ship, 3.2f, MapBatch.SpriteDot, 0.7f, 0f, Px(ShipColour, 1f));
            AddFacingArrow(ship);
        }

        if (hovered.Valid && PickAt(hovered, out GalacticPosition h))
            sprites.Sprite(Rel(h), MarkerReach(hovered) + 8f, MapBatch.SpriteRing, 0f, 0f, Px(Color.white, 0.45f));
        if (selected.Valid && PickAt(selected, out GalacticPosition sel))
        {
            Vector3 rel = Rel(sel);
            sprites.Sprite(rel, MarkerReach(selected) + 12f, MapBatch.SpriteRing, 0f, 0f, Px(SelectColour, 1f));
            sprites.Sprite(rel, MarkerReach(selected) + 17f, MapBatch.SpriteRing, 0f, 0f, Px(SelectColour, 0.35f));
            if (haveShip && selected.Kind != MapPickKind.Ship) lines.Line(Rel(shipAt), rel, Px(ShipColour, 0.3f));
        }
    }

    const float ArrowStartPx = 13f, ArrowLengthPx = 42f, ArrowHeadPx = 10f;

    /// <summary>
    /// An arrow from the player's ship marker along the way the ship faces. Map space shares the galaxy's axes, so the ship's forward (its Unity rotation, which
    /// is a pure direction and unaffected by the floating origin) is used as it is, in 3D, and the map camera projects it: it turns live with the ship and with the
    /// map's view. Its size is held constant on screen by converting pixels to km at the ship's depth (km per pixel = depth * 2 tan(fov/2) / screen height), and
    /// a dot at the tip keeps it readable when the nose points at or away from the map camera (the shaft then foreshortens).
    /// </summary>
    void AddFacingArrow(Vector3 ship)
    {
        Ship pilot = Pilot.Ship;
        if (pilot == null || pilot.Body == null) return;
        Vector3 f = pilot.Body.rotation * Vector3.forward;
        if (f.sqrMagnitude < 1e-6f) return;
        f.Normalize();
        float depth = Vector3.Dot(ship, mapForward) + (float)(cam.Distance * 0.001);
        if (depth <= 0.001f) return;
        float k = depth * 2f * Mathf.Tan(MapRenderer.FieldOfView * 0.5f * Mathf.Deg2Rad) / screenH; // km per screen pixel at the ship
        Vector3 side = Vector3.Cross(f, mapForward);
        side = side.sqrMagnitude < 1e-4f ? mapRight : side.normalized; // across the arrow in the view plane
        Vector3 start = ship + f * (ArrowStartPx * k), tip = ship + f * (ArrowLengthPx * k);
        Color32 col = Px(ShipColour, 1f);
        for (int i = -1; i <= 1; i += 2) lines.Line(start + side * (0.6f * k * i), tip + side * (0.6f * k * i), col); // two lines side by side read as a thicker shaft
        Vector3 back = tip - f * (ArrowHeadPx * k);
        lines.Line(tip, back + side * (ArrowHeadPx * 0.55f * k), col);
        lines.Line(tip, back - side * (ArrowHeadPx * 0.55f * k), col);
        sprites.Sprite(tip, 2.6f, MapBatch.SpriteDot, 0.7f, 0f, col);
    }

    /// <summary>Roughly the radius in pixels of a pick's marker on screen.</summary>
    static float MarkerReach(MapPick pick)
    {
        switch (pick.Kind)
        {
            case MapPickKind.Star: return Mathf.Max(5f, MapStyle.StarCorePixels(pick.Star.Radius));
            case MapPickKind.Giant: return 5f;
            case MapPickKind.Station: return 7f;
            case MapPickKind.Engine: return 8f;
            case MapPickKind.Field: return 7f;
            case MapPickKind.Waypoint: return 6f;
            case MapPickKind.Ship: return 11f;
            case MapPickKind.Vessel: return 5f;
            case MapPickKind.Derelict: return 5f;
            default: return 3f;
        }
    }
}
