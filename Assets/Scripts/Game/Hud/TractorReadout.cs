using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The Tractor beam's readout, floating on what it holds: the target's speed in big letters (down to fractions of a millimetre a second, so you can see
/// whether a huge body is budging at all), what the beam adds each second, its Mass, whether it nears the ship, and the keys. With nothing gripped it
/// marks what the beam would grip. Reads the flown ship's TractorGrip and its transforms every frame, so it keeps no position. Under the part
/// panels and windows, hidden by the map and in build mode.
/// </summary>
public sealed class TractorReadout : MonoBehaviour
{
    const float Margin = 70f;
    static TractorReadout instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    public static void Ensure()
    {
        if (instance == null) instance = new GameObject("Tractor readout").AddComponent<TractorReadout>();
    }

    Canvas canvas;
    RectTransform root;
    TMP_Text big, small;
    RectTransform plate;
    Camera cam;
    readonly StringBuilder sb = new StringBuilder(256);
    float nextText, speed;
    int keysVersion = -1;
    string grip, near, far, brake;

    void Awake()
    {
        var go = new GameObject("Tractor readout UI", typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(transform, false);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 11; // above the HUD (10), under the part panels (12) and the windows
        root = Ui.Node("Target", (RectTransform)go.transform);
        root.anchorMin = root.anchorMax = Vector2.zero;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = Vector2.zero;
        plate = Ui.Node("Plate", root);
        plate.anchorMin = plate.anchorMax = new Vector2(0.5f, 0.5f);
        plate.pivot = new Vector2(0.5f, 0f);
        plate.anchoredPosition = new Vector2(0f, -5f);
        Ui.Flat(plate, new Color(0.02f, 0.04f, 0.07f, 0.62f)); // the text has to read against a bright nebula too
        big = Line("Speed", 27f, 72f, 36f, UiWeight.Bold); // the scan panel is to the right of the target and below, so this sits above it
        small = Line("Details", 15f, 0f, 90f, UiWeight.Medium);
        root.gameObject.SetActive(false);
    }

    TMP_Text Line(string name, float size, float y, float height, UiWeight weight)
    {
        TMP_Text t = Ui.Label(root, "", size, Ui.Text, weight, TextAlignmentOptions.Bottom);
        t.name = name;
        t.overflowMode = TextOverflowModes.Overflow;
        t.outlineWidth = 0.16f;
        t.outlineColor = new Color32(0, 0, 0, 190);
        RectTransform r = t.rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0f, y);
        r.sizeDelta = new Vector2(620f, height);
        return t;
    }

    void LateUpdate()
    {
        Ship ship = Pilot.Ship;
        TractorGrip beam = ship != null ? ship.Beam : null;
        bool show = beam != null && beam.Installed && !MapScreen.IsOpen && !(ship.Build != null && ship.Build.Active);
        if (show && cam == null) cam = Camera.main;
        string notice = show ? beam.Notice : null;
        if (!show || cam == null || (!beam.Holding && !beam.HasAim && notice == null)) { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); return; }

        Vector3 at = beam.Holding ? beam.HeldPoint : beam.HasAim ? beam.AimPoint : cam.transform.position + cam.transform.forward * 50f;
        Vector3 screen = cam.WorldToScreenPoint(at);
        float width = Screen.width, height = Screen.height;
        if (screen.z > 0f && beam.Holding) screen.y = Mathf.Max(screen.y, cam.WorldToScreenPoint(at + cam.transform.up * beam.HeldRadius).y); // over its top edge
        if (screen.z <= 0f)
        {
            // Behind the camera: out at the edge it is towards.
            screen.x = width * 0.5f + (width * 0.5f - screen.x) * 1e4f;
            screen.y = height * 0.5f + (height * 0.5f - screen.y) * 1e4f;
        }
        float scale = Mathf.Max(0.01f, canvas.scaleFactor);
        float below = HudStrip.AtBottom ? HudStrip.BarHeight + ToolsBarRules.Height + 130f : 160f; // clear of the strip and the tools bar
        screen.x = Mathf.Clamp(screen.x, Margin * 2f, width - Margin * 2f);
        screen.y = Mathf.Clamp(screen.y + (beam.Holding ? 14f : 40f) * scale, // clear of the reticle
            Mathf.Min(height * 0.5f, below), height - Margin - 110f * scale);
        root.anchoredPosition = new Vector2(screen.x, screen.y) / scale;
        bool fresh = !root.gameObject.activeSelf;
        if (fresh) { root.gameObject.SetActive(true); speed = beam.Speed; }

        speed = Mathf.Lerp(speed, beam.Speed, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
        if (!fresh && Time.unscaledTime < nextText) return;
        nextText = Time.unscaledTime + 0.1f;
        ReadKeys();
        if (beam.Holding) Held(beam); else Aimed(beam);
        if (notice != null) small.text = "<color=#" + Ui.HexAmber + ">" + notice + "</color>" + (beam.Holding ? "\n" + small.text : "");
        float tall = small.preferredHeight;
        big.rectTransform.anchoredPosition = new Vector2(0f, tall + 2f);
        plate.sizeDelta = new Vector2(Mathf.Max(small.preferredWidth, big.preferredWidth) + 24f, tall + 10f + (beam.Holding ? 36f : 0f));
    }

    void Aimed(TractorGrip beam)
    {
        big.text = "";
        small.text = beam.HasAim ? (beam.AimIsShip ? beam.AimName + "   " : "") + "<color=#" + Ui.HexAccent + ">[" + grip + "]</color> grip" : "";
    }

    void Held(TractorGrip beam)
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        bool stuck = beam.Pushing && speed < 0.001f;
        big.text = TractorRules.SpeedText(speed);
        big.color = !beam.Powered ? Ui.Bad : stuck ? Ui.Amber : Ui.Text;

        sb.Clear();
        sb.Append("<color=#").Append(Ui.HexAccent).Append('>').Append(!beam.Powered ? "NO POWER" : beam.Feeding ? beam.FeedStatus : TractorRules.GainText(beam.Effort < 0.01f && !beam.Pushing ? 0f : beam.Gain)).Append("</color>\n");
        sb.Append(beam.HeldMass.ToString("N0", c)).Append(" Mass   ");
        float closing = beam.Closing;
        if (Mathf.Abs(closing) < 0.0005f) sb.Append("keeping its distance");
        else sb.Append(closing > 0f ? "nearing you at " : "leaving you at ").Append(TractorRules.SpeedText(closing));
        sb.Append("\n<size=88%><color=#C4D2DC>");
        if (beam.Feeding) { Key(near).Append(" or "); Key(grip).Append(" stop feeding"); }
        else if (beam.Steering) { sb.Append("flight keys move and turn it   "); Key(brake).Append(" stop it   "); Key(grip).Append(" done"); }
        else
        {
            Key(near).Append(" nearer   ");
            Key(far).Append(" away   ");
            if (beam.FeedRefusal() == null) Key(near + " " + near).Append(" feed the grinder   ");
            Key("hold " + grip).Append(" steer   ");
            Key(grip).Append(" let go");
        }
        sb.Append("</color></size>");
        small.text = sb.ToString();
    }

    StringBuilder Key(string key) => sb.Append("<color=#").Append("E6F0F5").Append(">[").Append(key).Append("]</color>");

    void ReadKeys()
    {
        if (keysVersion == KeyBindings.Version && grip != null) return;
        keysVersion = KeyBindings.Version;
        grip = KeyBindings.KeyText("Ship", "Tractor", "F");
        brake = KeyBindings.KeyText("Ship", "Brake", "X");
        near = ReelKey("positive", "R");
        far = ReelKey("negative", "G");
    }

    static string ReelKey(string part, string fallback)
    {
        foreach (KeyRow row in KeyBindings.Rows)
            if (row.Map == "Ship" && row.ActionName == "Reel" && row.Action.bindings[row.BindingIndex].name == part) return row.Display;
        return fallback;
    }
}
