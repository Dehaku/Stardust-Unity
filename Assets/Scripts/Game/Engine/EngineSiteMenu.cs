using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>What of the engine site is under a line of sight (for its right-click menu).</summary>
public sealed partial class EngineSite
{
    /// <summary>
    /// The first section or bit of deck a ray meets, by plain boxes and rings in the site's own frame, so it works for every shape at any height it is built
    /// to. Section is null for the deck itself.
    /// </summary>
    public bool Hit(Ray ray, out EngineSection? section, out float distance)
    {
        section = null;
        distance = float.MaxValue;
        for (int i = 0; i < sectionRoots.Length; i++)
        {
            if (!(shown[i] > 0f) || (EngineSection)i == EngineSection.GroundGrinder) continue;
            SiteSpot spot = SiteLayout.Spot((EngineSection)i);
            Transform t = sectionRoots[i];
            var box = new Bounds(new Vector3(0f, spot.Height * 0.5f, 0f), new Vector3(spot.HalfX * 2f, spot.Height, spot.HalfZ * 2f)); // the root's own scale grows it
            if (!box.IntersectRay(new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformVector(ray.direction)), out float along)) continue;
            // Ray makes its direction one long: measure back in metres.
            Vector3 local = t.InverseTransformPoint(ray.origin) + t.InverseTransformVector(ray.direction).normalized * along;
            float far = Mathf.Max(0f, Vector3.Dot(t.TransformPoint(local) - ray.origin, ray.direction));
            if (far < distance) { distance = far; section = (EngineSection)i; }
        }
        // The deck: its top or its underside, whichever faces the eye. The hole in its middle is the ground grinder.
        Vector3 from = transform.InverseTransformPoint(ray.origin), way = transform.InverseTransformDirection(ray.direction);
        float level = from.y > 0f ? 0f : -SiteLayout.DeckThick;
        if (Mathf.Abs(way.y) > 1e-5f)
        {
            float along = (level - from.y) / way.y;
            Vector3 at = from + way * along;
            float out_ = new Vector2(at.x, at.z).magnitude;
            if (along > 0f && along < distance && out_ < SiteLayout.DeckRadius)
            {
                distance = along;
                section = from.y > 0f && out_ < SiteLayout.StripeRadius ? EngineSection.GroundGrinder : (EngineSection?)null;
            }
        }
        return distance < float.MaxValue;
    }

    /// <summary>The home planet is in the way (by its average ground: its far stand-in has no collider).</summary>
    public bool BehindPlanet(Ray ray, float distance)
    {
        Vector3 to = transform.position - Up * planetBelow - ray.origin;
        float middle = Vector3.Dot(to, ray.direction), aside = (to - ray.direction * middle).sqrMagnitude, r = groundRadius;
        return middle > 0f && aside < r * r && middle - Mathf.Sqrt(r * r - aside) < distance;
    }
}

/// <summary>
/// The right-click menu of the engine site's buildings: a quick right-click (a tap, as the part panels take it; holding the button still steers) on a section
/// or the deck opens a small box at the pointer with its name, how far it is built or what it gives, and a button to the Celestial Engine's window. A waypoint's
/// marker or a ship's part under the pointer comes first. Esc, a click elsewhere or another window closes it. Made at start (no scene setup).
/// </summary>
[DefaultExecutionOrder(-55)] // after WaypointMenu (-60), before PartPanels (-50)
public sealed class EngineSiteMenu : MonoBehaviour
{
    const float Width = 340f, LineTop = 34f, ButtonHeight = 34f, Pad = 14f;
    /// <summary>The farthest building that can be clicked, in metres.</summary>
    const float Reach = 6000f;

    static EngineSiteMenu instance;

    public static bool IsOpen => instance != null && instance.open;
    /// <summary>The menu is up, or used this frame's Escape to close: nothing else should act on it.</summary>
    public static bool UsesEscape => instance != null && (instance.open || instance.escapeFrame == Time.frameCount);

    /// <summary>The point is on the open menu, or the left click that closes it is still down: the game's tools and wheel leave the mouse alone.</summary>
    public static bool PointerOver(Vector2 pointer)
    {
        if (instance == null) return false;
        if (instance.swallow) return true;
        return instance.open && (instance.Contains(pointer) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<EngineSiteMenu>() != null) return;
        var go = new GameObject("Engine Site Menu");
        DontDestroyOnLoad(go);
        go.AddComponent<EngineSiteMenu>();
    }

    TapDetector tap;
    EngineSection? pressed, picked; // null: the deck
    bool open, swallow;
    int escapeFrame = -1;
    float nextRefresh;
    Canvas canvas;
    RectTransform panel, divider, button;
    TMP_Text title, line;

    void Awake() => instance = this;
    void OnDestroy() { if (instance == this) instance = null; }

    void Build()
    {
        var root = new GameObject("Engine Site Menu UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 35; // as the waypoint menu
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Ui.Node("Panel", root.transform);
        panel.anchorMin = panel.anchorMax = Vector2.zero;
        panel.pivot = new Vector2(0f, 1f);
        Ui.Frame(panel, Ui.Window, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f), true, 0.6f);
        title = Ui.Label(panel, "", 21f, Ui.Text, UiWeight.SemiBold);
        title.rectTransform.TopBand(Pad, Pad, 7f, 28f);
        line = Ui.Para(panel, "", 16f, Ui.Dim);
        divider = Ui.Node("Divider", panel);
        Ui.Flat(divider, new Color(1f, 1f, 1f, 0.08f));
        Button go = Ui.Button(panel, "Open the Celestial Engine", UiButton.Primary, OpenEngine, 18f);
        button = (RectTransform)go.transform;
        panel.gameObject.SetActive(false);
    }

    void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) { swallow = false; tap.Cancel(); Close(); return; }
        Vector2 pointer = mouse.position.ReadValue();
        if (!mouse.leftButton.isPressed) swallow = false;

        if (open)
        {
            Keyboard keys = Keyboard.current;
            bool down = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) { escapeFrame = Time.frameCount; Close(); }
            else if (Site() == null || Busy() || EnginePanel.IsOpen) Close();
            else if (down && !Contains(pointer))
            {
                swallow = mouse.leftButton.wasPressedThisFrame; // the click only closes the menu: it doesn't fire
                Close();
            }
            else if (Time.unscaledTime >= nextRefresh) Fill();
        }

        if (mouse.rightButton.wasPressedThisFrame)
        {
            tap.Cancel();
            if (CanOpen(pointer) && Under(pointer, out pressed)) tap.Press(Time.unscaledTime, pointer.x, pointer.y);
        }
        if (mouse.rightButton.isPressed) tap.Move(pointer.x, pointer.y);
        if (mouse.rightButton.wasReleasedThisFrame && tap.Release(Time.unscaledTime, pointer.x, pointer.y) && CanOpen(pointer)) Open(pointer);
    }

    static EngineSite Site() => EngineRunner.Active != null ? EngineRunner.Active.Site : null;

    /// <summary>Something that leaves no room for the menu: the map, Settings, a card, building, arranging the HUD.</summary>
    static bool Busy()
    {
        Ship ship = Pilot.Ship;
        return ship == null || ShipControls.Blocked || MapScreen.IsOpen || SettingsMenu.IsOpen || StoryCard.IsOpen || ConfirmDialog.IsOpen || HudArranger.Arranging
            || (ship.Build != null && ship.Build.Active);
    }

    static bool CanOpen(Vector2 pointer) =>
        Site() != null && !Busy() && !PartPanels.PointerOver && !WaypointMenu.Claims(pointer) && !GameHud.PointerOverHud(pointer);

    /// <summary>The section (null: the deck) under the pointer, when nothing is in front of it. A ship's part anywhere under the pointer wins: its panel opens instead.</summary>
    static bool Under(Vector2 pointer, out EngineSection? section)
    {
        section = null;
        Camera cam = Camera.main;
        EngineSite site = Site();
        if (cam == null || site == null) return false;
        Ray ray = cam.ScreenPointToRay(pointer);
        if (!site.Hit(ray, out section, out float distance) || distance > Reach || site.BehindPlanet(ray, distance)) return false;
        if (PartPanels.Active != null && PartPanels.Active.Pick(pointer, out _, out _)) return false;
        return !Physics.Raycast(ray, out RaycastHit hit, distance - 1f, ~0, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(site.transform); // a rock in front
    }

    bool Contains(Vector2 pointer) => RectTransformUtility.RectangleContainsScreenPoint(panel, pointer, null);

    void Open(Vector2 pointer)
    {
        if (panel == null) Build();
        picked = pressed;
        Fill();
        float tall = Mathf.Clamp(line.GetPreferredValues(line.text, Width - Pad * 2f, 200f).y + 2f, 22f, 66f);
        line.rectTransform.TopBand(Pad, Pad, LineTop, tall);
        divider.TopBand(8f, 8f, LineTop + tall + 6f, 1f);
        button.TopBand(8f, 8f, LineTop + tall + 14f, ButtonHeight);
        float height = LineTop + tall + 14f + ButtonHeight + 8f;
        panel.sizeDelta = new Vector2(Width, height);
        // Its top left at the pointer; on the other side of the pointer where it would leave the screen.
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        float screenW = Screen.width / scale, screenH = Screen.height / scale, x = pointer.x / scale, y = pointer.y / scale;
        if (x + Width > screenW) x -= Width;
        if (y - height < 0f) y += height;
        panel.anchoredPosition = new Vector2(Mathf.Clamp(x, 0f, Mathf.Max(0f, screenW - Width)), Mathf.Clamp(y, Mathf.Min(height, screenH), screenH));
        panel.gameObject.SetActive(true);
        open = true;
        UiSkin.Click();
    }

    void Close()
    {
        if (!open) return;
        open = false;
        panel.gameObject.SetActive(false);
    }

    /// <summary>The name and the line under it, as things stand now.</summary>
    void Fill()
    {
        nextRefresh = Time.unscaledTime + 0.5f;
        EngineProject p = EngineRunner.Project;
        string name = picked.HasValue ? EngineRules.Of(picked.Value).Name : EngineSite.SiteName, about = Describe(p, picked);
        if (title.text != name) title.text = name;
        if (line.text != about) line.text = about;
    }

    static string Describe(EngineProject p, EngineSection? section)
    {
        if (p == null) return "";
        if (!section.HasValue)
        {
            int done = 0;
            foreach (EngineSectionDef s in EngineRules.Sections) if (p.Done(s.Section)) done++;
            return $"{done} of {EngineRules.Sections.Count} projects done" + (p.OpenStage <= EngineRules.StageCount ? $". Stage {p.OpenStage}: {EngineRules.StageName(p.OpenStage)}" : "");
        }
        EngineSectionDef d = EngineRules.Of(section.Value);
        if (p.Done(d.Section)) return d.Gives;
        double share = p.Progress(d.Section);
        if (!(share > 0.0)) return $"Not begun: a project of stage {d.Stage}, {EngineRules.StageName(d.Stage)}";
        return $"{System.Math.Floor(share * 100.0):0}% built: {Ui.Num((float)(share * d.Mass))} of {Ui.Num((float)d.Mass)} Mass";
    }

    void OpenEngine()
    {
        Close();
        if (!EnginePanel.OpenRemote() && Player.Active != null) Player.Active.Say("The Celestial Engine has no project yet");
    }
}
