using System;
using System.Collections.Generic;
using Kamgam.SettingsGenerator;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The game's settings, kept by the KAMGAM Settings Generator (Assets/Kamgam/SettingsGenerator) and shown by SettingsMenu. All of them are defined here in code:
/// Graphics (quality level, render scale, anti-aliasing, shadows, frame cap, VSync, full screen), Audio (master volume), Controls (mouse feel, the key rows of
/// KeyBindings). Each is a KAMGAM setting with one of its Connections, which reads and applies the real thing (QualitySettings, the URP asset, AudioListener, the
/// Input Actions asset...), so they take effect without the menu being open: Boot loads and applies them before the first scene.
/// They are saved through Prefs (PlayerPrefs, or settings.json in a web build; Resources/Settings/StardustSettings is the SettingsProvider that names the key and the Input
/// Actions asset). KAMGAM's own auto save waits on Task.Delay, which a single-threaded web build can't be trusted with, so saving is done here: a second after the
/// last change, when the menu closes, when the game loses focus or is paused, and when the page is hidden.
/// </summary>
public static class GameSettings
{
    /// <summary>The SettingsProvider asset (made in the editor; without it a default one is made, with no key rebinding).</summary>
    public const string ProviderResource = "Settings/StardustSettings";
    /// <summary>The groups the menu resets a page by.</summary>
    public const string GeneralGroup = "General", GraphicsGroup = "Graphics", AudioGroup = "Audio", MouseGroup = "Mouse", KeysGroup = "Keys";

    /// <summary>A web build (the browser's canvas): VSync, the frame cap and the window mode are the browser's, and the render scale tops out at 100 %.</summary>
    public static bool Web => Application.platform == RuntimePlatform.WebGLPlayer;

    public static SettingsProvider Provider { get; private set; }
    /// <summary>The loaded settings, or null before Initialise.</summary>
    public static Settings Store { get; private set; }
    public static bool Ready => Store != null;
    /// <summary>The Input Actions asset the key rows rebind (the provider's; null without one).</summary>
    public static InputActionAsset Controls { get; private set; }

    /// <summary>Any setting changed or was reset (the menu follows it).</summary>
    public static event Action Changed;

    public static SettingOption Quality, Msaa, ShadowDistance, FrameCap;
    public static SettingFloat AutosaveEvery, MusicEvery, RenderScale, GlowStrength, GameFeel, CameraShakes, MasterVolume, AmbienceVolume, MusicVolume, Steer, Orbit, MapOrbit;
    public static SettingBool Autosave, Shadows, Glow, FineShadows, BouncedLight, ScreenFlashes, VSync, FullScreen, InvertY, HudBottom, PacedGc, OriginalParts, BodyBumps, BodyMacro, BodyCavity, BodySpaceLight, BodyGlints, BodyIceSheen, BodyFreshCuts;

    static float saveAt = -1f;
    static bool syncKeys;
    static GameObject runner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Provider = null; Store = null; Controls = null; Changed = null;
        Quality = null; Msaa = null; ShadowDistance = null; FrameCap = null;
        AutosaveEvery = null; Autosave = null; MusicEvery = null; RenderScale = null; MasterVolume = null; AmbienceVolume = null; MusicVolume = null; Steer = null; Orbit = null; MapOrbit = null;
        GameFeel = null; CameraShakes = null; ScreenFlashes = null; GlowStrength = null; Glow = null; FineShadows = null; BouncedLight = null;
        Shadows = null; VSync = null; FullScreen = null; InvertY = null; HudBottom = null; PacedGc = null; OriginalParts = null;
        BodyBumps = null; BodyMacro = null; BodyCavity = null; BodySpaceLight = null; BodyGlints = null; BodyIceSheen = null; BodyFreshCuts = null;
        saveAt = -1f; syncKeys = false; runner = null;
        KeyBindings.ResetStatics();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        try { Initialise(); }
        catch (Exception e) { Debug.LogError("[Stardust] The settings could not start: " + e); }
    }

    /// <summary>Makes the provider, defines every setting, then loads the saved values and applies them. Does nothing a second time.</summary>
    public static void Initialise()
    {
        if (Ready) return;
        LoadingStage.Say("Loading your settings");
        var asset = Resources.Load<SettingsProvider>(ProviderResource);
        if (asset != null) Provider = UnityEngine.Object.Instantiate(asset); // a copy: what is set below never reaches the asset
        else
        {
            Provider = ScriptableObject.CreateInstance<SettingsProvider>();
            Debug.LogWarning("[Stardust] Resources/" + ProviderResource + " is missing: the settings use a default provider, and there is no key rebinding.");
        }
        Provider.SettingsSaver = ScriptableObject.CreateInstance<SettingsSaverPrefs>();
        Provider.AutoSave = false;                           // saved here (Task.Delay is not for a web build)
        Provider.AutoSaveOnClose = false;
        Provider.AutoSaveOnQuit = false;
        Provider.ApplyOnSceneLoad = false;                   // applied once, at boot
        Provider.DisableAutoInitialization = true;
        Provider.DeleteSavedSettingsAtStart = false;
        Provider.RemoveUnknownSettingsAfterLoad = false;
        Provider.DontApplyBindingOverridesToAllInstances = true; // the rebinds land on the asset; ShipControls hands them to its copies (KeyBindings.Sync)
        Controls = Provider.InputActionAsset;

        Settings s = Provider.GetOrCreateRuntimeSettingsAsset();
        Define(s);
        Store = Provider.Settings; // loads the saved values and applies them all
        Store.OnSettingChanged += OnSettingChanged;
        KeepInRange();
        KeyBindings.Sync();

        runner = new GameObject("Settings") { hideFlags = HideFlags.HideInHierarchy };
        UnityEngine.Object.DontDestroyOnLoad(runner);
        runner.AddComponent<Runner>();
        WebShell.PageHidden -= SaveNow;
        WebShell.PageHidden += SaveNow;
    }

    static List<string> G(string group) => new List<string> { group };

    /// <summary>
    /// An option setting with its connection. KAMGAM's own GetOrCreateOption(.., connection) throws for any connection (it hands it on as an IConnection&lt;int&gt;,
    /// whose SetConnection overload on SettingOption always throws), so the setting is made without one and the connection set on it here, the way that method would.
    /// </summary>
    static SettingOption Option(Settings s, string id, int defaultOption, string group, IConnectionWithOptions<string> connection)
    {
        SettingOption setting = s.GetOrCreateOption(id, defaultOption, G(group), null, null, Provider);
        (connection as IConnectionWithSettingsAccess)?.SetSettings(s);
        (connection as IConnectionWithProviderAccess)?.SetProvider(Provider);
        setting.SetConnection(connection);
        return setting;
    }

    static void Define(Settings s)
    {
        // Graphics. Quality applies first (its connection's order is lowest): the other settings read the render pipeline asset it picks.
        Quality = Option(s, "graphics.quality", 0, GraphicsGroup, new QualityConnection());
        RenderScale = s.GetOrCreateFloat("graphics.renderScale", 1f, G(GraphicsGroup), new RenderScaleConnection { ReapplyOnQualityChange = true }, Provider);
        Msaa = Option(s, "graphics.msaa", 0, GraphicsGroup, new MSAAConnection());
        // The distance applies before the switch: with shadows off the distance is 0, and setting it after would turn them on again.
        var distances = new ShadowDistanceConnection(new List<float> { 25f, 50f, 100f, 200f }, false);
        distances.SetOptionLabels(new List<string> { "25 m", "50 m", "100 m", "200 m" });
        ShadowDistance = Option(s, "graphics.shadowDistance", 1, GraphicsGroup, distances);
        Shadows = s.GetOrCreateBool("graphics.shadows", true, G(GraphicsGroup), new ShadowConnection { Order = 1 }, Provider);
        // Picture effects (PictureEffects): each can be off, which the web build needs.
        FineShadows = s.GetOrCreateBool("graphics.fineShadows", PictureEffects.FineShadowsDefault, G(GraphicsGroup), new GetSetConnection<bool>(() => PictureEffects.FineShadows, v => PictureEffects.FineShadows = v), Provider);
        Glow = s.GetOrCreateBool("graphics.glow", PictureEffects.GlowDefault, G(GraphicsGroup), new GetSetConnection<bool>(() => PictureEffects.Glow, v => PictureEffects.Glow = v), Provider);
        GlowStrength = s.GetOrCreateFloat("graphics.glowStrength", 1f, G(GraphicsGroup), new GetSetConnection<float>(() => PictureEffects.GlowStrength, v => PictureEffects.GlowStrength = v), Provider);
        BouncedLight = s.GetOrCreateBool("graphics.bouncedLight", PictureEffects.BouncedLightDefault, G(GraphicsGroup), new GetSetConnection<bool>(() => PictureEffects.BouncedLight, v => PictureEffects.BouncedLight = v), Provider);
        // Game feel (Juice): bounces, bursts and glows; the camera's kicks; bright flashes on their own, for players they bother.
        GameFeel = s.GetOrCreateFloat("graphics.gameFeel", 1f, G(GraphicsGroup), new GetSetConnection<float>(() => Juice.Bounce, v => Juice.Bounce = v), Provider);
        CameraShakes = s.GetOrCreateFloat("graphics.cameraShake", 1f, G(GraphicsGroup), new GetSetConnection<float>(() => Juice.Shake, v => Juice.Shake = v), Provider);
        ScreenFlashes = s.GetOrCreateBool("graphics.screenFlashes", true, G(GraphicsGroup), new GetSetConnection<bool>(() => Juice.Flashes, v => Juice.Flashes = v), Provider);
        if (!Web)
        {
            FrameCap = Option(s, "graphics.frameCap", 0, GraphicsGroup,
                new FrameRateConnection { RemoveUnlimited = false, CustomFrameRates = new List<int> { -1, 30, 60, 90, 120, 144, 240 } });
            VSync = s.GetOrCreateBool("graphics.vsync", false, G(GraphicsGroup), new VSyncConnection(), Provider);
            FullScreen = s.GetOrCreateBool("graphics.fullscreen", false, G(GraphicsGroup), new FullScreenConnection(), Provider);
        }
        BodyBumps = s.GetOrCreateBool("graphics.bodyBumps", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.Bumps, v => BodyLook.Bumps = v), Provider);
        BodyMacro = s.GetOrCreateBool("graphics.bodyMacro", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.Macro, v => BodyLook.Macro = v), Provider);
        BodyCavity = s.GetOrCreateBool("graphics.bodyCavity", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.Cavity, v => BodyLook.Cavity = v), Provider);
        BodySpaceLight = s.GetOrCreateBool("graphics.bodySpaceLight", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.SpaceLight, v => BodyLook.SpaceLight = v), Provider);
        BodyGlints = s.GetOrCreateBool("graphics.bodyGlints", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.Glints, v => BodyLook.Glints = v), Provider);
        BodyIceSheen = s.GetOrCreateBool("graphics.bodyIceSheen", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.IceSheen, v => BodyLook.IceSheen = v), Provider);
        BodyFreshCuts = s.GetOrCreateBool("graphics.bodyFreshCuts", true, G(GraphicsGroup), new GetSetConnection<bool>(() => BodyLook.FreshCuts, v => BodyLook.FreshCuts = v), Provider);
        // Interface (on the Graphics page, so its reset covers it): the HUD strip's side of the screen, read by HudStrip.
        HudBottom = s.GetOrCreateBool("interface.hudBottom", true, G(GeneralGroup), new GetSetConnection<bool>(() => HudStrip.AtBottom, v => HudStrip.AtBottom = v), Provider);
        PacedGc = s.GetOrCreateBool("general.pacedGc", true, G(GeneralGroup), new GetSetConnection<bool>(() => GcPacer.Enabled, v => GcPacer.Enabled = v), Provider);
        OriginalParts = s.GetOrCreateBool("general.originalParts", false, G(GeneralGroup), new GetSetConnection<bool>(() => PartLooks.Original, v => PartLooks.Original = v), Provider);
        // General: autosaves on or off, and the minutes of play between them (read live by Autosaver).
        Autosave = s.GetOrCreateBool("general.autosave", true, G(GeneralGroup), new GetSetConnection<bool>(() => Autosaver.Enabled, v => Autosaver.Enabled = v), Provider);
        AutosaveEvery = s.GetOrCreateFloat("general.autosaveEvery", 5f, G(GeneralGroup), new GetSetConnection<float>(() => Autosaver.EveryMinutes, v => Autosaver.EveryMinutes = v), Provider);
        // General: how often a music track plays, in minutes (read live by BackgroundAudio).
        MusicEvery = s.GetOrCreateFloat("general.musicEvery", 12f, G(GeneralGroup), new GetSetConnection<float>(() => BackgroundAudio.MusicEveryMinutes, v => BackgroundAudio.MusicEveryMinutes = v), Provider);
        // Audio: every sound plays through the listener (no mixer groups, no separate music), so the master volume is the one control.
        MasterVolume = s.GetOrCreateFloat("audio.master", 100f, G(AudioGroup), new AudioVolumeConnection(new Vector2(SettingsMath.VolumeMin, SettingsMath.VolumeMax)), Provider);
        AmbienceVolume = s.GetOrCreateFloat("audio.ambience", 0.35f, G(AudioGroup), new GetSetConnection<float>(() => BackgroundAudio.Volume, v => BackgroundAudio.Volume = v), Provider);
        MusicVolume = s.GetOrCreateFloat("audio.music", 0.6f, G(AudioGroup), new GetSetConnection<float>(() => BackgroundAudio.MusicVolume, v => BackgroundAudio.MusicVolume = v), Provider);
        // Controls: the mouse feel lives in ControlPrefs, which ShipFlight, OrbitCamera and MapScreen read.
        Steer = s.GetOrCreateFloat("controls.steer", 1f, G(MouseGroup), new GetSetConnection<float>(() => ControlPrefs.Steer, v => ControlPrefs.Steer = v), Provider);
        Orbit = s.GetOrCreateFloat("controls.orbit", 1f, G(MouseGroup), new GetSetConnection<float>(() => ControlPrefs.Orbit, v => ControlPrefs.Orbit = v), Provider);
        MapOrbit = s.GetOrCreateFloat("controls.mapOrbit", 1f, G(MouseGroup), new GetSetConnection<float>(() => ControlPrefs.MapOrbit, v => ControlPrefs.MapOrbit = v), Provider);
        InvertY = s.GetOrCreateBool("controls.invertY", false, G(MouseGroup), new GetSetConnection<bool>(() => ControlPrefs.InvertY, v => ControlPrefs.InvertY = v), Provider);
        KeyBindings.Define(s, Provider, Controls, G(KeysGroup));
    }

    /// <summary>A saved value outside what this build allows (a render scale above 100 % saved on the desktop and loaded in a web build) is brought inside it.</summary>
    static void KeepInRange()
    {
        float scale = SettingsMath.Snap(RenderScale.GetValue(), SettingsMath.RenderScaleMin, SettingsMath.RenderScaleMax(Web), SettingsMath.RenderScaleStep);
        if (!Mathf.Approximately(scale, RenderScale.GetValue())) RenderScale.SetValue(scale);
    }

    static void OnSettingChanged(ISetting setting)
    {
        saveAt = Time.unscaledTime + 1f;
        if (setting != null && setting.GetID().StartsWith("key.", StringComparison.Ordinal)) syncKeys = true; // the override is applied just after this event
        Changed?.Invoke();
    }

    /// <summary>Puts every setting of a group back to its default (a key row's default is the binding the game shipped with).</summary>
    public static void ResetGroup(string group)
    {
        if (!Ready) return;
        Provider.ResetGroup(group);
        if (group == KeysGroup) KeyBindings.Sync();
        if (group == GraphicsGroup) GraphicsOptimizer.Forget();
        saveAt = Time.unscaledTime + 1f;
        Changed?.Invoke();
    }

    /// <summary>Writes the settings to Prefs now, if anything changed since the last write.</summary>
    public static void SaveNow()
    {
        if (!Ready || saveAt < 0f) return;
        saveAt = -1f;
        Provider.Save();
    }

    static void Tick()
    {
        if (syncKeys) { syncKeys = false; KeyBindings.Sync(); }
        if (saveAt >= 0f && Time.unscaledTime >= saveAt) SaveNow();
    }

    sealed class Runner : MonoBehaviour
    {
        void Update() => Tick();
        void OnApplicationPause(bool paused) { if (paused) SaveNow(); }
        void OnApplicationFocus(bool focus) { if (!focus) SaveNow(); }
        void OnApplicationQuit() => SaveNow();
    }
}
