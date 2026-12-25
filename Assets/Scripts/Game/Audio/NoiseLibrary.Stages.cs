using System.Collections;
using UnityEngine;

/// <summary>How a library plays its candidates. Own: a player written for that one sound (NoiseLibrary.cs); the rest are shared.</summary>
public enum NoiseStage
{
    Own,
    /// <summary>A loop at the ship while something works, louder and higher the harder it works.</summary>
    Work,
    /// <summary>A one-shot at a place in the world.</summary>
    Place,
    /// <summary>A warning, heard everywhere and cut after a few seconds.</summary>
    Alarm,
    /// <summary>A one-shot of the interface, heard everywhere.</summary>
    Interface,
    /// <summary>A loop at something you come close to.</summary>
    Near,
}

/// <summary>The players most libraries share, by NoiseShelf.Stage: how the game would play a tool, a machine, an event, a warning or a place.</summary>
public partial class NoiseLibrary
{
    bool autoWork = true, grinderUnder;
    float workLevel = 0.7f, stageClock, placeDistance, nearDistance;

    const float WorkCycle = 9f, WorkSeconds = 6.5f; // a tool used for a while, let go, used again
    const float NearSweep = 18f;                    // coming close and going away again
    const float NearRange = 20f;                    // how far out a place is followed, in multiples of its full-volume distance

    static bool LoopedStage(NoiseStage stage) => stage == NoiseStage.Work || stage == NoiseStage.Near;

    bool ShelfLoops => LoopedStage(Shelf.Stage) || (Shelf.Stage == NoiseStage.Own && Looped(Shelf.Kind));

    /// <summary>Starts the candidate the shared way; false when the library has a player of its own.</summary>
    bool PlayStage(NoiseOption o)
    {
        switch (Shelf.Stage)
        {
            case NoiseStage.Own: return false;
            case NoiseStage.Work:
            case NoiseStage.Near: PlayAmbience(o); return true;
            default: run = StartCoroutine(OneShots(o, Shelf)); return true;
        }
    }

    IEnumerator OneShots(NoiseOption o, NoiseShelf at)
    {
        while (true)
        {
            if (o == null || o.Main == null) { status = "Nothing to play (file missing)"; yield break; }
            bool place = at.Stage == NoiseStage.Place;
            var where = new Vector3(0f, -4f, place ? placeDistance : 20f);
            float fade = at.Hold > 0f ? 0.4f : 0f, volume = at.Volume * o.Gain;
            status = "Playing: " + o.Label;
            PlayAt(o.Main, where, volume, 1f, place ? at.Distance : ShipSound.MinDistance, 600f, 0f, at.Hold, fade, place);
            PlayAt(o.LayerClip, where, volume * 0.8f, 1f, place ? at.Distance : ShipSound.MinDistance, 600f, 0f, at.Hold, fade, place);
            float seconds = at.Hold > 0f ? Mathf.Min(at.Hold, o.Main.length) : o.Main.length;
            yield return new WaitForSeconds(seconds);
            status = repeat ? "Again in a moment" : "Done";
            if (!repeat) yield break;
            yield return new WaitForSeconds(at.Every);
        }
    }

    /// <summary>The looped candidate this frame: how loud, how high and where. False when the library isn't a shared loop.</summary>
    bool DriveStage(float dt, out float want)
    {
        want = 0f;
        if (!LoopedStage(Shelf.Stage)) return false;
        NoiseOption o = Shelf.Options.Count > 0 ? Shelf.Options[index[shelf]] : null;
        if (ambience == null || o == null) return true;
        if (playing) stageClock += dt;
        want = Shelf.Volume * o.Gain * master;
        if (Shelf.Stage == NoiseStage.Work)
        {
            bool on = true;
            if (autoWork)
            {
                float t = stageClock % WorkCycle;
                on = t < WorkSeconds;
                if (on) workLevel = Mathf.Clamp01(0.35f + 0.65f * Mathf.Clamp01(t / 3f) + (Mathf.PerlinNoise(3f, stageClock * 0.8f) - 0.5f) * 0.3f);
            }
            status = on ? $"Working at {Mathf.RoundToInt(workLevel * 100f)}%" : "Let go";
            want *= on ? Mathf.Lerp(0.4f, 1f, workLevel) : 0f;
            ambience.pitch = Mathf.Lerp(0.9f, 1.12f, workLevel);
            ambience.transform.position = ShipAt;
        }
        else
        {
            float near = Shelf.Distance * 0.5f, far = Shelf.Distance * NearRange;
            if (autoWork) nearDistance = Mathf.Lerp(far, near, Mathf.Sqrt(0.5f - 0.5f * Mathf.Cos(stageClock * Mathf.PI * 2f / NearSweep)));
            status = $"{Mathf.RoundToInt(nearDistance).ToString("N0")} m away";
            ambience.minDistance = Shelf.Distance;
            ambience.maxDistance = far * 1.5f;
            ambience.transform.position = new Vector3(0.3f, 0f, 0.95f) * nearDistance;
        }
        return true;
    }

    /// <summary>The grinder's loop at a steady bite under a library, to hear whether a sound carries over a working ship.</summary>
    bool GrinderUnder => grinderUnder && playing && Shelf.Stage != NoiseStage.Own;

    void ResetStage()
    {
        stageClock = 0f;
        placeDistance = Shelf.Distance;
        nearDistance = Shelf.Distance * 3f;
    }

    void StageControls()
    {
        switch (Shelf.Stage)
        {
            case NoiseStage.Work:
                autoWork = GUILayout.Toggle(autoWork, " Used and let go on its own", toggle);
                GUILayout.Label($"How hard it works: {Mathf.RoundToInt(workLevel * 100f)}%", body);
                GUI.enabled = !autoWork;
                workLevel = GUILayout.HorizontalSlider(workLevel, 0f, 1f);
                GUI.enabled = true;
                break;
            case NoiseStage.Near:
                autoWork = GUILayout.Toggle(autoWork, " Come close and go away on its own", toggle);
                GUILayout.Label($"Distance: {Mathf.RoundToInt(nearDistance).ToString("N0")} m", body);
                GUI.enabled = !autoWork;
                nearDistance = GUILayout.HorizontalSlider(nearDistance, Shelf.Distance * 0.5f, Shelf.Distance * NearRange);
                GUI.enabled = true;
                break;
            case NoiseStage.Place:
                GUILayout.Label($"{Mathf.RoundToInt(placeDistance)} m away (moves with the next one)", body);
                placeDistance = GUILayout.HorizontalSlider(placeDistance, 5f, 300f);
                break;
            case NoiseStage.Alarm:
                GUILayout.Label($"Heard everywhere, cut after {Shelf.Hold:0.#} seconds.", dim);
                break;
            case NoiseStage.Interface:
                GUILayout.Label("Heard everywhere, like the other interface sounds.", dim);
                break;
        }
        GUILayout.Space(6);
        grinderUnder = GUILayout.Toggle(grinderUnder, " With the grinder running under it", toggle);
        GUILayout.Space(6);
        GUILayout.Label(Shelf.Note, dim);
    }

    // ---- the libraries, by group ----

    Vector2 shelfScroll;
    GUIStyle group, shelfRow, shelfOn;

    void ShelfList(float height)
    {
        if (group == null)
        {
            group = new GUIStyle(dim) { fontSize = 15, fontStyle = FontStyle.Bold, margin = new RectOffset(4, 4, 8, 0) };
            shelfRow = new GUIStyle(row) { fontSize = 15, padding = new RectOffset(10, 6, 2, 2), margin = new RectOffset(4, 4, 1, 1) };
            shelfOn = new GUIStyle(rowOn) { fontSize = 15, padding = shelfRow.padding, margin = shelfRow.margin };
        }
        GUILayout.BeginVertical(GUILayout.Width(300f));
        shelfScroll = GUILayout.BeginScrollView(shelfScroll, GUILayout.Height(height));
        string last = null;
        for (int s = 0; s < shelves.Count; s++)
        {
            if (shelves[s].Group != last) { last = shelves[s].Group; GUILayout.Label(last, group); }
            string mark = picks.ContainsKey(shelves[s].Kind) ? "★ " : "";
            if (GUILayout.Button(mark + shelves[s].Name, s == shelf ? shelfOn : shelfRow, GUILayout.Height(25)) && s != shelf) SelectShelf(s);
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
    }

    /// <summary>Keeps the chosen library in sight when Tab moves to it.</summary>
    void ShowShelf()
    {
        int groups = 0;
        for (int s = 0; s <= shelf; s++) if (s == 0 || shelves[s].Group != shelves[s - 1].Group) groups++;
        shelfScroll.y = Mathf.Max(0f, shelf * 27f + groups * 30f - 300f);
    }
}
