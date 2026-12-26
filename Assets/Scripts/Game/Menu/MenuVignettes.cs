using System;
using Fraktalia.VoxelGen;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The main menu's background: short scripted scenes (vignettes) that show what the game can do, played one after another behind the menu and
/// then round again, each 15 seconds with a soft fade through black between them and a caption at the bottom of the screen. The camera is the
/// vignettes' own (MenuCameraRig): no mouse or key moves it, and each vignette says where it sits (its Shots, which the shot overrides below can
/// replace so a framing can be tuned in the inspector). The main menu (MainMenu) adds this to the menu scene and leaves the rest to it.
///
/// The menu scene has no game state: no player, no fleet, no streamer. Each vignette makes real ships and voxel bodies through a VignetteKit,
/// plays, and destroys all of it. Nothing here reads or writes a save or a setting. Each vignette has its own stage on a ring round Unity's origin
/// (all within 1 km, so the floating origin never shifts, and WorldOrigin's automatic shifting is held off while this runs); the next one is made
/// during the end of the one playing, so the screen is only black while a heavy body (the moon) is still generating.
/// </summary>
public class MenuVignettes : MonoBehaviour
{
    /// <summary>One vignette's camera shot, replacing its default (Vignette.Shots) when Use Override is on.</summary>
    [Serializable]
    public class ShotOverride
    {
        public string vignette;
        public bool useOverride;
        public ShotKey[] keys = new ShotKey[0];
    }

    [Header("Prefabs (filled in by the editor: Stardust/Menu/Assign Vignette References)")]
    [Tooltip("The Ship prefab (Assets/Prefabs/Stardust/Ship.prefab).")]
    [SerializeField] GameObject shipPrefab;
    [Tooltip("The StreamedAsteroid prefab (Assets/Prefabs/Stardust/StreamedAsteroid.prefab).")]
    [SerializeField] GameObject asteroidPrefab;

    [Header("Playback")]
    [Tooltip("Play on its own when the scene starts. Off: call Play (the editor test does).")]
    [SerializeField] bool playOnStart = true;
    [Tooltip("The radius of the ring the vignettes' stages sit on round Unity's origin, in metres (their action stays within about 150 m of their stage).")]
    [SerializeField, Min(200f)] float stageRadius = 350f;
    [Tooltip("How far to the right of the screen's centre the action is held, as a share of half the screen's width: the menu is on the left.")]
    [SerializeField, Range(0f, 0.8f)] float actionRightBias = 0.4f;
    [Tooltip("The longest to wait, in seconds, for a vignette's bodies to generate before it plays anyway.")]
    [SerializeField, Min(2f)] float readyTimeout = 12f;
    [Tooltip("Milliseconds a frame the voxel bodies may take to generate while the screen is dark between vignettes.")]
    [SerializeField, Range(1f, 60f)] float darkVoxelMs = 25f;
    [Tooltip("Show only this vignette (0-based), over and over. Negative: all of them in order.")]
    [SerializeField] int onlyThis = -1;

    [Header("Look")]
    [Tooltip("The caption's size in pixels (at 1080 tall).")]
    [SerializeField, Min(10f)] float captionSize = 26f;
    [Tooltip("Camera shot overrides, one per vignette by name. Use the editor menu 'Stardust/Menu/Copy Default Shots Into Overrides' to start from the defaults.")]
    [SerializeField] ShotOverride[] shotOverrides = new ShotOverride[0];

    Vignette[] vignettes;
    Vignette currentVignette, upcomingVignette;
    int index = -1, upcomingIndex = -1;
    float time, waited;
    bool playing;
    MenuCameraRig rig;
    Image blackout;
    TMP_Text caption;
    bool restoreAutoShift;
    static readonly Color Ink = new Color(0.9f, 0.94f, 0.96f);

    /// <summary>The vignettes in play order (fresh ones each time, since a vignette keeps its scene's state).</summary>
    static Vignette[] MakeAll() => new Vignette[]
    {
        new DockVignette(), new ClampVignette(), new LaserVignette(), new MoonVignette(), new GrinderVignette(), new BuilderVignette(), new ScanVignette(), new ChargeVignette(),
    };

    /// <summary>How many vignettes there are.</summary>
    public static int Count => MakeAll().Length;

    /// <summary>The number of the vignette now playing (0-based), or -1 while one is being made.</summary>
    public int Index => index;

    /// <summary>The seconds into the vignette now playing.</summary>
    public float PlayTime => time;

    static MenuVignettes instance;
    static int pendingForce = -1;

    /// <summary>
    /// Debug: shows only one vignette, over and over, by name ("Grinder", "GrinderVignette", "scan", ...) or 0-based number ("3"); null or "" goes
    /// back to all of them. Works while the menu scene is playing (restarts at that vignette), or before it (applied at Start).
    /// From the editor: Stardust/Script eval, or a one-line MonoBehaviour calling MenuVignettes.Force("Scan"). Returns false if the name matches none.
    /// </summary>
    public static bool Force(string name)
    {
        Vignette[] all = MakeAll();
        int found = -1;
        if (!string.IsNullOrEmpty(name))
        {
            if (!int.TryParse(name, out found) || found < 0 || found >= all.Length)
            {
                found = -1;
                for (int i = 0; i < all.Length; i++)
                {
                    string n = all[i].GetType().Name;
                    if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase) || string.Equals(n, name + "Vignette", StringComparison.OrdinalIgnoreCase)) { found = i; break; }
                }
                if (found < 0) return false;
            }
        }
        if (instance != null && instance.vignettes != null)
        {
            instance.onlyThis = found;
            instance.Play(found >= 0 ? found : 0);
        }
        else pendingForce = found;
        return true;
    }

    void OnEnable() { instance = this; }

    void Reset() => AssignReferences();

    void OnValidate() { if (shipPrefab == null || asteroidPrefab == null) AssignReferences(); }

    /// <summary>Finds the two prefabs in the project (editor only), so the component works as soon as it is added.</summary>
    void AssignReferences()
    {
#if UNITY_EDITOR
        if (shipPrefab == null) shipPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Stardust/Ship.prefab");
        if (asteroidPrefab == null) asteroidPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Stardust/StreamedAsteroid.prefab");
#endif
    }

    /// <summary>Copies every vignette's default shot into the overrides (switched off), to tune from. Editor helper.</summary>
    public void CopyDefaultShots()
    {
        Vignette[] all = MakeAll();
        shotOverrides = new ShotOverride[all.Length];
        for (int i = 0; i < all.Length; i++)
            shotOverrides[i] = new ShotOverride { vignette = all[i].GetType().Name, useOverride = false, keys = (ShotKey[])all[i].Shots.Clone() };
    }

    void Start()
    {
        if (shipPrefab == null || asteroidPrefab == null)
        {
            Debug.LogError("[Stardust] MenuVignettes needs the Ship and StreamedAsteroid prefabs: use Stardust/Menu/Assign Vignette References.");
            enabled = false;
            return;
        }
        LoadingStage.Say("Setting up the scene behind the menu");
        vignettes = MakeAll();
        if (pendingForce >= 0) { onlyThis = pendingForce; pendingForce = -1; }
        rig = GetComponent<MenuCameraRig>();
        if (rig == null) rig = gameObject.AddComponent<MenuCameraRig>();
        rig.RightBias = actionRightBias;
        BuildOverlay();
        EnsureLight();
        restoreAutoShift = WorldOrigin.AutoShift;
        WorldOrigin.AutoShift = false; // everything here stays inside the bubble; the origin never moves
        if (playOnStart) Play(onlyThis >= 0 ? onlyThis : 0);
    }

    void OnDisable()
    {
        if (instance == this) instance = null;
        StardustBudget.FrameMs = StardustBudget.DefaultFrameMs;
        if (vignettes == null) return;
        StopAll();
        WorldOrigin.AutoShift = restoreAutoShift;
    }

    void OnDestroy()
    {
        if (blackout != null && blackout.canvas != null) Destroy(blackout.canvas.gameObject); // on a scene unload the canvas may be gone first
    }

    /// <summary>Starts playing at a vignette (0-based), then onwards in order.</summary>
    public void Play(int vignetteIndex)
    {
        StopAll();
        Prepare(Mathf.Clamp(vignetteIndex, 0, vignettes.Length - 1));
    }

    /// <summary>Makes a vignette's scene on its stage (it generates while another plays, or while the screen is dark).</summary>
    void Prepare(int i)
    {
        Vignette v = MakeAll()[i]; // a fresh one: it keeps the state of its own scene
        Vector3 stage = StageOf(i);
        v.Prepare(new VignetteKit(v.GetType().Name, stage, shipPrefab, asteroidPrefab), stage);
        upcomingVignette = v;
        upcomingIndex = i;
        waited = 0f;
    }

    Vector3 StageOf(int i)
    {
        Vec3 s = VignetteTimeline.StageOf(i, vignettes.Length, stageRadius);
        return new Vector3(s.X, s.Y, s.Z);
    }

    int NextIndex() => onlyThis >= 0 ? Mathf.Clamp(onlyThis, 0, vignettes.Length - 1) : VignetteTimeline.Next(index, vignettes.Length);

    void StopAll()
    {
        if (currentVignette != null) currentVignette.End();
        if (upcomingVignette != null) upcomingVignette.End();
        currentVignette = upcomingVignette = null;
        playing = false;
        index = upcomingIndex = -1;
    }

    void Update()
    {
        if (vignettes == null) return;
        // While the screen is dark nothing moves, so the bodies may take most of the frame.
        StardustBudget.FrameMs = playing ? StardustBudget.DefaultFrameMs : darkVoxelMs;
        if (!playing)
        {
            // In the dark, waiting for the next scene to be whole.
            SetBlack(1f);
            if (upcomingVignette == null) { Prepare(NextIndex()); return; }
            waited += Time.deltaTime;
            if ((upcomingVignette.Ready && waited > 0.4f) || waited > readyTimeout) Launch();
            return;
        }

        time += Time.deltaTime;
        currentVignette.Tick(time);
        // One shown over and over is made in the dark, once the last one is cleared away: both would stand on the same stage.
        if (upcomingVignette == null && time >= VignetteTimeline.Length - 6f && NextIndex() != index) Prepare(NextIndex());
        if (time >= VignetteTimeline.Length)
        {
            currentVignette.End();
            currentVignette = null;
            playing = false;
            waited = 0f;
            SetBlack(1f);
            return;
        }
        SetBlack(VignetteTimeline.BlackAlpha(time));
        SetCaption(time);
    }

    /// <summary>The prepared scene starts playing.</summary>
    void Launch()
    {
        index = upcomingIndex;
        currentVignette = upcomingVignette;
        upcomingVignette = null;
        upcomingIndex = -1;
        time = 0f;
        playing = true;
        currentVignette.Reveal();
        currentVignette.Begin();
        rig.SetShot(ShotFor(currentVignette), StageOf(index));
        caption.text = currentVignette.Caption;
        rig.Apply(0f, currentVignette.FovKick);
    }

    ShotKey[] ShotFor(Vignette v)
    {
        foreach (ShotOverride o in shotOverrides)
            if (o != null && o.useOverride && o.keys != null && o.keys.Length > 0 && o.vignette == v.GetType().Name) return o.keys;
        return v.Shots;
    }

    void LateUpdate()
    {
        // The waiting scene stays unseen: its renderers are off until it launches (a wide shot could see its stage otherwise).
        if (upcomingVignette != null) upcomingVignette.HideUntilLaunch();
        if (!playing || currentVignette == null) return;
        rig.Apply(time, currentVignette.FovKick);
    }

    // ------------------------------------------------------------------ the fade and the caption

    void BuildOverlay()
    {
        var canvasObject = new GameObject("Menu vignette overlay");
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -100; // under the menu's own canvases
        var scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        RectTransform root = (RectTransform)canvasObject.transform;
        RectTransform fade = Ui.Node("Fade", root);
        blackout = Ui.Flat(fade, new Color(0f, 0f, 0f, 1f), false);
        RectTransform bar = Ui.Node("Caption", root).BottomBand(0f, 0f, 36f, 40f);
        caption = Ui.Label(bar, "", captionSize, Ink, UiWeight.Medium, TextAlignmentOptions.Center);
    }

    void SetBlack(float alpha)
    {
        if (blackout != null) blackout.color = new Color(0f, 0f, 0f, alpha);
        if (caption != null && !playing) caption.color = new Color(Ink.r, Ink.g, Ink.b, 0f);
    }

    void SetCaption(float t)
    {
        float a = VignetteTimeline.Between(t, 0.8f, 1.8f) * (1f - VignetteTimeline.Between(t, VignetteTimeline.Length - 1.8f, VignetteTimeline.Length - 0.8f));
        caption.color = new Color(Ink.r, Ink.g, Ink.b, a * 0.9f);
    }

    /// <summary>The scene needs a light (a directional one as the sun) to show anything: a menu scene without one gets a simple one.</summary>
    static void EnsureLight()
    {
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) return;
        var go = new GameObject("Menu sun");
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.4f;
        light.color = new Color(1f, 0.96f, 0.9f);
        go.transform.rotation = Quaternion.Euler(35f, -40f, 0f);
    }
}
