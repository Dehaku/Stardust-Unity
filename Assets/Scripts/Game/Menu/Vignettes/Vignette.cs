using System;
using UnityEngine;

/// <summary>
/// One camera keyframe of a vignette's shot, in the vignette's own space (its stage is the origin). The camera sits at Position looking at Look
/// with a field of view of Fov degrees; between keys it eases. Edited in the inspector through MenuVignettes' shot overrides.
/// </summary>
[Serializable]
public struct ShotKey
{
    [Tooltip("Seconds into the vignette.")] public float time;
    [Tooltip("Where the camera is, relative to the vignette's stage.")] public Vector3 position;
    [Tooltip("The point it looks at, relative to the vignette's stage.")] public Vector3 look;
    [Tooltip("Vertical field of view, in degrees.")] public float fov;

    public ShotKey(float time, Vector3 position, Vector3 look, float fov = 45f) { this.time = time; this.position = position; this.look = look; this.fov = fov; }
}

/// <summary>
/// A scripted scene of the main menu's background: it makes what it needs (Prepare, while the screen is dark or another scene plays), plays
/// 15 seconds of it (Begin once, Tick every frame with the time into it, End to clear it away) and says where the camera should be (Shots).
/// Ships and bodies are the real ones; the script moves them and calls the real tool code. Everything stays within a few hundred metres of
/// the vignette's Stage, which sits on a ring round Unity's origin, so the floating origin never shifts.
/// </summary>
public abstract class Vignette
{
    protected VignetteKit Kit { get; private set; }
    /// <summary>Where this vignette's space starts in the scene: its local (0,0,0).</summary>
    protected Vector3 Stage { get; private set; }

    /// <summary>The caption shown at the bottom of the screen.</summary>
    public abstract string Caption { get; }

    /// <summary>Whether the scene counts its bodies before it can start (a clamp or a cut needs the body's Mass).</summary>
    protected virtual bool NeedsCounted => false;

    /// <summary>The camera's default shot, in stage space. The menu's shot overrides replace it.</summary>
    public abstract ShotKey[] Shots { get; }

    /// <summary>The camera pushes the field of view out by this much (a hyperdrive jump), in degrees.</summary>
    public float FovKick { get; protected set; }

    /// <summary>Makes what the scene needs, at its stage. Called once, well before Begin.</summary>
    public void Prepare(VignetteKit kit, Vector3 stage)
    {
        Kit = kit;
        Stage = stage;
        FovKick = 0f;
        OnPrepare();
    }

    protected abstract void OnPrepare();

    /// <summary>Everything the scene made is whole and ready to play.</summary>
    public virtual bool Ready => Kit != null && Kit.BodiesReady(NeedsCounted);

    /// <summary>Keeps the prepared scene invisible until it is launched (the menu calls it every frame while the scene waits).</summary>
    public void HideUntilLaunch() { if (Kit != null) Kit.HideUntilLaunch(); }

    /// <summary>Shows the prepared scene (the menu calls it just before Begin).</summary>
    public void Reveal() { if (Kit != null) Kit.Reveal(); }

    /// <summary>The scene starts (time 0).</summary>
    public virtual void Begin() { }

    /// <summary>Plays the scene at a time into it, in seconds (0 to 15), once a frame.</summary>
    public abstract void Tick(float t);

    /// <summary>The scene is over: everything it made is destroyed.</summary>
    public virtual void End()
    {
        if (Kit != null) Kit.DestroyAll();
        Kit = null;
    }

    /// <summary>A point in stage space as a point in the scene.</summary>
    protected Vector3 W(float x, float y, float z) => Stage + new Vector3(x, y, z);
    protected Vector3 W(Vector3 local) => Stage + local;
}
