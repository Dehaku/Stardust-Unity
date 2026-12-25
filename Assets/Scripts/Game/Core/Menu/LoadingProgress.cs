using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// What a loading screen shows: the step the game is in, the steps behind it with their times, and a bar that only goes forward. The steps and their places on
/// the bar are here for every loading screen: the web page's (TemplateData/loading.js) is told the place with each step, the game's own is LoadingScreen.
/// </summary>
public sealed class LoadingProgress
{
    public const string Unpacking = "Unpacking the save", Scene = "Loading the scene", FirstPicture = "Drawing the first picture",
        Charting = "Charting the space around you", Rocks = "Building nearby asteroids", Saving = "Saving your game";
    /// <summary>The scene's own share of the bar: from its step's place to here, by how much of it is loaded.</summary>
    public const float SceneDone = 0.4f;
    /// <summary>How far past its place the bar creeps while a step lasts.</summary>
    public const float Creep = 0.08f;

    /// <summary>Where each step is on the bar. A step that isn't here leaves the bar where it is.</summary>
    static readonly Dictionary<string, float> Places = new Dictionary<string, float>
    {
        // The program starting, after the download (web).
        ["Loading your settings"] = 0.47f, ["Opening your saves"] = 0.5f,
        // The main menu: at the start, and on the way back from a game.
        ["Building the main menu"] = 0.6f, ["Reading your saved games"] = 0.72f, ["Setting up the scene behind the menu"] = 0.8f, [FirstPicture] = 0.9f,
        // Into a game.
        [Unpacking] = 0.01f, [Scene] = 0.05f, ["Reading your save"] = 0.42f, ["Making a new game"] = 0.42f, ["Reading your ships"] = 0.46f,
        ["Building your ships"] = 0.5f, ["Opening the galaxy"] = 0.62f, ["Making a new galaxy"] = 0.62f, ["Preparing the shaders"] = 0.66f,
        [Charting] = 0.72f, [Rocks] = 0.8f,
        // Out of a game.
        [Saving] = 0.05f, ["Saving your ships"] = 0.15f, ["Saving the asteroids"] = 0.25f, ["Finishing the autosave"] = 0.4f, ["Closing the game"] = 0.5f,
    };

    public readonly struct Step
    {
        public readonly string Name;
        public readonly double Seconds;
        public Step(string name, double seconds) { Name = name; Seconds = seconds; }
    }

    readonly List<Step> done = new List<Step>(); // in the order they ended
    readonly double startedAt;
    double stepAt;
    float limit;

    public LoadingProgress(string first, double now) { Current = first; startedAt = stepAt = now; Reach(PlaceOf(first)); }

    /// <summary>The step the game is in.</summary>
    public string Current { get; private set; }
    /// <summary>A line about it ("12 of 40 asteroids"), or "".</summary>
    public string Note { get; private set; } = "";
    /// <summary>The bar, 0 to 1: how far the work is, and how far it is drawn (it catches up smoothly).</summary>
    public float Bar { get; private set; }
    public float Shown { get; private set; }
    /// <summary>The steps behind, the last one first. One that came back is there once, with its times together.</summary>
    public IReadOnlyList<Step> Done => done;

    /// <summary>A step's place on the bar, or -1.</summary>
    public static float PlaceOf(string step) => step != null && Places.TryGetValue(step, out float at) ? at : -1f;

    public double Elapsed(double now) => now - startedAt;

    /// <summary>The next step starts. The same one again changes nothing.</summary>
    public void Say(string step, double now)
    {
        if (string.IsNullOrEmpty(step) || step == Current) return;
        End(now);
        Current = step;
        Note = "";
        Reach(PlaceOf(step));
    }

    /// <summary>How far the current step is: a line, and the bar's place (below 0: as it is).</summary>
    public void Tell(string note, float bar = -1f)
    {
        Note = note ?? "";
        if (bar <= Bar) return;
        Bar = Math.Min(bar, 1f);
        limit = Math.Max(limit, Bar);
    }

    /// <summary>All done: the bar is full.</summary>
    public void Finish(double now)
    {
        End(now);
        Current = "";
        Bar = limit = 1f;
    }

    /// <summary>A frame: the bar creeps on inside its step, so it always moves and never claims the next one.</summary>
    public void Tick(float seconds)
    {
        seconds = Math.Max(0f, Math.Min(seconds, 0.1f));
        Bar += (limit - Bar) * (1f - (float)Math.Exp(-seconds / 4f));
        Shown += (Bar - Shown) * (1f - (float)Math.Exp(-seconds * 8f));
    }

    /// <summary>One line for the log: "Loading the game: 4.1 s. Loading the scene 1.2, ...". Steps under 0.05 s are left out.</summary>
    public string Summary(string what, double now)
    {
        var text = new StringBuilder(what).Append(": ").Append(Tenths(Elapsed(now))).Append(" s.");
        string between = " ";
        for (int i = done.Count - 1; i >= 0; i--)
        {
            if (done[i].Seconds < 0.05) continue;
            text.Append(between).Append(done[i].Name).Append(' ').Append(Tenths(done[i].Seconds));
            between = ", ";
        }
        return text.ToString();
    }

    static string Tenths(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);

    void End(double now)
    {
        double took = Math.Max(0.0, now - stepAt);
        stepAt = now;
        if (string.IsNullOrEmpty(Current)) return;
        for (int i = done.Count - 1; i >= 0; i--)
            if (done[i].Name == Current) { took += done[i].Seconds; done.RemoveAt(i); }
        done.Insert(0, new Step(Current, took));
    }

    void Reach(float place)
    {
        if (place < 0f) return;
        Bar = Math.Max(Bar, place);
        limit = Math.Max(limit, Math.Min(0.99f, place + Creep));
    }
}
