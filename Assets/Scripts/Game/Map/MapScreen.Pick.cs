using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The region map's eye (its pose from the MapCamera each frame), projecting map-space points to the screen, and what the pointer is on.</summary>
public sealed partial class MapScreen
{
    Matrix4x4 viewProj;
    float screenW = 1f, screenH = 1f;
    Vector2 mouse;
    Vector3 mapForward, mapUp, mapRight;

    static Vector3 V(Double3 d) => new Vector3((float)d.X, (float)d.Y, (float)d.Z);

    /// <summary>A galactic position in map space: km from the map centre.</summary>
    Vector3 Rel(GalacticPosition p) => ToKm(p - cam.Centre);

    void PlaceCamera()
    {
        mapForward = V(cam.Forward); mapUp = V(cam.Up); mapRight = V(cam.Right);
        float distanceKm = (float)(cam.Distance * 0.001);
        renderer.SetPose(-mapForward * distanceKm, mapForward, mapUp);
        screenW = Mathf.Max(1, Screen.width); screenH = Mathf.Max(1, Screen.height);
        Camera c = renderer.Camera;
        c.aspect = screenW / screenH;
        viewProj = c.projectionMatrix * c.worldToCameraMatrix;
    }

    /// <summary>Screen pixels (y up) of a map-space point. Behind the camera it returns false, and the pixels are the flipped projection (what MapPins wants).</summary>
    bool Project(Vector3 p, out float sx, out float sy, out bool behind)
    {
        Matrix4x4 m = viewProj;
        float x = m.m00 * p.x + m.m01 * p.y + m.m02 * p.z + m.m03;
        float y = m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13;
        float w = m.m30 * p.x + m.m31 * p.y + m.m32 * p.z + m.m33;
        behind = w <= 0f;
        if (Mathf.Abs(w) < 1e-6f) w = behind ? -1e-6f : 1e-6f;
        sx = (x / w * 0.5f + 0.5f) * screenW;
        sy = (y / w * 0.5f + 0.5f) * screenH;
        return !behind;
    }

    // ------------------------------------------------------------------ hover and selection

    float bestScore;
    MapPick bestPick;

    void Offer(Vector3 rel, float bias, float reach, MapPick pick)
    {
        if (!Project(rel, out float sx, out float sy, out bool behind) || behind) return;
        float dx = sx - mouse.x, dy = sy - mouse.y;
        float d = Mathf.Sqrt(dx * dx + dy * dy) - reach;
        if (d > PickPixels) return;
        float score = Mathf.Max(0f, d) + bias;
        if (score >= bestScore) return;
        bestScore = score; bestPick = pick;
    }

    void UpdateHover()
    {
        hovered = default;
        if (aPoint == null || PointerOverUi()) return;
        mouse = aPoint.ReadValue<Vector2>();
        bestScore = float.MaxValue;
        bestPick = default;

        if (haveShip) Offer(Rel(shipAt), -3f, 9f, new MapPick { Kind = MapPickKind.Ship, At = shipAt });
        for (int i = 0; i < stations.Count; i++)
            Offer(Rel(stationAt[i]), -2f, 7f, new MapPick { Kind = MapPickKind.Station, Station = stations[i], At = stationAt[i] });
        for (int i = 0; i < genShown.Count; i++)
            Offer(Rel(genShown[i].Position), -2f, 7f, new MapPick { Kind = MapPickKind.Station, Gen = genShown[i], At = genShown[i].Position });
        for (int i = 0; i < derelictShown.Count; i++)
            Offer(Rel(derelictShown[i].Position), -1f, 6f, new MapPick { Kind = MapPickKind.Derelict, Wreck = derelictShown[i], At = derelictShown[i].Position });
        for (int i = 0; i < vessels.Count; i++)
            Offer(Rel(vessels[i].At), -1f, 5f, new MapPick { Kind = MapPickKind.Vessel, VesselId = vessels[i].Id, VesselName = vessels[i].Name, At = vessels[i].At });
        if (EngineMark(out GalacticPosition engineAt)) Offer(Rel(engineAt), -2f, 7f, new MapPick { Kind = MapPickKind.Engine, At = engineAt });
        for (int i = 0; FieldsShown && i < fieldSearch.Found.Count; i++)
            Offer(Rel(fieldSearch.Found[i].Field.Centre), 1f, 6f, PickOfField(fieldSearch.Found[i].Field));
        if (selected.Kind == MapPickKind.Field) Offer(Rel(selected.Field.Centre), 1f, 6f, selected);
        OfferWaypoints();
        double rangeMetres = scanRangeKm * 1000.0;
        for (int i = 0; showStars && i < stars.Count; i++)
        {
            Star s = stars[i];
            if (GalacticPosition.Distance(s.Centre, cam.Centre) > rangeMetres) continue;
            Offer(Rel(s.Centre), 0f, MapStyle.StarCorePixels(s.Radius), new MapPick { Kind = MapPickKind.Star, Star = s, At = s.Centre });
        }

        for (int i = 0; showGiants && i < giants.Count; i++)
        {
            GasGiant g = giants[i];
            if (GalacticPosition.Distance(g.Centre, cam.Centre) > rangeMetres) continue;
            Offer(Rel(g.Centre), -0.5f, 4f, new MapPick { Kind = MapPickKind.Giant, Giant = g, At = g.Centre });
        }

        BodySet set = DrawnBodies;
        if (set != null)
        {
            // Thousands of dots: project them by hand and only build a pick for the one that wins.
            Vector3 offset = ToKm(set.Centre - cam.Centre);
            Matrix4x4 m = viewProj;
            int best = -1;
            float bestBody = PickPixels * PickPixels;
            int n = set.List.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = set.Rel[i] + offset;
                float w = m.m30 * p.x + m.m31 * p.y + m.m32 * p.z + m.m33;
                if (w <= 0f) continue;
                float inv = 0.5f / w;
                float sx = (( m.m00 * p.x + m.m01 * p.y + m.m02 * p.z + m.m03) * inv + 0.5f) * screenW - mouse.x;
                if (sx > PickPixels || sx < -PickPixels) continue;
                float sy = (( m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13) * inv + 0.5f) * screenH - mouse.y;
                float d2 = sx * sx + sy * sy;
                if (d2 < bestBody && BodyVisible(set.Kinds[i], set.List[i].Mass)) { bestBody = d2; best = i; }
            }
            if (best >= 0)
            {
                float score = Mathf.Sqrt(bestBody) + 6f;
                if (score < bestScore)
                {
                    bestScore = score;
                    GeneratedAsteroid body = set.List[best];
                    bestPick = new MapPick { Kind = MapPickKind.Body, Body = body, BodyKind = set.Kinds[best], At = body.Position };
                }
            }
        }
        hovered = bestPick;
    }

    void HandleClicks()
    {
        if (aSelect == null || !aSelect.WasPressedThisFrame() || PointerOverUi()) return;
        float now = Time.unscaledTime;
        if (hovered.Valid)
        {
            bool doubled = lastClick.Valid && lastClick.Same(hovered) && now - lastClickTime < DoubleClickSeconds;
            selected = hovered;
            if (doubled && PickAt(hovered, out GalacticPosition at)) cam.GlideTo(at);
            lastClick = hovered;
            lastClickTime = now;
        }
        else
        {
            selected = default;
            lastClick = default;
        }
    }
}
