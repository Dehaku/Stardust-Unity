using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Put on every body the asteroid streamer makes: which generated asteroid (or split-off piece) it is, and what it was built from. The
/// streamer unloads it when the player is far away and saves it if it changed; if it is destroyed any other way (ground to nothing, sold,
/// delivered) the streamer is told, so it is never made again.
/// </summary>
[DisallowMultipleComponent]
public class StreamedBody : MonoBehaviour
{
    [SerializeField, HideInInspector] string key;
    [SerializeField, HideInInspector] BodySpec spec;
    [SerializeField, HideInInspector] GalacticPositionData generatedAt;
    [SerializeField, HideInInspector] bool fromRecord;

    /// <summary>Raised when a streamed body is destroyed for good: not unloaded by the streamer, and not because the game is ending.</summary>
    public static event Action<StreamedBody> Gone;

    static bool quitting;
    static readonly List<StreamedBody> all = new List<StreamedBody>();

    /// <summary>Every enabled streamed body (the streamer looks here for pieces a split made).</summary>
    public static IReadOnlyList<StreamedBody> All => all;

    /// <summary>Set by the streamer for a body it is about to unload: it will be made again, so it is not consumed.</summary>
    [NonSerialized] public bool Unloading;
    /// <summary>The streamer knows this body. A copy made by a split has the same saved fields but is not registered yet, which is how a new piece is told from its parent.</summary>
    [NonSerialized] public bool Registered;

    public BodyId Id => BodyId.TryParse(key, out BodyId id) ? id : default;
    public BodySpec Spec => spec;
    /// <summary>Where the body was generated; compared with where it is when unloading, to tell if it moved.</summary>
    public GalacticPosition GeneratedAt => generatedAt.ToPosition();
    /// <summary>The body came from a record (changed earlier), so it is saved again when unloaded whatever happens.</summary>
    public bool FromRecord => fromRecord;

    public void Set(BodyId id, BodySpec bodySpec, GalacticPosition generated, bool recorded)
    {
        key = id.Key;
        spec = bodySpec;
        generatedAt = generated.ToData();
        fromRecord = recorded;
        Registered = true;
    }

    /// <summary>Gives a piece split off a streamed body its own id.</summary>
    public void Rename(BodyId id)
    {
        key = id.Key;
        fromRecord = true; // a new piece always has to be saved: it can't be generated
        Registered = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void WatchQuit()
    {
        quitting = false;
        Gone = null;
        all.Clear();
        Application.quitting -= OnQuit;
        Application.quitting += OnQuit;
    }

    static void OnQuit() => quitting = true;

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    void OnDestroy()
    {
        if (Unloading || quitting || !Application.isPlaying || !gameObject.scene.isLoaded) return;
        Gone?.Invoke(this);
    }
}
