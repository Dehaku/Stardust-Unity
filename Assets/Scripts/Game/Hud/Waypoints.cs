using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One HUD marker as the right-click menu and the map's Active waypoints panel see it: the thing it is on, where that is, and (when it is drawn) its icon and
/// label. Written afresh every frame by the script that draws the marker, through its WaypointSource. No Unity world position is kept: At is galactic, and
/// where it is on screen is read from the marker itself, so it is right after the markers were pushed apart too.
/// </summary>
public sealed class Waypoint
{
    public WaypointKey Key;
    /// <summary>The thing the marker is on (a station's name, a star's), never the marker.</summary>
    public string Name;
    /// <summary>What the panel's line says instead of Name, when one line stands for several markers (a job); null for none.</summary>
    public string ListName;
    public Color Colour;
    public GalacticPosition At;
    /// <summary>The thing's radius: distances are to its surface, as the marker's label says them.</summary>
    public double Radius;
    /// <summary>What the map selects for it: a Station, Star, GasGiant or GeneratedDerelict (Body for a planet or moon); null for none.</summary>
    public object Thing;
    public GeneratedAsteroid Body;
    /// <summary>Switched on: its marker may be drawn.</summary>
    public bool On;

    bool drawn;
    RectTransform root;
    TMP_Text label;
    float iconHalf;

    /// <summary>Room round an icon that still counts as a click on it, in canvas units.</summary>
    const float Slack = 6f;
    /// <summary>The most of a big marker (the square round a near rock) that takes a click, so what is behind it can still be clicked.</summary>
    const float MaxReach = 44f;

    internal void Reset(WaypointKey key, string name, Color colour, GalacticPosition at)
    {
        Key = key; Name = name; Colour = colour; At = at;
        ListName = null; Radius = 0.0; Thing = null; Body = default;
        On = Waypoints.IsOn(key);
        drawn = false; root = null; label = null;
    }

    /// <summary>The marker is on the screen (or its edge) this frame: its root (at the icon's centre), its label (null for none) and half the icon's size.</summary>
    public void Drawn(RectTransform markerRoot, TMP_Text markerLabel, float halfIcon)
    {
        drawn = true; root = markerRoot; label = markerLabel; iconHalf = halfIcon;
    }

    /// <summary>Copies what the waypoint is (not its marker), for something that outlives the frame.</summary>
    public void CopyFrom(Waypoint o)
    {
        Key = o.Key; Name = o.Name; ListName = o.ListName; Colour = o.Colour; At = o.At; Radius = o.Radius; Thing = o.Thing; Body = o.Body; On = o.On;
        drawn = false; root = null; label = null;
    }

    /// <summary>On, and its marker is wanted: not when the player's own waypoint stands on the same thing (that one is drawn, this one is only listed).</summary>
    public bool Drawable => On && !KeptOff && Waypoints.OwnOn(this, true) == null;

    /// <summary>The First Hour hasn't come to such things yet: off and not listed, whatever its switch says.</summary>
    public bool KeptOff => Key.Kind switch
    {
        WaypointKind.Station => FirstHourRunner.Hides(Thing is EngineSite ? FirstHourSight.Engine : Thing is TradeStation ? FirstHourSight.TradeStation : Thing is QuestStation ? FirstHourSight.QuestStation : FirstHourSight.OtherStation),
        WaypointKind.Derelict => FirstHourRunner.Hides(FirstHourSight.Derelict),
        WaypointKind.Comet => FirstHourRunner.Hides(FirstHourSight.Comet),
        WaypointKind.Planet or WaypointKind.Moon => FirstHourRunner.Hides(FirstHourSight.World),
        _ => false,
    };

    /// <summary>The place of the thing itself: a field's middle, where the HUD's marker is on its nearest part.</summary>
    public GalacticPosition ThingAt => Thing is GalaxyField field ? field.Centre : At;

    /// <summary>It is on the Celestial Engine's site.</summary>
    public bool IsEngine => Key.Kind == WaypointKind.Station ? Thing is EngineSite : Key.Kind == WaypointKind.Player && Waypoints.OwnIsEngine(Key.Slot);

    /// <summary>Metres from a place to the thing's surface.</summary>
    public double DistanceFrom(GalacticPosition from) => System.Math.Max(0.0, GalacticPosition.Distance(from, At) - Radius);

    /// <summary>Whether a screen point is on the marker's icon or its label's words; Score is lower the closer it is to the icon.</summary>
    public bool Hit(Vector2 pointer, out float score)
    {
        score = float.MaxValue;
        if (!drawn || !On || root == null || !root.gameObject.activeInHierarchy) return false;
        // The marker canvases are screen-space overlays: a world position is a pixel.
        Vector2 at = root.position;
        float scale = Mathf.Max(0.01f, root.lossyScale.x);
        float reach = Mathf.Min(iconHalf + Slack, MaxReach) * scale;
        float distance = (pointer - at).magnitude;
        if (distance <= reach) { score = distance; return true; }
        if (label == null || !label.gameObject.activeInHierarchy) return false;
        Bounds words = label.textBounds; // the words, not the label's (much wider) box
        if (!(words.size.x > 0f) || !(words.size.y > 0f)) return false;
        Vector2 min = label.transform.TransformPoint(words.min), max = label.transform.TransformPoint(words.max);
        float pad = 3f * scale;
        if (pointer.x < min.x - pad || pointer.x > max.x + pad || pointer.y < min.y - pad || pointer.y > max.y + pad) return false;
        score = reach + distance;
        return true;
    }
}

/// <summary>
/// One script's markers. Every frame it calls Begin, then Add for each thing it has a marker for, drawn or not (also the ones switched off, and while the map
/// covers the HUD, so the map's panel has them). The Waypoint objects are used again every frame: don't keep one.
/// </summary>
public sealed class WaypointSource
{
    readonly List<Waypoint> pool = new List<Waypoint>();
    int count, frame = -10;

    public int Count => count;
    public Waypoint this[int i] => pool[i];
    /// <summary>Its script reported this frame or the last.</summary>
    public bool Live => Time.frameCount - frame <= 1;

    public void Begin() { count = 0; frame = Time.frameCount; }

    /// <summary>Reports a marker. Draw it only if the result is On, and then say so with Drawn.</summary>
    public Waypoint Add(WaypointKey key, string name, Color colour, GalacticPosition at)
    {
        if (count == pool.Count) pool.Add(new Waypoint());
        Waypoint w = pool[count++];
        w.Reset(key, name, colour, at);
        return w;
    }
}

/// <summary>
/// Every waypoint (HUD marker) of the game in one place: the marker scripts report theirs through a WaypointSource, the right-click menu (WaypointMenu) and the
/// map's Active waypoints panel read them, and this knows which are switched off. "Nearest X" switches are kept in Prefs like the map's toggles; a fleet
/// ship's is its Marker box, a job's its Show bodies and the player's own waypoints have theirs (all saved with the game); other things stay hidden until the scene changes.
/// </summary>
public static class Waypoints
{
    const string PrefPrefix = "Stardust.Waypoint.";

    static readonly List<WaypointSource> sources = new List<WaypointSource>();
    static readonly WaypointBook book = new WaypointBook();
    static readonly List<WaypointRow> live = new List<WaypointRow>();
    static readonly List<WaypointKey> hidden = new List<WaypointKey>();
    static bool loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        sources.Clear(); live.Clear(); hidden.Clear();
        book.Clear();
        loaded = false;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    /// <summary>Another game may be loaded next, and its home stations have the same names.</summary>
    static void OnSceneChanged(Scene from, Scene to) => book.ForgetHidden();

    public static void Register(WaypointSource source) { if (!sources.Contains(source)) sources.Add(source); }
    public static void Unregister(WaypointSource source) => sources.Remove(source);

    // ------------------------------------------------------------------ on and off

    static WaypointBook Book
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            IReadOnlyList<WaypointKey> nearest = WaypointRules.NearestKeys;
            for (int i = 0; i < nearest.Count; i++)
                if (Prefs.GetInt(PrefPrefix + nearest[i].PrefName, 1) == 0) book.Set(nearest[i], false);
            return book;
        }
    }

    static VesselRecord RecordOf(WaypointKey key) => FleetManager.Active != null ? FleetManager.Active.Roster.Find(key.Slot) : null;
    static ActiveJob JobOf(WaypointKey key) => Player.Active != null && Player.Active.State != null ? Player.Active.State.Jobs.Get(key.Slot) : null;

    /// <summary>The waypoints the player made in the game being played, or null.</summary>
    public static PlayerWaypoints Own => Player.Active != null && Player.Active.State != null ? Player.Active.State.Waypoints : null;

    /// <summary>The player's own waypoint on the same thing as this one, or null (also when this is one of the player's).</summary>
    public static PlayerWaypoint OwnOn(Waypoint w, bool shownOnly = false)
    {
        PlayerWaypoints own = Own;
        return own == null || own.Count == 0 || !PlayerWaypoints.CanMark(w.Key.Kind) ? null : own.On(w.Key.Kind, w.ThingAt, shownOnly);
    }

    internal static bool OwnIsEngine(int id)
    {
        PlayerWaypoint w = Own?.Find(id);
        EngineRunner engine = EngineRunner.Active;
        return w != null && w.Thing == WaypointKind.Station && engine != null && engine.PlanetKnown && GalacticPosition.Distance(w.At, engine.SiteAt) <= PlayerWaypoints.SameSpot;
    }

    public static Color ColourOf(PlayerWaypoint w) => new Color(((w.Colour >> 16) & 255) / 255f, ((w.Colour >> 8) & 255) / 255f, (w.Colour & 255) / 255f);

    public static bool IsOn(WaypointKey key)
    {
        if (key.Kind == WaypointKind.Player) { PlayerWaypoint w = Own?.Find(key.Slot); return w != null && w.Shown; }
        if (key.Kind == WaypointKind.Ship) { VesselRecord r = RecordOf(key); return r == null || r.ShowMarker; }
        if (key.Kind == WaypointKind.Job) { ActiveJob j = JobOf(key); return j == null || j.Shown; }
        return !Book.IsOff(key);
    }

    /// <summary>Switches a waypoint on or off, and remembers it where that belongs.</summary>
    public static void SetOn(WaypointKey key, bool on)
    {
        if (key.Kind == WaypointKind.Player)
        {
            if (Own != null && Own.SetShown(key.Slot, on)) Player.Active.Save();
            return;
        }
        Book.Set(key, on);
        if (key.Nearest)
        {
            Prefs.SetInt(PrefPrefix + key.PrefName, on ? 1 : 0);
            Prefs.Save();
        }
        else if (key.Kind == WaypointKind.Ship)
        {
            VesselRecord r = RecordOf(key);
            if (r != null && r.ShowMarker != on) FleetManager.Active.SetMarker(r, on);
        }
        else if (key.Kind == WaypointKind.Job)
        {
            ActiveJob j = JobOf(key);
            if (j != null && j.Shown != on) { j.Shown = on; Player.Active.Save(); }
        }
    }

    /// <summary>How many single things were hidden from a waypoint and would show again (ShowHidden).</summary>
    public static int HiddenCount()
    {
        hidden.Clear();
        Book.Hidden(hidden);
        int n = 0;
        for (int i = 0; i < hidden.Count; i++)
        {
            WaypointKey key = hidden[i];
            bool there = key.Kind == WaypointKind.Ship ? RecordOf(key) != null : key.Kind == WaypointKind.Job ? JobOf(key) != null : Find(key, GalacticPosition.Zero) != null;
            if (there && !IsOn(key)) n++;
        }
        return n;
    }

    /// <summary>Shows every single thing hidden from a waypoint again. The "nearest X" switches are left as they are.</summary>
    public static void ShowHidden()
    {
        hidden.Clear();
        Book.Hidden(hidden);
        for (int i = 0; i < hidden.Count; i++) SetOn(hidden[i], true);
    }

    // ------------------------------------------------------------------ looking them up

    /// <summary>The lines of the Active waypoints panel, distances from a place.</summary>
    public static void Gather(GalacticPosition from, List<WaypointRow> into)
    {
        live.Clear();
        for (int s = 0; s < sources.Count; s++)
        {
            WaypointSource source = sources[s];
            if (!source.Live) continue;
            for (int i = 0; i < source.Count; i++)
            {
                Waypoint w = source[i];
                if (w.KeptOff) continue;
                live.Add(new WaypointRow { Key = w.Key, Name = w.ListName ?? w.Name, Distance = w.DistanceFrom(from), On = w.On });
            }
        }
        WaypointList.Build(live, Book, into);
    }

    /// <summary>Every waypoint there is now, on or off. They are only good for this frame.</summary>
    public static void All(List<Waypoint> into)
    {
        into.Clear();
        for (int s = 0; s < sources.Count; s++)
        {
            WaypointSource source = sources[s];
            if (!source.Live) continue;
            for (int i = 0; i < source.Count; i++) into.Add(source[i]);
        }
    }

    /// <summary>The waypoint of a switch as it is now (the one nearest a place, when there are several), or null. Not to be kept.</summary>
    public static Waypoint Find(WaypointKey key, GalacticPosition from)
    {
        Waypoint best = null;
        double nearest = double.MaxValue;
        for (int s = 0; s < sources.Count; s++)
        {
            WaypointSource source = sources[s];
            if (!source.Live) continue;
            for (int i = 0; i < source.Count; i++)
            {
                Waypoint w = source[i];
                if (w.Key != key) continue;
                double d = w.DistanceFrom(from);
                if (best != null && d >= nearest) continue;
                best = w; nearest = d;
            }
        }
        return best;
    }

    /// <summary>The marker under a screen point (its icon or its label), or null. Not to be kept.</summary>
    public static Waypoint At(Vector2 pointer)
    {
        Waypoint best = null;
        float bestScore = float.MaxValue;
        for (int s = 0; s < sources.Count; s++)
        {
            WaypointSource source = sources[s];
            if (!source.Live) continue;
            for (int i = 0; i < source.Count; i++)
                if (source[i].Hit(pointer, out float score) && score < bestScore) { best = source[i]; bestScore = score; }
        }
        return best;
    }

    /// <summary>A distance as the waypoint menu and panel say it.</summary>
    public static string Distance(double metres) =>
        metres < 1000.0 ? metres.ToString("0", Ui.Culture) + " m" : (metres * 0.001).ToString(metres < 100000.0 ? "0.0" : "#,0", Ui.Culture) + " km";
}
