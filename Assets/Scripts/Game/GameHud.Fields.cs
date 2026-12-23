using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Markers for the nearest asteroid fields (up to FieldMarkers of them), drawn like the station markers: over a field when it is on
/// screen, on the screen's edge with a pointer when it is not. Each points at the centre of its field's nearest lobe (its dense core). A
/// marker is wordless until you aim close to it, with the view's centre or the mouse: then it shows the field's name and how far its edge
/// is.
///
/// The search is in galactic coordinates, over the ship's field cell and the cells around it out to FieldSearchCells, twice a second (the
/// fields are cached by cell, as they never change for a seed). Targets are kept as GalacticPositions and turned into Unity positions every
/// frame, so an origin shift never moves them.
/// </summary>
public partial class GameHud
{
    const int FieldMarkers = WaypointRules.FieldSlots;
    /// <summary>Cells searched on each side of the ship's field cell (2: a 5x5x5 block, 70 km across).</summary>
    const int FieldSearchCells = 2;
    const float FieldSearchSeconds = 0.5f;
    /// <summary>How close (canvas units) the view's centre or the mouse must be to a marker for it to show its name.</summary>
    const float FieldLabelReach = 90f;
    static readonly Color FieldTint = new Color(0.55f, 0.85f, 1f);

    static readonly System.Comparison<FieldMark> ByEdge = (a, b) => a.Edge.CompareTo(b.Edge);

    sealed class FieldMark
    {
        public GalaxyField Field;
        public GalacticPosition Target;
        public double Edge;
        /// <summary>The radius of the lobe Target is the centre of.</summary>
        public double LobeRadius;
        /// <summary>The field's name, kept because the family builds a new string each time it is asked.</summary>
        public string Name;
        public GalaxyField NamedField;
    }

    readonly MarkerView[] fieldViews = new MarkerView[FieldMarkers];
    readonly List<FieldMark> nearestFields = new List<FieldMark>();
    readonly List<FieldMark> fieldCandidates = new List<FieldMark>();
    // The marks are reused search to search (125 a search, twice a second, were garbage).
    readonly List<FieldMark> fieldMarkPool = new List<FieldMark>();
    readonly Dictionary<Long3, GalaxyField> fieldCache = new Dictionary<Long3, GalaxyField>();
    long fieldCacheSeed;
    float fieldSearchStamp = float.NegativeInfinity;

    /// <summary>The fields the HUD marks, nearest first (empty before the galaxy has a seed).</summary>
    public IReadOnlyList<GalaxyField> NearestFields
    {
        get
        {
            var list = new List<GalaxyField>(nearestFields.Count);
            foreach (FieldMark m in nearestFields) list.Add(m.Field);
            return list;
        }
    }

    partial void UpdateFieldMarker(Camera cam)
    {
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        bool show = streamer != null && streamer.Initialised && cam != null && canvas != null && (build == null || !build.Active);
        if (show && Time.unscaledTime - fieldSearchStamp >= FieldSearchSeconds)
        {
            fieldSearchStamp = Time.unscaledTime;
            FindNearestFields(streamer.Seed, WorldOrigin.ToGalactic(ship.transform.position));
        }

        float scaleFactor = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
        float reach = FieldLabelReach * scaleFactor;
        Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        bool hasMouse = Mouse.current != null;
        Vector2 mouse = hasMouse ? Mouse.current.position.ReadValue() : Vector2.zero;

        for (int i = 0; i < FieldMarkers; i++)
        {
            MarkerView view = fieldViews[i];
            if (!show || i >= nearestFields.Count)
            {
                if (view != null) view.root.gameObject.SetActive(false);
                continue;
            }
            FieldMark mark = nearestFields[i];
            if (mark.NamedField != mark.Field) { mark.NamedField = mark.Field; mark.Name = mark.Field.Family.Name; }
            Waypoint waypoint = waypoints.Add(new WaypointKey(WaypointKind.Field, i), mark.Name, FieldTint, mark.Target);
            waypoint.Radius = mark.LobeRadius;
            waypoint.Thing = mark.Field;
            if (!waypoint.Drawable)
            {
                if (view != null) view.root.gameObject.SetActive(false);
                continue;
            }
            if (view == null)
            {
                view = fieldViews[i] = NewMarkerView("Asteroid field " + (i + 1));
                if (view == null) return;
            }
            view.root.gameObject.SetActive(true);
            Vector2 screen = PlaceMarker(view, WorldOrigin.ToUnity(mark.Target), cam, out bool offScreen);
            waypoint.Drawn(view.root, view.label, MarkerIconHalf);
            TintMarker(view, FieldTint);

            bool aimed = !offScreen && ((screen - centre).sqrMagnitude <= reach * reach || (hasMouse && (screen - mouse).sqrMagnitude <= reach * reach));
            if (view.label == null) continue;
            if (view.label.gameObject.activeSelf != aimed) view.label.gameObject.SetActive(aimed);
            if (!aimed) continue;

            // Shown in 10 m steps, and -1 for "inside". The name is written with it, so a marker that moves to another field is relabelled.
            int metres = mark.Edge <= 0.0 ? -1 : (int)(System.Math.Round(mark.Edge / 10.0) * 10.0);
            int stamp = metres ^ (mark.Field.Cell.GetHashCode() * 31);
            if (stamp == view.shownDistance) continue;
            view.shownDistance = stamp;
            sb.Clear();
            sb.Append(mark.Name.ToUpperInvariant()).Append("\n<size=80%>");
            if (metres < 0) sb.Append("inside the field");
            else sb.Append(metres.ToString("N0", Culture)).Append(" m");
            sb.Append("</size>");
            Put(view.label, sb);
        }
    }

    GalaxyField CachedField(long seed, Long3 cell)
    {
        if (seed != fieldCacheSeed || fieldCache.Count > 4096) { fieldCache.Clear(); fieldCacheSeed = seed; }
        if (!fieldCache.TryGetValue(cell, out GalaxyField field)) fieldCache[cell] = field = GalaxyLayout.FieldOfCell(seed, cell);
        return field;
    }

    /// <summary>Finds the fields whose nearest lobe edges are closest to a place, nearest first.</summary>
    void FindNearestFields(long seed, GalacticPosition from)
    {
        Long3 home = GalaxyLayout.CellOf(from.Sector);
        fieldCandidates.Clear();
        for (long dx = -FieldSearchCells; dx <= FieldSearchCells; dx++)
        for (long dy = -FieldSearchCells; dy <= FieldSearchCells; dy++)
        for (long dz = -FieldSearchCells; dz <= FieldSearchCells; dz++)
        {
            GalaxyField field = CachedField(seed, home + new Long3(dx, dy, dz));
            if (field == null) continue;
            if (fieldMarkPool.Count <= fieldCandidates.Count) fieldMarkPool.Add(new FieldMark());
            FieldMark mark = fieldMarkPool[fieldCandidates.Count];
            mark.Field = field;
            mark.Edge = double.MaxValue;
            mark.Target = default;
            foreach (FieldLobe lobe in field.Lobes)
            {
                GalacticPosition lobeCentre = field.Centre + lobe.Offset;
                double edge = GalacticPosition.Distance(from, lobeCentre) - lobe.Radius;
                if (edge >= mark.Edge) continue;
                mark.Edge = edge;
                mark.Target = lobeCentre;
                mark.LobeRadius = lobe.Radius;
            }
            fieldCandidates.Add(mark);
        }
        fieldCandidates.Sort(ByEdge);
        nearestFields.Clear();
        for (int i = 0; i < fieldCandidates.Count && i < FieldMarkers; i++) nearestFields.Add(fieldCandidates[i]);
    }
}
