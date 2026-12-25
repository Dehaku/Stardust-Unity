using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The way into a game (New Game, Play, loading an autosave) and back to the main menu, behind a loading screen in the look of the web page's: the step the game
/// is in, a bar, how long it has taken and the steps behind it. In a web build the page's own screen opens again instead (LoadingStage.OpenPage), because it goes on
/// moving while the game is frozen; this one can only change between frames. The steps are named by the code that does the work, with LoadingStage.Say.
/// It stays until the ships are in place and the nearest rocks are built, but no longer than AroundSeconds for the rocks.
/// </summary>
public sealed class LoadingScreen : MonoBehaviour
{
    const int AroundRocks = 6;        // the nearest rocks it waits for: the rest are drawn from afar until they are built, as when flying
    const float AroundSeconds = 4f;   // the longest wait for them
    const float LimitSeconds = 30f;   // whatever goes wrong, the screen is gone this long after the scene opened...
    const int LimitFrames = 60;       // ...and this many frames: one frozen frame can last longer than the limit
    const float FadeSeconds = 0.3f;
    const int Rows = 6;

    static LoadingScreen active;
    static bool showing;

    /// <summary>The steps of the screen the game draws itself, or null: none is up, or the web page shows it.</summary>
    public static LoadingProgress Progress { get; private set; }

    /// <summary>A game is being loaded or left. The ship's keys are off, and messages wait.</summary>
    public static bool Showing
    {
        get => showing;
        private set { showing = value; ShipControls.LoadBlock = value; }
    }

    string what;
    float openedAt;     // when the new scene opened (unscaled time), or below 0
    int openedFrame;
    CanvasGroup group;
    float fade = -1f;   // seconds into the fade out, or below 0

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { active = null; showing = false; Progress = null; }

    // ------------------------------------------------------------------ the ways

    /// <summary>
    /// Into the selected profile's game. Prepare (or null) runs first, behind the screen: it returns what went wrong, or null. When something did, the screen goes
    /// and Failed is told.
    /// </summary>
    public static void EnterGame(Func<string> prepare, Action<string> failed)
    {
        if (Showing) return;
        Open("Loading the game", prepare != null ? LoadingProgress.Unpacking : LoadingProgress.Scene);
        active.StartCoroutine(active.Enter(prepare, failed));
    }

    /// <summary>Out of a game: Save writes it, in one go, once the screen is up. Then the main menu's scene loads, and the menu says when it is there.</summary>
    public static void LeaveGame(Action save)
    {
        if (Showing) return;
        Open("Leaving the game", LoadingProgress.Saving);
        active.StartCoroutine(active.Leave(save));
    }

    IEnumerator Enter(Func<string> prepare, Action<string> failed)
    {
        yield return null; // the screen is drawn before the work takes the frame
        yield return null;
        if (prepare != null)
        {
            string problem;
            try { problem = prepare(); }
            catch (Exception e) { Debug.LogException(e); problem = e.Message; }
            if (problem != null) { LoadingStage.Ready(); failed?.Invoke(problem); yield break; }
        }
        LoadingStage.Say(LoadingProgress.Scene);
        yield return null;
        AsyncOperation load = SceneManager.LoadSceneAsync(SceneFlow.GameScene);
        if (load == null) { LoadingStage.Ready(); failed?.Invoke("The game's scene couldn't be loaded."); yield break; }
        float from = LoadingProgress.PlaceOf(LoadingProgress.Scene);
        while (!load.isDone)
        {
            if (load.progress < 0.9f) LoadingStage.Tell("", Mathf.Lerp(from, LoadingProgress.SceneDone, load.progress / 0.9f));
            yield return null;
        }

        // The scene is open. Its scripts name their own steps as they wake and start; the ships are put in place at the first physics step.
        while (FleetManager.Active == null || !FleetManager.Active.Placed || AsteroidStreamer.Active == null || !AsteroidStreamer.Active.Initialised) yield return null;
        LoadingStage.Say("Preparing the shaders"); // the ones met later are drawn once now (ShaderWarmUp)
        yield return new WaitForEndOfFrame();
        yield return null;
        int placed = Time.frameCount;
        float since = Time.unscaledTime;
        while (Time.unscaledTime - since < AroundSeconds)
        {
            AsteroidStreamer world = AsteroidStreamer.Active;
            if (world == null) break;
            if (world.ScanFrame > placed)
            {
                AsteroidStreamer.Around a = world.AroundPlayer(AroundRocks);
                if (a.Settled) break;
                if (a.SectorsReady < a.Sectors) Count(LoadingProgress.Charting, a.SectorsReady, a.Sectors, "sectors", LoadingProgress.PlaceOf(LoadingProgress.Rocks));
                else Count(LoadingProgress.Rocks, a.BodiesReady, a.Bodies, "asteroids", 0.99f);
            }
            yield return null;
        }
        LoadingStage.Ready();
    }

    static void Count(string step, int ready, int all, string things, float to)
    {
        LoadingStage.Say(step);
        LoadingStage.Tell($"{ready} of {all} {things}", Mathf.Lerp(LoadingProgress.PlaceOf(step), to, all > 0 ? (float)ready / all : 1f));
    }

    IEnumerator Leave(Action save)
    {
        yield return null;
        yield return null;
        save(); // the saves and the scene change belong in one frame: nothing may change in the game between them
        LoadingStage.Say("Closing the game");
        SceneManager.LoadScene(SceneFlow.MenuScene);
    }

    // ------------------------------------------------------------------ up and down

    static void Open(string what, string first)
    {
        if (active != null) Destroy(active.gameObject); // the last one, still fading
        var go = new GameObject("Loading Screen");
        DontDestroyOnLoad(go);
        active = go.AddComponent<LoadingScreen>();
        active.what = what;
        active.openedAt = -1f;
        Showing = true;
        SceneManager.sceneLoaded += active.OnSceneLoaded;
        if (LoadingStage.OpenPage(what, first)) return;
        Progress = new LoadingProgress(first, Time.realtimeSinceStartupAsDouble);
        active.Build();
    }

    /// <summary>LoadingStage.Ready calls this.</summary>
    public static void Close()
    {
        if (!Showing) return;
        Showing = false;
        if (active == null) return;
        if (Progress != null)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            Progress.Finish(now);
            Debug.Log("[Stardust] " + Progress.Summary(active.what, now));
        }
        active.fade = 0f;
        if (active.group != null) active.group.blocksRaycasts = false;
        active.shown = Progress;
        Progress = null;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        openedAt = Time.unscaledTime;
        openedFrame = Time.frameCount;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (haloSprite != null) { Destroy(haloSprite.texture); Destroy(haloSprite); }
        if (active == this) { active = null; if (Showing) Showing = false; }
    }

    void Update()
    {
        if (fade >= 0f)
        {
            fade += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (group != null) group.alpha = 1f - fade / FadeSeconds;
            if (fade >= FadeSeconds) { Destroy(gameObject); return; }
        }
        else if (openedAt >= 0f && Time.unscaledTime - openedAt > LimitSeconds && Time.frameCount - openedFrame > LimitFrames)
        {
            Debug.LogWarning($"[Stardust] {what} took too long; the loading screen goes away without waiting for the rest.");
            StopAllCoroutines();
            LoadingStage.Ready();
        }
        Draw();
    }

    // ------------------------------------------------------------------ the picture

    static readonly Color Back = new Color32(5, 8, 12, 255), TitleColor = new Color32(255, 194, 94, 255), Bright = new Color32(228, 242, 250, 255),
        Soft = new Color32(159, 183, 196, 255), Quiet = new Color32(125, 150, 163, 255), Track = new Color32(20, 33, 43, 255),
        Bar = new Color32(63, 169, 216, 255), Tick = new Color32(95, 211, 160, 255);
    const float Width = 900f, LineHeight = 36f;

    LoadingProgress shown;
    TMP_Text step, percent, note, clock;
    RectTransform bar, shine;
    Sprite haloSprite;
    readonly CanvasGroup[] rows = new CanvasGroup[Rows];
    readonly TMP_Text[] rowNames = new TMP_Text[Rows], rowTimes = new TMP_Text[Rows];

    void Build()
    {
        var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000; // above everything but a save folder's own message (SaveRoot)
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = canvasGo.AddComponent<CanvasGroup>();

        RectTransform back = Ui.Node("Back", canvasGo.transform).Stretch();
        Ui.Flat(back, Back, true);

        RectTransform halo = Centred("Halo", back, 900f, 230f, 190f);
        var haloImage = halo.gameObject.AddComponent<Image>();
        haloImage.raycastTarget = false;
        haloImage.sprite = haloSprite = RadialSprite.Make();
        haloImage.color = new Color(1f, 0.43f, 0.08f, 0.05f);
        TMP_Text title = Ui.Label(Centred("Title", back, 1200f, 120f, 190f), "STARDUST", 84f, TitleColor, UiWeight.Bold, TextAlignmentOptions.Midline);
        title.characterSpacing = 22f;
        title.overflowMode = TextOverflowModes.Overflow;
        title.rectTransform.Stretch();

        RectTransform box = Centred("Progress", back, Width, 400f, -110f);
        step = Line(box, 0f, 30f, Bright, UiWeight.SemiBold, TextAlignmentOptions.MidlineLeft);
        percent = Line(box, 0f, 30f, Bright, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        RectTransform track = Ui.Node("Track", box).TopLeft(0f, 52f, Width, 16f);
        Ui.Flat(track, Track);
        bar = Ui.Node("Bar", track).TopLeft(0f, 0f, 2f, 16f);
        Ui.Flat(bar, Bar);
        bar.gameObject.AddComponent<RectMask2D>();
        shine = Ui.Node("Shine", bar).TopLeft(0f, -40f, 260f, 96f); // a light running along it: the game is alive
        var shineImage = shine.gameObject.AddComponent<Image>();
        shineImage.raycastTarget = false;
        shineImage.sprite = haloSprite;
        shineImage.color = new Color(1f, 1f, 1f, 0.55f);
        note = Line(box, 78f, 21f, Soft, UiWeight.Medium, TextAlignmentOptions.MidlineLeft);
        clock = Line(box, 78f, 21f, Quiet, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        for (int i = 0; i < Rows; i++)
        {
            RectTransform row = Ui.Node("Step", box).TopLeft(0f, 126f + i * LineHeight, Width, LineHeight);
            rows[i] = row.gameObject.AddComponent<CanvasGroup>();
            Stroke(row, new Vector2(6f, -20f), 9f, -45f);
            Stroke(row, new Vector2(14.5f, -17f), 16f, 50f);
            rowNames[i] = Line(row, 0f, 21f, Soft, UiWeight.Medium, TextAlignmentOptions.MidlineLeft);
            rowNames[i].rectTransform.TopLeft(38f, 0f, Width - 180f, LineHeight);
            rowTimes[i] = Line(row, 0f, 21f, Quiet, UiWeight.Medium, TextAlignmentOptions.MidlineRight);
        }
        Draw();
    }

    static RectTransform Centred(string name, Transform parent, float width, float height, float up)
    {
        RectTransform r = Ui.Node(name, parent);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = new Vector2(0f, up);
        r.sizeDelta = new Vector2(width, height);
        return r;
    }

    static TMP_Text Line(RectTransform parent, float y, float size, Color color, UiWeight weight, TextAlignmentOptions align)
    {
        TMP_Text t = Ui.Label(parent, "", size, color, weight, align);
        t.richText = false; // a ship's name can be in it
        t.rectTransform.TopLeft(0f, y, Width, Mathf.Max(LineHeight, size * 1.5f));
        return t;
    }

    /// <summary>Half of a row's tick mark.</summary>
    static void Stroke(RectTransform row, Vector2 at, float length, float angle)
    {
        RectTransform r = Ui.Node("Tick", row);
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = at;
        r.sizeDelta = new Vector2(length, 2.6f);
        r.localRotation = Quaternion.Euler(0f, 0f, angle);
        Ui.Flat(r, Tick);
    }

    void Draw()
    {
        LoadingProgress p = Progress ?? shown;
        if (step == null || p == null) return;
        p.Tick(Time.unscaledDeltaTime);
        double now = Time.realtimeSinceStartupAsDouble;
        if (fade < 0f)
        {
            step.text = p.Current + new string('.', 1 + (int)(now / 0.4 % 3));
            note.text = p.Note;
            int seconds = (int)p.Elapsed(now);
            clock.text = $"{seconds / 60}:{seconds % 60:00}";
        }
        percent.text = Mathf.FloorToInt(p.Shown * 100f) + "%";
        float full = Mathf.Max(2f, p.Shown * Width);
        bar.sizeDelta = new Vector2(full, 16f);
        shine.anchoredPosition = new Vector2((float)(now / 1.6 % 1.0) * (full + 260f) - 260f, 40f);
        for (int i = 0; i < Rows; i++)
        {
            bool used = i < p.Done.Count;
            rows[i].alpha = used ? 1f - i * 0.14f : 0f;
            if (!used) continue;
            rowNames[i].text = p.Done[i].Name;
            rowTimes[i].text = p.Done[i].Seconds >= 0.05 ? p.Done[i].Seconds.ToString("0.0", Ui.Culture) + " s" : "";
        }
    }
}
